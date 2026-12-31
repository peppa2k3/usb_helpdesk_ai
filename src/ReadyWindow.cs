using System.IO;
using System.Net.Http;
using System.Windows;
using Microsoft.Win32;

namespace Helpdesk;

public partial class MainWindow
{
    void TranslateReady()
    {
        int previous=Math.Max(Symptom.SelectedIndex,0);
        Symptom.ItemsSource=Vi
            ? new[]{"Tổng quát","Máy chậm","Treo máy","Màn hình xanh","Mất mạng","Lỗi cập nhật","Lỗi ứng dụng","Ổ đĩa"}
            : new[]{"General","Slow PC","Freezes","Blue screen","Network","Update","Application","Storage"};
        Symptom.SelectedIndex=previous;
        NotesTab.Header=T("Ghi chú","Notes");
        NotesPolicy.Text=T("Chỉ có trong báo cáo nội bộ. Không gửi AI. Xuất trước khi quét lại hoặc đóng ứng dụng.",
            "Internal reports only. Never sent to AI. Export before rescanning or closing.");
        ConfirmedLabel.Text=T("Bằng chứng đã xác nhận","Confirmed evidence");
        WorkingLabel.Text=T("Giả thuyết đang kiểm tra","Working hypothesis");
        FixedLabel.Text=T("Cách xử lý đã kiểm chứng","Verified resolution");
        TodoLabel.Text=T("Việc còn lại","Follow-up");
        OverviewTab.Header=T("Ưu tiên","Priority");
        SymptomTitle.Text=T("Triệu chứng","Symptom");
        TimeTitle.Text=T("Giờ máy · tùy chọn","Local · optional");
        Incident.ToolTip=T("yyyy-MM-dd HH:mm · ví dụ 2026-12-31 14:30","yyyy-MM-dd HH:mm");
        FocusScan.Content=T("Quét theo triệu chứng","Guided scan");
        PackButton.Content=T("Tạo USB","Build USB");
        RulesOnly.Content=T("Không cần AI","No AI");
        Retain.Content=T("Giữ model tối đa 2 phút rỗi","Keep model 2 min idle");
        Unload.Content=T("Dừng model","Stop model");
        Verify.Content=T("Xác minh gói offline","Verify offline pack");
        Connect.Content=T("Kiểm tra và lấy model","Test and list models");
        Ready();
        SetMode();
    }

