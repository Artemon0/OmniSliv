namespace OmniDesk.Services.Servers;

public sealed class ServerProfile
{
	public string Id { get; set; } = "";

	public string Name { get; set; } = "";

	public string Host { get; set; } = "";

	public int Port { get; set; } = 22;

	public string User { get; set; } = "root";

	public string Auth { get; set; } = "password";

	public string? KeyPath { get; set; }

	public string? Group { get; set; }

	public string? Color { get; set; }

	public string? StartDir { get; set; }

	public long Created { get; set; }

	public long? LastUsed { get; set; }
}
