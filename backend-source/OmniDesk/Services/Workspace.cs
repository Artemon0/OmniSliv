using System.Collections.Generic;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class Workspace
{
	public string Id { get; set; } = DocStore.NewId();

	public string Name { get; set; } = "Новое пространство";

	public string Icon { get; set; } = "layout-grid";

	public string Color { get; set; } = "#7c5cff";

	public string Description { get; set; } = "";

	public List<ActionDef> Actions { get; set; } = new List<ActionDef>();

	public List<ActionDef> OnDeactivate { get; set; } = new List<ActionDef>();
}
