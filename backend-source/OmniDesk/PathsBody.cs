using System.Collections.Generic;

namespace OmniDesk;

public sealed record PathsBody(List<string> Paths, bool Permanent = false, string? Dest = null, bool Move = false);
