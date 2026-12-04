namespace OmniDesk;

public sealed record AudioRouteBody(string Key, string Flow = "render", string? DeviceId = null);
