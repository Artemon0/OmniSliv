using System.Collections.Generic;

namespace OmniDesk;

public sealed record ZipBody(List<string> Paths, string Dest);
