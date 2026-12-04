using System.Collections.Generic;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class MailBox
{
	public string Id { get; set; } = DocStore.NewId();

	public string Address { get; set; } = "";

	public string Password { get; set; } = "";

	public string Token { get; set; } = "";

	public string Api { get; set; } = "https://api.mail.tm";

	public List<string> Seen { get; set; } = new List<string>();
}
