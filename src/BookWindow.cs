using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace Helpdesk;

public partial class MainWindow
{
    CaseStore? store;
    int page;
    CancellationTokenSource? lookupToken;
    readonly SemaphoreSlim searchGate=new(1,1);
    Article? CurrentArticle => BookList.SelectedItem as Article;

    void WorkspaceClick(object sender,RoutedEventArgs e)
    {
        if(store==null)
        {
            string code=Microsoft.VisualBasic.Interaction.InputBox(T(
                "Nhập mã đơn vị (A-Z, 0-9, _ hoặc -), legacy để mở kho V1.4. Chỉ dùng trên ổ được tổ chức bảo vệ. SQLite không mã hóa. Không nhập tên khách.",
                "Enter organization code (letters, digits, _ or -), or legacy for v1.4. Use protected drives only. SQLite is plaintext. No customer names."),
                T("Kho nội bộ","Internal cases")).Trim();
            if(code.Length==0) return;
            try { store=new(CaseStore.Workspace(code)); Org.Text=code; }
            catch(ArgumentException) { Status.Text=T("Mã không hợp lệ.","Invalid ID."); return; }
        }
        else { store=null; Org.Text=""; }
        Lookup.Clear();
        OnlyCases.IsChecked=OnlyRelated.IsChecked=false;
        UnloadClick(null,EventArgs.Empty);
        ResetChat();
        ClearReference();
        TranslateBook();
    }

