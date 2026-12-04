namespace OmniDesk.Services.BrowserBackup;

public sealed class CsvEntry
{
	public string File { get; set; } = "";

	public string Browser { get; set; } = "";

	public long Size { get; set; }
}
