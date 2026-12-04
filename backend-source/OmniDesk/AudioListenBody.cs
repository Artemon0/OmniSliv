namespace OmniDesk;

public sealed record AudioListenBody(string Id, bool On, string? Target = null, double? Volume = null);
