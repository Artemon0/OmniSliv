using System;

namespace OmniDesk.Services.Servers;

public sealed class NeedAuthException(string need, string message) : Exception(message)
{
	public string Need { get; } = need;
}
