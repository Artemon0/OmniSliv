using System;

namespace OmniDesk.Services.Messenger;

public sealed class PreHeader
{
	public byte[] Sign { get; set; } = Array.Empty<byte>();

	public byte[] Ikd { get; set; } = Array.Empty<byte>();

	public byte[] IkdSig { get; set; } = Array.Empty<byte>();

	public byte[] Ek { get; set; } = Array.Empty<byte>();

	public long Spk { get; set; }

	public long? Opk { get; set; }

	public long Pq { get; set; }

	public byte[] PqCt { get; set; } = Array.Empty<byte>();
}
