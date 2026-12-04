namespace OmniDesk.Services;

public sealed record DlEntry(string Url, string? Title = null, string? Thumbnail = null, int? Index = null, double? Duration = null);