    async void ArchiveClick(object sender,RoutedEventArgs e)
    {
        var current=store;
        if(current==null) return;
        bool restore=sender==Restore;
        Microsoft.Win32.FileDialog dialog=restore ? new Microsoft.Win32.OpenFileDialog() :
            new Microsoft.Win32.SaveFileDialog { FileName=$"cases-{DateTime.UtcNow:yyyyMMdd-HHmmss}" };
        dialog.Filter="SQLite (*.db)|*.db";
        if(MessageBox.Show(this,restore
            ? T("Chỉ nhập từ bản sao đáng tin cậy vào kho mới. Tiếp tục?","Import a trusted backup into a new empty workspace?")
            : T("Bản sao chưa mã hóa. Chỉ lưu ở nơi được bảo vệ, dùng tên tệp mới. Tiếp tục?","Unencrypted backup. Save to a protected location under a new name?"),
            "USB Helpdesk AI",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes) return;
        if(dialog.ShowDialog(this)!=true) return;
        string path=dialog.FileName;
        await Work(async ct=>{
            try
            {
                await Task.Run(()=>{if(restore) current.RestoreNew(path,ct); else current.Backup(path);},ct);
                Status.Text=T("Hoàn tất.","Completed.");
            }
            catch(Exception ex) when(ex is not OperationCanceledException)
            { Status.Text=T("Kiểm tra tệp nguồn, kho đích phải mới. ","Check source and use a new destination. ")+Error(ex); }
        });
    }

    void LoadCases() => FilterBook();
    void ReloadCases(object sender,RoutedEventArgs e)
    {
        ClearReference();
        FilterBook();
    }

    void FilterChanged(object sender,RoutedEventArgs e) => FilterBook(0,sender==Lookup);
    void PageClick(object sender,RoutedEventArgs e) => FilterBook(page+(sender==PageNext ? 1 : -1));

    async void FilterBook(int requested=0,bool debounce=false)
    {
        if(BookList==null || UseArticle==null) return;
        lookupToken?.Cancel();
        using var query=new CancellationTokenSource();
        lookupToken=query;
        var ct=query.Token;
        string text=Lookup.Text;
        bool vi=Vi,related=OnlyRelated.IsChecked==true,only=OnlyCases.IsChecked==true;
        var events=result?.Events ?? [];
        var keys=events.Select(Knowledge.Key).ToHashSet(StringComparer.Ordinal);
        var current=store;
        page=Math.Max(0,requested);
        int offset=page;
        Resolution[] rows=[];
        bool ok=true;
        PagePrev.IsEnabled=PageNext.IsEnabled=false;
        BookList.ItemsSource=null;
        ShowArticle();
        try
        {
            if(debounce) await Task.Delay(250,ct);
            if(current!=null)
            {
                await searchGate.WaitAsync(ct);
                try { rows=await Task.Run(()=>current.Page(text,keys,related,offset,ct),ct); }
                finally { searchGate.Release(); }
            }
        }
        catch(OperationCanceledException) { return; }
        catch(Exception ex)
        {
            if(ct.IsCancellationRequested) return;
            ok=false;
            Status.Text=T("Không mở được kho ca · ","Cannot read cases · ")+Error(ex);
        }
        finally { if(lookupToken==query) lookupToken=null; }
        if(ct.IsCancellationRequested) return;
        NewCase.IsEnabled=current!=null && ok;
        PageNext.IsEnabled=rows.Length>CaseStore.PageSize;
        PagePrev.IsEnabled=page>0;
        var builtin=only || page>0 ? [] : Knowledge.Search(Knowledge.Catalog(vi,[]),text,events,related);
        var saved=Knowledge.Catalog(vi,rows.Take(CaseStore.PageSize)).Where(a=>a.Saved!=null);
        var items=saved.Concat(builtin).OrderByDescending(a=>keys.Contains(a.Signature)).ToArray();
        int matches=items.Count(a=>keys.Contains(a.Signature));
        BookTab.Header=T("Tra cứu","Library")+(matches>0 ? $" · {matches}" : "");
        BookCount.Text=ok ? T($"Trang {page+1} · {matches} khớp",$"Page {page+1} · {matches} matches") : "cases.db · Error";
        BookList.ItemsSource=items;
        BookList.SelectedItem=items.FirstOrDefault();
        ShowArticle();
    }

    void TranslateBook()
    {
        BookTab.Header=T("Tra cứu","Library");
        NewCase.Content=T("+ Lưu ca","+ Save case");
        LookupLabel.Text=T("Tìm mã lỗi hoặc từ khóa, ví dụ 41, 0x9F, o dia","Search codes or words such as 41, 0x9F or disk");
        OnlyRelated.Content=T("Khớp log hiện tại","Current matches");
        OnlyCases.Content=T("Ca đã lưu","Saved cases");
        UseArticle.Content=T("Kèm lần hỏi AI tới","Attach once to AI");
        ModifyCase.Content=T("Sửa","Edit");
        RemoveCase.Content=T("Xóa","Delete");
        ReloadBook.Content=T("Tải lại","Reload");
        Detach.Content=T("Bỏ đính kèm","Remove");
        OrgButton.Content=store==null ? T("Mở kho ca","Open cases") : T("Đóng kho","Close cases");
        Backup.Content=T("Sao lưu","Backup");
        Restore.Content=T("Khôi phục","Restore");
        OnlyCases.IsEnabled=NewCase.IsEnabled=Backup.IsEnabled=Restore.IsEnabled=store!=null;
        FilterBook();
    }

    void ArticleChanged(object sender,SelectionChangedEventArgs e) => ShowArticle();

    void ShowArticle()
    {
        var a=CurrentArticle;
        ModifyCase.IsEnabled=RemoveCase.IsEnabled=a?.Saved!=null;
        UseArticle.IsEnabled=a!=null && result!=null;
        if(a==null)
        {
            BookDetail.Text=T("Không có kết quả. Thử bỏ bộ lọc hoặc tìm theo mã lỗi.","No results. Clear filters or search by code.");
            return;
        }
        bool match=result?.Events.Any(f=>Knowledge.Key(f)==a.Signature)==true;
        string stamp=a.Saved==null ? T("Hướng dẫn có sẵn","Built-in guide") :
            T("Ca đã xử lý","Resolved case")+" · "+a.Saved.Updated;
        BookDetail.Text=stamp+(match ? T(" · Khớp log hiện tại"," · Current match") : "")+
            "\n"+a.Title+(a.Signature=="" ? "" : "\n"+a.Signature)+"\n\n"+a.Body;
        BookDetail.ScrollToHome();
    }

    void ClearReference()
    {
        RefBar.Visibility=Visibility.Collapsed;
        ReferenceLabel.Text="";
        Preview.Text=result?.Summary(Vi,checks.Values) ?? "";
    }

    void DetachClick(object sender,RoutedEventArgs e) => ClearReference();

    void ChooseReference(object sender,RoutedEventArgs e)
    {
        if(CurrentArticle is not { } a || result==null) return;
        Preview.Text=Knowledge.Attach(result.Summary(Vi,checks.Values),a);
        ReferenceLabel.Text=T("Kèm 1 lần · ","Attached once · ")+a.Title;
        RefBar.Visibility=Visibility.Visible;
        Tabs.SelectedItem=DataTab;
        Status.Text=T("Kiểm tra Reference trước khi phân tích hoặc hỏi AI.","Review Reference before analyzing or asking AI.");
    }

    void EditCase(object sender,RoutedEventArgs e)
    {
        if(store==null) return;
        var item=sender==ModifyCase ? CurrentArticle?.Saved : null;
        var dialog=new Window { Owner=this,Title=T("Ca đã xử lý","Resolved case"),Width=560,Height=565,
            WindowStartupLocation=WindowStartupLocation.CenterOwner };
        var form=new StackPanel { Margin=new Thickness(18) };
        dialog.Content=new ScrollViewer { Content=form, VerticalScrollBarVisibility=ScrollBarVisibility.Auto };
        void Label(string text) => form.Children.Add(new TextBlock {
            Text=text,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,6,0,4)
        });
        TextBox Field(string label,string? value,int max,int height)
        {
            Label(label);
            var box=new TextBox { Text=value ?? "", MaxLength=max,Height=height, TextWrapping=TextWrapping.Wrap,
                AcceptsReturn=height>40, VerticalScrollBarVisibility=ScrollBarVisibility.Auto };
            form.Children.Add(box);
            return box;
        }
        Label(T("Lưu dạng văn bản trong knowledge/…/cases.db trên USB. Không nhập tên khách hàng, thông tin đăng nhập hoặc log thô.",
            "Saved unencrypted in knowledge/…/cases.db on the USB. Omit personal data, credentials and raw logs."));
        var title=Field(T("Triệu chứng","Symptom"),item?.Symptom,120,36);
        Label(T("Liên kết một sự kiện (tùy chọn)","Link one event (optional)"));
        var links=(result?.Events ?? []).Select(Knowledge.Key).Where(x=>x.Length<=300).Distinct().ToList();
        if(item is { Signature.Length: >0 } && !links.Contains(item.Signature)) links.Insert(0,item.Signature);
        links.Insert(0,T("Không gắn log","No event"));
        var link=new ComboBox { ItemsSource=links, SelectedIndex=Math.Max(0,links.IndexOf(item?.Signature ?? "")) };
        form.Children.Add(link);
        var cause=Field(T("Nguyên nhân đã xác nhận","Confirmed cause"),item?.Cause,360,70);
        var fix=Field(T("Cách xử lý thành công","Successful fix"),item?.Fix,600,94);
        var buttons=new StackPanel {Orientation=Orientation.Horizontal, Margin=new Thickness(0,12,0,0)};
        var save=new Button {Content=T("Lưu trên USB","Save to USB")};
        var cancel=new Button {Content=T("Hủy","Cancel"),IsCancel=true};
        buttons.Children.Add(save);
        buttons.Children.Add(cancel);
        form.Children.Add(buttons);
        save.Click+=(_,_)=>{
            if(new[]{title,cause,fix}.Any(box=>string.IsNullOrWhiteSpace(box.Text))) {
                MessageBox.Show(dialog,T("Điền đủ ba ô văn bản.","Fill all three text fields."));
                return;
            }
            try
            {
                store.Save(new(item?.Id ?? 0,title.Text,cause.Text,fix.Text,
                    link.SelectedIndex>0 ? links[link.SelectedIndex] : "",item?.Updated ?? ""));
                dialog.DialogResult=true;
            }
            catch(Exception ex) {
                MessageBox.Show(dialog,T("Chưa lưu. Kiểm tra quyền ghi hoặc tải lại kho. ","Not saved. Check write access or reload. ")+Error(ex));
            }
        };
        if(dialog.ShowDialog()!=true) return;
        ClearReference();
        Lookup.Clear();
        OnlyRelated.IsChecked=false;
        OnlyCases.IsChecked=true;
        LoadCases();
        Status.Text=T("Đã lưu ca vào kho nội bộ.","Case saved in the selected workspace.");
    }

