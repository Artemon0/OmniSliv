using System.Collections.Generic;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class AlarmItem
{
	public string Id { get; set; } = DocStore.NewId();

	public string Label { get; set; } = "Будильник";

	public string Time { get; set; } = "08:00";

	public List<int> Days { get; set; } = new List<int>();

	public bool Enabled { get; set; } = true;

	public string? LastFired { get; set; }

	public List<ActionDef> Actions { get; set; } = new List<ActionDef>();
}
