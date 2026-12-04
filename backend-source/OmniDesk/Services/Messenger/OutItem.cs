namespace OmniDesk.Services.Messenger;

public sealed class OutItem
{
	public string To { get; set; } = "";

	public string Payload { get; set; } = "";

	public string? MsgId { get; set; }

	public string? Chat { get; set; }

	public bool Ephemeral { get; set; }
}
