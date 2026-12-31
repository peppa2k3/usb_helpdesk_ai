using System.Text.Json;

namespace Helpdesk;

record Hit(string Channel,string Source,int Id,DateTime Utc,int Level=0,long? RecordId=null);
record Finding(string Channel,string Source,int Id,int Count,DateTime LatestUtc,string Advice,
    DateTime FirstUtc,int Level,long? RecordId,int Critical,int Errors,int Warnings,DateTime? NearUtc=null)
{
    public string Severity => Level switch { 1=>"Critical",2=>"Error",3=>"Warning",_=>"Unknown" };
    public bool Priority => (Rules.PublicName(Source),Id) is
        ("disk",7 or 51 or 153) or ("storahci" or "stornvme" or "iastora",129)
        or ("microsoft-windows-whea-logger",18 or 19)
        or ("microsoft-windows-wer-systemerrorreporting",1001);
}

record Snapshot(DateTime TimeUtc, int Hours, long FreeRamMB, long FreeDiskGB,
    string[] Issues, Finding[] Events)
{
    public string CaseId { get; init; } = Guid.NewGuid().ToString("N")[..12];
    public DateTime? IncidentUtc { get; init; }
    public string Symptom { get; init; } = "General";
    public int FailedChannels => Issues.Count(s=>s.StartsWith("System / ") || s.StartsWith("Application / "));
    public Finding[] Ranked() => Events
        .OrderByDescending(x=>x.Level==1 || x.Priority)
        .ThenByDescending(x=>x.NearUtc!=null)
        .ThenByDescending(x=>Guided.Related(x,Symptom))
        .ThenByDescending(x=>x.Priority)
        .ThenBy(x=>x.Level==0 ? 4 : x.Level)
        .ThenByDescending(x=>x.LatestUtc).ThenByDescending(x=>x.Count).ToArray();

    public string Summary(bool vi, IEnumerable<Probe>? probes = null)
    {
        var aliases=Events.Select(x=>x.Source).Where(n=>Rules.PublicName(n)=="other")
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select((name,index)=>(name,alias:$"Other-{index+1:00}"))
            .ToDictionary(x=>x.name,x=>x.alias,StringComparer.OrdinalIgnoreCase);
        var ranked=Ranked();
        var omitted=ranked.Skip(20).ToArray();
        return JsonSerializer.Serialize(new {
            TimeUtc,Hours,FreeRamMB,FreeDiskGB,Issues,Symptom,IncidentUtc,
            Checks=(probes ?? []).Select(p=>new {Check=p.Kind.ToString(),p.CheckedUtc,State=p.State.ToString(),p.Metrics}),
            Events=ranked.Take(20).Select(x=>new {
                x.Channel, Source=aliases.GetValueOrDefault(x.Source,Rules.PublicName(x.Source)),
                x.Id,x.Count,x.Severity,x.FirstUtc,x.LatestUtc,x.NearUtc,x.Priority
            }),
            AdditionalGroups=omitted.Length,
            Omitted=new {
                Total=omitted.Sum(x=>x.Count),Critical=omitted.Sum(x=>x.Critical),
                Errors=omitted.Sum(x=>x.Errors),Warnings=omitted.Sum(x=>x.Warnings),
                PriorityGroups=omitted.Count(x=>x.Priority),NearIncident=omitted.Count(x=>x.NearUtc!=null)
            },
            Language=vi ? "Vietnamese" : "English"
        },new JsonSerializerOptions {WriteIndented=true});
    }
}

static class Rescan
{
    public static async Task<Snapshot> Read(Func<Snapshot> reader,CancellationToken ct)
    {
        var next=await Task.Run(reader,ct);
        ct.ThrowIfCancellationRequested();
        if(next.FailedChannels==2) throw new InvalidOperationException("No event channels");
        return next;
    }
}

static class Rules
{
    // Never forward arbitrary event provider names, messages or record properties.
    public static string PublicName(string name) => name.ToLowerInvariant() switch {
        "disk" or "storahci" or "stornvme" or "iastora" or "ntfs" or
        "microsoft-windows-kernel-power" or "microsoft-windows-whea-logger" or
        "microsoft-windows-dns-client" or "application error" or "application hang" or "service control manager" or
        "microsoft-windows-windowsupdateclient" or "microsoft-windows-wer-systemerrorreporting"
            => name.ToLowerInvariant(),
        _ => "other"
    };

    internal static string Advice(string source, int id, bool vi) => (PublicName(source), id) switch {
        ("disk", 7 or 51 or 153) or ("storahci" or "stornvme" or "iastora",129)
            => vi ? "Lỗi I/O. Ưu tiên sao lưu, kiểm tra SMART, cáp và driver lưu trữ."
                  : "Storage I/O. Back up first, check SMART, cables and storage drivers.",
        ("microsoft-windows-dns-client",1014)
            => vi ? "Đối chiếu adapter và cấu hình DNS tại thời điểm lỗi." : "Check adapter and DNS settings at failure time.",
        ("microsoft-windows-wer-systemerrorreporting",1001)
            => vi ? "Đối chiếu mã bugcheck, thời điểm và dump." : "Check bugcheck code, time and dump.",
        ("microsoft-windows-kernel-power",41)
            => vi ? "Tắt máy bất thường. Đối chiếu dump và nguồn điện. Chưa thể kết luận lỗi nguồn."
                  : "Unclean shutdown. Check dumps and power history. This does not prove PSU failure.",
        ("microsoft-windows-whea-logger",18 or 19)
            => vi ? "Xem chi tiết WHEA để xác định thành phần phần cứng." : "Inspect WHEA details for the affected component.",
        ("application error",1000) or ("application hang",1002)
            => vi ? "Đối chiếu ứng dụng, module và phiên bản lúc lỗi." : "Check application, module and version at failure.",
        ("service control manager",7000 or 7001 or 7031 or 7034)
            => vi ? "Kiểm tra dịch vụ và các phụ thuộc." : "Inspect service and dependencies.",
        ("microsoft-windows-windowsupdateclient",20)
            => vi ? "Xem mã lỗi và KB trong lịch sử cập nhật." : "Check error code and KB in update history.",
        _ => vi ? "Cần xem chi tiết trong Event Viewer." : "Inspect details in Event Viewer."
    };

    public static Finding[] Group(IEnumerable<Hit> hits,bool vi,DateTime? incident=null) =>
        hits.GroupBy(h=>(h.Channel,h.Source.ToLowerInvariant(),h.Id))
            .Select(g=>{
                var latest=g.MaxBy(h=>h.Utc)!;
                int level=g.Where(h=>h.Level is >=1 and <=3).Select(h=>h.Level).DefaultIfEmpty(0).Min();
                DateTime? near=incident is DateTime time
                    ? g.Where(h=>Math.Abs((h.Utc-time).TotalMinutes)<=15)
                        .MinBy(h=>Math.Abs((h.Utc-time).TotalMinutes))?.Utc : null;
                return new Finding(g.Key.Channel,g.First().Source,g.Key.Id,g.Count(),latest.Utc,
                    Advice(latest.Source,g.Key.Id,vi),g.Min(h=>h.Utc),level,latest.RecordId,
                    g.Count(h=>h.Level==1),g.Count(h=>h.Level==2),g.Count(h=>h.Level==3),near);
            })
            .OrderByDescending(x=>x.LatestUtc).ToArray();
}
