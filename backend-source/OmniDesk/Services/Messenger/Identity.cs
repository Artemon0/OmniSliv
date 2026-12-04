using System;

namespace OmniDesk.Services.Messenger;

public sealed class Identity
{
	public string Id { get; set; } = "";

	public byte[] SignPriv { get; set; } = Array.Empty<byte>();

	public byte[] SignPub { get; set; } = Array.Empty<byte>();

	public byte[] DhPriv { get; set; } = Array.Empty<byte>();

	public byte[] DhPub { get; set; } = Array.Empty<byte>();

	public byte[] DhSig { get; set; } = Array.Empty<byte>();

	public static Identity Create()
	{
		MsgCrypto.KeyPair s = MsgCrypto.NewSign();
		MsgCrypto.KeyPair d = MsgCrypto.NewDh();
		Identity identity = new Identity();
		identity.Id = MsgCrypto.IdOf(s.Pub);
		identity.SignPriv = s.Priv;
		identity.SignPub = s.Pub;
		identity.DhPriv = d.Priv;
		identity.DhPub = d.Pub;
		byte[] priv = s.Priv;
		ReadOnlySpan<byte> readOnlySpan = "OmniMsg-ikd"u8;
		byte[] pub = d.Pub;
		int num = 0;
		byte[] array = new byte[readOnlySpan.Length + pub.Length];
		readOnlySpan.CopyTo(new Span<byte>(array).Slice(num, readOnlySpan.Length));
		num += readOnlySpan.Length;
		ReadOnlySpan<byte> readOnlySpan2 = new ReadOnlySpan<byte>(pub);
		readOnlySpan2.CopyTo(new Span<byte>(array).Slice(num, readOnlySpan2.Length));
		num += readOnlySpan2.Length;
		identity.DhSig = MsgCrypto.Sign(priv, array);
		return identity;
	}

	public static bool CheckDh(byte[] signPub, byte[] dhPub, byte[] sig)
	{
		ReadOnlySpan<byte> readOnlySpan = "OmniMsg-ikd"u8;
		int num = 0;
		byte[] array = new byte[readOnlySpan.Length + dhPub.Length];
		readOnlySpan.CopyTo(new Span<byte>(array).Slice(num, readOnlySpan.Length));
		num += readOnlySpan.Length;
		ReadOnlySpan<byte> readOnlySpan2 = new ReadOnlySpan<byte>(dhPub);
		readOnlySpan2.CopyTo(new Span<byte>(array).Slice(num, readOnlySpan2.Length));
		num += readOnlySpan2.Length;
		return MsgCrypto.Verify(signPub, array, sig);
	}
}
