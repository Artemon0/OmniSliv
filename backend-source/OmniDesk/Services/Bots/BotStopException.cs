using System;

namespace OmniDesk.Services.Bots;

public sealed class BotStopException : Exception
{
	public BotStopException()
		: base("Остановлено")
	{
	}
}
