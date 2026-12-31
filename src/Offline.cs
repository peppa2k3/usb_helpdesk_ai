using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace Helpdesk;

sealed class Offline
{
    // Work() serializes use; the UI timer is stopped before dispatching work.
    VerifiedPack? lease;
    Process? server;
    HttpClient? client;
    string pin="",token="",label="";
    public bool Loaded => server!=null;

    public void Stop()
    {
        try
        {
            if(server!=null && !server.HasExited)
            {
                server.Kill(true);
                server.WaitForExit(1200);
            }
        }
        finally
        {
            server?.Dispose(); server=null;
            client?.Dispose(); client=null;
            lease?.Dispose(); lease=null;
            pin=token=label="";
        }
    }

    public async Task<(string Provider,string Reply)> Run(string evidence,bool vi,string fingerprint,bool retain,CancellationToken ct)
    {
        bool success=false;
        try
        {
            if(server==null || server.HasExited || pin!=fingerprint)
            {
                Stop();
                string root=AppContext.BaseDirectory;
                if(fingerprint.Length!=64) return ("",vi ? "Cần SHA-256 do IT cấp để chạy offline." : "IT SHA-256 receipt required.");
                try { lease=await VerifiedPack.Open(root,fingerprint,ct); }
                catch(Exception ex) when(ex is not OperationCanceledException)
                { return ("",vi ? "Không xác minh được gói offline. Đã chặn chạy." : "Offline verification failed. Launch blocked."); }
                var model=Ai.Choose(lease.Models,Scan.FreeMB());
                if(model==null) return ("",vi ? "Không đủ RAM trống cho model." : "Insufficient free RAM.");
                await Launch(root,model,ct);
                pin=fingerprint;
                label="OFFLINE · "+model.Name;
            }
            ct.ThrowIfCancellationRequested();
            if(server==null || server.HasExited || client==null) throw new InvalidOperationException();
            var reply=await Ai.Ask(client,new Uri(client.BaseAddress!,"v1/chat/completions"),token,"helpdesk",evidence,ct);
            ct.ThrowIfCancellationRequested();
            success=true;
            return (label,reply);
        }
        finally { if(!success || !retain) Stop(); }
    }

    async Task Launch(string root,FileInfo model,CancellationToken ct)
    {
        string dir=Path.Combine(root,"engine");
        string exe=Path.Combine(dir,"llama-server.exe");
        ct.ThrowIfCancellationRequested();
        int port;
        using (var listener = new TcpListener(IPAddress.Loopback,0))
        {
            listener.Start();
            port = ((IPEndPoint)listener.LocalEndpoint).Port;
        }
        var start = new ProcessStartInfo(exe) {
            WorkingDirectory=dir, CreateNoWindow=true, UseShellExecute=false
        };
        start.Environment.Clear();
        start.Environment["SystemRoot"]=Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        start.Environment["PATH"]=dir+Path.PathSeparator+Environment.SystemDirectory;
        start.Environment["TEMP"]=start.Environment["TMP"]=Path.GetTempPath();
        token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        foreach (string arg in new[] { "-m",model.FullName,"--alias","helpdesk","--host","127.0.0.1",
            "--port",port.ToString(),"--api-key",token,"-c","4096","-np","1","-ngl","0",
            "-t",Math.Clamp(Environment.ProcessorCount/2,1,6).ToString() })
            start.ArgumentList.Add(arg);
        server=Process.Start(start) ?? throw new InvalidOperationException();
        client=Ai.Client(true);
        client.BaseAddress=new Uri($"http://127.0.0.1:{port}/");
        using var ready=CancellationTokenSource.CreateLinkedTokenSource(ct);
        ready.CancelAfter(TimeSpan.FromMinutes(3));
        while(!server.HasExited)
        {
            await Task.Delay(500,ready.Token);
            try
            {
                using var response=await client.GetAsync("health",ready.Token);
                if(response.IsSuccessStatusCode && !server.HasExited) return;
            }
            catch(HttpRequestException) {}
        }
        throw new InvalidOperationException();
    }
}
