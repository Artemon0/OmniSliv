using System.Collections.Generic;

namespace OmniDesk.Services.BrowserBackup;

public sealed class BrowserProfile
{
	public string Key { get; set; } = "";

	public string BrowserId { get; set; } = "";

	public string Browser { get; set; } = "";

	public string Family { get; set; } = "chromium";

	public string Root { get; set; } = "";

	public string Dir { get; set; } = "";

	public string ProfileDir { get; set; } = "";

	public string Name { get; set; } = "";

	public bool Running { get; set; }

	public string? Exe { get; set; }

	public Dictionary<string, long>? Sizes { get; set; }

	public long? Total { get; set; }
}
