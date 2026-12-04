namespace OmniDesk.Services;

public sealed class RemapCatalogItem
{
	public string Id { get; set; } = "";

	public string Key { get; set; } = "";

	public string Title { get; set; } = "";

	public string DefaultWindows { get; set; } = "";

	public string DefaultAction { get; set; } = "";

	public string Icon { get; set; } = "";

	public int VkCode { get; set; }
}
