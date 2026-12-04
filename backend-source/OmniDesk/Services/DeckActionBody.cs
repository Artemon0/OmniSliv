namespace OmniDesk.Services;

public sealed record DeckActionBody(string? Action = null, string? Value = null, double? Num = null, bool? Bool = null);
