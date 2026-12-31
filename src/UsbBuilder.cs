using System.IO;
using System.Text.Json;
using System.Security.Cryptography;

namespace Helpdesk;

record OfflineSource(string Server,string Model,string Version);
record BuiltUsb(string Folder,string? Receipt);

static class UsbBuilder
{
    public static bool AppFile(string relative)
    {
        string[] parts=relative.Split('/');
        if(parts.Length>2 || parts.Any(x=>x is "" or "." or ".." || x.Contains('\\') || x.Contains(':'))) return false;
        string name=parts.Last();
        if(parts.Length==2) return parts[0].All(c=>char.IsAsciiLetterOrDigit(c) || c=='-') &&
            name.EndsWith(".resources.dll",StringComparison.OrdinalIgnoreCase);
        return name.EndsWith(".dll",StringComparison.OrdinalIgnoreCase) || name is "Start.exe" or "createdump.exe" or "Start.deps.json" or
            "Start.runtimeconfig.json" or "Prepare-Offline.ps1" or "README.md" or "VERSIONING.md" or "CHANGELOG.md" or "BUILD.txt";
    }

    public static async Task<BuiltUsb> Create(string source,string destination,OfflineSource? offline,CancellationToken ct)
    {
        string id=Guid.NewGuid().ToString("N")[..10];
        string stage=Path.Combine(destination,".building-"+id);
        string final=Path.Combine(destination,"Helpdesk-"+(offline==null?"Lite-":"Offline-")+id);
        var list=Path.Combine(source,"package.json");
        if(new FileInfo(list).Length>524288) throw new InvalidDataException();
        var inventory=JsonSerializer.Deserialize<Dictionary<string,string>>(await File.ReadAllBytesAsync(list,ct))
            ?? throw new InvalidDataException();
        if(!inventory.ContainsKey("Start.exe") || !inventory.ContainsKey("Start.dll") || inventory.Keys.Any(k=>!AppFile(k)))
            throw new InvalidDataException();
        var extras=new Dictionary<string,string>();
        if(offline!=null)
        {
            if(!Path.GetFileName(offline.Server).Equals("llama-server.exe",StringComparison.OrdinalIgnoreCase) ||
                !offline.Model.EndsWith(".gguf",StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(offline.Version) || offline.Version.Length>60) throw new InvalidDataException();
            extras["engine/llama-server.exe"]=offline.Server;
            foreach(var dll in Directory.GetFiles(Path.GetDirectoryName(offline.Server)!,"*.dll"))
                extras["engine/"+Path.GetFileName(dll)]=dll;
            extras["models/"+Path.GetFileName(offline.Model)]=offline.Model;
        }
        long size=inventory.Keys.Select(k=>Path.Combine(source,k)).Concat(extras.Values).Sum(p=>new FileInfo(p).Length);
        if(new DriveInfo(Path.GetPathRoot(Path.GetFullPath(destination))!).AvailableFreeSpace < size+1048576)
            throw new IOException("Insufficient space");
        Directory.CreateDirectory(stage);
        try
        {
            async Task<string> Copy(string src,string relative)
            {
                ct.ThrowIfCancellationRequested();
                if(File.GetAttributes(src).HasFlag(FileAttributes.ReparsePoint)) throw new InvalidDataException();
                var target=Path.Combine(stage,relative);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                using var input=File.OpenRead(src);
                using var output=new FileStream(target,FileMode.CreateNew,FileAccess.Write,FileShare.None);
                using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                var buffer=new byte[81920];
                int n;
                while((n=await input.ReadAsync(buffer,ct))>0)
                {
                    hash.AppendData(buffer,0,n);
                    await output.WriteAsync(buffer.AsMemory(0,n),ct);
                }
                return Convert.ToHexString(hash.GetHashAndReset());
            }
            foreach(var pair in inventory)
                if(await Copy(Path.Combine(source,pair.Key),pair.Key)!=pair.Value) throw new InvalidDataException();
            await File.WriteAllBytesAsync(Path.Combine(stage,"package.json"),JsonSerializer.SerializeToUtf8Bytes(inventory),ct);
            string? receipt=null;
            if(offline!=null)
            {
                var hashes=new Dictionary<string,string>();
                foreach(var pair in extras) hashes[pair.Key]=await Copy(pair.Value,pair.Key);
                var manifest=JsonSerializer.SerializeToUtf8Bytes(new PackManifest(1,offline.Version,"win-x64",hashes));
                await File.WriteAllBytesAsync(Path.Combine(stage,"offline.json"),manifest,ct);
                receipt=Convert.ToHexString(SHA256.HashData(manifest));
                using var verified=await VerifiedPack.Open(stage,receipt,ct);
            }
            ct.ThrowIfCancellationRequested();
            Directory.Move(stage,final);
            return new(final,receipt);
        }
        catch
        {
            try { Directory.Delete(stage,true); } catch(IOException) {} catch(UnauthorizedAccessException) {}
            throw;
        }
    }
}
