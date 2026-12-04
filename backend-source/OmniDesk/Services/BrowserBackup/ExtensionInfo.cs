namespace OmniDesk.Services.BrowserBackup;

public sealed class ExtensionInfo
{
	public string Id { get; set; } = "";

	public string Name { get; set; } = "";

	public string? Version { get; set; }

	public bool Enabled { get; set; } = true;

	public string? Url { get; set; }
}
