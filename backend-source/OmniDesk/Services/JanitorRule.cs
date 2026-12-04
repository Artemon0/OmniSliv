using System.Collections.Generic;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class JanitorRule
{
	public string Id { get; set; } = DocStore.NewId();

	public string Name { get; set; } = "Новое правило";

	public bool Enabled { get; set; } = true;

	public string Folder { get; set; } = "";

	public bool Recursive { get; set; }

	public List<string> Extensions { get; set; } = new List<string>();

	public string? NamePattern { get; set; }

	public int? OlderThanDays { get; set; }

	public int? LargerThanMb { get; set; }

	public string Action { get; set; } = "recycle";

	public string? Target { get; set; }

	public double IntervalHours { get; set; } = 24.0;

	public long? LastRun { get; set; }
}
