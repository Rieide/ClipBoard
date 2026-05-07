using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Data.Sqlite;
using ClipBoard.Models;

namespace ClipBoard.Services;

public sealed class DatabaseService
{
    private const string MainSchema = """
        CREATE TABLE IF NOT EXISTS workspaces (
            id          INTEGER PRIMARY KEY AUTOINCREMENT,
            name        TEXT    NOT NULL UNIQUE,
            is_active   INTEGER NOT NULL DEFAULT 0,
            created_at  TEXT    NOT NULL
        );
        """;

    private const string ClipsSchema = """
        CREATE TABLE IF NOT EXISTS clips (
            id            INTEGER PRIMARY KEY AUTOINCREMENT,
            type          TEXT    NOT NULL CHECK(type IN ('text','image')),
            content       TEXT,
            image_path    TEXT,
            content_hash  TEXT    NOT NULL,
            size_bytes    INTEGER NOT NULL,
            created_at    TEXT    NOT NULL
        );
        CREATE INDEX IF NOT EXISTS idx_clips_time ON clips(created_at DESC);
        CREATE INDEX IF NOT EXISTS idx_clips_hash ON clips(content_hash);
        """;

    private static string MainConnStr => $"Data Source={AppPaths.DbPath};Pooling=False";

    private static string WsConnStr(string name) =>
        $"Data Source={Path.Combine(AppPaths.GetWorkspaceDir(name), "data.db")};Pooling=False";

    private static SqliteConnection OpenMain()
    {
        var conn = new SqliteConnection(MainConnStr);
        conn.Open();
        return conn;
    }

    private static SqliteConnection OpenWs(string name)
    {
        Directory.CreateDirectory(AppPaths.GetWorkspaceDir(name));
        var conn = new SqliteConnection(WsConnStr(name));
        conn.Open();
        conn.ExecuteNonQuery("PRAGMA journal_mode=WAL");
        conn.ExecuteNonQuery(ClipsSchema);
        return conn;
    }

    public void InitDb()
    {
        AppPaths.EnsureDirs();
        using var conn = OpenMain();
        conn.ExecuteNonQuery(MainSchema);
    }

    public void EnsureDefaultWorkspace()
    {
        var active = GetActiveWorkspace();
        if (active != null) return;

        var existing = GetWorkspaceByName("default");
        if (existing == null)
            CreateWorkspace("default");
        ActivateWorkspace("default");
    }

