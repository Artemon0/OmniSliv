using System.Collections.Generic;

namespace OmniDesk.Services;

public sealed class SpaceNode
{
	public long Size;

	public long Files;

	public string Name { get; set; } = "";

	public string Path { get; set; } = "";

	public bool IsDir { get; set; }

	public bool Synthetic { get; set; }

	public List<SpaceNode>? Children { get; set; }
}
