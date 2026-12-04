namespace OmniDesk.Services.Audio;

public sealed class VoiceConfig
{
	public bool AutoStart { get; set; }

	public string InputId { get; set; } = "";

	public string OutputId { get; set; } = "";

	public string MonitorId { get; set; } = "";

	public bool Monitor { get; set; }

	public double MonitorVolume { get; set; } = 0.8;

	public double InputGain { get; set; }

	public double OutputGain { get; set; }

	public string Preset { get; set; } = "clean";

	public bool Bypass { get; set; }

	public string Ptt { get; set; } = "off";

	public bool Hpf { get; set; } = true;

	public bool Gate { get; set; } = true;

	public double GateThreshold { get; set; } = -52.0;

	public bool Denoise { get; set; } = true;

	public double DenoiseAmount { get; set; } = 55.0;

	public bool Compressor { get; set; }
}
