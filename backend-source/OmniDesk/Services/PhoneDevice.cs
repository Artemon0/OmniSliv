namespace OmniDesk.Services;

public sealed class PhoneDevice
{
	public string Id { get; set; } = "";

	public string Name { get; set; } = "";

	public string Model { get; set; } = "";

	public string KeyHash { get; set; } = "";

	public long Created { get; set; }

	public long LastSeen { get; set; }

	public string? LastIp { get; set; }

	public int Sent { get; set; }

	public int Received { get; set; }
}
