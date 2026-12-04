using System.Collections.Generic;

namespace OmniDesk.Services;

public sealed record GiveawayConfig
{
	public bool Enabled { get; init; } = true;

	public double IntervalHours { get; init; } = 4.0;

	public bool Notify { get; init; } = true;

	public List<string> NotifyPlatforms { get; init; } = ["epic", "steam", "gog", "prime"];

	public List<string> NotifyTypes { get; init; } = ["game"];

	public List<string> NotifyGenres { get; init; } = [];

	public bool NotifyUpcoming { get; init; }

	public double MinWorth { get; init; }
}
