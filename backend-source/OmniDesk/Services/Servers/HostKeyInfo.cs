namespace OmniDesk.Services.Servers;

public sealed record HostKeyInfo(string Host, int Port, string Type, string Fingerprint, string Status, string? OldFingerprint);
