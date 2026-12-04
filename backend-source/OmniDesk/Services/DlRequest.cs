using System.Collections.Generic;

namespace OmniDesk.Services;

public sealed record DlRequest(string Url, string Kind = "video", string? Quality = null, string? AudioFormat = null, bool WithAudio = false, string? Title = null, string? Thumbnail = null, string? Site = null, double? Duration = null, List<DlEntry>? Entries = null, string? PlaylistTitle = null, int? Count = null);
