namespace OmniDesk.Services;

public sealed record VolInfo(string Scope, int Volume, bool Muted, int Sessions = 0, string? Connect = null);
