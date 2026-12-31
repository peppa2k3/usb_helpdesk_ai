using System.IO;
using System.Management;
using System.Net.NetworkInformation;

namespace Helpdesk;

static partial class Inspect
{
    public static Probe Run(CheckKind kind, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var now = DateTime.UtcNow;
        try
        {
            var lines = new List<string>();
            string metrics;
            bool review=false;
            switch (kind)
            {
                case CheckKind.Storage:
                    var states = new List<string>();
                    Query(@"root\Microsoft\Windows\Storage",
                        "SELECT FriendlyName, HealthStatus FROM MSFT_PhysicalDisk", ct, row => {
                            var state = Probe.StorageStatus(row["HealthStatus"] is { } code ? Convert.ToInt32(code) : null);
                            states.Add(state);
                            lines.Add($"{row["FriendlyName"]} · {state}");
                        });
                    if (states.All(s=>s=="Unknown")) return Probe.Missing(kind,string.Join("\n",lines));
                    review = states.Any(s=>s is "Warning" or "Unhealthy");
                    metrics =
                        string.Join(", ",states.GroupBy(s=>s).Select(g=>$"{g.Key}={g.Count()}"));
                    break;
                case CheckKind.Devices:
                    var codes = new List<int>();
                    int read = 0;
                    Query(@"root\cimv2","SELECT Name, ConfigManagerErrorCode FROM Win32_PnPEntity",ct,row => {
                        if (row["ConfigManagerErrorCode"] is not { } value) return;
                        read++;
                        int code = Convert.ToInt32(value);
                        if(code==0) return;
                        codes.Add(code);
                        lines.Add($"{row["Name"]} · Code {code}");
                    });
                    if (read==0) return Probe.Missing(kind,"PnP");
                    review=codes.Count>0;
                    metrics = $"PnP checked={read}, nonzero={codes.Count} " +
                        string.Join(", ",codes.GroupBy(x=>x).Select(g=>$"Code {g.Key} ×{g.Count()}"));
                    break;
                case CheckKind.Network:
                    int up=0, dns=0, gateway=0;
                    foreach(var nic in NetworkInterface.GetAllNetworkInterfaces())
                    {
                        ct.ThrowIfCancellationRequested();
                        if (nic.NetworkInterfaceType==NetworkInterfaceType.Loopback ||
                            nic.OperationalStatus!=OperationalStatus.Up) continue;
                        var ip = nic.GetIPProperties();
                        up++;
                        if (ip.DnsAddresses.Count>0) dns++;
                        if (ip.GatewayAddresses.Count>0) gateway++;
                        lines.Add($"{nic.Name} · DNS ×{ip.DnsAddresses.Count} · Gateway ×{ip.GatewayAddresses.Count}");
                    }
                    review=up==0 || dns==0 || gateway==0;
                    metrics=$"Adapters up={up}, with DNS={dns}, with gateway={gateway}";
                    break;
                case CheckKind.Dumps:
                    var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                    var folder = new DirectoryInfo(Path.Combine(windows,"Minidump"));
                    FileInfo[] dumps;
                    try { dumps = folder.GetFiles("*.dmp"); }
                    catch(DirectoryNotFoundException) { dumps=[]; }
                    var full = new DirectoryInfo(windows).GetFiles("MEMORY.DMP");
                    var files = dumps.Concat(full).OrderByDescending(f=>f.LastWriteTimeUtc).ToArray();
                    review=files.Length>0;
                    metrics=$"Minidumps={dumps.Length}, MEMORY.DMP={full.Length}";
                    if(files.Length>0) metrics += $", latest UTC={files[0].LastWriteTimeUtc:u}";
                    lines.AddRange(files.Take(10).Select(f=>$"{f.LastWriteTimeUtc:u} · {f.Name}"));
                    break;
                case CheckKind.Performance: return Performance(ct);
                case CheckKind.Smart: return Smart(ct);
                case CheckKind.Drivers: return Drivers(ct);
                case CheckKind.Services: return Services(ct);
                case CheckKind.Updates: return Updates(ct);
                default: throw new ArgumentOutOfRangeException(nameof(kind));
            }
            ct.ThrowIfCancellationRequested();
            return new(kind,now,metrics,string.Join("\n",lines),review ? ResultState.Review : ResultState.Collected);
        }
        catch(Exception ex) when (ex is not OperationCanceledException)
        {
            return Probe.Missing(kind,ex.GetType().Name);
        }
    }

    static void Query(string scope,string query,CancellationToken ct, Action<ManagementObject> visit)
    {
        using var search = new ManagementObjectSearcher(scope,query,
            new System.Management.EnumerationOptions { Timeout=TimeSpan.FromSeconds(12), Rewindable=false });
        using var rows = search.Get();
        foreach(ManagementObject row in rows)
        {
            using(row) { ct.ThrowIfCancellationRequested(); visit(row); }
        }
    }
}
