using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class BackupService
{
	public sealed record RestoreResult(bool Ok, object Info);

	private readonly AppPaths _paths;

	private readonly SecretStore _secrets;


	private static readonly byte[] Magic = Encoding.ASCII.GetBytes("OMNIBK");

	private const byte FormatVersion = 1;

	private const int SaltLen = 16;

	private const int NonceLen = 12;

	private const int TagLen = 16;

	private const int Iterations = 210000;

	private static readonly HashSet<string> SkipDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		"logs", "cache", "tmp", "temp", "models", "tools", "recordings", ".restore-pending", "Code Cache", "GPUCache",
		"GPUPersistentCache", "GrShaderCache", "ShaderCache", "DawnGraphiteCache", "DawnWebGPUCache", "Local Storage", "Session Storage", "IndexedDB", "Service Worker", "WebStorage",
		"Network", "blob_storage", "shared_proto_db", "Shared Dictionary", "SharedStorage", "VideoDecodeStats", "Extension State", "Crashpad", "Partitions", "Trust Tokens",
		"databases", "File System", "Dictionaries", "component_crx_cache", "Storage"
	};

	private static readonly HashSet<string> SkipFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		"secrets.bin", "Local State", "Preferences", "DevToolsActivePort", "lockfile", "DIPS", "DIPS-wal", "DIPS-journal", "Cookies", "Cookies-journal",
		"Network Persistent State", "TransportSecurity", "Trust Tokens", "Trust Tokens-journal", "declarative_performance_observer.db", "declarative_performance_observer.db-journal", "SharedStorage", "SharedStorage-wal"
	};

	private const string RestoreDir = ".restore-pending";

	private static bool Skip(string rel)
	{
		string top = (rel.Contains('/') ? rel.Substring(0, rel.IndexOf('/')) : rel);
		if (SkipDirs.Contains(top))
		{
			return true;
		}
		if (!rel.Contains('/'))
		{
			return SkipFiles.Contains(rel);
		}
		return false;
	}

	public BackupService(AppPaths paths, SecretStore secrets)
	{
		_paths = paths;
		_secrets = secrets;
	}

	public byte[] Create(string password)
	{
		if (string.IsNullOrWhiteSpace(password) || password.Length < 4)
		{
			throw new ApiException("Пароль для бекапа — минимум 4 символа");
		}
		byte[] plain;
		using (MemoryStream mem = new MemoryStream())
		{
			using (ZipArchive zip = new ZipArchive(mem, ZipArchiveMode.Create, leaveOpen: true))
			{
				string root = _paths.Data;
				long files = 0L;
				foreach (string file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
				{
					string rel = Path.GetRelativePath(root, file).Replace('\\', '/');
					if (Skip(rel))
					{
						continue;
					}
					try
					{
						using FileStream fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
						ZipArchiveEntry entry = zip.CreateEntry("data/" + rel, CompressionLevel.Optimal);
						using Stream es = entry.Open();
						fs.CopyTo(es);
						files++;
					}
					catch (IOException)
					{
					}
				}
				JsonObject secrets = new JsonObject();
				foreach (string k in _secrets.Keys())
				{
					secrets[k] = _secrets.Get(k);
				}
				JsonObject manifest = new JsonObject
				{
					["app"] = "OmniDesk",
					["format"] = (byte)1,
					["appVersion"] = LicenseService.AppVersion,
					["created"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
					["device"] = Environment.MachineName,
					["files"] = files,
					["secrets"] = secrets
				};
				ZipArchiveEntry me = zip.CreateEntry("manifest.json", CompressionLevel.Optimal);
				using Stream ms = me.Open();
				ms.Write(JsonSerializer.SerializeToUtf8Bytes(manifest));
			}
			plain = mem.ToArray();
		}
		return Encrypt(plain, password);
	}

	public object Peek(byte[] file, string password)
	{
		byte[] plain = Decrypt(file, password);
		JsonObject manifest = ReadManifest(plain);
		return Summary(manifest);
	}

	public RestoreResult Restore(byte[] file, string password)
	{
		byte[] plain = Decrypt(file, password);
		JsonObject manifest = ReadManifest(plain);
		using MemoryStream mem = new MemoryStream(plain);
		using ZipArchive zip = new ZipArchive(mem, ZipArchiveMode.Read);
		string stage = Path.Combine(_paths.Data, ".restore-pending");
		if (Directory.Exists(stage))
		{
			Directory.Delete(stage, recursive: true);
		}
		string fullStage = Path.GetFullPath(stage) + Path.DirectorySeparatorChar;
		foreach (ZipArchiveEntry entry in zip.Entries)
		{
			if (!entry.FullName.StartsWith("data/", StringComparison.Ordinal) || entry.FullName.EndsWith('/') || (entry.Length == 0L && entry.Name == ""))
			{
				continue;
			}
			string fullName = entry.FullName;
			int length = "data/".Length;
			string rel = fullName.Substring(length, fullName.Length - length);
			if (!string.IsNullOrEmpty(rel) && !Skip(rel))
			{
				string dest = Path.GetFullPath(Path.Combine(stage, rel));
				if (dest.StartsWith(fullStage, StringComparison.OrdinalIgnoreCase))
				{
					Directory.CreateDirectory(Path.GetDirectoryName(dest));
					entry.ExtractToFile(dest, overwrite: true);
				}
			}
		}
		File.WriteAllText(Path.Combine(stage, ".ready"), DateTimeOffset.UtcNow.ToString("O"));
		if (manifest["secrets"] is JsonObject secrets)
		{
			foreach (KeyValuePair<string, JsonNode> kv in secrets)
			{
				if (!kv.Key.StartsWith("license.", StringComparison.Ordinal))
				{
					_secrets.Set(kv.Key, kv.Value?.GetValue<string>());
				}
			}
		}
		return new RestoreResult(Ok: true, Summary(manifest));
	}

	public static void ApplyPending(AppPaths paths)
	{
		string stage = Path.Combine(paths.Data, ".restore-pending");
		if (!File.Exists(Path.Combine(stage, ".ready")))
		{
			return;
		}
		int moved = 0;
		int left = 0;
		foreach (string file in Directory.EnumerateFiles(stage, "*", SearchOption.AllDirectories).ToList())
		{
			string rel = Path.GetRelativePath(stage, file);
			if (!(rel == ".ready"))
			{
				string dest = Path.Combine(paths.Data, rel);
				try
				{
					Directory.CreateDirectory(Path.GetDirectoryName(dest));
					File.Move(file, dest, overwrite: true);
					moved++;
				}
				catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) ? true : false)
				{
					left++;
					Log.Info($"Восстановление из бекапа: {rel} занят — повторю при следующем запуске ({ex.Message})");
				}
			}
		}
		if (left == 0)
		{
			try
			{
				Directory.Delete(stage, recursive: true);
			}
			catch
			{
			}
		}
		Log.Info($"Восстановление из бекапа: перенесено файлов {moved}" + ((left > 0) ? $", отложено {left}" : ""));
	}

	private static object Summary(JsonObject m)
	{
		return new
		{
			app = m["app"]?.GetValue<string>(),
			appVersion = m["appVersion"]?.GetValue<string>(),
			created = m["created"]?.GetValue<long>(),
			device = m["device"]?.GetValue<string>(),
			files = (m["files"]?.GetValue<long>() ?? 0),
			hasKey = (m["secrets"] is JsonObject s && s.ContainsKey("license.key"))
		};
	}

	private static JsonObject ReadManifest(byte[] plain)
	{
		using MemoryStream mem = new MemoryStream(plain);
		using ZipArchive zip = new ZipArchive(mem, ZipArchiveMode.Read);
		ZipArchiveEntry me = zip.GetEntry("manifest.json") ?? throw new ApiException("Файл не похож на бекап OmniDesk");
		using Stream s = me.Open();
		using MemoryStream ms = new MemoryStream();
		s.CopyTo(ms);
		return (JsonNode.Parse(ms.ToArray()) as JsonObject) ?? throw new ApiException("Повреждённый бекап");
	}

	private static byte[] Encrypt(byte[] plain, string password)
	{
		byte[] salt = RandomNumberGenerator.GetBytes(16);
		byte[] nonce = RandomNumberGenerator.GetBytes(12);
		byte[] key = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, 210000, HashAlgorithmName.SHA256, 32);
		byte[] cipher = new byte[plain.Length];
		byte[] tag = new byte[16];
		using (AesGcm aes = new AesGcm(key, 16))
		{
			aes.Encrypt(nonce, plain, cipher, tag);
		}
		using MemoryStream outp = new MemoryStream();
		outp.Write(Magic);
		outp.WriteByte(1);
		outp.WriteByte(0);
		outp.Write(salt);
		outp.Write(nonce);
		outp.Write(tag);
		outp.Write(cipher);
		return outp.ToArray();
	}

	private static byte[] Decrypt(byte[] file, string password)
	{
		if (string.IsNullOrEmpty(password))
		{
			throw new ApiException("Введите пароль от бекапа");
		}
		int head = Magic.Length + 2;
		if (file.Length < head + 16 + 12 + 16 || !((ReadOnlySpan<byte>)file.AsSpan(0, Magic.Length)).SequenceEqual((ReadOnlySpan<byte>)Magic))
		{
			throw new ApiException("Файл не похож на бекап OmniDesk");
		}
		int o = head;
		byte[] salt = file.AsSpan(o, 16).ToArray();
		o += 16;
		byte[] nonce = file.AsSpan(o, 12).ToArray();
		o += 12;
		byte[] tag = file.AsSpan(o, 16).ToArray();
		o += 16;
		byte[] cipher = file.AsSpan(o).ToArray();
		byte[] key = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, 210000, HashAlgorithmName.SHA256, 32);
		byte[] plain = new byte[cipher.Length];
		try
		{
			using AesGcm aes = new AesGcm(key, 16);
			aes.Decrypt(nonce, cipher, tag, plain);
			return plain;
		}
		catch (CryptographicException)
		{
			throw new ApiException("Неверный пароль или повреждённый файл бекапа");
		}
	}
}
