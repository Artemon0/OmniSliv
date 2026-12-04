using System;
using System.Threading;
using System.Threading.Tasks;

namespace OmniDesk.Services.Bots;

public interface IBotSession : IAsyncDisposable
{
	Task Start(CancellationToken ct);
}
