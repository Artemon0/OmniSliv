using System.Collections.Generic;

namespace OmniDesk;

public sealed record DnsBody(int Index, List<string>? Servers);
