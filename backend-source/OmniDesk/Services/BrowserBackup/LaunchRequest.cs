using System.Collections.Generic;

namespace OmniDesk.Services.BrowserBackup;

public sealed record LaunchRequest(string? Target, List<string> Urls, bool NewWindow = true);
