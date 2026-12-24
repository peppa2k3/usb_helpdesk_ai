using System.Diagnostics.Eventing.Reader;
using System.IO;
using System.Runtime.InteropServices;

namespace Helpdesk;

static class Scan
{
    [StructLayout(LayoutKind.Sequential)]
    struct Memory
    {
        public uint Size, Load;
        public ulong Total, Available, Page, FreePage, Virtual, FreeVirtual, Extended;
    }

    [DllImport("kernel32.dll")]
    static extern bool GlobalMemoryStatusEx(ref Memory memory);

    public static long FreeMB()
    {
        var m = new Memory { Size = (uint)Marshal.SizeOf<Memory>() };
        return GlobalMemoryStatusEx(ref m) ? (long)(m.Available >> 20) : -1;
    }

    public static Snapshot Read(int hours, bool vi, CancellationToken ct)
    {
        var hits = new List<Hit>();
        var issues = new List<string>();
        var now = DateTime.UtcNow;
        foreach (var channel in new[] { "System", "Application" })
        {
            try
            {
                string xpath = $"*[System[(Level=1 or Level=2 or Level=3) and TimeCreated[timediff(@SystemTime) <= {hours * 3600000L}]]]";
                using var reader = new EventLogReader(new EventLogQuery(channel,PathType.LogName,xpath)
                    { ReverseDirection = true });
                for (int i=0; ; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    using var e = reader.ReadEvent();
                    if (e == null) break;
                    if (i == 500) { issues.Add(channel + " (max 500)"); break; }
                    hits.Add(new(channel,e.ProviderName ?? "?",e.Id,e.TimeCreated?.ToUniversalTime() ?? DateTime.MinValue));
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                issues.Add(channel + " / " + ex.GetType().Name);
            }
        }
        long disk = -1;
        try { disk = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)!).AvailableFreeSpace >> 30; }
        catch (Exception) { issues.Add("Disk N/A"); }
        long ram = FreeMB();
        if (ram < 0) issues.Add("RAM N/A");
        return new(now,hours,ram,disk,issues.ToArray(),Rules.Group(hits,vi));
    }
}