    void DeleteCase(object sender,RoutedEventArgs e)
    {
        if(store==null || CurrentArticle?.Saved is not { } item) return;
        if(MessageBox.Show(this,T("Xóa vĩnh viễn ca này?","Delete this case permanently?")+"\n"+item.Symptom,
            "USB Helpdesk AI",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes) return;
        try
        {
            store.Delete(item);
            ClearReference();
            LoadCases();
            Status.Text=T("Đã xóa ca.","Case deleted.");
        }
        catch(Exception ex) { Status.Text=T("Không xóa được ca · ","Delete failed · ")+Error(ex); }
    }

    void ExerciseBook()
    {
        Lookup.Text="0x9f";
        FilterBook();
        if(CurrentArticle?.Title.Contains("DRIVER_POWER_STATE_FAILURE")!=true) throw new InvalidOperationException();
        ChooseReference(this,new RoutedEventArgs());
        if(!Preview.Text.Contains("Reference")) throw new InvalidOperationException();
        ClearReference();
        Lookup.Clear();
        var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".db");
        try
        {
            var temporary=new CaseStore(path);
            temporary.Save(new(0,"CI","sample","sample","",""));
            if(temporary.Read().Length!=1) throw new InvalidOperationException();
        }
        finally { File.Delete(path); }
    }
}
