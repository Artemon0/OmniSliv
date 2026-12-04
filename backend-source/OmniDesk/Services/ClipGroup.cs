using System.Collections.Generic;

namespace OmniDesk.Services;

public sealed record ClipGroup(string Date, List<ClipEntry> Items);
