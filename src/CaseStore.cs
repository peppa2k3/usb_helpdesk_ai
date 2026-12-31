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

    public Resolution[] Read()
    {
        if(!File.Exists(path)) return [];
        using var db=Open(false);
        using var cmd=db.CreateCommand();
        cmd.CommandText="SELECT id,symptom,cause,fix,signature,updated FROM cases ORDER BY updated DESC,id DESC";
        using var reader=cmd.ExecuteReader();
        var rows=new List<Resolution>();
        while(reader.Read())
            rows.Add(new(reader.GetInt64(0),reader.GetString(1),reader.GetString(2),
                reader.GetString(3),reader.GetString(4),reader.GetString(5)));
        return rows.ToArray();
    }

    public void Save(Resolution item)
    {
        string Field(string v,int max) => !string.IsNullOrWhiteSpace(v) && v.Length<=max && !v.Contains('\0')
            ? v.Trim() : throw new ArgumentException("Invalid case field");
        var title=Field(item.Symptom,120);
        var cause=Field(item.Cause,360);
        var fix=Field(item.Fix,600);
        if(item.Signature.Length>300) throw new ArgumentException("Invalid signature");
        using var db=Open(true);
        using var cmd=db.CreateCommand();
        cmd.CommandText=item.Id==0
            ? "INSERT INTO cases(symptom,cause,fix,signature,updated) VALUES($title,$cause,$fix,$sig,$now)"
            : "UPDATE cases SET symptom=$title,cause=$cause,fix=$fix,signature=$sig,updated=$now WHERE id=$id AND updated=$old";
        cmd.Parameters.AddWithValue("$title",title);
        cmd.Parameters.AddWithValue("$cause",cause);
        cmd.Parameters.AddWithValue("$fix",fix);
        cmd.Parameters.AddWithValue("$sig",item.Signature);
        cmd.Parameters.AddWithValue("$now",DateTime.UtcNow.ToString("O"));
        if(item.Id!=0)
        {
            cmd.Parameters.AddWithValue("$id",item.Id);
            cmd.Parameters.AddWithValue("$old",item.Updated);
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
