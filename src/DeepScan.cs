using System.Diagnostics.Eventing.Reader;
using System.Runtime.InteropServices;

namespace Helpdesk;

static partial class Inspect
{
    [DllImport("kernel32.dll")]
    static extern bool GetSystemTimes(out long idle, out long kernel, out long user);

    static Probe Finish(CheckKind kind,string metrics,IEnumerable<string> details,bool review) =>
        new(kind,DateTime.UtcNow,metrics,string.Join("\n",details),
            review ? ResultState.Review : ResultState.Collected);

    static Probe Performance(CancellationToken ct)
    {
        int? cpu=null;
        if(GetSystemTimes(out var idle,out var kernel,out var user))
        {
            if(ct.WaitHandle.WaitOne(1000)) ct.ThrowIfCancellationRequested();
            if(GetSystemTimes(out var i,out var k,out var u))
                cpu=Signals.Cpu(i-idle,k-kernel,u-user);
        }
        var mem=Scan.MemoryReading();
        if(cpu==null && mem.Load==null) return Probe.Missing(CheckKind.Performance,"GetSystemTimes / GlobalMemoryStatusEx");
        return Finish(CheckKind.Performance,
            $"CPU (1s)={cpu?.ToString() ?? "N/A"}%, RAM={mem.Load?.ToString() ?? "N/A"}%, available/total MiB={mem.Free}/{mem.Total}",
            [$"Logical CPU (process) ×{Environment.ProcessorCount}"],Signals.Pressure(cpu,mem.Load));
    }

    static Probe Smart(CancellationToken ct)
    {
        int predicted=0, flags=0, counters=0, risks=0;
        var lines=new List<string>();
        try
        {
            Query(@"root\wmi","SELECT PredictFailure FROM MSStorageDriver_FailurePredictStatus",ct,row=>{
                if(row["PredictFailure"] is not bool flag) return;
                predicted++;
                if(flag) flags++;
                lines.Add($"SMART #{predicted} · PredictFailure={flag}");
            });
        }
        catch(Exception ex) when (ex is not OperationCanceledException)
        { lines.Add("SMART · "+ex.GetType().Name); }

        try
        {
            Query(@"root\Microsoft\Windows\Storage",
                "SELECT DeviceId, Temperature, Wear, ReadErrorsUncorrected, WriteErrorsUncorrected FROM MSFT_StorageReliabilityCounter",ct,row=>{
                int? wear=row["Wear"] is byte w ? w : null;
                int? temp=row["Temperature"] is byte t && t>0 ? t : null;
                ulong? read=row["ReadErrorsUncorrected"] as ulong?;
                ulong? write=row["WriteErrorsUncorrected"] as ulong?;
                if(wear==null && temp==null && read==null && write==null) return;
                counters++;
                if(Signals.DiskRisk(null,wear,read,write)) risks++;
                lines.Add($"Disk {row["DeviceId"]} · °C={temp?.ToString() ?? "?"}, Wear %={wear?.ToString() ?? "?"}, "+
                    $"Uncorrected R/W={read?.ToString() ?? "?"}/{write?.ToString() ?? "?"}");
            });
        }
        catch(Exception ex) when (ex is not OperationCanceledException)
        { lines.Add("Storage counters · "+ex.GetType().Name); }

        if(predicted+counters==0) return Probe.Missing(CheckKind.Smart,string.Join("\n",lines));
        string predictions=predicted==0 ? "N/A" : $"{flags}/{predicted}";
        string reliability=counters==0 ? "N/A" : $"{risks}/{counters}";
        return Finish(CheckKind.Smart,$"PredictFailure true/sampled={predictions}, wear or uncorrected flags/sampled={reliability}",
            lines,flags+risks>0);
    }

    static Probe Drivers(CancellationToken ct)
    {
        var entries=new List<(bool Flag,string Line)>();
        int unknown=0;
        Query(@"root\cimv2","SELECT DeviceName, DriverVersion, DriverProviderName, IsSigned FROM Win32_PnPSignedDriver",ct,row=>{
            bool? signed=row["IsSigned"] as bool?;
            if(!signed.HasValue) unknown++;
            entries.Add((signed==false,
                $"{row["DeviceName"] ?? "?"} · {row["DriverProviderName"] ?? "?"} · {row["DriverVersion"] ?? "?"} · IsSigned={signed?.ToString() ?? "?"}"));
        });
        if(entries.Count==0) return Probe.Missing(CheckKind.Drivers,"Win32_PnPSignedDriver");
        int flagged=entries.Count(x=>x.Flag);
        return Finish(CheckKind.Drivers,$"Driver records={entries.Count}, IsSigned false={flagged}, unknown={unknown}",
            entries.OrderByDescending(x=>x.Flag).ThenBy(x=>x.Line).Select(x=>x.Line),flagged>0);
    }

    static Probe Services(CancellationToken ct)
    {
        int total=0,stopped=0,errors=0;
        var rows=new List<(bool Flag,string Line)>();
        Query(@"root\cimv2","SELECT DisplayName, State, ExitCode FROM Win32_Service WHERE StartMode='Auto'",ct,row=>{
            total++;
            var state=row["State"] as string;
            if(state=="Running") return;
            if(state=="Stopped") stopped++;
            var exit=row["ExitCode"] as uint?;
            bool flag=Signals.ServiceRisk(state,exit);
            if(flag) errors++;
            rows.Add((flag,$"{row["DisplayName"]} · {state} · ExitCode={exit?.ToString() ?? "?"}"));
        });
        if(total==0) return Probe.Missing(CheckKind.Services,"Win32_Service");
        return Finish(CheckKind.Services,$"Auto={total}, stopped={stopped}, stopped with error excluding 1077={errors}",
            rows.OrderByDescending(x=>x.Flag).Select(x=>x.Line),errors>0);
    }

    static Probe Updates(CancellationToken ct)
    {
        const string xpath="*[System[Provider[@Name='Microsoft-Windows-WindowsUpdateClient'] and "+
            "(EventID=19 or EventID=20) and TimeCreated[timediff(@SystemTime) <= 2592000000]]]";
        using var reader=new EventLogReader(new EventLogQuery("System",PathType.LogName,xpath){ ReverseDirection=true });
        var ids=new List<int>();
        var lines=new List<string>();
        while(ids.Count<200)
        {
            ct.ThrowIfCancellationRequested();
            using var e=reader.ReadEvent();
            if(e==null) break;
            ids.Add(e.Id);
            lines.Add($"{e.TimeCreated?.ToUniversalTime():u} · WindowsUpdateClient #{e.Id} · Record {e.RecordId}");
        }
        return Finish(CheckKind.Updates,Signals.UpdateSummary(ids),lines,ids.Contains(20));
    }
}
