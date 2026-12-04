using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class GameBoosterImport
{
	public static string LegacyDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "game-booster");

	public List<string?> Unseal(IEnumerable<string?> values)
	{
		List<string> list = values.ToList();
		byte[] key = null;
		List<string> result = new List<string>(list.Count);
		foreach (string v in list)
		{
			if (string.IsNullOrEmpty(v))
			{
				result.Add(null);
				continue;
			}
			if (v.StartsWith("plain:"))
			{
				string text = v;
				result.Add(text.Substring(6, text.Length - 6));
				continue;
			}
			if (!v.StartsWith("enc:"))
			{
				result.Add(null);
				continue;
			}
			try
			{
				if (key == null)
				{
					key = MasterKey();
				}
				byte[] key2 = key;
				string text = v;
				result.Add(Decrypt(key2, Convert.FromBase64String(text.Substring(4, text.Length - 4))));
			}
			catch (Exception ex)
			{
				Log.Info("game-booster: значение не расшифровано: " + ex.Message);
				result.Add(null);
			}
		}
		if (key != null)
		{
			CryptographicOperations.ZeroMemory(key);
		}
		return result;
	}

	private static byte[] MasterKey()
	{
		string file = Path.Combine(LegacyDir, "Local State");
		if (!File.Exists(file))
		{
			throw new ApiException("Не найден Local State отдельного Game Booster", 404);
		}
		string b64 = JsonNode.Parse(File.ReadAllText(file))?["os_crypt"]?["encrypted_key"]?.GetValue<string>() ?? throw new ApiException("В Local State нет ключа шифрования", 404);
		byte[] blob = Convert.FromBase64String(b64);
		if (blob.Length < 6 || Encoding.ASCII.GetString(blob, 0, 5) != "DPAPI")
		{
			throw new ApiException("Неизвестный формат ключа");
		}
		return UserProtect.Unprotect(blob[5..]);
	}

	private static string Decrypt(byte[] key, byte[] data)
	{
		if (data.Length < 31 || Encoding.ASCII.GetString(data, 0, 3) != "v10")
		{
			throw new ApiException("Неизвестный формат шифра");
		}
		Span<byte> nonce = data.AsSpan(3, 12);
		Span<byte> body = data.AsSpan(15, data.Length - 15 - 16);
		Span<byte> tag = data.AsSpan(data.Length - 16);
		byte[] plain = new byte[body.Length];
		using AesGcm aes = new AesGcm(key, 16);
		aes.Decrypt(nonce, body, tag, plain);
		return Encoding.UTF8.GetString(plain);
	}
}
