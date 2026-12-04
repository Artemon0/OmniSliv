namespace OmniDesk.Services;

public sealed record MouseState(int Speed, bool Precision, int ScrollLines, bool SwapButtons, int DoubleClickMs);
