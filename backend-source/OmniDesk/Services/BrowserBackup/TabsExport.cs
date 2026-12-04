using System.Collections.Generic;

namespace OmniDesk.Services.BrowserBackup;

public sealed class TabsExport
{
	public List<WindowInfo> Windows { get; set; } = new List<WindowInfo>();

	public string? Source { get; set; }

	public long? SourceDate { get; set; }

	public string? Note { get; set; }
}
