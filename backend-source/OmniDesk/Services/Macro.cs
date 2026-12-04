using System.Collections.Generic;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class Macro
{
	public string Id { get; set; } = DocStore.NewId();

	public string Name { get; set; } = "Макрос";

	public string? Hotkey { get; set; }

	public int Repeat { get; set; } = 1;

	public double Speed { get; set; } = 1.0;

	public double RepeatDelayMs { get; set; }

	public double RandomMs { get; set; }

	public bool Relative { get; set; }

	public List<MacroStep> Steps { get; set; } = new List<MacroStep>();
}