    public int CreateWorkspace(string name)
    {
        using var conn = OpenMain();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "INSERT INTO workspaces (name, created_at) VALUES ($name, $now)";
        cmd.Parameters.AddWithValue("$name", name);
        cmd.Parameters.AddWithValue("$now", DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss"));
        cmd.ExecuteNonQuery();
        var id = (int)(long)conn.ExecuteScalar("SELECT last_insert_rowid()");

        Directory.CreateDirectory(AppPaths.GetImagesDir(name));
        using var wsConn = OpenWs(name);
        return id;
    }

    public List<Workspace> ListWorkspaces()
    {
        using var conn = OpenMain();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT w.id, w.name, w.is_active, w.created_at
            FROM workspaces w ORDER BY w.is_active DESC, w.created_at
            """;
        var list = new List<Workspace>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            var wsName = reader.GetString(1);
            list.Add(new Workspace
            {
                Id = (int)reader.GetInt64(0),
                Name = wsName,
                IsActive = reader.GetInt64(2) == 1,
                CreatedAt = reader.GetString(3),
                ClipCount = GetClipCount(wsName)
            });
        }
        return list;
    }

    private int GetClipCount(string workspaceName)
    {
        var dbPath = Path.Combine(AppPaths.GetWorkspaceDir(workspaceName), "data.db");
        if (!File.Exists(dbPath)) return 0;
        try
        {
            using var conn = OpenWs(workspaceName);
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT COUNT(*) FROM clips";
            return (int)(long)cmd.ExecuteScalar()!;
        }
        catch { return 0; }
    }

    public Workspace? GetActiveWorkspace()
    {
        using var conn = OpenMain();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id, name FROM workspaces WHERE is_active = 1";
        using var reader = cmd.ExecuteReader();
        if (reader.Read())
            return new Workspace { Id = (int)reader.GetInt64(0), Name = reader.GetString(1) };
        return null;
    }

    public void ActivateWorkspace(string name)
    {
        using var conn = OpenMain();
        conn.ExecuteNonQuery("UPDATE workspaces SET is_active = 0");
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE workspaces SET is_active = 1 WHERE name = $name";
        cmd.Parameters.AddWithValue("$name", name);
        cmd.ExecuteNonQuery();
    }

    public void RenameWorkspace(string oldName, string newName)
    {
        using var conn = OpenMain();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE workspaces SET name = $new WHERE name = $old";
        cmd.Parameters.AddWithValue("$new", newName);
        cmd.Parameters.AddWithValue("$old", oldName);
        cmd.ExecuteNonQuery();

        var oldPath = AppPaths.GetWorkspaceDir(oldName);
        var newPath = AppPaths.GetWorkspaceDir(newName);
        if (Directory.Exists(oldPath))
            Directory.Move(oldPath, newPath);
    }

    public void DeleteWorkspace(string name)
    {
        using var conn = OpenMain();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM workspaces WHERE name = $name";
        cmd.Parameters.AddWithValue("$name", name);
        cmd.ExecuteNonQuery();

        var wsDir = AppPaths.GetWorkspaceDir(name);
        if (Directory.Exists(wsDir))
            Directory.Delete(wsDir, true);
    }

    public Workspace? GetWorkspaceByName(string name)
    {
        using var conn = OpenMain();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id, name FROM workspaces WHERE name = $name";
        cmd.Parameters.AddWithValue("$name", name);
        using var reader = cmd.ExecuteReader();
        if (reader.Read())
            return new Workspace { Id = (int)reader.GetInt64(0), Name = reader.GetString(1) };
        return null;
    }

    public void InsertClip(int workspaceId, string type, string? content,
        string? imagePath, string contentHash, long sizeBytes)
    {
        var ws = GetWorkspaceById(workspaceId);
        if (ws == null) return;
        using var conn = OpenWs(ws.Name);
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO clips (type, content, image_path, content_hash, size_bytes, created_at)
            VALUES ($type, $content, $imgPath, $hash, $size, $now)
            """;
        cmd.Parameters.AddWithValue("$type", type);
        cmd.Parameters.AddWithValue("$content", (object?)content ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$imgPath", (object?)imagePath ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$hash", contentHash);
        cmd.Parameters.AddWithValue("$size", sizeBytes);
        cmd.Parameters.AddWithValue("$now", DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss"));
        cmd.ExecuteNonQuery();
    }

    public bool IsDuplicate(int workspaceId, string contentHash)
    {
        var ws = GetWorkspaceById(workspaceId);
        if (ws == null) return false;
        var dbPath = Path.Combine(AppPaths.GetWorkspaceDir(ws.Name), "data.db");
        if (!File.Exists(dbPath)) return false;
        using var conn = OpenWs(ws.Name);
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id FROM clips WHERE content_hash = $hash ORDER BY created_at DESC LIMIT 1";
        cmd.Parameters.AddWithValue("$hash", contentHash);
        using var reader = cmd.ExecuteReader();
        return reader.Read();
    }

    public List<Clip> ListClips(int workspaceId, int limit = 100,
        string? keyword = null, string? startDate = null, string? endDate = null)
    {
        var ws = GetWorkspaceById(workspaceId);
        if (ws == null) return [];
        var dbPath = Path.Combine(AppPaths.GetWorkspaceDir(ws.Name), "data.db");
        if (!File.Exists(dbPath)) return [];
        using var conn = OpenWs(ws.Name);
        using var cmd = conn.CreateCommand();

        var sql = "SELECT id, type, content, image_path, size_bytes, created_at FROM clips WHERE 1=1";
        // Keyword applies only to text rows; images bypass it (and are always excluded
        // when keyword is non-empty by the type='text' guard).
        if (!string.IsNullOrEmpty(keyword))
        {
            sql += " AND type = 'text' AND content LIKE $kw";
            cmd.Parameters.AddWithValue("$kw", "%" + keyword + "%");
        }
        if (!string.IsNullOrEmpty(startDate))
        {
            sql += " AND created_at >= $start";
            cmd.Parameters.AddWithValue("$start", startDate);
        }
        if (!string.IsNullOrEmpty(endDate))
        {
            sql += " AND created_at <= $end";
            cmd.Parameters.AddWithValue("$end", endDate);
        }
        sql += " ORDER BY created_at DESC LIMIT $limit";
        cmd.Parameters.AddWithValue("$limit", limit);
        cmd.CommandText = sql;

        var list = new List<Clip>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new Clip
            {
                Id = (int)reader.GetInt64(0),
                Type = reader.GetString(1),
                Content = reader.IsDBNull(2) ? null : reader.GetString(2),
                ImagePath = reader.IsDBNull(3) ? null : reader.GetString(3),
                SizeBytes = reader.GetInt64(4),
                CreatedAt = reader.GetString(5),
                WorkspaceId = workspaceId
            });
        }
        return list;
    }

    public void DeleteClip(int workspaceId, int clipId)
    {
        var ws = GetWorkspaceById(workspaceId);
        if (ws == null) return;

        string? imageRelPath;
        using (var conn = OpenWs(ws.Name))
        {
            using (var sel = conn.CreateCommand())
            {
                sel.CommandText = "SELECT image_path FROM clips WHERE id = $id";
                sel.Parameters.AddWithValue("$id", clipId);
                using var reader = sel.ExecuteReader();
                imageRelPath = reader.Read() && !reader.IsDBNull(0) ? reader.GetString(0) : null;
            }

            using var del = conn.CreateCommand();
            del.CommandText = "DELETE FROM clips WHERE id = $id";
            del.Parameters.AddWithValue("$id", clipId);
            del.ExecuteNonQuery();
        }

        if (!string.IsNullOrEmpty(imageRelPath))
        {
            try
            {
                var fullPath = Path.Combine(AppPaths.GetWorkspaceDir(ws.Name), imageRelPath);
                if (File.Exists(fullPath)) File.Delete(fullPath);
            }
            catch { }
        }
    }

    private Workspace? GetWorkspaceById(int id)
    {
        using var conn = OpenMain();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id, name FROM workspaces WHERE id = $id";
        cmd.Parameters.AddWithValue("$id", id);
        using var reader = cmd.ExecuteReader();
        if (reader.Read())
            return new Workspace { Id = (int)reader.GetInt64(0), Name = reader.GetString(1) };
        return null;
    }
}

file static class SqliteConnectionExtensions
{
    public static void ExecuteNonQuery(this SqliteConnection conn, string sql)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    public static object ExecuteScalar(this SqliteConnection conn, string sql)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        return cmd.ExecuteScalar()!;
    }
}
