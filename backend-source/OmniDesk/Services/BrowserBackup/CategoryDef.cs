namespace OmniDesk.Services.BrowserBackup;

public sealed record CategoryDef(string Id, string Title, string Hint, string[] Chromium, string[] Firefox, bool Secret = false);
