using System.Collections.Generic;

namespace OmniDesk.Services;

public sealed class StopwatchTrigger
{
	public long AtMs { get; set; }

	public bool Fired { get; set; }

	public List<ActionDef> Actions { get; set; } = new List<ActionDef>();
}
