using System.Collections.Generic;

namespace OmniDesk.Services.Bots;

public static class BotCatalog
{
	public static readonly HashSet<string> Triggers = new HashSet<string>
	{
		"core.manual", "pc.hotkey", "pc.schedule", "pc.process", "pc.window", "pc.file", "pc.clipboard", "pc.usb", "pc.idle", "pc.start",
		"pc.webhook", "telegram.command", "telegram.text", "telegram.callback", "telegram.file", "discord.slash", "discord.message", "discord.button", "discord.join", "discord.reaction"
	};
}
