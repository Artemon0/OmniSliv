using System.Collections.Generic;

namespace OmniDesk.Services.Messenger;

public sealed class Msg
{
	public string Id { get; set; } = "";

	public string Chat { get; set; } = "";

	public string From { get; set; } = "";

	public string Text { get; set; } = "";

	public long Ts { get; set; }

	public string Status { get; set; } = "queued";

	public List<MsgAtt> Atts { get; set; } = new List<MsgAtt>();

	public string? Reply { get; set; }

	public bool Edited { get; set; }

	public long Expires { get; set; }

	public Dictionary<string, List<string>>? Reactions { get; set; }

	public string Kind { get; set; } = "msg";

	public MsgCall? Call { get; set; }
}
