using System.Collections.Generic;

namespace OmniDesk.Services.BrowserBackup;

public sealed class BackupEntry
{
	public string Id { get; set; } = "";

	public string File { get; set; } = "";

	public long CreatedAt { get; set; }

	public string Kind { get; set; } = "full";

	public string? BaseId { get; set; }

	public List<string> Deps { get; set; } = new List<string>();

	public long Size { get; set; }

	public bool Auto { get; set; }

	public List<string> Profiles { get; set; } = new List<string>();

	public List<string> Categories { get; set; } = new List<string>();

	public int Files { get; set; }

	public int Stored { get; set; }

	public int Skipped { get; set; }

	public List<string> Warnings { get; set; } = new List<string>();

	public bool Exists { get; set; }

	public string? Note { get; set; }
}
