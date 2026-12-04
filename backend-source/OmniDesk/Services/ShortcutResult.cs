namespace OmniDesk.Services;

public sealed record ShortcutResult(string Path, int? X, int? Y, bool Placed, string? Note);
