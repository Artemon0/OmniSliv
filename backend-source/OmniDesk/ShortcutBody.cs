namespace OmniDesk;

public sealed record ShortcutBody(string Name, string Target, string? Args, string? WorkDir, string? Icon, int? Monitor);
