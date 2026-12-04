namespace OmniDesk.Services.BrowserBackup;

public sealed class TabInfo
{
	public string Url { get; set; } = "";

	public string Title { get; set; } = "";

	public bool Pinned { get; set; }
}
