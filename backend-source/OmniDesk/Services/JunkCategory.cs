using System.Collections.Generic;

namespace OmniDesk.Services;

public sealed record JunkCategory(string Id, string Name, string Description, List<string> Paths, string? Pattern = null, int? OlderThanDays = null);
