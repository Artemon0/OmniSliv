namespace OmniDesk;

public sealed record AudioDeviceBody(string Id, double? Volume = null, bool? Muted = null);
