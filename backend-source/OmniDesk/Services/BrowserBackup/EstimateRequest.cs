using System.Collections.Generic;

namespace OmniDesk.Services.BrowserBackup;

public sealed record EstimateRequest(List<string>? Profiles, List<string>? Categories);
