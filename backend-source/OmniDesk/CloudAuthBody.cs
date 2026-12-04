namespace OmniDesk;

public sealed record CloudAuthBody(string? Access, string? Refresh, long? ExpiresIn, string? ClientId, string? ClientSecret);
