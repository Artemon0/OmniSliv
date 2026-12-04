using System;

namespace OmniDesk.Services.Bots;

public sealed class BotBreakException : Exception
{
	public BotBreakException()
		: base("break")
	{
	}
}
