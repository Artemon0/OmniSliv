using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Org.BouncyCastle.Crypto;
using Org.BouncyCastle.Crypto.Generators;
using Org.BouncyCastle.Crypto.Kems;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;
using Org.BouncyCastle.Security;

namespace OmniDesk.Services.Messenger;

public static class MsgCrypto
{
	public sealed record KeyPair(byte[] Priv, byte[] Pub);

	private static readonly SecureRandom Rnd = new SecureRandom();

	private const string B32 = "abcdefghijklmnopqrstuvwxyz234567";

	public static KeyPair NewDh()
	{
		X25519PrivateKeyParameters k = new X25519PrivateKeyParameters(Rnd);
		return new KeyPair(k.GetEncoded(), k.GeneratePublicKey().GetEncoded());
	}

	public static byte[] Dh(byte[] priv, byte[] pub)
	{
		if (pub.Length != 32)
		{
			throw new CryptographicException("Неверный ключ X25519");
		}
		byte[] s = new byte[32];
		new X25519PrivateKeyParameters(priv).GenerateSecret(new X25519PublicKeyParameters(pub), s, 0);
		if (s.All((byte b) => b == 0))
		{
			throw new CryptographicException("Слабый ключ X25519");
		}
		return s;
	}

	public static KeyPair NewSign()
	{
		Ed25519PrivateKeyParameters k = new Ed25519PrivateKeyParameters(Rnd);
		return new KeyPair(k.GetEncoded(), k.GeneratePublicKey().GetEncoded());
	}

	public static byte[] Sign(byte[] priv, byte[] msg)
	{
		Ed25519Signer s = new Ed25519Signer();
		s.Init(forSigning: true, new Ed25519PrivateKeyParameters(priv));
		s.BlockUpdate(msg, 0, msg.Length);
		return s.GenerateSignature();
	}

	public static bool Verify(byte[] pub, byte[] msg, byte[] sig)
	{
		try
		{
			Ed25519Signer v = new Ed25519Signer();
			v.Init(forSigning: false, new Ed25519PublicKeyParameters(pub));
			v.BlockUpdate(msg, 0, msg.Length);
			return v.VerifySignature(sig);
		}
		catch
		{
			return false;
		}
	}

	public static KeyPair NewKem()
	{
		MLKemKeyPairGenerator g = new MLKemKeyPairGenerator();
		g.Init(new MLKemKeyGenerationParameters(Rnd, MLKemParameters.ml_kem_768));
		AsymmetricCipherKeyPair kp = g.GenerateKeyPair();
		return new KeyPair(((MLKemPrivateKeyParameters)kp.Private).GetEncoded(), ((MLKemPublicKeyParameters)kp.Public).GetEncoded());
	}

	public static (byte[] Ct, byte[] Ss) Encaps(byte[] pub)
	{
		MLKemEncapsulator e = new MLKemEncapsulator(MLKemParameters.ml_kem_768);
		e.Init(new ParametersWithRandom(MLKemPublicKeyParameters.FromEncoding(MLKemParameters.ml_kem_768, pub), Rnd));
		byte[] ct = new byte[e.EncapsulationLength];
		byte[] ss = new byte[e.SecretLength];
		e.Encapsulate(ct, 0, ct.Length, ss, 0, ss.Length);
		return (Ct: ct, Ss: ss);
	}

	public static byte[] Decaps(byte[] priv, byte[] ct)
	{
		MLKemDecapsulator d = new MLKemDecapsulator(MLKemParameters.ml_kem_768);
		d.Init(MLKemPrivateKeyParameters.FromEncoding(MLKemParameters.ml_kem_768, priv));
		byte[] ss = new byte[d.SecretLength];
		d.Decapsulate(ct, 0, ct.Length, ss, 0, ss.Length);
		return ss;
	}

	public static byte[] Argon2(string password, byte[] salt, int memKb = 65536, int iters = 3)
	{
		Argon2BytesGenerator g = new Argon2BytesGenerator();
		g.Init(new Argon2Parameters.Builder(Argon2Parameters.Argon2id).WithSalt(salt).WithIterations(iters).WithMemoryAsKB(memKb)
			.WithParallelism(4)
			.Build());
		byte[] o = new byte[32];
		g.GenerateBytes(password.ToCharArray(), o);
		return o;
	}

