namespace Helpdesk;

enum CheckKind { Storage, Devices, Network, Dumps, Performance, Smart, Drivers, Updates, Services }
enum ResultState { Collected, Review, Unavailable }

record Probe(CheckKind Kind, DateTime CheckedUtc, string Metrics, string LocalDetails,
    ResultState State = ResultState.Collected)
{
    public static CheckKind? Suggestion(string text)
    {
        var last = text.TrimEnd().Split('\n').Last().Trim();
        foreach (var k in Enum.GetValues<CheckKind>())
            if (last == $"[CHECK:{k.ToString().ToUpperInvariant()}]") return k;
        return null;
    }

    public static string StorageStatus(int? code) => code switch {
        0 => "Healthy", 1 => "Warning", 2 => "Unhealthy", _ => "Unknown"
    };

    public static Probe Missing(CheckKind kind, string reason) =>
        new(kind,DateTime.UtcNow,"Unavailable",reason,ResultState.Unavailable);

    public string Label(bool vi) => State switch {
        ResultState.Review => vi ? "Cần xem" : "Review",
        ResultState.Unavailable => vi ? "Thiếu dữ liệu" : "Unavailable",
        _ => vi ? "Đã đọc" : "Collected"
    };

    public string Guidance(bool vi) => State switch {
        ResultState.Unavailable => vi ? "Kiểm tra quyền đọc và khả năng hỗ trợ của Windows hoặc thiết bị."
                                     : "Verify access and Windows or hardware support.",
        ResultState.Review => (Kind,vi) switch {
            (CheckKind.Smart or CheckKind.Storage,true) => "Ưu tiên sao lưu. Đối chiếu bằng công cụ của nhà sản xuất ổ đĩa.",
            (CheckKind.Performance,true) => "Đo lại khi xảy ra lỗi. Xem tiến trình dùng nhiều tài nguyên trong Task Manager.",
            (CheckKind.Services,true) => "Đối chiếu mã thoát với Service Control Manager. Dịch vụ có thể dừng theo thiết kế.",
            (CheckKind.Updates,true) => "Kiểm tra lịch sử cập nhật. Một lần lỗi có thể đã được khắc phục ở lần sau.",
            (CheckKind.Drivers or CheckKind.Devices,true) => "Đối chiếu với Device Manager và thông tin driver của nhà sản xuất.",
            (CheckKind.Network,true) => "Kiểm tra adapter, DHCP và cấu hình mạng tĩnh. Chưa kiểm tra kết nối Internet.",
            (CheckKind.Dumps,true) => "Đối chiếu giờ tạo dump với lúc gặp sự cố trước khi phân tích tệp.",
            (CheckKind.Smart or CheckKind.Storage,false) => "Prioritize backup and verify with the manufacturer's storage tool.",
            (CheckKind.Performance,false) => "Sample during the incident and compare with Task Manager.",
            (CheckKind.Services,false) => "Check exit codes against Service Control Manager. A service can stop by design.",
            (CheckKind.Updates,false) => "Check update history. Later attempts may have succeeded.",
            (CheckKind.Network,false) => "Review adapter and DHCP or static settings. Internet access was not tested.",
            (CheckKind.Dumps,false) => "Match dump timestamps against the incident before analyzing files.",
            _ => "Verify with Device Manager and the driver's vendor."
        },
        _ => ""
    };
}

static class Signals
{
    public static int? Cpu(long idle,long kernel,long user)
    {
        double total = (double)kernel + user;
        return idle<0 || kernel<idle || user<0 || total<=0 ? null :
            (int)Math.Round(100*(1-idle/total));
    }

    public static string UpdateSummary(IEnumerable<int> newestFirst)
    {
        var ids=newestFirst.Take(200).ToArray();
        string latest=ids.Length==0 ? "N/A" : $"#{ids[0]}";
        return $"System last 30d (max 200), installed #19={ids.Count(x=>x==19)}, failed #20={ids.Count(x=>x==20)}, latest={latest}";
    }

    public static bool Pressure(int? cpu,int? ram) => cpu>=90 || ram>=90;
    public static bool DiskRisk(bool? failure,int? wear,ulong? read,ulong? written) =>
        failure==true || wear>=100 || read>0 || written>0;
    public static bool ServiceRisk(string? state, uint? exit) =>
        state=="Stopped" && exit is >0 and not 1077;

    public static async Task<Probe[]> Collect(IEnumerable<CheckKind> kinds,
        Func<CheckKind,CancellationToken,Probe> inspect, Action<CheckKind> progress, CancellationToken ct,int timeoutMs=22000)
    {
        var batch = new List<Probe>();
        foreach(var kind in kinds)
        {
            ct.ThrowIfCancellationRequested();
            progress(kind);
            using var limit=CancellationTokenSource.CreateLinkedTokenSource(ct);
            Probe probe;
            var token=limit.Token;
            var running=Task.Run(()=>inspect(kind,token),token);
            try { probe=await running.WaitAsync(TimeSpan.FromMilliseconds(timeoutMs),ct); }
            catch(TimeoutException) { probe=Probe.Missing(kind,"Timeout"); }
            finally
            {
                limit.Cancel();
                _=running.ContinueWith(t=>{ _=t.Exception; },TaskContinuationOptions.OnlyOnFaulted);
            }
            ct.ThrowIfCancellationRequested();
            batch.Add(probe);
        }
        return batch.ToArray();
    }
}
