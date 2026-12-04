namespace OmniDesk.Services.BrowserBackup;

public sealed class BackupHeader
{
	public int V { get; set; } = 1;

	public string App { get; set; } = "OmniDesk";

	public string Kdf { get; set; } = "pbkdf2-sha256";

	public int Iter { get; set; } = 600000;

	public string Salt { get; set; } = "";

	public string Nonce { get; set; } = "";

	public int Chunk { get; set; } = 1048576;

	public string Id { get; set; } = "";

	public long CreatedAt { get; set; }

	public string Kind { get; set; } = "full";

	public string? BaseId { get; set; }
}