	public static byte[] Hkdf(byte[] ikm, byte[] salt, string info, int len)
	{
		return HKDF.DeriveKey(HashAlgorithmName.SHA256, ikm, len, salt, Encoding.UTF8.GetBytes(info));
	}

	public static byte[] Hmac(byte[] key, byte[] data)
	{
		return HMACSHA256.HashData(key, data);
	}

	public static byte[] Random(int n)
	{
		return RandomNumberGenerator.GetBytes(n);
	}

	public static byte[] Seal(byte[] key, byte[] plain, byte[]? ad = null)
	{
		byte[] nonce = RandomNumberGenerator.GetBytes(12);
		byte[] outp = new byte[12 + plain.Length + 16];
		nonce.CopyTo(outp, 0);
		using AesGcm g = new AesGcm(key, 16);
		g.Encrypt(nonce, plain, outp.AsSpan(12, plain.Length), outp.AsSpan(12 + plain.Length, 16), ad);
		return outp;
	}

	public static byte[] Open(byte[] key, byte[] sealedData, byte[]? ad = null)
	{
		if (sealedData.Length < 28)
		{
			throw new CryptographicException("Повреждённые данные");
		}
		byte[] plain = new byte[sealedData.Length - 28];
		using AesGcm g = new AesGcm(key, 16);
		g.Decrypt(sealedData.AsSpan(0, 12), sealedData.AsSpan(12, plain.Length), sealedData.AsSpan(sealedData.Length - 16), plain, ad);
		return plain;
	}

	public static byte[] SealWith(byte[] secret, string info, byte[] plain, byte[] ad)
	{
		byte[] kn = Hkdf(secret, new byte[32], info, 44);
		byte[] outp = new byte[plain.Length + 16];
		using AesGcm g = new AesGcm(kn.AsSpan(0, 32), 16);
		g.Encrypt(kn.AsSpan(32, 12), plain, outp.AsSpan(0, plain.Length), outp.AsSpan(plain.Length), ad);
		CryptographicOperations.ZeroMemory(kn);
		return outp;
	}

	public static byte[] OpenWith(byte[] secret, string info, byte[] ct, byte[] ad)
	{
		if (ct.Length < 16)
		{
			throw new CryptographicException("Повреждённые данные");
		}
		byte[] kn = Hkdf(secret, new byte[32], info, 44);
		byte[] plain = new byte[ct.Length - 16];
		using AesGcm g = new AesGcm(kn.AsSpan(0, 32), 16);
		try
		{
			g.Decrypt(kn.AsSpan(32, 12), ct.AsSpan(0, plain.Length), ct.AsSpan(plain.Length), plain, ad);
		}
		finally
		{
			CryptographicOperations.ZeroMemory(kn);
		}
		return plain;
	}

	public static byte[] Pad(byte[] data)
	{
		int need = data.Length + 1;
		int size = 256;
		while (size < need && size < 65536)
		{
			size *= 2;
		}
		if (size < need)
		{
			size = (need + 65535) / 65536 * 65536;
		}
		byte[] outp = new byte[size];
		data.CopyTo(outp, 0);
		outp[data.Length] = 128;
		return outp;
	}

	public static byte[] Unpad(byte[] data)
	{
		int i = data.Length - 1;
		while (i >= 0 && data[i] == 0)
		{
			i--;
		}
		if (i < 0 || data[i] != 128)
		{
			throw new CryptographicException("Неверное выравнивание");
		}
		return data[..i];
	}

