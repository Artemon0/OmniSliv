using System;

namespace OmniDesk.Services.Bots;

public sealed class BotNodeException(BotNode node, Exception inner) : Exception(inner.Message, inner)
{
	public BotNode Node { get; } = node;
}
