using System;
using System.Security.Cryptography;

namespace OmniDesk.Services.Messenger;

public static class SealedSender
{
	public static byte[] Seal(byte[] recipientIkd, byte[] inner)
	{
		MsgCrypto.KeyPair e = MsgCrypto.NewDh();
		byte[] ikm = MsgCrypto.Dh(e.Priv, recipientIkd);
		byte[] pub = e.Pub;
		byte[] array = recipientIkd;
		int num = 0;
		byte[] array2 = new byte[pub.Length + array.Length];
		ReadOnlySpan<byte> readOnlySpan = new ReadOnlySpan<byte>(pub);
		readOnlySpan.CopyTo(new Span<byte>(array2).Slice(num, readOnlySpan.Length));
		num += readOnlySpan.Length;
		ReadOnlySpan<byte> readOnlySpan2 = new ReadOnlySpan<byte>(array);
		readOnlySpan2.CopyTo(new Span<byte>(array2).Slice(num, readOnlySpan2.Length));
		num += readOnlySpan2.Length;
		byte[] key = MsgCrypto.Hkdf(ikm, array2, "OmniMsg-Seal-v1", 32);
		byte[] ct = MsgCrypto.Seal(key, inner);
		CryptographicOperations.ZeroMemory(key);
		byte b = 1;
		array2 = e.Pub;
		array = ct;
		num = 0;
		pub = new byte[1 + (array2.Length + array.Length)];
		pub[num] = b;
		num++;
		readOnlySpan2 = new ReadOnlySpan<byte>(array2);
		readOnlySpan2.CopyTo(new Span<byte>(pub).Slice(num, readOnlySpan2.Length));
		num += readOnlySpan2.Length;
		readOnlySpan = new ReadOnlySpan<byte>(array);
		readOnlySpan.CopyTo(new Span<byte>(pub).Slice(num, readOnlySpan.Length));
		num += readOnlySpan.Length;
		return pub;
	}

	public static byte[] Open(Identity me, byte[] env)
	{
		if (env.Length < 61 || env[0] != 1)
		{
			throw new CryptographicException("Неизвестный формат конверта");
		}
		byte[] epub = env[1..33];
		byte[] ikm = MsgCrypto.Dh(me.DhPriv, epub);
		byte[] array = epub;
		byte[] dhPub = me.DhPub;
		int num = 0;
		byte[] array2 = new byte[array.Length + dhPub.Length];
		ReadOnlySpan<byte> readOnlySpan = new ReadOnlySpan<byte>(array);
		readOnlySpan.CopyTo(new Span<byte>(array2).Slice(num, readOnlySpan.Length));
		num += readOnlySpan.Length;
		ReadOnlySpan<byte> readOnlySpan2 = new ReadOnlySpan<byte>(dhPub);
		readOnlySpan2.CopyTo(new Span<byte>(array2).Slice(num, readOnlySpan2.Length));
		num += readOnlySpan2.Length;
		byte[] key = MsgCrypto.Hkdf(ikm, array2, "OmniMsg-Seal-v1", 32);
		try
		{
			return MsgCrypto.Open(key, env[33..]);
		}
		finally
		{
			CryptographicOperations.ZeroMemory(key);
		}
	}
}
