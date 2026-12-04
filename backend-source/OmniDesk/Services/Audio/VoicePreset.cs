using System.Collections.Generic;

namespace OmniDesk.Services.Audio;

public sealed class VoicePreset
{
	public string Id { get; set; } = "";

	public string Name { get; set; } = "";

	public string Category { get; set; } = "Свои";

	public string Icon { get; set; } = "mic";

	public string Hint { get; set; } = "";

	public string Hotkey { get; set; } = "";

	public bool Builtin { get; set; }

	public bool Favorite { get; set; }

	public List<ChainItem> Chain { get; set; } = new List<ChainItem>();
}
