namespace OmniDesk.Services.BrowserBackup;

public sealed record ConfigRequest(BackupConfig Config, string? Password);
