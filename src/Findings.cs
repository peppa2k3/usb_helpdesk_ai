using System.Text.Json;

namespace Helpdesk;

record Hit(string Channel, string Source, int Id, DateTime Utc);
record Finding(string Channel, string Source, int Id, int Count, DateTime LatestUtc, string Advice);
record Snapshot(DateTime TimeUtc, int Hours, long FreeRamMB, long FreeDiskGB,
    string[] Issues, Finding[] Events)
{
    public string Summary(bool vi, IEnumerable<Probe>? probes = null) => JsonSerializer.Serialize(new {
        TimeUtc, Hours, FreeRamMB, FreeDiskGB, Issues,
        Checks = (probes ?? []).Select(p => new { Check=p.Kind.ToString(), p.CheckedUtc, State=p.State.ToString(), p.Metrics }),
        Events = Events.Take(20).Select(x => new {
            x.Channel, Source = Rules.PublicName(x.Source), x.Id, x.Count, x.LatestUtc
        }),
        AdditionalGroups = Math.Max(0, Events.Length - 20),
        Language = vi ? "Vietnamese" : "English"
    }, new JsonSerializerOptions { WriteIndented = true });
}

static class Rules
{
    // Never forward arbitrary event provider names, messages or record properties.
    public static string PublicName(string name) => name.ToLowerInvariant() switch {
        "disk" or "storahci" or "stornvme" or "iastora" or "ntfs" or
        "microsoft-windows-kernel-power" or "microsoft-windows-whea-logger" or
        "application error" or "application hang" or "service control manager" or
        "microsoft-windows-windowsupdateclient" or "microsoft-windows-wer-systemerrorreporting"
            => name.ToLowerInvariant(),
        _ => "other"
    };

    internal static string Advice(string source, int id, bool vi) => (PublicName(source), id) switch {
        ("disk", 7 or 51 or 153) or ("storahci" or "stornvme" or "iastora",129)
            => vi ? "Lỗi I/O. Ưu tiên sao lưu, kiểm tra SMART, cáp và driver lưu trữ."
                  : "Storage I/O. Back up first, check SMART, cables and storage drivers.",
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

    public static Finding[] Group(IEnumerable<Hit> hits, bool vi) =>
        hits.GroupBy(h => (h.Channel, h.Source, h.Id))
            .Select(g => new Finding(g.Key.Channel,g.Key.Source,g.Key.Id,g.Count(),
                g.Max(x => x.Utc),Advice(g.Key.Source,g.Key.Id,vi)))
            .OrderByDescending(x => x.LatestUtc).ToArray();
}
