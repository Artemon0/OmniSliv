using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace OmniDesk.Core;

public sealed class SecretStore
{
	private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("OmniDesk.Secrets.v1");

	private readonly string _file;

	private readonly object _lock = new object();

	private readonly Dictionary<string, string> _data = new Dictionary<string, string>();

	public SecretStore(AppPaths paths)
	{
		_file = Path.Combine(paths.Data, "secrets.bin");
		try
		{
			if (File.Exists(_file))
			{
				byte[] raw = UserProtect.Unprotect(File.ReadAllBytes(_file), Entropy);
				_data = JsonSerializer.Deserialize<Dictionary<string, string>>(raw) ?? new Dictionary<string, string>();
			}
		}
		catch (Exception ex)
		{
			Log.Error("Не удалось расшифровать secrets.bin", ex);
		}
	}

	public string? Get(string key)
	{
		lock (_lock)
		{
			string v;
			return _data.TryGetValue(key, out v) ? v : null;
		}
	}

	public bool Has(string key)
	{
		return !string.IsNullOrEmpty(Get(key));
	}

	public IReadOnlyList<string> Keys()
	{
		lock (_lock)
		{
			return _data.Keys.ToList();
		}
	}

	public void Set(string key, string? value)
	{
		lock (_lock)
		{
			if (string.IsNullOrEmpty(value))
			{
				_data.Remove(key);
			}
			else
			{
				_data[key] = value;
			}
			byte[] raw = JsonSerializer.SerializeToUtf8Bytes(_data);
			File.WriteAllBytes(_file, UserProtect.Protect(raw, Entropy));
		}
	}
}
