using System.Collections.Generic;

namespace OmniDesk.Services.BrowserBackup;

public sealed record RestoreRequest(string File, string Password, string Profile, string Mode, string? Target, string? BrowserId, string? NewName, List<string> Categories, bool ReplaceKey = false);
