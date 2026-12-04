using System.Text.Json.Nodes;

namespace OmniDesk.Services.Audio;

public sealed class ChainItem
{
	public string Type { get; set; } = "";

	public bool On { get; set; } = true;

	public JsonObject Params { get; set; } = new JsonObject();
}
