using Helpdesk;
using System.Text.Json;

static void Check(bool valid,string name)
{
    if (!valid) throw new Exception(name);
    Console.WriteLine("PASS " + name);
}

var now = DateTime.UtcNow;
var hits = new List<Hit> {
    new("System","disk",153,now.AddMinutes(-1)),
    new("System","disk",153,now),
    new("Application","private-workstation",153,now),
    new("System","Microsoft-Windows-Kernel-Power",41,now)
};
var groups = Rules.Group(hits,true);
Check(groups.Length==3 && groups[0].Count==2 && groups[0].LatestUtc==now,"deduplication");
Check(groups[0].Advice.Contains("SMART") && !groups[1].Advice.Contains("SMART"),"provider-aware rule");
Check(groups[2].Advice.Contains("Chưa thể"),"power uncertainty");
var input = new Snapshot(now,24,3000,60,[],groups).Summary(true);
Check(!input.Contains("private-workstation") && input.Contains("other"),"source privacy");
Check(!input.Contains("SMART"),"no advice leakage");
Check(Rules.Group([],false).Length==0,"empty log");
var many = new Snapshot(now,24,3000,60,[],Enumerable.Repeat(groups[0],30).ToArray()).Summary(false);
Check(JsonDocument.Parse(many).RootElement.GetProperty("Events").GetArrayLength()==20,"context cap");
foreach (var bad in new[]{"http://host","https://key@host","https://host/?key=1","file:///tmp"})
{
    try { Ai.Endpoint(bad); throw new Exception("accepted unsafe URL"); }
    catch (ArgumentException) {}
}
Check(Ai.Endpoint("https://host/v1/").AbsolutePath=="/v1/chat/completions","URL handling");
var file = new FileInfo(Path.GetTempFileName());
try
{
    File.WriteAllText(file.FullName,"sample");
    Check(Ai.Choose([file],512)==null && Ai.Choose([file],4096)==file,"RAM guard");
}
finally { file.Delete(); }

using var client = new HttpClient(new Fake());
Check(await Ai.Ask(client,Ai.Endpoint("https://host/v1"),"dummy","test",input,default)=="OK","mock completion");
Check(Probe.Suggestion("Review\n[CHECK:STORAGE]\r\n")==CheckKind.Storage,"exact AI suggestion");
Check(Probe.Suggestion("[CHECK:UNKNOWN]")==null &&
    Probe.Suggestion("[CHECK:DUMPS] args")==null && Probe.Suggestion("[CHECK:NETWORK]\nmore")==null,"reject arbitrary actions");
Check(Probe.StorageStatus(null)=="Unknown" && Probe.StorageStatus(1)=="Warning" &&
    Probe.StorageStatus(2)=="Unhealthy" && Probe.StorageStatus(99)=="Unknown","storage states");
var extra=new Snapshot(now,24,3000,60,[],groups).Summary(false,
    [new Probe(CheckKind.Devices,now,"nonzero=1","private-device")]);
Check(extra.Contains("nonzero=1") && !extra.Contains("private-device"),"local details excluded");
var chat=new CaseChat();
chat.Add("","initial analysis","mock-provider");
chat.Add("old question","old response","private-provider");
chat.Add("last one",new string('a',600),"private-provider");
chat.Add("last two","private reply","private-provider");
var single=chat.Input(input,"Máy treo?",false);
Check(single.Contains("Máy treo?") && !single.Contains("private reply") && !single.Contains("last one"),"isolated question");
var follow=chat.Input(input,"follow up",true);
using var parsed=JsonDocument.Parse(follow);
var previous=parsed.RootElement.GetProperty("Previous");
Check(previous.GetArrayLength()==2 && previous[0].GetProperty("Reply").GetString()!.Length==451,"bounded history");
Check(!follow.Contains("old question") && !follow.Contains("private-provider") && follow.Contains("private reply"),"only selected context");
Check(chat.Assessment=="mock-provider\ninitial analysis","assessment excludes chat");
Check(parsed.RootElement.GetProperty("Evidence").GetProperty("Hours").GetInt32()==24,"case context");
foreach(var question in new[]{"   ",new string('x',501)})
{
    try { chat.Input(input,question,false); throw new Exception("invalid question accepted"); }
    catch(ArgumentException) {}
}
Check(chat.Input(input,new string('x',500),false).Contains(new string('x',500)),"question limit");
for(int i=0;i<12;i++) chat.Add("Q"+i,"reply","test");
Check(chat.Turns.Count()==10 && chat.Turns.First().Question=="Q2","local history eviction");
chat.Reset();
Check(!chat.Turns.Any() && chat.Assessment=="" && !chat.Input(input,"new",true).Contains("Q2"),"reset between cases");
sealed class Fake : HttpMessageHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
    {
        var body = await request.Content!.ReadAsStringAsync(ct);
        if (request.Headers.Authorization?.ToString()!="Bearer dummy" || body.Contains("dummy") ||
            !body.Contains("messages") || request.Method!=HttpMethod.Post) throw new Exception("request");
        return new HttpResponseMessage { Content=new StringContent("""{"choices":[{"message":{"content":"OK"}}]}""") };
    }
}
