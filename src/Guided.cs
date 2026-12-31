using System.Globalization;
using System.Net;
using System.Text.Json;

namespace Helpdesk;

static class Guided
{
    public static readonly string[] Names=["General","Slow","Freeze","BSOD","Network","Update","Application","Disk"];
    public static CheckKind[] Plan(string symptom) => symptom switch {
        "Slow" => [CheckKind.Performance, CheckKind.Storage, CheckKind.Services],
        "Freeze" => [CheckKind.Smart, CheckKind.Drivers, CheckKind.Performance],
        "BSOD" => [CheckKind.Dumps, CheckKind.Drivers, CheckKind.Smart],
        "Network" => [CheckKind.Network, CheckKind.Devices, CheckKind.Services],
        "Update" => [CheckKind.Updates, CheckKind.Services, CheckKind.Storage],
        "Application" => [CheckKind.Performance, CheckKind.Services, CheckKind.Updates],
        "Disk" => [CheckKind.Storage, CheckKind.Smart, CheckKind.Drivers],
        _ => [CheckKind.Performance, CheckKind.Storage, CheckKind.Network]
    };

    public static bool Related(Finding f,string symptom) => (symptom,Rules.PublicName(f.Source),f.Id) switch {
        ("Disk" or "Freeze" or "Slow","disk",7 or 51 or 153) => true,
        ("Disk" or "Freeze","storahci" or "stornvme" or "iastora",129) => true,
        ("BSOD" or "Freeze","microsoft-windows-wer-systemerrorreporting",1001) => true,
        ("BSOD" or "Freeze","microsoft-windows-whea-logger",18 or 19) => true,
        ("Application" or "Freeze","application hang",1002) => true,
        ("Application","application error",1000) => true,
        ("Update","microsoft-windows-windowsupdateclient",20) => true,
        ("Network","microsoft-windows-dns-client",1014) => true,
        _ => false
    };

    public static bool Parse(string raw, DateTime now, int hours,out DateTime? utc)
    {
        utc=null;
        if(string.IsNullOrWhiteSpace(raw)) return true;
        if(!DateTime.TryParseExact(raw.Trim(),"yyyy-MM-dd HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out var local)
            || TimeZoneInfo.Local.IsInvalidTime(local) || TimeZoneInfo.Local.IsAmbiguousTime(local)) return false;
        utc=local.ToUniversalTime();
        return utc<=now && utc>=now.AddHours(-hours);
    }

    public static string Overview(Snapshot data,bool vi)
    {
        var lines=data.Ranked().Take(5).Select(f=>{
            string relevance=f.NearUtc.HasValue && Related(f,data.Symptom)
                ? (vi?"Khớp triệu chứng và giờ":"Symptom and time match")
                : f.NearUtc.HasValue ? (vi?"Gần giờ sự cố":"Near incident")
                : Related(f,data.Symptom) ? (vi?"Khớp triệu chứng":"Symptom match")
                : (vi?"Cần đối chiếu":"Needs verification");
            return $"{f.Severity}   ·   {f.Source} #{f.Id} ×{f.Count}   ·   {relevance}\n{f.NearUtc ?? f.LatestUtc:u}   {f.Advice}";
        });
        return string.Join("\n\n",lines);
    }
}

static class Reports
{
    public static string Clean(Snapshot scan,IEnumerable<Probe> checks,bool vi,bool json)
    {
        var probes=checks.ToArray();
        // Rebuild from the scan, never use a chat prompt, raw UI details or a selected case.
        using var doc=JsonDocument.Parse(scan.Summary(vi,probes));
        var root=doc.RootElement;
        if(json) return JsonSerializer.Serialize(new {Schema=1,scan.CaseId,Summary=root},
            new JsonSerializerOptions{WriteIndented=true});
        var lines=new List<string>{
            $"USB Helpdesk AI   ·   {scan.CaseId}",
            $"{scan.TimeUtc:u}   ·   {scan.Hours} h   ·   {scan.Symptom}",
            vi?"Dấu hiệu cần xác minh, chưa kết luận nguyên nhân.":"Observations for review. No root cause confirmed.",
            string.Join(" · ",scan.Issues), ""
        };
        foreach(var x in root.GetProperty("Events").EnumerateArray())
        {
            string Get(string key)=>x.GetProperty(key).ToString();
            lines.Add($"{Get("Severity")} · {Get("Channel")} / {Get("Source")} #{Get("Id")} ×{Get("Count")} · {Get("LatestUtc")}");
            lines.Add(Rules.Advice(Get("Source"),x.GetProperty("Id").GetInt32(),vi));
        }
        lines.Add($"{(vi?"Số nhóm khác":"Other groups")}: {root.GetProperty("AdditionalGroups")}");
        foreach(var p in probes) lines.Add($"\n{p.Kind} · {p.Label(vi)} · {p.Metrics}\n{p.Guidance(vi)}");
        return Html(string.Join("\n",lines));
    }

    public static string Html(string text) =>
        "<!doctype html><meta charset=utf-8><title>USB Helpdesk AI</title><style>body{max-width:900px;margin:3em auto;color:#112a43}pre{white-space:pre-wrap;overflow-wrap:anywhere;font:16px/1.6 Segoe UI,sans-serif}</style><pre>"+
        WebUtility.HtmlEncode(text)+"</pre>";
}
