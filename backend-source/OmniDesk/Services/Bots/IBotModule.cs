using System.Collections.Generic;

namespace OmniDesk.Services.Bots;

public interface IBotModule
{
	string Prefix { get; }

	void Register(Dictionary<string, NodeHandler> handlers);

	IBotSession? CreateSession(BotRuntime rt);
}
