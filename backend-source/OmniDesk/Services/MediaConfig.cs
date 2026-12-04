using System.Collections.Generic;

namespace OmniDesk.Services;

public sealed record MediaConfig
{
	public string Mode { get; init; } = "smart";

	public string? Pinned { get; init; }

	public List<string> Priority { get; init; } = new List<string>();

	public string Fallback { get; init; } = "smart";

	public List<string> Ignore { get; init; } = new List<string>();

	public double BlipSeconds { get; init; } = 5.0;

	public bool InterceptKeys { get; init; } = true;

	public Dictionary<string, string> Hotkeys { get; init; } = new Dictionary<string, string>();

	public int SeekStep { get; init; } = 10;

	public bool NotifyTrack { get; init; }

	public bool Osd { get; init; } = true;

	public bool Tray { get; init; } = true;

	public bool IncludeOmni { get; init; } = true;

	public Dictionary<string, string> Names { get; init; } = new Dictionary<string, string>();

	public int VolumeStep { get; init; } = 5;

	public bool VolumeMaster { get; init; } = true;

	public bool AppVolume { get; init; } = true;

	public bool YandexAuto { get; init; } = true;
}
