namespace OmniDesk;

public sealed record MediaVolumeBody(string? Id = null, double? Volume = null, double? Delta = null, bool? Muted = null, bool ToggleMute = false, string? Scope = null);
