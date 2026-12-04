using System.Collections.Generic;
using OmniDesk.Services.Audio;

namespace OmniDesk;

public sealed record AudioChainBody(List<ChainItem>? Chain);
