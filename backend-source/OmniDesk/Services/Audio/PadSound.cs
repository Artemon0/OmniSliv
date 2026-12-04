namespace OmniDesk.Services.Audio;

public sealed class PadSound
{
	public string Id { get; set; } = "";

	public string Name { get; set; } = "";

	public string Path { get; set; } = "";

	public string Category { get; set; } = "";

	public bool Favorite { get; set; }

	public double Volume { get; set; } = 1.0;

	public string Hotkey { get; set; } = "";

	public double TrimStart { get; set; }

	public double TrimEnd { get; set; }

	public double Duration { get; set; }

	public string Color { get; set; } = "";

	public long Added { get; set; }

	public int Plays { get; set; }
}
