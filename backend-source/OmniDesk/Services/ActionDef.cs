namespace OmniDesk.Services;

public sealed record ActionDef(string Type, string? Value = null, string? Args = null, bool CloseOnExit = false);
