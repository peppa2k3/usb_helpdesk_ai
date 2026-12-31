using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Helpdesk;

record Article(string Title, string Body, string Signature, Resolution? Saved=null)
{
    public string Display => Saved==null ? Title : $"#{Saved.Id} · {Title}";
}

static class Knowledge
{
    static readonly (string Channel,string Provider,int[] Codes)[] RulesIndex = [
        ("System","disk",[7,51,153]),
        ("System","storahci",[129]),("System","stornvme",[129]),("System","iaStorA",[129]),
        ("System","Microsoft-Windows-Kernel-Power",[41]),
        ("System","Microsoft-Windows-WHEA-Logger",[18,19]),
        ("System","Service Control Manager",[7000,7001,7031,7034]),
        ("System","Microsoft-Windows-WindowsUpdateClient",[20]),
        ("Application","Application Error",[1000]),("Application","Application Hang",[1002])
    ];

    static readonly (string Code,string Vi,string En)[] Codes = [
        ("BSOD 0x0000007B · INACCESSIBLE_BOOT_DEVICE",
         "Windows mất quyền truy cập phân vùng khởi động. Đối chiếu driver lưu trữ, thay đổi gần đây và tình trạng ổ.",
         "Check boot storage access, storage drivers, recent changes and disk health."),
        ("BSOD 0x0000009F · DRIVER_POWER_STATE_FAILURE",
         "Xem lúc ngủ hoặc đánh thức máy, đối chiếu driver và dump trước khi kết luận.",
         "Compare sleep or resume times with the dump and recent driver changes."),
        ("BSOD 0x00000124 · WHEA_UNCORRECTABLE_ERROR",
         "Đối chiếu bản ghi WHEA và dump để xác định thành phần phần cứng cần kiểm tra.",
         "Cross-check the WHEA record and dump before identifying a hardware component."),
        ("Windows 5 · 0x80070005 · ACCESS_DENIED",
         "Kiểm tra tài khoản đang chạy tác vụ và quyền truy cập tài nguyên bị từ chối.",
         "Check the task identity and permissions on the denied resource."),
        ("Windows 2 · 0x80070002 · FILE_NOT_FOUND",
         "Kiểm tra đường dẫn, tên tệp và thời điểm xảy ra lỗi. Đối chiếu lịch sử cập nhật nếu có.",
         "Verify the path and file name. Compare the timestamp with update history if applicable."),
        ("Windows 112 · 0x80070070 · DISK_FULL",
         "Kiểm tra dung lượng trống của ổ đích và ổ chứa tệp tạm.",
         "Check free space on the target and temporary volumes.")
    ];

    static string Key(string channel,string provider,int id) =>
        $"{channel} · {provider} · #{id}".ToLowerInvariant();
    public static string Key(Finding f) => Key(f.Channel,f.Source,f.Id);

    public static IEnumerable<Article> Catalog(bool vi,IEnumerable<Resolution> saved)
    {
        foreach(var item in saved)
            yield return new(item.Symptom,
                $"{(vi?"Nguyên nhân":"Cause")}\n{item.Cause}\n\n{(vi?"Cách xử lý":"Resolution")}\n{item.Fix}",
                item.Signature,item);
        foreach(var (channel,provider,ids) in RulesIndex)
            foreach(var id in ids)
                yield return new($"Event ID {id} · {provider}",Rules.Advice(provider,id,vi),Key(channel,provider,id));
        foreach(var (title,v,e) in Codes) yield return new(title,vi?v:e,"");
    }

    internal static string Fold(string s) => new string(s.ToLowerInvariant().Replace('đ','d').Normalize(NormalizationForm.FormD)
        .Where(c=>CharUnicodeInfo.GetUnicodeCategory(c)!=UnicodeCategory.NonSpacingMark).ToArray())
        .Normalize(NormalizationForm.FormC);

    public static Article[] Search(IEnumerable<Article> entries,string query,IEnumerable<Finding> events,bool relatedOnly)
    {
        var keys=events.Select(Key).ToHashSet(StringComparer.Ordinal);
        bool Match(Article a) => a.Signature.Length>0 && keys.Contains(a.Signature);
        var terms=Fold(query).Split(' ',StringSplitOptions.RemoveEmptyEntries);
        bool Contains(Article a)
        {
            if(terms.Length==0) return true;
            string hay=Fold($"{a.Title} {a.Body} {a.Signature}");
            return terms.All(term=>{
                if(term.StartsWith("0x") && uint.TryParse(term.AsSpan(2),NumberStyles.HexNumber,
                    CultureInfo.InvariantCulture,out var value)) return hay.Contains($"0x{value:x8}");
                if(term.All(char.IsAsciiDigit))
                    return hay.Split([' ','#','·','\n'],StringSplitOptions.RemoveEmptyEntries).Contains(term);
                return hay.Contains(term);
            });
        }
        return entries.Where(a=>(!relatedOnly || Match(a)) && Contains(a))
            .OrderByDescending(Match).ThenByDescending(a=>a.Saved!=null).ToArray();
    }

    // Only include the explicitly selected text. Never append the database or the provider signature.
    public static string Attach(string evidence,Article? chosen)
    {
        if(chosen==null) return evidence;
        using var doc=JsonDocument.Parse(evidence);
        var fields=doc.RootElement.EnumerateObject().ToDictionary(p=>p.Name,p=>p.Value);
        fields["Reference"]=JsonSerializer.SerializeToElement(new { chosen.Title,chosen.Body });
        return JsonSerializer.Serialize(fields,new JsonSerializerOptions {
            WriteIndented=true, Encoder=System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        });
    }
}
