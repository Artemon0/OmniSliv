namespace OmniDesk.Services;

public sealed class MacroStep
{
	public string Type { get; set; } = "delay";

	public double Ms { get; set; }

	public double? MsMax { get; set; }

	public int? X { get; set; }

	public int? Y { get; set; }

	public string? Button { get; set; }

	public int Count { get; set; } = 1;

	public int Delta { get; set; }

	public bool Horizontal { get; set; }

	public string? Key { get; set; }

	public string? Text { get; set; }
}
