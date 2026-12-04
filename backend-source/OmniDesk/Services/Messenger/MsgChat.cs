using System.Collections.Generic;

namespace OmniDesk.Services.Messenger;

public sealed class MsgChat
{
	public string Id { get; set; } = "";

	public int Unread { get; set; }

	public string LastText { get; set; } = "";

	public long LastTs { get; set; }

	public int Ttl { get; set; }

	public bool Pinned { get; set; }

	public List<string> Pins { get; set; } = new List<string>();
}
