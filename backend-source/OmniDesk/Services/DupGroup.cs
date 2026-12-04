using System.Collections.Generic;

namespace OmniDesk.Services;

public sealed record DupGroup(string Hash, long Size, List<DupFile> Files)
{
	public long Wasted => Size * (Files.Count - 1);
}
