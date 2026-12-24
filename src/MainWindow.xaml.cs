using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using Microsoft.Win32;

namespace Helpdesk;

public partial class MainWindow : Window
{
    [STAThread]
    public static void Main() => new Application().Run(new MainWindow());

    readonly Dictionary<CheckKind,Probe> checks = new();
    Snapshot? result;
    CancellationTokenSource? active;
    bool closing;
    bool Vi => Lang.SelectedIndex == 0;
    string T(string vi,string en) => Vi ? vi : en;

    public MainWindow()
    {
        InitializeComponent();
        if (Environment.GetCommandLineArgs().Contains("--smoke-test"))
            Loaded += SmokeTest;
        else Loaded += ScanClick;
        CheckList.SelectionChanged += (_,_) => Suggested.Text = "";
        Closing += (_,e) => {
            if (active == null) return;
            e.Cancel = closing = true;
            active.Cancel();
        };
        Lang.SelectionChanged += (_,_) => { Translate(); ScanClick(this,new RoutedEventArgs()); };
        Provider.SelectionChanged += (_,_) => Preset();
        Url.TextChanged += (_,_) => Key.Clear();
        Mode.SelectionChanged += (_,_) => {
            Remote.IsEnabled = Mode.SelectedIndex != 2;
            Provider.IsEnabled = Mode.SelectedIndex != 3;
            Provider.SelectedIndex = Mode.SelectedIndex == 3 ? 3 : 0;
            Preset();
        };
        Preset();
        Translate();
    }

    void Preset()
    {
        Key.Clear();
        Model.Clear();
        Url.Text = Provider.SelectedIndex switch {
            0 => "https://api.openai.com/v1",
            1 => "https://generativelanguage.googleapis.com/v1beta/openai/",
            2 => "https://api.x.ai/v1",
            _ => ""
        };
    }

    void Translate()
    {
        CheckList.ItemsSource = Vi
            ? new[] { "Ổ đĩa · trạng thái", "Thiết bị · mã lỗi PnP", "Mạng · DNS và gateway", "Màn hình xanh · tệp dump" }
            : new[] { "Storage · health", "Devices · PnP codes", "Network · DNS and gateway", "Crashes · dump files" };
        CheckList.SelectedIndex=0;
        CheckButton.Content=T("Kiểm tra bổ sung","Run check");
        CheckTab.Header=T("Bổ sung","Checks");
        Rescan.Content = T("Quét lại","Rescan");
        Analyze.Content = T("Phân tích AI","Analyze with AI");
        Export.Content = T("Xuất báo cáo","Export report");
        Stop.Content = T("Hủy","Cancel");
        ModeLabel.Text = T("Chế độ AI","AI mode");
        LogTab.Header = T("Sự kiện","Events");
        DataTab.Header = T("Dữ liệu gửi AI","AI input");
        AiTab.Header = T("Nhận định AI","AI assessment");
        Hint.Text = T("AUTO dùng AI trên USB nếu chưa nhập model, từ chối gửi hoặc API lỗi. LAN cần URL nội bộ HTTPS. Key chỉ dùng trong phiên. Luôn xác minh nhận định AI.",
            "AUTO uses USB AI if the model is blank, sending is declined or the API fails. LAN needs an internal HTTPS URL. Session-only key. Verify all AI advice.");
    }

    async Task Work(Func<CancellationToken,Task> job)
    {
        if (active != null) return;
        using var source = new CancellationTokenSource();
        active = source;
        CheckBar.IsEnabled = Settings.IsEnabled = Lang.IsEnabled = Hours.IsEnabled = Rescan.IsEnabled = Analyze.IsEnabled = Export.IsEnabled = false;
        Stop.IsEnabled = true;
        try { await job(source.Token); }
        catch (OperationCanceledException) when (source.IsCancellationRequested) { Status.Text=T("Đã hủy","Cancelled"); }
        catch (Exception ex) { Status.Text = T("Lỗi ","Error ") + Error(ex); }
        finally
        {
            active = null;
            Stop.IsEnabled=false;
            CheckBar.IsEnabled = Settings.IsEnabled = Lang.IsEnabled = Hours.IsEnabled = Rescan.IsEnabled = true;
            Analyze.IsEnabled = Export.IsEnabled = result != null;
            CheckBar.IsEnabled = result != null;
            if (closing) Close();
        }
    }

