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
    readonly Offline offline=new();
    readonly System.Windows.Threading.DispatcherTimer idle=new() {Interval=TimeSpan.FromMinutes(2)};
    void UnloadClick(object? sender,EventArgs e)
    {
        idle.Stop();
        try { offline.Stop(); }
        catch(Exception ex) { Status.Text=Error(ex); }
        Unload.Visibility=Visibility.Collapsed;
    }
    CancellationTokenSource? active;
    bool closing;
    bool Vi => Lang.SelectedIndex == 0;
    string T(string vi,string en) => Vi ? vi : en;

    public MainWindow()
    {
        InitializeComponent();
        idle.Tick+=UnloadClick;
        Closed+=UnloadClick;
        Retain.Unchecked+=UnloadClick;
        Title += "  /  v" + typeof(MainWindow).Assembly.GetName().Version!.ToString(3);
        Question.IsUndoEnabled=Answer.IsUndoEnabled=false;
        Composer.IsEnabled=false;
        if(Environment.GetCommandLineArgs().Contains("--smoke-copy"))
            Loaded+=(_,_)=>Application.Current.Shutdown(Mode.SelectedIndex==4 && BookList.Items.Count==22 ? 0 : 1);
        else if (Environment.GetCommandLineArgs().Contains("--smoke-test"))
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
        Url.TextChanged += (_,_) => RefreshAddress();
        Mode.SelectionChanged += (_,_) => {
            UnloadClick(null,EventArgs.Empty);
            SetMode();
            Provider.IsEnabled = Mode.SelectedIndex != 3;
            Provider.Visibility=Mode.SelectedIndex==3 ? Visibility.Collapsed : Visibility.Visible;
            Preset();
        };
        Key.PasswordChanged+=(_,_)=>TestResult.Text="";
        Fingerprint.TextChanged+=(_,_)=>{ UnloadClick(null,EventArgs.Empty); Ready(); };
        Preset();
        Translate();
        LoadCases();
    }

    readonly string[] defaults = ["https://api.openai.com/v1","https://generativelanguage.googleapis.com/v1beta/openai/",
        "https://api.x.ai/v1","",""];
    readonly Dictionary<int,(string Url,string Model,System.Security.SecureString Secret)> profiles=new();
    int profile=-1;
    bool switching;
    void Preset()
    {
        if(switching) return;
        int target=Mode.SelectedIndex==3 ? 4 : Provider.SelectedIndex;
        if(target==profile || target<0) return;
        switching=true;
        try
        {
            if(profile>=0)
            {
                if(profiles.Remove(profile,out var previous)) previous.Secret.Dispose();
                profiles[profile]=(Url.Text,Model.Text,Key.SecurePassword);
            }
            profile=target;
            Model.ItemsSource=null;
            TestResult.Text="";
            Key.Clear();
            if(profiles.TryGetValue(target,out var saved))
            {
                Url.Text=saved.Url;
                Model.Text=saved.Model;
                Key.Password=new System.Net.NetworkCredential("",saved.Secret).Password;
            }
            else { Url.Text=defaults[target]; Model.Text=""; }
            RefreshAddress();
        }
        finally { switching=false; }
    }

    string lastAddress="";
    void RefreshAddress()
    {
        var address=Ai.AddressIdentity(Url.Text);
        if(!switching && lastAddress!=address)
        {
            Key.Clear();
            Model.ItemsSource=null; TestResult.Text="";
            if(profiles.Remove(profile,out var old)) old.Secret.Dispose();
        }
        lastAddress=address;
    }

    void ForgetClick(object sender,RoutedEventArgs e)
    {
        Key.Clear();
        foreach(var saved in profiles.Values) saved.Secret.Dispose();
        profiles.Clear();
        Status.Text=T("Đã xóa khóa và cấu hình phiên đã lưu.","Cleared cached profiles and session keys.");
    }

    void Translate()
    {
        CheckList.ItemsSource = Vi
            ? new[] { "Ổ đĩa · trạng thái", "Thiết bị · mã lỗi PnP", "Mạng · DNS và gateway", "Màn hình xanh · tệp dump",
                "Tải CPU và RAM", "SMART và độ tin cậy", "Driver · phiên bản và chữ ký", "Windows Update · 30 ngày", "Dịch vụ tự khởi động" }
            : new[] { "Storage · health", "Devices · PnP codes", "Network · DNS and gateway", "Crashes · dump files",
                "CPU and memory load", "SMART and reliability", "Driver versions and signatures", "Windows Update · 30 days", "Automatic services" };
        Forget.Content=T("Quên khóa phiên","Forget session keys");
        Back.Content=T("Xem ca trước","Previous scan");
        TranslateBook();
        Deep.Content=T("Quét sâu · 9 mục","Deep scan · 9 checks");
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
        AiTab.Header = T("Hỏi AI","Chat");
        Send.Content=T("Hỏi AI","Ask AI");
        ClearChat.Content=T("Xóa chat","Clear chat");
        Previous.Content=T("Kèm 2 lượt gần nhất","Include last 2 turns");
        Privacy.Text=T("Tối đa 500 ký tự. Không nhập thông tin cá nhân hoặc khóa. Báo cáo chỉ giữ phần phân tích tổng quan.",
            "500 characters max. Omit personal data and keys. Reports include the assessment only.");
        TranslateReady();
    }

    async Task Work(Func<CancellationToken,Task> job)
    {
        if (active != null) return;
        using var source = new CancellationTokenSource();
        active = source;
        NotesTab.IsEnabled=IncidentBar.IsEnabled=PackButton.IsEnabled=false;
        BookTab.IsEnabled=Detach.IsEnabled=false;
        Composer.IsEnabled=false;
        CheckBar.IsEnabled = Settings.IsEnabled = Lang.IsEnabled = Hours.IsEnabled = Rescan.IsEnabled = Analyze.IsEnabled = Export.IsEnabled = false;
        Stop.IsEnabled = true;
        try { await job(source.Token); }
        catch (OperationCanceledException) when (source.IsCancellationRequested) { Status.Text=T("Đã hủy","Cancelled"); }
        catch (Exception ex) { Status.Text = T("Lỗi ","Error ") + Explain(ex); }
        finally
        {
            active = null;
            NotesTab.IsEnabled=IncidentBar.IsEnabled=PackButton.IsEnabled=true;
            BookTab.IsEnabled=Detach.IsEnabled=true;
            FilterBook();
            Stop.IsEnabled=false;
            CheckBar.IsEnabled = Settings.IsEnabled = Lang.IsEnabled = Hours.IsEnabled = Rescan.IsEnabled = true;
            Analyze.IsEnabled = Export.IsEnabled = result != null;
            Composer.IsEnabled = CheckBar.IsEnabled = result != null;
            SetMode();
            if (closing) Close();
        }
    }

    static string Error(Exception ex) => ex is HttpRequestException { StatusCode: { } code }
        ? "HTTP " + (int)code : ex is OperationCanceledException ? "Timeout" : ex.GetType().Name;

    void StopClick(object sender,RoutedEventArgs e) => active?.Cancel();

    void BackClick(object sender,RoutedEventArgs e) => Tabs.SelectedItem=LogTab;

    async void ScanClick(object sender,RoutedEventArgs e) => await Work(async ct => {
        bool vi = Vi;
        int hours = new[] {6,24,72,168}[Hours.SelectedIndex];
        if(new[]{Confirmed,Working,Fixed,Todo}.Any(x=>x.Text.Length!=0) &&
            MessageBox.Show(this,T("Ca mới sẽ xóa ghi chú chưa xuất nếu quét thành công. Tiếp tục?",
                "A successful scan clears the current notes. Continue?"),"USB Helpdesk AI",
                MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes) return;
        if(!Guided.Parse(Incident.Text,DateTime.UtcNow,hours,out var incident))
        {
            Status.Text=T("Dùng yyyy-MM-dd HH:mm trong khoảng quét, hoặc để trống.","Use yyyy-MM-dd HH:mm inside the scan window or leave blank.");
            return;
        }
        var symptom=Guided.Names[Symptom.SelectedIndex];
        Status.Text=T("Đang đọc nhật ký…","Reading logs…");
        Snapshot data;
        Probe[] guided=[];
        try
        {
            data=await Helpdesk.Rescan.Read(()=>Scan.Read(hours,vi,ct,incident,symptom),ct);
            if(sender==FocusScan) guided=await CollectChecks(Guided.Plan(symptom),ct);
            ct.ThrowIfCancellationRequested();
        }
        catch(Exception ex)
        {
            if(result==null) Readiness.Text=T("Không có dữ liệu. Kiểm tra quyền đọc log.","No data. Verify log access.");
            Back.Visibility=result==null ? Visibility.Collapsed : Visibility.Visible;
            Status.Text=(ex is OperationCanceledException ? T("Đã hủy.","Cancelled.") :
                T("Không thể đọc nhật ký. Kiểm tra quyền. ","Log read failed. Check permissions. ")+Error(ex))+
                (result!=null ? T(" Đang giữ ca trước."," Previous case retained.") : "");
            return;
        }
        Back.Visibility=Visibility.Collapsed;
        UnloadClick(null,EventArgs.Empty);
        result = null;
        Confirmed.Clear(); Working.Clear(); Fixed.Clear(); Todo.Clear();
        ClearReference();
        Lookup.Clear(); OnlyRelated.IsChecked=OnlyCases.IsChecked=false;
        checks.Clear();
        Suggested.Text="";
        Rows.ItemsSource=null;
        Counts.Text=T("Chọn một mục hoặc nhấn Quét sâu để chạy cả 9 mục.","Select a check or use Deep scan to run all 9.");
        Tabs.SelectedIndex=0;
        Logs.Clear(); Preview.Clear(); ResetChat(); Stats.Text="";

        result = data;
        BookList.SelectedIndex=-1;
        Stats.Text = $"{data.Hours} h    ·    {data.Events.Sum(x=>x.Count)} {T("sự kiện","events")}    ·    " +
            $"{T("Còn trống","Free")}  RAM {data.FreeRamMB} MiB    /    Disk {data.FreeDiskGB} GiB";
        Logs.Text = string.Join("\n\n",data.Ranked().Select(x =>
            $"{x.Severity} · {x.FirstUtc:u} → {x.LatestUtc:u} · Record {x.RecordId}\n{x.Channel}    {x.Source}    #{x.Id}    ×{x.Count}\n{x.Advice}"));
        if (data.Events.Length == 0) Logs.Text=T("Không thu được sự kiện phù hợp. Kiểm tra phạm vi và quyền đọc.","No matching events collected. Check time range and permissions.");
        if(data.Issues.Length>0) Logs.Text = T("Dữ liệu hạn chế","Partial data") + " · " + string.Join(", ",data.Issues) + "\n\n" + Logs.Text;
        Preview.Text=data.Summary(vi);
        Ready();
        OverviewOf(data);
        if(sender==FocusScan)
        {
            PublishChecks(guided);
            Tabs.SelectedItem=OverviewTab;
            return;
        }
        Status.Text=data.Issues.Length>0 ? string.Join(" · ",data.Issues) : T("Chỉ đọc · Chưa gửi dữ liệu","Read only · No data sent");
    });

    readonly CaseChat chat = new();

    void ResetChat()
    {
        chat.Reset();
        Question.Clear();
        Answer.Clear();
        Previous.IsChecked=false;
        Suggested.Text="";
    }

    void ClearClick(object sender,RoutedEventArgs e)
    {
        UnloadClick(null,EventArgs.Empty);
        ResetChat();
        ClearReference();
        Status.Text=T("Đã xóa hội thoại và nhận định AI.","Chat and assessment cleared.");
    }

    void AnalyzeClick(object sender,RoutedEventArgs e) => Request("");
    void SendClick(object sender,RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(Question.Text)) {
            Status.Text=T("Nhập câu hỏi.","Enter a question.");
            return;
        }
        Request(Question.Text.Trim());
    }

    bool Confirm(Uri endpoint,string model,string input)
    {
        var dialog = new Window { Owner=this, Title=T("Xác nhận gửi dữ liệu","Review request"),
            Width=660, Height=510, WindowStartupLocation=WindowStartupLocation.CenterOwner };
        var panel = new System.Windows.Controls.DockPanel { Margin=new Thickness(16) };
        var label = new System.Windows.Controls.TextBlock { TextWrapping=TextWrapping.Wrap,
            Text=T("Kiểm tra địa chỉ và nội dung. API key sẽ được gửi kèm nếu đã nhập.",
                "Check destination and payload. The key, if entered, will also be sent.") +
                "\n" + endpoint.AbsoluteUri + "\n" + model + "\n" };
        var buttons = new System.Windows.Controls.StackPanel { Orientation=System.Windows.Controls.Orientation.Horizontal,
            Margin=new Thickness(0,12,0,0) };
        var cancel = new System.Windows.Controls.Button { Content=T("Không gửi","Don't send"), IsCancel=true, IsDefault=true };
        var send = new System.Windows.Controls.Button { Content=T("Đồng ý gửi","Send") };
        send.Click += (_,_) => dialog.DialogResult=true;
        buttons.Children.Add(cancel);
        buttons.Children.Add(send);
        System.Windows.Controls.DockPanel.SetDock(label,System.Windows.Controls.Dock.Top);
        System.Windows.Controls.DockPanel.SetDock(buttons,System.Windows.Controls.Dock.Bottom);
        panel.Children.Add(label);
        panel.Children.Add(buttons);
        panel.Children.Add(new System.Windows.Controls.TextBox { Text=input, IsReadOnly=true,
            TextWrapping=TextWrapping.Wrap, VerticalScrollBarVisibility=System.Windows.Controls.ScrollBarVisibility.Auto });
        dialog.Content=panel;
        return dialog.ShowDialog()==true;
    }

    async void Request(string question) => await Work(async ct => {
        int mode=Mode.SelectedIndex;
        if(mode==4) return;
        bool vi=Vi;
        string model=Model.Text.Trim();
        if(model.Length>128 || model.Any(char.IsControl)) throw new ArgumentException();
        string input=question.Length==0 ? Preview.Text : chat.Input(Preview.Text,question,Previous.IsChecked==true);
        ClearReference();
        Tabs.SelectedItem=AiTab;
        string fallback="";
        if(mode!=2 && (mode!=0 || model.Length>0))
        {
            if(model.Length==0) { Status.Text=T("Nhập Model ID.","Enter a model ID."); return; }
            Uri endpoint;
            try { endpoint=Ai.Endpoint(Url.Text); }
            catch(ArgumentException) { Status.Text=T("Kiểm tra Base URL HTTPS.","Check HTTPS base URL."); return; }
            if(Confirm(endpoint,model,input))
            {
                Status.Text=T("Đang chờ AI…","Waiting for AI…");
                try
                {
                    using var client=Ai.Client(false);
                    var reply=await Ai.Ask(client,endpoint,Key.Password.Trim(),model,input,ct);
                    ct.ThrowIfCancellationRequested();
                    Record(question,reply,endpoint.Host+" · "+model);
                    return;
                }
                catch(Exception ex) when(mode==0 && !ct.IsCancellationRequested)
                { fallback="API · "+Explain(ex)+" → "; }
            }
            else if(mode!=0) { Status.Text=T("Không gửi.","Not sent."); return; }
        }
        Status.Text=fallback+T("Đang kiểm tra AI trên USB…","Checking USB AI…");
        var fingerprint=Fingerprint.Text.Trim();
        bool cache=Retain.IsChecked==true;
        idle.Stop();
        (string Provider,string Reply) local;
        try { local=await Task.Run(()=>offline.Run(input,vi,fingerprint,cache,ct),ct); }
        finally
        {
            if (ct.IsCancellationRequested) UnloadClick(null,EventArgs.Empty);
            Unload.Visibility=offline.Loaded ? Visibility.Visible : Visibility.Collapsed;
            if(offline.Loaded) idle.Start();
        }
        ct.ThrowIfCancellationRequested();
        if(local.Provider=="") { Status.Text=fallback+local.Reply; return; }
        Record(question,local.Reply,local.Provider);
        Status.Text=fallback+Status.Text;
    });

    void Record(string question,string reply,string provider)
    {
        chat.Add(question,reply,provider);
        Answer.Text=string.Join("\n\n",chat.Turns.Select(t=>
            (t.Question=="" ? T("Phân tích tổng quan","Assessment") : T("Bạn · ","You · ")+t.Question) +
            "\n"+t.Provider+"\n"+t.Reply));
        Answer.ScrollToEnd();
        if(question.Length>0) Question.Clear();
        Previous.IsChecked=false;
        Suggested.Text="";
        Status.Text=T("Đã nhận kết quả từ ","Received reply from ")+provider;
        Suggest(reply);
    }

    void Suggest(string reply)
    {
        var kind = Probe.Suggestion(reply);
        if (kind == null || checks.ContainsKey(kind.Value)) return;
        CheckList.SelectedIndex=(int)kind.Value;
        Suggested.Text=T("← AI đề xuất · Chưa chạy","← AI suggestion · Not run");
    }

    async void CheckClick(object sender,RoutedEventArgs e) =>
        await Work(ct=>RunChecks([(CheckKind)CheckList.SelectedIndex],ct));

    async void DeepClick(object sender,RoutedEventArgs e) =>
        await Work(ct=>RunChecks(Enum.GetValues<CheckKind>(),ct));

    async Task RunChecks(CheckKind[] kinds,CancellationToken ct)
    {
        var batch=await CollectChecks(kinds,ct);
        ct.ThrowIfCancellationRequested();
        PublishChecks(batch);
    }

    Task<Probe[]> CollectChecks(CheckKind[] kinds,CancellationToken ct)
    {
        int index=0;
        return Signals.Collect(kinds,Inspect.Run,kind=>{
            Status.Text=$"{T("Đang kiểm tra","Checking")} {++index}/{kinds.Length} · {CheckList.Items[(int)kind]}";
        },ct);
    }

    void PublishChecks(Probe[] batch)
    {
        foreach(var item in batch) checks[item.Kind]=item;
        var ordered=checks.Values.OrderBy(x=>x.State switch {
            ResultState.Review=>0,ResultState.Unavailable=>1,_=>2
        }).ThenByDescending(x=>x.CheckedUtc).ToList();
        int review=ordered.Count(x=>x.State==ResultState.Review);
        int missing=ordered.Count(x=>x.State==ResultState.Unavailable);
        Counts.Text=T($"{ordered.Count} mục   ·   {review} cần xem   ·   {missing} thiếu dữ liệu",
                      $"{ordered.Count} checks   ·   {review} to review   ·   {missing} unavailable");
        Rows.ItemsSource=ordered.Select(x=>new {
            Name=CheckList.Items[(int)x.Kind],
            State=x.Label(Vi),
            Color=x.State switch { ResultState.Review=>"#A84212",ResultState.Unavailable=>"#685478",_=>"#006955" },
            Info=$"{x.CheckedUtc:u}   ·   {x.Metrics}\n{x.Guidance(Vi)}\n{x.LocalDetails}".Trim(),
            Open=batch.Length==1 ? x.Kind==batch[0].Kind : x.State==ResultState.Review
        }).ToList();
        CheckScroll.ScrollToTop();
        ClearReference();
        OverviewOf(result!);
        ResetChat();
        Tabs.SelectedItem=CheckTab;
        Status.Text=Mode.SelectedIndex==4 ? T("Hoàn tất. Xem Ưu tiên và Bổ sung.","Done. Review Priority and Checks.") :
            T("Đã cập nhật dữ liệu. Nhấn Phân tích AI để đánh giá lại.","Evidence updated. Click Analyze with AI to reassess.");
    }

    string CheckReport() => string.Join("\n\n",checks.Values.OrderByDescending(x=>x.State==ResultState.Review)
        .Select(x=>$"{CheckList.Items[(int)x.Kind]} · {x.Label(Vi)} · {x.CheckedUtc:u}\n{x.Metrics}\n{x.Guidance(Vi)}\n{x.LocalDetails}"));

    // CI exercises the packaged WPF app without exporting host information.
    async Task ExerciseUsb()
    {
        var root=Directory.CreateTempSubdirectory("HelpdeskTests-");
        try
        {
            var lite=await UsbBuilder.Create(AppContext.BaseDirectory,root.FullName,null,default);
            using var child=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                Path.Combine(lite.Folder,"Start.exe"),"--smoke-copy"){UseShellExecute=false,WorkingDirectory=lite.Folder})
                ?? throw new InvalidOperationException();
            if(!child.WaitForExit(30000)) { child.Kill(true); throw new TimeoutException(); }
            if(child.ExitCode!=0) throw new InvalidOperationException("Lite startup");
            // A PE fixture checks packaging only. Never launch the offline test fixture.
            var fixtures=root.CreateSubdirectory("fixtures");
            var binary=Path.Combine(fixtures.FullName,"llama-server.exe");
            File.Copy(Path.Combine(AppContext.BaseDirectory,"Start.exe"),binary);
            var gguf=Path.Combine(fixtures.FullName,"sample.gguf");
            File.WriteAllText(gguf,"GGUF fixture only");
            var simulated=await UsbBuilder.Create(AppContext.BaseDirectory,root.FullName,
                new OfflineSource(binary,gguf,"fixture"),default);
            File.AppendAllText(Path.Combine(simulated.Folder,"models","sample.gguf"),"change");
            try
            {
                using var test=await VerifiedPack.Open(simulated.Folder,simulated.Receipt!,default);
                throw new InvalidOperationException("Modified model accepted");
            }
            catch(InvalidDataException) { }
        }
        finally { root.Delete(true); }
    }

    async void SmokeTest(object sender,RoutedEventArgs e)
    {
        try
        {
            if (CheckList.Items.Count!=9 || Mode.SelectedIndex!=4) throw new InvalidOperationException();
            var scan = await Task.Run(() => Scan.Read(6,true,default));
            if (scan.FreeRamMB<=0 || scan.Issues.Any(i=>i.Contains(" / "))) throw new InvalidOperationException();
            Mode.SelectedIndex=1;
            Model.Text="sample"; Key.Password="dummy"; Mode.SelectedIndex=2; Mode.SelectedIndex=1;
            if (Model.Text!="sample" || Key.Password!="dummy") throw new InvalidOperationException();
            Provider.SelectedIndex=1;
            if(Key.Password!="") throw new InvalidOperationException();
            Provider.SelectedIndex=0;
            if(Key.Password!="dummy" || Model.Text!="sample") throw new InvalidOperationException();
            Url.Text="https://example.invalid/v1";
            if(Key.Password!="") throw new InvalidOperationException();
            result=scan;
            ExerciseBook();
            await RunChecks(Enum.GetValues<CheckKind>(),default);
            if (Rows.Items.Count!=9 || !CheckReport().Contains("CPU")) throw new InvalidOperationException();
            using var doc=JsonDocument.Parse(Preview.Text);
            if(doc.RootElement.GetProperty("Checks").GetArrayLength()!=9 ||
               new[]{ CheckKind.Network,CheckKind.Performance,CheckKind.Updates,CheckKind.Services,CheckKind.Drivers }
                   .Any(k=>checks[k].State==ResultState.Unavailable)) throw new InvalidOperationException();
            Record("sample","test reply","mock");
            if (!Answer.Text.Contains("test reply") || chat.Assessment!="") throw new InvalidOperationException();
            ResetChat();
            if (Answer.Text.Length!=0 || chat.Turns.Any()) throw new InvalidOperationException();
            await ExerciseUsb();
            Application.Current.Shutdown(0);
        }
        catch(Exception ex)
        {
            File.WriteAllText(Path.Combine(AppContext.BaseDirectory,"smoke-error.txt"),ex.GetType().Name+" "+ex.StackTrace);
            Application.Current.Shutdown(1);
        }
    }

}
