using OmniDesk.Services;

namespace OmniDesk;

public sealed record ActionBody(ActionDef Action, string? Source);
