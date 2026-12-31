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
Check(Signals.Cpu(20,60,40)==80 && Signals.Cpu(80,80,0)==0,"CPU subtracts idle time from kernel");
Check(Signals.Cpu(1,0,1)==null && Signals.Cpu(0,0,0)==null && Signals.Cpu(-1,2,2)==null,"invalid CPU samples are unknown");
Check(Signals.Pressure(90,10) && Signals.Pressure(null,91) && !Signals.Pressure(89,null),"resource review threshold");
Check(!Signals.ServiceRisk("Stopped",0) && !Signals.ServiceRisk("Stopped",1077) &&
      !Signals.ServiceRisk("Stopped",null) && !Signals.ServiceRisk("Running",2) &&
      Signals.ServiceRisk("Stopped",1067),"stopped services require an actionable exit code");
Check(Signals.DiskRisk(true,null,null,null) && Signals.DiskRisk(false,100,0,0) &&
      Signals.DiskRisk(null,null,1,null) && Signals.DiskRisk(null,null,null,1) &&
      !Signals.DiskRisk(null,null,null,null),"independent disk indicators");
var kinds=Enum.GetValues<CheckKind>();
Check(kinds.Length==9 && kinds.All(k=>Probe.Suggestion($"[CHECK:{k.ToString().ToUpperInvariant()}]")==k),"allowlist covers all nine checks");
Check(Probe.Suggestion("[CHECK:1]")==null && Probe.Suggestion("[CHECK:SMART] --extra")==null,"no numeric or parameterized probes");
var progress=new List<CheckKind>();
var all=await Signals.Collect(kinds,(k,_)=>k==CheckKind.Smart ? Probe.Missing(k,"AccessDenied") :
    new Probe(k,now,"sample=1","sensitive-"+k,ResultState.Review),progress.Add,default);
Check(progress.SequenceEqual(kinds) && all.Length==9 && all.Last().Kind==CheckKind.Services,"continue after unsupported SMART");
Check(all[5].State==ResultState.Unavailable && all[5].Metrics=="Unavailable","missing data not treated as healthy");
var detailSummary=new Snapshot(now,24,100,60,[],[]).Summary(true,all);
Check(!detailSummary.Contains("sensitive-") && !detailSummary.Contains("AccessDenied") &&
    detailSummary.Contains("Unavailable") && detailSummary.Contains("Review"),"no driver, service or failure details in AI summary");
Check(all.All(x=>x.Guidance(true).Length>0 && x.Guidance(false).Length>0),"localized follow-up");
using var canceled=new CancellationTokenSource();
int attempts=0;
try {
    await Signals.Collect(kinds,(k,_)=>{
        attempts++;
        canceled.Cancel();
        return new Probe(k,now,"test","test");
    },_=>{},canceled.Token);
    throw new Exception("partial results published");
}
catch(OperationCanceledException) { Check(attempts==1,"cancel without publishing partial batch"); }
Check(Signals.UpdateSummary([19,20]).Contains("failed #20=1, latest=#19") &&
    Signals.UpdateSummary([]).Contains("latest=N/A"),"update failures and later success remain distinct");
Check(Signals.UpdateSummary(Enumerable.Repeat(19,200).Append(20)).Contains("failed #20=0"),"update history capped at 200");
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
