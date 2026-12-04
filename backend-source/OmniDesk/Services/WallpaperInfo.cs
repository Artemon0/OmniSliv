using System.Collections.Generic;

namespace OmniDesk.Services;

public sealed record WallpaperInfo(string Position, string Color, List<WallpaperMonitor> Monitors);
