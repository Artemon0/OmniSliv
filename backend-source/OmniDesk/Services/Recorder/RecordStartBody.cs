namespace OmniDesk.Services.Recorder;

public sealed record RecordStartBody(string Target = "display", int Display = 0, long Hwnd = 0L, int? X = null, int? Y = null, int? W = null, int? H = null, int Fps = 30, bool SystemAudio = true, bool Microphone = false, string? MicDeviceId = null, string Quality = "high");
