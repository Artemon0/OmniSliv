using System;

namespace OmniDesk.Services.Servers;

public sealed class HostKeyException(HostKeyInfo info) : Exception("Ключ сервера не подтверждён")
{
	public HostKeyInfo Info { get; } = info;
}
