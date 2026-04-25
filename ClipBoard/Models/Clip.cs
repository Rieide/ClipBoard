namespace ClipBoard.Models;

public sealed class Clip
{
    public int Id { get; init; }
    public int WorkspaceId { get; init; }
    public string Type { get; init; } = "";
    public string? Content { get; init; }
    public string? ImagePath { get; init; }
    public string ContentHash { get; init; } = "";
    public long SizeBytes { get; init; }
    public string CreatedAt { get; init; } = "";
}
