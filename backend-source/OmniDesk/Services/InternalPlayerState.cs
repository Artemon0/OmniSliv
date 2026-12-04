namespace OmniDesk.Services;

public sealed record InternalPlayerState(bool HasTrack, bool Playing, string? Title, string? Artist, double Position, double Duration, double Rate = 1.0, bool Video = false, double Volume = 1.0, bool Muted = false, string? Path = null, string? Owner = null, string? Cover = null);
