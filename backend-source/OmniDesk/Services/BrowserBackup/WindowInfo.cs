using System.Collections.Generic;

namespace OmniDesk.Services.BrowserBackup;

public sealed class WindowInfo
{
	public List<TabInfo> Tabs { get; set; } = new List<TabInfo>();

	public int Selected { get; set; }
}