    async void PackClick(object sender,RoutedEventArgs e) => await Work(async ct=>{
        var kind=MessageBox.Show(this,T(
            "Tạo thư mục mới trên USB. Không sao chép kho ca, khóa hoặc báo cáo.\n\nCó = Offline (chọn llama-server.exe và GGUF đã kiểm tra)\nKhông = Lite (không kèm model)",
            "Create a new folder without cases, keys or reports.\n\nYes = Offline (select verified llama-server.exe and GGUF)\nNo = Lite (no model)"),
            "USB · Offline / Lite",MessageBoxButton.YesNoCancel,MessageBoxImage.Question,MessageBoxResult.Cancel);
        if(kind==MessageBoxResult.Cancel) return;
        OfflineSource? extra=null;
        if(kind==MessageBoxResult.Yes)
        {
            var exe=new OpenFileDialog {Filter="llama-server.exe|llama-server.exe"};
            var gguf=new OpenFileDialog {Filter="GGUF|*.gguf"};
            if(exe.ShowDialog(this)!=true || gguf.ShowDialog(this)!=true) return;
            string version=Microsoft.VisualBasic.Interaction.InputBox(T("Phiên bản llama.cpp đã kiểm tra (ví dụ bXXXX)","Verified llama.cpp release identifier"),"llama.cpp");
            if(string.IsNullOrWhiteSpace(version)) return;
            if(MessageBox.Show(this,T("Bạn đã xác minh nguồn, checksum và quyền sử dụng các tệp? Toàn bộ DLL cùng thư mục với llama-server sẽ được chép.",
                "Verified sources, checksums and licenses? All DLLs beside llama-server will be copied.")+"\n\n"+exe.FileName+"\n"+gguf.FileName,
                version,MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes) return;
            extra=new(exe.FileName,gguf.FileName,version);
        }
        var destination=new OpenFolderDialog{Title=T("Chọn thư mục đích trên USB","Select USB destination")};
        if(destination.ShowDialog(this)!=true) return;
        string folder=destination.FolderName;
        Status.Text=T("Đang sao chép và xác minh gói…","Copying and verifying package…");
        try
        {
            var pack=await Task.Run(()=>UsbBuilder.Create(AppContext.BaseDirectory,folder,extra,ct),ct);
            Status.Text=T("Đã tạo ","Created ")+pack.Folder;
            if(pack.Receipt!=null)
            {
                var receipt=new Window {Owner=this,Title=T("Lưu mã IT riêng, ngoài USB","Keep the IT receipt off the USB"),
                    WindowStartupLocation=WindowStartupLocation.CenterOwner,Width=610,Height=195};
                receipt.Content=new System.Windows.Controls.TextBox {IsReadOnly=true,TextWrapping=TextWrapping.Wrap,
                    Text=T("Chọn và sao chép mã SHA-256 cho mỗi phiên offline. Không để mã cùng USB.","Copy this SHA-256 for offline sessions and store it separately.")+
                        "\n\n"+pack.Receipt+"\n\n"+pack.Folder};
                receipt.ShowDialog();
            }
        }
        catch(Exception ex) when(!ct.IsCancellationRequested)
        {
            Status.Text=T("Không tạo được USB. Kiểm tra dung lượng, quyền ghi, package.json, kiến trúc và checksum. ",
                "Build failed. Check space, write access, package.json, architecture and hashes. ")+Error(ex);
        }
    });

    void Ready()
    {
        var mem=Scan.MemoryReading();
        bool pack=File.Exists(Path.Combine(AppContext.BaseDirectory,"offline.json"));
        var log=result==null ? T("Chưa đọc log","No logs yet") :
            result.FailedChannels>0 ? T("Đọc log một phần","Partial log access") : T("Đọc được 2 kênh","2 channels accessible");
        Readiness.Text=$"Windows {Environment.OSVersion.Version}   ·   CPU ×{Environment.ProcessorCount}   ·   RAM {mem.Free}/{mem.Total} MiB   ·   {log}   ·   "+
            (pack ? T("Offline cần xác minh","Offline needs verification") : T("Lite · chưa có gói offline","Lite · no offline pack"));
    }

    void SetMode()
    {
        int mode=Mode.SelectedIndex;
        Remote.Visibility=mode is 2 or 4 ? Visibility.Collapsed : Visibility.Visible;
        LocalPanel.Visibility=mode is 2 or 0 ? Visibility.Visible : Visibility.Collapsed;
        Provider.Visibility=mode==3 ? Visibility.Collapsed : Visibility.Visible;
        Analyze.IsEnabled=Send.IsEnabled=mode!=4 && result!=null && active==null;
        Hint.Text=mode switch {
            4 => T("Chọn triệu chứng, nhập giờ nếu biết (yyyy-MM-dd HH:mm) và quét. Mở Ưu tiên để xem bằng chứng. Đổi chế độ nếu cần AI.",
                   "Choose a symptom and optional local time (yyyy-MM-dd HH:mm), scan, then review Priority. Change mode to use AI."),
            2 => T("Nhập mã SHA-256 do IT cấp riêng. Xác minh trước khi chạy. Thiếu RAM vẫn quét được.","Enter IT's separate SHA-256 receipt. Verify before use. Scanning works without a model."),
            3 => T("Chỉ dùng URL HTTPS của máy chủ nội bộ được phê duyệt.","Use your approved internal HTTPS server only."),
            1 => T("Kiểm tra tên miền trước khi nhập khóa. Có thể nhập Model ID thủ công.","Verify the host before entering a key. Manual model IDs are supported."),
            _ => T("AUTO thử API nếu có model. Nếu lỗi, từ chối gửi hoặc bỏ trống model, chỉ gói offline đã xác minh mới có thể chạy.",
                   "AUTO tries the configured API. On failure, refusal or blank model, only a verified offline pack can run.")
        };
    }

    string Explain(Exception ex) => ex switch {
        HttpRequestException {StatusCode:System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden}
            => T("401/403 · Kiểm tra khóa và quyền.","401/403 · Check key and permissions."),
        HttpRequestException {StatusCode:System.Net.HttpStatusCode.TooManyRequests}
            => T("429 · Kiểm tra hạn mức hoặc thử lại sau.","429 · Check quota or retry later."),
        HttpRequestException {StatusCode:null} => T("Kiểm tra kết nối, DNS và TLS.","Check network, DNS and TLS."),
        OperationCanceledException => T("Quá thời gian chờ.","Timed out."),
        ArgumentException => T("Kiểm tra URL HTTPS và Model ID.","Check HTTPS URL and model ID."),
        _ => Error(ex)
    };

    async void TestClick(object sender,RoutedEventArgs e) => await Work(async ct=>{
        TestResult.Text="";
        try
        {
            var url=Ai.ModelsUri(Url.Text);
            if(MessageBox.Show(this,T("Gửi yêu cầu GET kèm khóa nếu có, không gửi dữ liệu máy. Kiểm tra địa chỉ trước khi gửi.",
                "Send GET with the optional key and no diagnostic evidence? Verify this endpoint.")+"\n\n"+url.AbsoluteUri,
                "GET /models",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes) return;
            using var client=Ai.Client(false);
            client.Timeout=TimeSpan.FromSeconds(15);
            var timer=System.Diagnostics.Stopwatch.StartNew();
            var ids=await Ai.Models(client,url,Key.Password.Trim(),ct);
            ct.ThrowIfCancellationRequested();
            var selected=Model.Text;
            Model.ItemsSource=ids;
            Model.Text=selected;
            TestResult.Text=$"{timer.ElapsedMilliseconds} ms · {ids.Length} model · "+
                T("Chưa thử chat.","Chat not tested.");
        }
        catch(Exception ex) when(!ct.IsCancellationRequested)
        {
            TestResult.Text=Explain(ex)+T(" Nếu API thiếu /models, nhập ID thủ công."," Enter an ID manually if /models is unsupported.");
        }
    });

    async void VerifyClick(object sender,RoutedEventArgs e) => await Work(async ct=>{
        var hash=Fingerprint.Text.Trim();
        Status.Text=T("Đang xác minh engine, DLL và model…","Checking engine, DLLs and model…");
        try
        {
            using var pack=await Task.Run(()=>VerifiedPack.Open(AppContext.BaseDirectory,hash,ct),ct);
            var model=Ai.Choose(pack.Models,Scan.FreeMB());
            Status.Text=T("Khớp gói ","Verified pack ")+pack.Version+" · "+
                (model?.Name ?? T("RAM trống chưa đủ","Insufficient free RAM"));
            Ready();
            Readiness.Text=Readiness.Text[..Readiness.Text.LastIndexOf('·')]+Status.Text;
        }
        catch(Exception) when(!ct.IsCancellationRequested)
        {
            Ready();
            Status.Text=T("Chưa xác minh được. Kiểm tra mã IT, offline.json, engine và GGUF.","Verification failed. Check IT receipt, offline.json, engine and GGUF.");
        }
    });

    void OverviewOf(Snapshot data)
    {
        OverviewHeader.Text=$"{data.CaseId} · {data.Symptom} · "+
            T("Tối đa 5 nhóm ưu tiên. Cần xác minh nguyên nhân.","Up to five priority groups. Verify the cause.");
        var alerts=checks.Values.Where(p=>p.State!=ResultState.Collected)
            .Select(p=>$"{CheckList.Items[(int)p.Kind]} · {p.Label(Vi)}\n{p.Guidance(Vi)}");
        var relevant=Guided.Overview(data,Vi);
        if(relevant=="") relevant=T("Chưa có sự kiện phù hợp.","No matching events.");
        Overview.Text=string.Join("\n\n",alerts.Prepend(relevant));
        if(data.Issues.Length!=0) Overview.Text=string.Join(" · ",data.Issues)+"\n\n"+Overview.Text;
        Overview.ScrollToHome();
    }

    void SaveClick(object sender,RoutedEventArgs e)
    {
        if(result==null) return;
        string clean=T("Chia sẻ đã ẩn dữ liệu","Redacted"),full=T("Nội bộ · đầy đủ","Internal");
        var dlg=new SaveFileDialog {Filter=$"{clean} HTML|*.html|{clean} JSON|*.json|{full} HTML|*.html|{full} JSON|*.json",
            FileName=$"Helpdesk-{result.CaseId}",InitialDirectory=AppContext.BaseDirectory};
        if(dlg.ShowDialog(this)!=true) return;
        bool json=dlg.FilterIndex%2==0;
        if(dlg.FilterIndex>2 && MessageBox.Show(this,T("Bản nội bộ chứa tên nguồn, thiết bị và nhận định AI. Chỉ lưu vào nơi được phép. Tiếp tục?",
            "Internal reports include source and device names and AI output. Save to authorized storage only. Continue?"),
            "USB Helpdesk AI",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes) return;
        try
        {
            var body=dlg.FilterIndex<=2 ? Reports.Clean(result,checks.Values,Vi,json) : json
                ? System.Text.Json.JsonSerializer.Serialize(new { Schema=2,Scan=result,
                    Notes=new {Confirmed=Confirmed.Text,Hypothesis=Working.Text,Resolution=Fixed.Text,Pending=Todo.Text},Checks=checks.Values.Select(x=>new {
                    Check=x.Kind.ToString(),State=x.State.ToString(),Guidance=x.Guidance(Vi),x.CheckedUtc,x.Metrics,x.LocalDetails }),
                    AI=chat.Assessment },new System.Text.Json.JsonSerializerOptions {WriteIndented=true})
                : Reports.Html($"USB Helpdesk AI · {result.CaseId} · {result.Symptom}\n{result.TimeUtc:u}\n{Stats.Text}\n\n{Logs.Text}\n\n{CheckReport()}\n\n{ConfirmedLabel.Text}\n{Confirmed.Text}\n\n{WorkingLabel.Text}\n{Working.Text}\n\n{FixedLabel.Text}\n{Fixed.Text}\n\n{TodoLabel.Text}\n{Todo.Text}\n\nAI\n{chat.Assessment}");
            File.WriteAllText(dlg.FileName,body);
            Status.Text=T("Đã lưu báo cáo.","Report saved.");
        }
        catch(Exception ex) {Status.Text=Error(ex);}
    }
}
