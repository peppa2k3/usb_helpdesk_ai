using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace Helpdesk;

static class Offline
{
    public static async Task<(string Provider,string Reply)> Run(string evidence, bool vi,string fingerprint, CancellationToken ct)
    {
        string root = AppContext.BaseDirectory;
        string dir = Path.Combine(root,"engine");
        string exe = Path.Combine(dir,"llama-server.exe");
        var models = new DirectoryInfo(Path.Combine(root,"models"));
        if (!File.Exists(exe) || !models.Exists || !models.GetFiles("*.gguf").Any())
            return ("", vi ? "Thiếu engine/llama-server.exe hoặc models/*.gguf." : "Missing engine/llama-server.exe or models/*.gguf.");
        if(fingerprint.Length!=64) return ("",vi ? "Cần SHA-256 do IT cấp để chạy offline." : "Enter the SHA-256 supplied by IT.");
        VerifiedPack verified;
        try { verified=await VerifiedPack.Open(root,fingerprint,ct); }
        catch(Exception ex) when(ex is not OperationCanceledException)
        { return ("",vi ? "Không xác minh được gói offline. Đã chặn chạy." : "Offline verification failed. Launch blocked."); }
        using var lease=verified;
        var model = Ai.Choose(verified.Models,Scan.FreeMB());
        if (model == null) return ("", vi ? "Không đủ RAM trống cho model." : "Insufficient available RAM for model.");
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
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        foreach (string arg in new[] { "-m",model.FullName,"--alias","helpdesk","--host","127.0.0.1",
            "--port",port.ToString(),"--api-key",token,"-c","4096","-np","1","-ngl","0",
            "-t",Math.Clamp(Environment.ProcessorCount/2,1,6).ToString() })
            start.ArgumentList.Add(arg);
        using var process = Process.Start(start) ?? throw new InvalidOperationException();
        try
        {
            using var client = Ai.Client(true);
            client.BaseAddress = new Uri($"http://127.0.0.1:{port}/");
            using var ready = CancellationTokenSource.CreateLinkedTokenSource(ct);
            ready.CancelAfter(TimeSpan.FromMinutes(3));
            while (!process.HasExited)
            {
                await Task.Delay(500,ready.Token);
                try
                {
                    using var response = await client.GetAsync("health",ready.Token);
                    if (response.IsSuccessStatusCode && !process.HasExited) break;
                }
                catch (HttpRequestException) { }
            }
            if (process.HasExited) throw new InvalidOperationException();
            return ("OFFLINE · " + model.Name,
                await Ai.Ask(client,new Uri(client.BaseAddress,"v1/chat/completions"),token,"helpdesk",evidence,ct));
        }
        finally
        {
            if (!process.HasExited) { process.Kill(true); await process.WaitForExitAsync(); }
        }
    }
}
