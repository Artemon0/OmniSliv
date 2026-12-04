namespace OmniDesk.Services;

public sealed class RecordOptions
{
	public bool Moves { get; set; } = true;

	public int MoveIntervalMs { get; set; } = 15;

	public bool Clicks { get; set; } = true;

	public bool Keys { get; set; } = true;

	public bool Wheel { get; set; } = true;
}
