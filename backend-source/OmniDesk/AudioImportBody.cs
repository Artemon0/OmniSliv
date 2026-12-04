using System.Collections.Generic;

namespace OmniDesk;

public sealed record AudioImportBody(List<string> Paths, string? Category = null);
