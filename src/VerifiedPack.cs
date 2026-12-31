using System.IO;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text.Json;

namespace Helpdesk;

record PackManifest(int Schema,string RuntimeVersion,string Target,Dictionary<string,string> Hashes);

// The expected digest is supplied out of band by the operator, never read from the USB.
sealed class VerifiedPack : IDisposable
{
    readonly List<FileStream> locks=[];
    public List<FileInfo> Models { get; }=[];
    public string Version {get; private set;}="";
    public static async Task<VerifiedPack> Open(string root,string fingerprint,CancellationToken ct)
    {
        var verified=new VerifiedPack();
        try
        {
            if(fingerprint.Length!=64 || !fingerprint.All(char.IsAsciiHexDigit)) throw new InvalidDataException();
            var path=Path.Combine(root,"offline.json");
            using var receipt=File.OpenRead(path);
            if(receipt.Length is <1 or >131072) throw new InvalidDataException();
            var bytes=new byte[receipt.Length];
            await receipt.ReadExactlyAsync(bytes,ct);
            if(!Convert.ToHexString(SHA256.HashData(bytes)).Equals(fingerprint,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException();
            var m=JsonSerializer.Deserialize<PackManifest>(bytes);
            if(m is not {Schema:1,Target:"win-x64",Hashes:not null} || string.IsNullOrWhiteSpace(m.RuntimeVersion)
                || !m.Hashes.ContainsKey("engine/llama-server.exe") ||
                !m.Hashes.Keys.Any(k=>k.StartsWith("models/") && k.EndsWith(".gguf",StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException();
            verified.Version=m.RuntimeVersion;
            int count=0;
            foreach(var folder in new[]{"engine","models"})
            {
                var dir=new DirectoryInfo(Path.Combine(root,folder));
                if(dir.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new InvalidDataException();
                foreach(var file in dir.EnumerateFileSystemInfos())
                {
                    ct.ThrowIfCancellationRequested();
                    if(file is not FileInfo || file.Attributes.HasFlag(FileAttributes.ReparsePoint)
                        || !m.Hashes.TryGetValue(folder+"/"+file.Name,out string? hash)) throw new InvalidDataException();
                    count++;
                    var stream=new FileStream(file.FullName,FileMode.Open,FileAccess.Read,FileShare.Read,131072,FileOptions.SequentialScan);
                    verified.locks.Add(stream);
                    var digest=Convert.ToHexString(await SHA256.HashDataAsync(stream,ct));
                    if(!digest.Equals(hash,StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException();
                    stream.Position=0;
                    if(file.Extension.Equals(".gguf",StringComparison.OrdinalIgnoreCase))
                    {
                        if(folder=="models") verified.Models.Add((FileInfo)file);
                        if(stream.ReadByte()!='G' || stream.ReadByte()!='G' || stream.ReadByte()!='U' || stream.ReadByte()!='F')
                            throw new InvalidDataException();
                    }
                    else if(file.Extension.Equals(".exe",StringComparison.OrdinalIgnoreCase) ||
                            file.Extension.Equals(".dll",StringComparison.OrdinalIgnoreCase))
                    {
                        using var pe=new PEReader(stream,PEStreamOptions.LeaveOpen);
                        if(pe.PEHeaders.CoffHeader.Machine!=Machine.Amd64) throw new BadImageFormatException();
                    }
                }
            }
            if(count!=m.Hashes.Count) throw new InvalidDataException();
            return verified;
        }
        catch { verified.Dispose(); throw; }
    }
    public void Dispose() { foreach(var f in locks) f.Dispose(); locks.Clear(); }
}
