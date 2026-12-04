using System.Collections.Generic;

namespace OmniDesk.Services.BrowserBackup;

public sealed class ManifestProfile
{
	public string Key { get; set; } = "";

	public string BrowserId { get; set; } = "";

	public string Browser { get; set; } = "";

	public string Family { get; set; } = "";

	public string ProfileDir { get; set; } = "";

	public string Name { get; set; } = "";

	public string Root { get; set; } = "";

	public string Folder { get; set; } = "";

	public bool Running { get; set; }

	public List<string> Categories { get; set; } = new List<string>();

	public bool LocalState { get; set; }

	public string? KeyFp { get; set; }

	public List<ManifestFile> Files { get; set; } = new List<ManifestFile>();

	public List<SkippedFile> Skipped { get; set; } = new List<SkippedFile>();

	public ProfileStats Stats { get; set; } = new ProfileStats();

	public List<string> Exports { get; set; } = new List<string>();

	public string? TabsNote { get; set; }

	public List<string> Notes { get; set; } = new List<string>();
}
