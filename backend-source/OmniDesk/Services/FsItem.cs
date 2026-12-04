using System;

namespace OmniDesk.Services;

public sealed record FsItem(string Name, string Path, bool IsDir, long Size, DateTime Modified, DateTime Created, string Ext, bool Hidden, bool ReadOnly);
