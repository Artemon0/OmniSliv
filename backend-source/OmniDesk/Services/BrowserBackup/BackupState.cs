namespace OmniDesk.Services.BrowserBackup;

public sealed class BackupState
{
	public bool Running { get; set; }

	public string Phase { get; set; } = "";

	public string Label { get; set; } = "";

	public int Done { get; set; }

	public int Total { get; set; }

	public long Bytes { get; set; }

	public long TotalBytes { get; set; }

	public string? Error { get; set; }

	public BackupEntry? Result { get; set; }

	public bool Auto { get; set; }
}
