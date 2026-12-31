using Microsoft.Data.Sqlite;
using System.IO;

namespace Helpdesk;

record Resolution(long Id, string Symptom, string Cause, string Fix, string Signature, string Updated);

sealed class CaseStore(string path)
{
    public static readonly string DefaultPath = Path.Combine(AppContext.BaseDirectory,"knowledge","cases.db");

    SqliteConnection Open(bool write)
    {
        if(write) Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var db=new SqliteConnection(new SqliteConnectionStringBuilder {
            DataSource=path, Pooling=false, DefaultTimeout=2,
            Mode=write ? SqliteOpenMode.ReadWriteCreate : SqliteOpenMode.ReadOnly
        }.ToString());
        try
        {
            db.Open();
            using var cmd=db.CreateCommand();
            cmd.CommandText="PRAGMA trusted_schema=OFF; PRAGMA user_version;";
            var version=Convert.ToInt32(cmd.ExecuteScalar());
            if(version==0 && write)
            {
                using var tx=db.BeginTransaction();
                cmd.Transaction=tx;
                cmd.CommandText="""
                    CREATE TABLE cases (
                        id INTEGER PRIMARY KEY AUTOINCREMENT,
                        symptom TEXT NOT NULL, cause TEXT NOT NULL, fix TEXT NOT NULL,
                        signature TEXT NOT NULL, updated TEXT NOT NULL
                    );
                    CREATE INDEX idx_case_signature ON cases(signature);
                    CREATE INDEX idx_case_date ON cases(updated DESC,id DESC);
                    PRAGMA user_version=1;
                    """;
                cmd.ExecuteNonQuery();
                tx.Commit();
            }
            else if(version!=1) throw new InvalidDataException("Unsupported case database");
            return db;
        }
        catch { db.Dispose(); throw; }
    }

    public static string Workspace(string code)
    {
        if(code.Length is <1 or >32 || !code.All(c=>char.IsAsciiLetterOrDigit(c) || c=='-' || c=='_'))
            throw new ArgumentException("Workspace ID");
        if(code.Equals("legacy",StringComparison.OrdinalIgnoreCase)) return DefaultPath;
        return Path.Combine(AppContext.BaseDirectory,"knowledge","org-"+code.ToUpperInvariant(),"cases.db");
    }

    public const int PageSize=30;
    public Resolution[] Page(string query,HashSet<string> signatures,bool relatedOnly,int page,CancellationToken ct)
    {
        if(!File.Exists(path)) return [];
        if(new FileInfo(path).Length>128*1024*1024 || page<0) throw new InvalidDataException();
        using var db=Open(false);
        using var cmd=db.CreateCommand();
        var terms=Knowledge.Fold(query).Split(' ',StringSplitOptions.RemoveEmptyEntries);
        db.CreateFunction("same_event",(string signature)=>signatures.Contains(signature),true);
        db.CreateFunction("has_terms",(string text)=>{
            ct.ThrowIfCancellationRequested();
            string value=Knowledge.Fold(text);
            return terms.All(value.Contains);
        },true);
        var match=terms.Length==0 ? "1" : "has_terms(symptom||' '||cause||' '||fix||' '||signature)";
        var filter=relatedOnly ? "same_event(signature)" : "1";
        cmd.CommandText=$"""
            SELECT id,symptom,cause,fix,signature,updated FROM cases
            WHERE length(symptom)<=120 AND length(cause)<=360 AND length(fix)<=600
                AND length(signature)<=300 AND length(updated)<=64 AND {filter} AND {match}
            ORDER BY same_event(signature) DESC,updated DESC,id DESC LIMIT $n OFFSET $offset
            """;
        cmd.Parameters.AddWithValue("$n",PageSize+1);
        cmd.Parameters.AddWithValue("$offset",checked(page*PageSize));
        return Rows(cmd,ct);
    }

    static Resolution[] Rows(SqliteCommand cmd,CancellationToken ct)
    {
        using var reader=cmd.ExecuteReader();
        var rows=new List<Resolution>();
        while(reader.Read())
        {
            ct.ThrowIfCancellationRequested();
            rows.Add(new(reader.GetInt64(0),reader.GetString(1),reader.GetString(2),
                reader.GetString(3),reader.GetString(4),reader.GetString(5)));
        }
        return rows.ToArray();
    }

    public void Backup(string destination)
    {
        if(!File.Exists(path) || File.Exists(destination)) throw new IOException();
        using var source=Open(false);
        var stage=destination+"."+Guid.NewGuid()+".tmp";
        try
        {
            using(var dest=new SqliteConnection(new SqliteConnectionStringBuilder {
                DataSource=stage,Pooling=false,DefaultTimeout=2 }.ToString()))
            {
                dest.Open();
                source.BackupDatabase(dest);
            }
            File.Move(stage,destination);
        }
        finally { if(File.Exists(stage)) File.Delete(stage); }
    }

