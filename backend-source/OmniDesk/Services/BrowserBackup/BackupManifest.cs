using System.Collections.Generic;

namespace OmniDesk.Services.BrowserBackup;

public sealed class BackupManifest
{
	public string Format { get; set; } = "omnidesk-browser-backup";

	public int Version { get; set; } = 1;

	public string Id { get; set; } = "";

	public long CreatedAt { get; set; }

	public string Kind { get; set; } = "full";

	public string? BaseId { get; set; }

	public List<string> Deps { get; set; } = new List<string>();

	public string Machine { get; set; } = "";

	public string User { get; set; } = "";

	public string Sid { get; set; } = "";

	public List<string> Categories { get; set; } = new List<string>();

	public List<ManifestProfile> Profiles { get; set; } = new List<ManifestProfile>();

	public List<CsvEntry> PasswordCsv { get; set; } = new List<CsvEntry>();

	public List<string> Warnings { get; set; } = new List<string>();

	public string? Note { get; set; }
}
