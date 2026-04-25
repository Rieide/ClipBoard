using System.IO;
using System.Text;
using ClipBoard.Models;

namespace ClipBoard.Services;

public sealed class ExportService
{
    private readonly DatabaseService _db;

    public ExportService(DatabaseService db)
    {
        _db = db;
    }

    public string ExportIndex(string workspaceName)
    {
        var ws = _db.GetWorkspaceByName(workspaceName) ??
            throw new System.ArgumentException($"Workspace '{workspaceName}' not found");

        var clips = _db.ListClips(ws.Id, 10000);
        var sb = new StringBuilder();
        sb.AppendLine($"# {workspaceName}");

        foreach (var clip in clips)
        {
            sb.AppendLine($"\n## {clip.CreatedAt} [{clip.Type}]");

            if (clip.Type == "text")
            {
                sb.AppendLine("```");
                sb.AppendLine(clip.Content ?? "");
                sb.AppendLine("```");
            }
            else if (clip.Type == "image")
            {
                sb.AppendLine($"![]({clip.ImagePath})");
            }
        }

        var wsDir = AppPaths.GetWorkspaceDir(workspaceName);
        Directory.CreateDirectory(wsDir);
        var indexPath = Path.Combine(wsDir, "index.md");
        File.WriteAllText(indexPath, sb.ToString(), Encoding.UTF8);
        return indexPath;
    }
}
