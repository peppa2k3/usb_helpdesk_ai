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

    Snapshot? result;
    CancellationTokenSource? active;
    bool closing;
    bool Vi => Lang.SelectedIndex == 0;
    string T(string vi,string en) => Vi ? vi : en;

    public MainWindow()
    {
        InitializeComponent();
        Loaded += ScanClick;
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
        Settings.IsEnabled = Lang.IsEnabled = Hours.IsEnabled = Rescan.IsEnabled = Analyze.IsEnabled = Export.IsEnabled = false;
        Stop.IsEnabled = true;
        try { await job(source.Token); }
        catch (OperationCanceledException) when (source.IsCancellationRequested) { Status.Text=T("Đã hủy","Cancelled"); }
        catch (Exception ex) { Status.Text = T("Lỗi ","Error ") + Error(ex); }
        finally
        {
            active = null;
            Stop.IsEnabled=false;
            Settings.IsEnabled = Lang.IsEnabled = Hours.IsEnabled = Rescan.IsEnabled = true;
            Analyze.IsEnabled = Export.IsEnabled = result != null;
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
        Answer.Clear();
        Tabs.SelectedIndex=2;
        Status.Text=T("Đang phân tích…","Analyzing…");
        if (mode != 2 && (mode != 0 || model.Length > 0))
        {
            if (model.Length == 0) { Status.Text=T("Nhập Model ID.","Enter a model ID."); return; }
            Uri endpoint;
            try { endpoint = Ai.Endpoint(Url.Text); }
            catch (ArgumentException) { Status.Text=T("Kiểm tra Base URL HTTPS.","Check HTTPS base URL."); return; }
            Tabs.SelectedIndex=1;
            var consent = MessageBox.Show(this,
                T("Gửi dữ liệu trong tab này cùng Model ID và API key đến địa chỉ dưới đây? Kiểm tra tên miền trước khi đồng ý.",
                  "Send this tab's data with the model ID and API key to this endpoint? Verify the domain first.") +
                "\n\n" + endpoint.AbsoluteUri + "\n" + model,"USB Helpdesk AI",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No);
            if (consent == MessageBoxResult.Yes)
            {
                Tabs.SelectedIndex=2;
                try
                {
                    using var client = Ai.Client(false);
                    Answer.Text = endpoint.Host + " · " + model + "\n" + await Ai.Ask(client,endpoint,Key.Password.Trim(),model,input,ct);
                    Status.Text=T("Đã nhận kết quả AI.","AI response received.");
                    return;
                }
                catch (Exception ex) when (mode == 0 && !ct.IsCancellationRequested)
                { Answer.Text = "API · " + Error(ex) + "\n"; }
            }
            else if (mode != 0) { Status.Text=T("Không gửi.","Not sent."); return; }
        }
        Tabs.SelectedIndex=2;
        Status.Text=T("Đang kiểm tra AI trên USB…","Checking USB AI…");
        var local = await Task.Run(() => Offline.Run(input,vi,ct),ct);
        Answer.AppendText(local);
        Status.Text=T("Đã kết thúc bước offline.","Offline step finished.");
    });

    void SaveClick(object sender,RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog { Filter="HTML|*.html|JSON|*.json", FileName=$"Helpdesk-{DateTime.Now:yyyyMMdd-HHmmss}",
            InitialDirectory=AppContext.BaseDirectory };
        if (dlg.ShowDialog(this)!=true) return;
        try
        {
            string body = dlg.FilterIndex==2
                ? JsonSerializer.Serialize(new { Scan=result, AI=Answer.Text },new JsonSerializerOptions { WriteIndented=true })
                : "<!doctype html><meta charset=utf-8><title>USB Helpdesk AI</title><style>body{max-width:900px;margin:3em auto;font:16px Segoe UI;color:#112a43}pre{white-space:pre-wrap;font:inherit}</style><h1>USB Helpdesk AI</h1><pre>" +
                  WebUtility.HtmlEncode($"{result!.TimeUtc:u}\n{Stats.Text}\n\n{Logs.Text}\n\nAI\n{Answer.Text}") + "</pre>";
            File.WriteAllText(dlg.FileName,body);
            Status.Text=T("Đã lưu báo cáo.","Report saved.");
        }
        catch (Exception ex) { Status.Text=Error(ex); }
    }
}
