namespace OmniDesk.Services.Audio;

public sealed class SoundpadConfig
{
	public string Mode { get; set; } = "overlap";

	public bool ToMic { get; set; } = true;

	public bool ToMe { get; set; } = true;

	public double MicVolume { get; set; } = 0.8;

	public double MeVolume { get; set; } = 0.6;
}
