namespace OmniDesk.Services.Messenger;

public sealed class MsgContact
{
	public string Id { get; set; } = "";

	public byte[]? Sign { get; set; }

	public byte[]? Ikd { get; set; }

	public string Name { get; set; } = "";

	public string Bio { get; set; } = "";

	public string? Avatar { get; set; }

	public string Alias { get; set; } = "";

	public long? Num { get; set; }

	public bool Verified { get; set; }

	public long Seen { get; set; }

	public bool HidesOnline { get; set; }

	public string State { get; set; } = "known";

	public long Added { get; set; }
}
