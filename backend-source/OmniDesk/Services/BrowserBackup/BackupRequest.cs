using System.Collections.Generic;

namespace OmniDesk.Services.BrowserBackup;

public sealed record BackupRequest(List<string>? Profiles, List<string>? Categories, string Password, string? Dest, bool Incremental = false, List<CsvInput>? Csv = null, string? Note = null);
