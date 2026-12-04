using System.Collections.Generic;

namespace OmniDesk;

public sealed record UsbItemsBody(string Device, List<string> Items);
