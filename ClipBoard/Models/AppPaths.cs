using System;
using System.IO;

namespace ClipBoard.Models;

public static class AppPaths
{
    public static readonly string RootDir = Path.Combine(
        AppContext.BaseDirectory, "data");

    public static readonly string DbPath = Path.Combine(RootDir, "clipboard.db");
    public static readonly string WorkspacesDir = Path.Combine(RootDir, "workspaces");
    public static readonly string LocalizationDir = Path.Combine(AppContext.BaseDirectory, "localization");

    public static void EnsureDirs()
    {
        Directory.CreateDirectory(RootDir);
        Directory.CreateDirectory(WorkspacesDir);
        Directory.CreateDirectory(LocalizationDir);
    }

    public static string GetWorkspaceDir(string workspaceName) =>
        Path.Combine(WorkspacesDir, workspaceName);

    public static string GetImagesDir(string workspaceName) =>
        Path.Combine(WorkspacesDir, workspaceName, "images");
}
