namespace OmniDesk.Services.BrowserBackup;

public sealed record ExtractRequest(string File, string Password, string Dest, bool Passwords = false);
