using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace Helpdesk;

public partial class MainWindow
{
    readonly CaseStore store=new(CaseStore.DefaultPath);
    Resolution[] saved=[];
    Article[] articles=[];
    Article? CurrentArticle => BookList.SelectedItem as Article;
    bool bookAvailable=true;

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
        articles=Knowledge.Catalog(Vi,saved).ToArray();
        FilterBook();
    }

    void LoadCases()
    {
        try
        {
            saved=store.Read();
            bookAvailable=true;
        }
        catch(Exception ex)
        {
            saved=[];
            bookAvailable=false;
            Status.Text=T("Không mở được kho ca · ","Cannot open cases · ")+Error(ex);
        }
        NewCase.IsEnabled=bookAvailable;
        articles=Knowledge.Catalog(Vi,saved).ToArray();
        FilterBook();
    }

    void ReloadCases(object sender,RoutedEventArgs e)
    {
        ClearReference();
        LoadCases();
        if(bookAvailable) Status.Text=T("Đã tải lại kho ca.","Case library refreshed.");
    }

    void FilterChanged(object sender,RoutedEventArgs e) => FilterBook();

    void FilterBook()
    {
        if(BookList==null || BookCount==null || UseArticle==null) return;
        var selected=CurrentArticle;
        var events=result?.Events ?? [];
        var items=Knowledge.Search(OnlyCases.IsChecked==true ? articles.Where(a=>a.Saved!=null) : articles,
            Lookup.Text,events,OnlyRelated.IsChecked==true);
        var keys=events.Select(Knowledge.Key).ToHashSet(StringComparer.Ordinal);
        int related=items.Count(a=>keys.Contains(a.Signature));
        int total=articles.Count(a=>keys.Contains(a.Signature));
        BookTab.Header=T("Tra cứu","Library")+(total>0 ? $" · {total}" : "");
        BookCount.Text=bookAvailable ? T($"{items.Length} mục · {related} khớp",$"{items.Length} items · {related} matches")
                                     : T("Không đọc được cases.db","Cannot read cases.db");
        BookList.ItemsSource=items;
        BookList.SelectedItem=selected!=null && items.Contains(selected) ? selected : items.FirstOrDefault();
        if (BookList.SelectedItem!=null) BookList.ScrollIntoView(BookList.SelectedItem);
        ShowArticle();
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
        Label(T("Lưu dạng văn bản trong knowledge/cases.db trên USB. Không nhập tên khách hàng, thông tin đăng nhập hoặc log thô.",
            "Saved unencrypted in knowledge/cases.db on the USB. Omit personal data, credentials and raw logs."));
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
        if(bookAvailable) Status.Text=T("Đã lưu ca vào knowledge/cases.db.","Case saved in knowledge/cases.db.");
    }

    void DeleteCase(object sender,RoutedEventArgs e)
    {
        if(CurrentArticle?.Saved is not { } item) return;
        if(MessageBox.Show(this,T("Xóa vĩnh viễn ca này?","Delete this case permanently?")+"\n"+item.Symptom,
            "USB Helpdesk AI",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes) return;
        try
        {
            store.Delete(item);
            ClearReference();
            LoadCases();
            if(bookAvailable) Status.Text=T("Đã xóa ca.","Case deleted.");
        }
        catch(Exception ex) { Status.Text=T("Không xóa được ca · ","Delete failed · ")+Error(ex); }
    }

    void ExerciseBook()
    {
        Lookup.Text="0x9f";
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
