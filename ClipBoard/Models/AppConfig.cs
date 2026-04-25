namespace ClipBoard.Models;

public sealed class AppConfig
{
    public int PollIntervalMs { get; init; } = 500;
    public int MaxImageBytes { get; init; } = 10 * 1024 * 1024;
}
