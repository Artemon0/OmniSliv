namespace OmniDesk.Services;

public sealed record TrimResult(int Trimmed, ulong Freed, ulong AvailBefore, ulong AvailAfter);
