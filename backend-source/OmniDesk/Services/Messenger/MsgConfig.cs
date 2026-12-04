using System.Collections.Generic;
using OmniDesk.Core;

namespace OmniDesk.Services.Messenger;

public sealed class MsgConfig
{
	public static readonly string DefaultServer = OmniServer.Url + "/msg";

	public string Server { get; set; } = DefaultServer;

	public string Notify { get; set; } = "full";

	public bool InApp { get; set; } = true;

	public bool ShowOnline { get; set; } = true;

	public long? MyNum { get; set; }

	public Dictionary<string, long> RoomSeq { get; set; } = new Dictionary<string, long>();

	public HashSet<string> RoomInit { get; set; } = new HashSet<string>();

	public Dictionary<string, long> RoomRVer { get; set; } = new Dictionary<string, long>();

	public bool PubShared { get; set; }

	public string? KeysUploadedTo { get; set; }
}
