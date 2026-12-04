using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text.Json.Serialization;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class RunInfo
{
	[JsonIgnore]
	public readonly List<string> Buffer = new List<string>();

	[JsonIgnore]
	public readonly List<object> Pending = new List<object>();

	public string Id { get; init; } = DocStore.NewId();

	public string ProjectId { get; init; } = "";

	public string ProjectName { get; init; } = "";

	public string Command { get; init; } = "";

	public string Cmdline { get; init; } = "";

	public string Cwd { get; init; } = "";

	public int Pid { get; set; }

	public long StartedAt { get; init; } = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

	public long? EndedAt { get; set; }

	public int? ExitCode { get; set; }

	public bool Running => !EndedAt.HasValue;

	[JsonIgnore]
	public Process? Process { get; set; }
}
