namespace OmniDesk.Services.Recorder;

public sealed record WindowInfo(long Hwnd, string Title, string Exe, int Pid, int X, int Y, int W, int H, bool Minimized);
