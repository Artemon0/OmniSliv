using System.Collections.Generic;

namespace OmniDesk.Services;

public sealed record ChatRequest(List<ChatMessage> Messages, string? Provider = null, string? Model = null, string? System = null, List<AiStep>? Chain = null, bool Restart = false, bool Tools = false);
