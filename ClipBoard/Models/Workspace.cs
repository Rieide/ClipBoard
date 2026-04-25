namespace ClipBoard.Models;

public sealed class Workspace
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    public bool IsActive { get; init; }
    public string CreatedAt { get; init; } = "";
    public int ClipCount { get; init; }
}
