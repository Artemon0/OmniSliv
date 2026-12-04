namespace OmniDesk.Services;

public sealed class KeyRemapRule
{
	public string Id { get; set; } = "";

	public string Key { get; set; } = "";

	public string Title { get; set; } = "";

	public bool Enabled { get; set; }

	public string Action { get; set; } = "calc";

	public string? CustomTarget { get; set; }
}
