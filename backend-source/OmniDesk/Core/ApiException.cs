using System;

namespace OmniDesk.Core;

public sealed class ApiException(string message, int status = 400) : Exception(message)
{
	public int Status { get; } = status;
}