	public static string IdOf(byte[] signPub)
	{
		ReadOnlySpan<byte> readOnlySpan = "OmniMsg-id"u8;
		int num = 0;
		byte[] array = new byte[readOnlySpan.Length + signPub.Length];
		readOnlySpan.CopyTo(new Span<byte>(array).Slice(num, readOnlySpan.Length));
		num += readOnlySpan.Length;
		ReadOnlySpan<byte> readOnlySpan2 = new ReadOnlySpan<byte>(signPub);
		readOnlySpan2.CopyTo(new Span<byte>(array).Slice(num, readOnlySpan2.Length));
		num += readOnlySpan2.Length;
		byte[] h = SHA256.HashData(new ReadOnlySpan<byte>(array));
		StringBuilder sb = new StringBuilder();
		int buf = 0;
		int bits = 0;
		Span<byte> span = h.AsSpan(0, 20);
		for (int i = 0; i < span.Length; i++)
		{
			byte x = span[i];
			buf = (buf << 8) | x;
			for (bits += 8; bits >= 5; bits -= 5)
			{
				sb.Append("abcdefghijklmnopqrstuvwxyz234567"[(buf >> bits - 5) & 0x1F]);
			}
		}
		return sb.ToString();
	}

	public static string? NormalizeId(string? code)
	{
		if (string.IsNullOrWhiteSpace(code))
		{
			return null;
		}
		string s = code.Trim().ToLowerInvariant();
		if (s.StartsWith("omni:"))
		{
			string text = s;
			s = text.Substring(5, text.Length - 5);
		}
		s = new string(s.Where((char c) =>
		{
			bool flag = ((c == '\t' || c == ' ' || c == '-') ? true : false);
			return !flag;
		}).ToArray());
		if (s.Length != 32 || !s.All((char c) => "abcdefghijklmnopqrstuvwxyz234567".Contains(c)))
		{
			return null;
		}
		return s;
	}

	public static string PrettyId(string id)
	{
		return string.Join("-", from i in Enumerable.Range(0, id.Length / 4)
			select id.Substring(i * 4, 4));
	}

	public static string SafetyNumber(byte[] signA, byte[] signB)
	{
		byte[] y;
		byte[] x;
		byte[] array;
		if (CompareBytes(signA, signB) > 0)
		{
			array = signA;
			y = array;
			x = signB;
		}
		else
		{
			array = signB;
			y = array;
			x = signA;
		}
		ReadOnlySpan<byte> readOnlySpan = "OmniMsg-safety"u8;
		array = x;
		byte[] array2 = y;
		int num = 0;
		byte[] array3 = new byte[readOnlySpan.Length + array.Length + array2.Length];
		readOnlySpan.CopyTo(new Span<byte>(array3).Slice(num, readOnlySpan.Length));
		num += readOnlySpan.Length;
		ReadOnlySpan<byte> readOnlySpan2 = new ReadOnlySpan<byte>(array);
		readOnlySpan2.CopyTo(new Span<byte>(array3).Slice(num, readOnlySpan2.Length));
		num += readOnlySpan2.Length;
		ReadOnlySpan<byte> readOnlySpan3 = new ReadOnlySpan<byte>(array2);
		readOnlySpan3.CopyTo(new Span<byte>(array3).Slice(num, readOnlySpan3.Length));
		num += readOnlySpan3.Length;
		byte[] h = SHA512.HashData(new ReadOnlySpan<byte>(array3));
		StringBuilder sb = new StringBuilder();
		for (int i = 0; i < 12; i++)
		{
			long v = (long)(((ulong)h[i * 5] << 32) | ((ulong)h[i * 5 + 1] << 24) | ((ulong)h[i * 5 + 2] << 16) | ((ulong)h[i * 5 + 3] << 8) | h[i * 5 + 4]) % 100000L;
			if (i > 0)
			{
				sb.Append(' ');
			}
			sb.Append(v.ToString("D5"));
		}
		return sb.ToString();
	}

	private static int CompareBytes(byte[] a, byte[] b)
	{
		for (int i = 0; i < Math.Min(a.Length, b.Length); i++)
		{
			if (a[i] != b[i])
			{
				return a[i].CompareTo(b[i]);
			}
		}
		return a.Length.CompareTo(b.Length);
	}

	public static string B64(byte[] b)
	{
		return Convert.ToBase64String(b);
	}

	public static byte[] UnB64(string? s)
	{
		if (!string.IsNullOrEmpty(s))
		{
			return Convert.FromBase64String(s);
		}
		return Array.Empty<byte>();
	}
}
