namespace OmniDesk.Services;

public sealed record CloudItem(string Id, string Name, bool IsDir, long Size, string? Modified, string Path);
