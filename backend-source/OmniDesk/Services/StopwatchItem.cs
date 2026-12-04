using System.Collections.Generic;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class StopwatchItem
{
	public string Id { get; set; } = DocStore.NewId();

	public string Label { get; set; } = "Секундомер";

	public long? StartedAt { get; set; }

	public long AccumulatedMs { get; set; }

	public bool Running { get; set; }

	public List<long> Laps { get; set; } = new List<long>();

	public List<StopwatchTrigger> Triggers { get; set; } = new List<StopwatchTrigger>();

	public long Elapsed(long now)
	{
		return AccumulatedMs + ((Running && StartedAt.HasValue) ? (now - StartedAt.Value) : 0);
	}
}
