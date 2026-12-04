using System.Collections.Generic;

namespace OmniDesk.Services.Messenger;

public sealed class MsgGroup
{
	public string Id { get; set; } = "";

	public string Name { get; set; } = "";

	public List<string> Members { get; set; } = new List<string>();

	public List<string> Admins { get; set; } = new List<string>();

	public bool Left { get; set; }
}
