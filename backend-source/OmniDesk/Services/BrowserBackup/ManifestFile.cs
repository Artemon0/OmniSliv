using System.Collections.Generic;

namespace OmniDesk.Services.BrowserBackup;

public sealed class ManifestFile
{
	public string P { get; set; } = "";

	public long Size { get; set; }

	public long Mtime { get; set; }

	public string? Sha { get; set; }

	public List<string> Cats { get; set; } = new List<string>();

	public string In { get; set; } = "";
}
