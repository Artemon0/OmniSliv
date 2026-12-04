using System.Collections.Generic;

namespace OmniDesk.Services;

public sealed class ClickerConfig
{
	public string Button { get; set; } = "left";

	public string Key { get; set; } = "Space";

	public string ClickType { get; set; } = "single";

	public double IntervalMs { get; set; } = 100.0;

	public double JitterMs { get; set; }

	public double HoldMs { get; set; } = 10.0;

	public double HoldJitterMs { get; set; }

	public string Repeat { get; set; } = "infinite";

	public int Count { get; set; } = 100;

	public double DurationSec { get; set; } = 60.0;

	public string Position { get; set; } = "cursor";

	public List<ClickPoint> Points { get; set; } = new List<ClickPoint>();

	public ClickPoint? AreaFrom { get; set; }

	public ClickPoint? AreaTo { get; set; }

	public int PositionJitter { get; set; }

	public bool ReturnCursor { get; set; } = true;

	public string Activation { get; set; } = "toggle";

	public double StartDelaySec { get; set; }

	public string? TargetProcess { get; set; }

	public bool FailSafe { get; set; } = true;
}
