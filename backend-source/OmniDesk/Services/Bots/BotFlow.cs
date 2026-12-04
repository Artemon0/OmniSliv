using System.Collections.Generic;
using System.Text.Json.Nodes;
using OmniDesk.Core;

namespace OmniDesk.Services.Bots;

public sealed class BotFlow
{
	public string Id { get; set; } = DocStore.NewId();

	public string Name { get; set; } = "Новый бот";

	public string? Description { get; set; }

	public string Icon { get; set; } = "bot";

	public string Color { get; set; } = "#7c5cff";

	public bool Autostart { get; set; }

	public List<BotNode> Nodes { get; set; } = new List<BotNode>();

	public List<BotEdge> Edges { get; set; } = new List<BotEdge>();

	public JsonObject? Vars { get; set; }

	public JsonObject? Connectors { get; set; }

	public long? CreatedAt { get; set; }

	public long? UpdatedAt { get; set; }

	public JsonObject Conn(string kind)
	{
		return (Connectors?[kind] as JsonObject) ?? new JsonObject();
	}
}
