using System.Collections.Generic;

namespace OmniDesk;

public sealed record ClipIngestBody(string Kind, string? Text, List<string>? Files, string? Png);
