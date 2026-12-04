using System;
using System.Text.Json.Serialization;
using System.Threading;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class ScanJob
{
	public long Files;

	public long Done;

	public long Total;

	public long Bytes;

	public string Id { get; } = DocStore.NewId();

	public string Kind { get; init; } = "";

	public string State { get; set; } = "running";

	public string Phase { get; set; } = "";

	public string? Current { get; set; }

	public string? Error { get; set; }

	public long StartedAt { get; } = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

	public long? EndedAt { get; set; }

	[JsonIgnore]
	public CancellationTokenSource Cts { get; } = new CancellationTokenSource();

	public object Snapshot()
	{
		return new
		{
			id = Id,
			kind = Kind,
			state = State,
			phase = Phase,
			files = Interlocked.Read(in Files),
			done = Interlocked.Read(in Done),
			total = Interlocked.Read(in Total),
			bytes = Interlocked.Read(in Bytes),
			current = Current,
			error = Error,
			startedAt = StartedAt,
			endedAt = EndedAt
		};
	}
}
