namespace OmniDesk.Services.Messenger;

public sealed class MsgAtt
{
	public string Name { get; set; } = "";

	public long Size { get; set; }

	public string Mime { get; set; } = "application/octet-stream";

	public string? Blob { get; set; }

	public string? Key { get; set; }

	public string? Sha { get; set; }

	public string? File { get; set; }

	public string State { get; set; } = "remote";

	public bool Voice { get; set; }

	public double Duration { get; set; }
}
