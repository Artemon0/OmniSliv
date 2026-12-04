using System.Collections.Generic;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class TimerItem
{
	public string Id { get; set; } = DocStore.NewId();

	public string Label { get; set; } = "Таймер";

	public long DurationMs { get; set; }

	public long? EndsAt { get; set; }

	public long RemainingMs { get; set; }

	public string State { get; set; } = "idle";

	public bool Repeat { get; set; }

	public List<ActionDef> Actions { get; set; } = new List<ActionDef>();
}
