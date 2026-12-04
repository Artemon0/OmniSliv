using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace OmniDesk.Core;

public static class UserProtect
{
	private static readonly byte[] Magic = "OMNIU1"u8.ToArray();

	private static byte[]? _key;

	private static readonly object Gate = new object();

	private const string Attr1 = "application";

	private const string Attr1Value = "omnidesk";

	private const string Attr2 = "kind";

	private const string Attr2Value = "user-key";

	public static byte[] Protect(byte[] data, byte[]? entropy = null)
	{
		if (OperatingSystem.IsWindows())
		{
			return ProtectedData.Protect(data, entropy, DataProtectionScope.CurrentUser);
		}
		byte[] key = Key();
		byte[] nonce = RandomNumberGenerator.GetBytes(12);
		byte[] tag = new byte[16];
		byte[] ct = new byte[data.Length];
		using (AesGcm gcm = new AesGcm(key, 16))
		{
			gcm.Encrypt(nonce, data, ct, tag, entropy);
		}
		List<byte> list = new List<byte>();
		list.AddRange(Magic);
		list.AddRange(nonce);
		list.AddRange(tag);
		list.AddRange(ct);
		return list.ToArray();
	}

	public static byte[] Unprotect(byte[] blob, byte[]? entropy = null)
	{
		if (OperatingSystem.IsWindows())
		{
			return ProtectedData.Unprotect(blob, entropy, DataProtectionScope.CurrentUser);
		}
		if (blob.Length < Magic.Length + 28 || !((ReadOnlySpan<byte>)blob.AsSpan(0, Magic.Length)).SequenceEqual((ReadOnlySpan<byte>)Magic))
		{
			throw new CryptographicException("Данные зашифрованы на другой системе (не этим пользователем Linux)");
		}
		byte[] key = Key();
		Span<byte> nonce = blob.AsSpan(Magic.Length, 12);
		Span<byte> tag = blob.AsSpan(Magic.Length + 12, 16);
		Span<byte> ct = blob.AsSpan(Magic.Length + 28);
		byte[] pt = new byte[ct.Length];
		using AesGcm gcm = new AesGcm(key, 16);
		gcm.Decrypt(nonce, ct, tag, pt, entropy);
		return pt;
	}

	private static byte[] Key()
	{
		lock (Gate)
		{
			if (_key != null)
			{
				return _key;
			}
			string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OmniSliv-key");
			string file = Path.Combine(dir, "user.key");
			if (Os.Has("secret-tool"))
			{
				var (code, text) = Os.Run("secret-tool", new _003C_003Ez__ReadOnlyArray<string>(new string[5] { "lookup", "application", "omnidesk", "kind", "user-key" }), 8000);
				if (code == 0 && TryKey(text.Trim(), out byte[] k))
				{
					return _key = k;
				}
			}
			if (File.Exists(file) && TryKey(File.ReadAllText(file).Trim(), out byte[] fk))
			{
				_key = fk;
				Store(Convert.ToBase64String(fk), dir, file, keepFile: true);
				return _key;
			}
			byte[] nk = RandomNumberGenerator.GetBytes(32);
			Store(Convert.ToBase64String(nk), dir, file, keepFile: false);
			return _key = nk;
		}
	}

	private static bool TryKey(string b64, out byte[] key)
	{
		key = Array.Empty<byte>();
		try
		{
			key = Convert.FromBase64String(b64);
		}
		catch
		{
			return false;
		}
		return key.Length == 32;
	}

	private static void Store(string b64, string dir, string file, bool keepFile)
	{
		if (Os.Has("secret-tool"))
		{
			Os.Run("secret-tool", new _003C_003Ez__ReadOnlyArray<string>(new string[6] { "store", "--label=OmniDesk", "application", "omnidesk", "kind", "user-key" }), 8000, b64);
		}
		if (!keepFile)
		{
			Directory.CreateDirectory(dir);
			if (!OperatingSystem.IsWindows())
			{
				File.SetUnixFileMode(dir, UnixFileMode.UserExecute | UnixFileMode.UserWrite | UnixFileMode.UserRead);
			}
			File.WriteAllText(file, b64, Encoding.ASCII);
			if (!OperatingSystem.IsWindows())
			{
				File.SetUnixFileMode(file, UnixFileMode.UserWrite | UnixFileMode.UserRead);
			}
		}
	}
}
