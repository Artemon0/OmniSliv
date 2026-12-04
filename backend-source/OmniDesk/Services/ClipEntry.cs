using System.Collections.Generic;

namespace OmniDesk.Services;

public sealed class ClipEntry
{
	public string Id { get; set; } = "";

	public long Time { get; set; }

	public long First { get; set; }

	public string Kind { get; set; } = "text";

	public string? Text { get; set; }

	public bool Truncated { get; set; }

	public List<string>? Files { get; set; }

	public string? Image { get; set; }

	public string? Ocr { get; set; }

	public int W { get; set; }

	public int H { get; set; }

	public long Size { get; set; }

	public string? App { get; set; }

	public string? Exe { get; set; }

	public bool Pinned { get; set; }

	public int Count { get; set; } = 1;

	public string Hash { get; set; } = "";
}
