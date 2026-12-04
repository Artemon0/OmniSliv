using System;

namespace OmniDesk.Services.Bots;

public sealed class BotException : Exception
{
	public BotException(string message)
		: base(message)
	{
	}
}
