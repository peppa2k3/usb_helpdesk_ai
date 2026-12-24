using System.Text.Json;

namespace Helpdesk;

record Exchange(string Question, string Reply, string Provider);

sealed class CaseChat
{
    readonly Queue<Exchange> history = new();
    public IEnumerable<Exchange> Turns => history;
    public string Assessment { get; private set; } = "";

    public void Reset()
    {
        history.Clear();
        Assessment = "";
    }

    public void Add(string question, string reply, string provider)
    {
        if (string.IsNullOrWhiteSpace(reply)) throw new ArgumentException(nameof(reply));
        if (question.Length==0) Assessment = provider + "\n" + reply;
        if (history.Count == 10) history.Dequeue();
        history.Enqueue(new(question,reply,provider));
    }

    static string Clip(string value, int length)
    {
        if (value.Length <= length) return value;
        if (char.IsHighSurrogate(value[length-1])) length--;
        return value[..length] + "…";
    }

    public string Input(string evidence, string question, bool includePrevious)
    {
        question=question.Trim();
        if (question.Length is 0 or > 500) throw new ArgumentException(nameof(question));
        using var doc=JsonDocument.Parse(evidence);
        return JsonSerializer.Serialize(new {
            Evidence=doc.RootElement,
            Previous=history.TakeLast(includePrevious ? 2 : 0).Select(t=>new {
                Question=Clip(t.Question,180), Reply=Clip(t.Reply,450)
            }),
            Question=question
        },new JsonSerializerOptions {
            WriteIndented=true,
            Encoder=System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        });
    }
}
