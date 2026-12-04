namespace OmniDesk.Services.Bots;

public sealed record BotLogEntry(long Ts, string Level, string Text, string? Node, string? Run);
