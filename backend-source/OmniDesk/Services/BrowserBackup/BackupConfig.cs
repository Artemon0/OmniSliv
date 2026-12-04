using System.Collections.Generic;

namespace OmniDesk.Services.BrowserBackup;

public sealed class BackupConfig
{
	public bool Enabled { get; set; }

	public string Frequency { get; set; } = "daily";

	public int Hour { get; set; } = 20;

	public int Weekday { get; set; }

	public int Keep { get; set; } = 7;

	public int FullEvery { get; set; } = 7;

	public bool Incremental { get; set; } = true;

	public string? Dest { get; set; }

	public List<string> Profiles { get; set; } = new List<string>();

	public List<string> Categories { get; set; } = new List<string>();

	public long? EnabledAt { get; set; }

	public long? LastRun { get; set; }

	public string? LastResult { get; set; }

	public bool HasPassword { get; set; }

	public long? NextRun { get; set; }
}