    static string Error(Exception ex) => ex is HttpRequestException { StatusCode: { } code }
        ? "HTTP " + (int)code : ex is OperationCanceledException ? "Timeout" : ex.GetType().Name;

    void StopClick(object sender,RoutedEventArgs e) => active?.Cancel();

    async void ScanClick(object sender,RoutedEventArgs e) => await Work(async ct => {
        bool vi = Vi;
        int hours = new[] {6,24,72,168}[Hours.SelectedIndex];
        result = null;
        checks.Clear();
        Suggested.Text="";
        Details.Text=T("Chọn mục phía trên rồi nhấn Kiểm tra bổ sung.","Choose a check above and click Run check.");
        Tabs.SelectedIndex=0;
        Logs.Clear(); Preview.Clear(); Answer.Clear(); Stats.Text="";
        Status.Text=T("Đang đọc nhật ký…","Reading logs…");
        var data = await Task.Run(() => Scan.Read(hours,vi,ct),ct);
        ct.ThrowIfCancellationRequested();
        result = data;
        Stats.Text = $"{data.Hours} h    ·    {data.Events.Sum(x=>x.Count)} {T("sự kiện","events")}    ·    " +
            $"{T("Còn trống","Free")}  RAM {data.FreeRamMB} MiB    /    Disk {data.FreeDiskGB} GiB";
        Logs.Text = string.Join("\n\n",data.Events.Select(x =>
            $"{x.LatestUtc:u}    {x.Channel}    {x.Source}    #{x.Id}    ×{x.Count}\n{x.Advice}"));
        if (data.Events.Length == 0) Logs.Text=T("Không thu được sự kiện phù hợp. Kiểm tra phạm vi và quyền đọc.","No matching events collected. Check time range and permissions.");
        if(data.Issues.Length>0) Logs.Text = T("Dữ liệu hạn chế","Partial data") + " · " + string.Join(", ",data.Issues) + "\n\n" + Logs.Text;
        Preview.Text=data.Summary(vi);
        Status.Text=T("Chỉ đọc · Chưa gửi dữ liệu","Read only · No data sent");
    });

    async void AnalyzeClick(object sender,RoutedEventArgs e) => await Work(async ct => {
        int mode = Mode.SelectedIndex;
        bool vi = Vi;
        string input = Preview.Text, model = Model.Text.Trim();
        Suggested.Text="";
        Answer.Clear();
        Tabs.SelectedItem=AiTab;
        Status.Text=T("Đang phân tích…","Analyzing…");
        if (mode != 2 && (mode != 0 || model.Length > 0))
        {
            if (model.Length == 0) { Status.Text=T("Nhập Model ID.","Enter a model ID."); return; }
            Uri endpoint;
            try { endpoint = Ai.Endpoint(Url.Text); }
            catch (ArgumentException) { Status.Text=T("Kiểm tra Base URL HTTPS.","Check HTTPS base URL."); return; }
            Tabs.SelectedItem=DataTab;
            var consent = MessageBox.Show(this,
                T("Gửi dữ liệu trong tab này cùng Model ID và API key đến địa chỉ dưới đây? Kiểm tra tên miền trước khi đồng ý.",
                  "Send this tab's data with the model ID and API key to this endpoint? Verify the domain first.") +
                "\n\n" + endpoint.AbsoluteUri + "\n" + model,"USB Helpdesk AI",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No);
            if (consent == MessageBoxResult.Yes)
            {
                Tabs.SelectedItem=AiTab;
                try
                {
                    using var client = Ai.Client(false);
                    Answer.Text = endpoint.Host + " · " + model + "\n" + await Ai.Ask(client,endpoint,Key.Password.Trim(),model,input,ct);
                    Status.Text=T("Đã nhận kết quả AI.","AI response received.");
                    Suggest();
                    return;
                }
                catch (Exception ex) when (mode == 0 && !ct.IsCancellationRequested)
                { Answer.Text = "API · " + Error(ex) + "\n"; }
            }
            else if (mode != 0) { Status.Text=T("Không gửi.","Not sent."); return; }
        }
        Tabs.SelectedItem=AiTab;
        Status.Text=T("Đang kiểm tra AI trên USB…","Checking USB AI…");
        var local = await Task.Run(() => Offline.Run(input,vi,ct),ct);
        Answer.AppendText(local);
        Status.Text=T("Đã kết thúc bước offline.","Offline step finished.");
        Suggest();
    });