    // Import data only. Never install foreign triggers, views or a replacement schema.
    public void RestoreNew(string archive,CancellationToken ct)
    {
        if(File.Exists(path) || new FileInfo(archive).Length>64*1024*1024) throw new IOException();
        var incoming=new CaseStore(archive);
        using var source=incoming.Open(false);
        using var query=source.CreateCommand();
        query.CommandText="""
            SELECT id,substr(symptom,1,121),substr(cause,1,361),substr(fix,1,601),substr(signature,1,301),
                substr(updated,1,65) FROM cases ORDER BY id LIMIT 10001
            """;
        var data=Rows(query,ct);
        if(data.Length is 0 or >10000) throw new InvalidDataException();
        var stage=path+"."+Guid.NewGuid()+".tmp";
        try
        {
            using(var db=new CaseStore(stage).Open(true))
            using(var tx=db.BeginTransaction())
            {
                foreach(var item in data)
                {
                    ct.ThrowIfCancellationRequested();
                    if(item.Id<1 || !DateTime.TryParseExact(item.Updated,"O",null,
                        System.Globalization.DateTimeStyles.RoundtripKind,out _)) throw new InvalidDataException();
                    Store(db,item,tx);
                }
                tx.Commit();
            }
            ct.ThrowIfCancellationRequested();
            File.Move(stage,path);
        }
        finally { if(File.Exists(stage)) File.Delete(stage); }
    }

    public Resolution[] Read()
    {
        if(!File.Exists(path)) return [];
        using var db=Open(false);
        using var cmd=db.CreateCommand();
        cmd.CommandText="SELECT id,symptom,cause,fix,signature,updated FROM cases ORDER BY updated DESC,id DESC LIMIT 30";
        using var reader=cmd.ExecuteReader();
        var rows=new List<Resolution>();
        while(reader.Read())
            rows.Add(new(reader.GetInt64(0),reader.GetString(1),reader.GetString(2),
                reader.GetString(3),reader.GetString(4),reader.GetString(5)));
        return rows.ToArray();
    }

    public void Save(Resolution item)
    {
        Validate(item);
        using var db=Open(true);
        Store(db,item,null);
    }

    static void Validate(Resolution item)
    {
        if(item.Signature.Length>300 || item.Signature.Contains('\0') ||
            new[]{item.Symptom,item.Cause,item.Fix}.Any(v=>string.IsNullOrWhiteSpace(v)||v.Contains('\0')) ||
            item.Symptom.Length>120 || item.Cause.Length>360 || item.Fix.Length>600)
            throw new ArgumentException("Invalid case field");
    }

    static void Store(SqliteConnection db,Resolution item,SqliteTransaction? restore)
    {
        Validate(item);
        var title=item.Symptom.Trim();
        var cause=item.Cause.Trim();
        var fix=item.Fix.Trim();
        using var cmd=db.CreateCommand();
        cmd.Transaction=restore;
        cmd.CommandText=restore!=null
            ? "INSERT INTO cases(id,symptom,cause,fix,signature,updated) VALUES($id,$title,$cause,$fix,$sig,$now)"
            : item.Id==0
            ? "INSERT INTO cases(symptom,cause,fix,signature,updated) VALUES($title,$cause,$fix,$sig,$now)"
            : "UPDATE cases SET symptom=$title,cause=$cause,fix=$fix,signature=$sig,updated=$now WHERE id=$id AND updated=$old";
        cmd.Parameters.AddWithValue("$title",title);
        cmd.Parameters.AddWithValue("$cause",cause);
        cmd.Parameters.AddWithValue("$fix",fix);
        cmd.Parameters.AddWithValue("$sig",item.Signature);
        cmd.Parameters.AddWithValue("$now",restore!=null ? item.Updated : DateTime.UtcNow.ToString("O"));
        if(item.Id!=0)
        {
            cmd.Parameters.AddWithValue("$id",item.Id);
            if(restore==null) cmd.Parameters.AddWithValue("$old",item.Updated);
        }
        if(cmd.ExecuteNonQuery()!=1) throw new InvalidOperationException("Case changed");
    }

    public void Delete(Resolution item)
    {
        using var db=Open(true);
        using var cmd=db.CreateCommand();
        cmd.CommandText="DELETE FROM cases WHERE id=$id AND updated=$old";
        cmd.Parameters.AddWithValue("$id",item.Id);
        cmd.Parameters.AddWithValue("$old",item.Updated);
        if(cmd.ExecuteNonQuery()!=1) throw new InvalidOperationException("Case changed");
    }
}
