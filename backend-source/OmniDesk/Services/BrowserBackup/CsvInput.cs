namespace OmniDesk.Services.BrowserBackup;

public sealed record CsvInput(string Browser, string Path, bool Delete = false);