    void Suggest()
    {
        var kind = Probe.Suggestion(Answer.Text);
        if (kind == null || checks.ContainsKey(kind.Value)) return;
        CheckList.SelectedIndex=(int)kind.Value;
        Suggested.Text=T("← AI đề xuất · Chưa chạy","← AI suggestion · Not run");
    }

    async void CheckClick(object sender,RoutedEventArgs e) => await Work(async ct => {
        var kind = (CheckKind)CheckList.SelectedIndex;
        Status.Text=T("Đang kiểm tra…","Checking…");
        var probe = await Task.Run(() => Inspect.Run(kind,ct),ct);
        ct.ThrowIfCancellationRequested();
        checks[kind]=probe;
        Details.Text=string.Join("\n\n",checks.Values.OrderByDescending(x=>x.CheckedUtc)
            .Select(x=>$"{CheckList.Items[(int)x.Kind]} · {x.CheckedUtc:u}\n{x.Metrics}\n{x.LocalDetails}"));
        Preview.Text=result!.Summary(Vi,checks.Values);
        Suggested.Text="";
        Answer.Clear();
        Tabs.SelectedItem=CheckTab;
        Status.Text=T("Đã cập nhật dữ liệu. Nhấn Phân tích AI để đánh giá lại.","Evidence updated. Click Analyze with AI to reassess.");
    });

    // CI exercises the packaged WPF app without exporting host information.
    async void SmokeTest(object sender,RoutedEventArgs e)
    {
        try
        {
            if (CheckList.Items.Count!=4 || Mode.SelectedIndex!=0) throw new InvalidOperationException();
            var scan = await Task.Run(() => Scan.Read(6,true,default));
            if (scan.FreeRamMB<=0 || scan.Issues.Any(i=>i.Contains(" / "))) throw new InvalidOperationException();
            foreach (var kind in Enum.GetValues<CheckKind>())
                checks[kind]=await Task.Run(() => Inspect.Run(kind,default));
            Preview.Text=scan.Summary(true,checks.Values);
            using var doc=JsonDocument.Parse(Preview.Text);
            if(doc.RootElement.GetProperty("Checks").GetArrayLength()!=4 ||
               checks[CheckKind.Network].Metrics=="Unavailable") throw new InvalidOperationException();
            Application.Current.Shutdown(0);
        }
        catch { Application.Current.Shutdown(1); }
    }

    void SaveClick(object sender,RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog { Filter="HTML|*.html|JSON|*.json", FileName=$"Helpdesk-{DateTime.Now:yyyyMMdd-HHmmss}",
            InitialDirectory=AppContext.BaseDirectory };
        if (dlg.ShowDialog(this)!=true) return;
        try
        {
            string body = dlg.FilterIndex==2
                ? JsonSerializer.Serialize(new { Scan=result, Checks=checks.Values.Select(x=>new { Check=x.Kind.ToString(),x.CheckedUtc,x.Metrics,x.LocalDetails }), AI=Answer.Text },new JsonSerializerOptions { WriteIndented=true })
                : "<!doctype html><meta charset=utf-8><title>USB Helpdesk AI</title><style>body{max-width:900px;margin:3em auto;font:16px Segoe UI;color:#112a43}pre{white-space:pre-wrap;font:inherit}</style><h1>USB Helpdesk AI</h1><pre>" +
                  WebUtility.HtmlEncode($"{result!.TimeUtc:u}\n{Stats.Text}\n\n{Logs.Text}\n\n{(checks.Count==0 ? "" : Details.Text)}\n\nAI\n{Answer.Text}") + "</pre>";
            File.WriteAllText(dlg.FileName,body);
            Status.Text=T("Đã lưu báo cáo.","Report saved.");
        }
        catch (Exception ex) { Status.Text=Error(ex); }
    }
}
