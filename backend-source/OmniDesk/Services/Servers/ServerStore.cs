using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using OmniDesk.Core;

namespace OmniDesk.Services.Servers;

public sealed class ServerStore
{
	public sealed record SaveBody(string? Id, string? Name, string? Host, int? Port, string? User, string? Auth, string? KeyPath, string? Group, string? Color, string? StartDir, string? Password, string? Passphrase, bool ClearPassword = false, bool ClearPassphrase = false);

	private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("OmniDesk.Servers.v1");

	private readonly string _dir;

	private readonly object _lock = new object();

	private List<ServerProfile> _profiles = new List<ServerProfile>();

	private Dictionary<string, string> _secrets = new Dictionary<string, string>();

	private Dictionary<string, Dictionary<string, string>> _hosts = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);

	private string ProfilesFile => Path.Combine(_dir, "profiles.json");

	private string SecretsFile => Path.Combine(_dir, "secrets.bin");

	private string HostsFile => Path.Combine(_dir, "known_hosts.json");

	private string TabsFile => Path.Combine(_dir, "tabs.json");

	public ServerStore(AppPaths paths)
	{
		_dir = paths.Sub("servers");
		try
		{
			if (File.Exists(ProfilesFile))
			{
				_profiles = JsonSerializer.Deserialize<List<ServerProfile>>(File.ReadAllText(ProfilesFile), Json.Options) ?? new List<ServerProfile>();
			}
		}
		catch (Exception ex)
		{
			Log.Error("Серверы: не прочитался profiles.json", ex);
		}
		try
		{
			if (File.Exists(SecretsFile))
			{
				_secrets = JsonSerializer.Deserialize<Dictionary<string, string>>(UserProtect.Unprotect(File.ReadAllBytes(SecretsFile), Entropy)) ?? new Dictionary<string, string>();
			}
		}
		catch (Exception ex2)
		{
			Log.Error("Серверы: secrets.bin не расшифровался (бекап с другого ПК?) — пароли нужно ввести заново", ex2);
		}
		try
		{
			if (File.Exists(HostsFile))
			{
				Dictionary<string, Dictionary<string, string>> h = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(File.ReadAllText(HostsFile));
				_hosts = ((h != null) ? new Dictionary<string, Dictionary<string, string>>(h, StringComparer.OrdinalIgnoreCase) : new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase));
			}
		}
		catch (Exception ex3)
		{
			Log.Error("Серверы: не прочитался known_hosts.json", ex3);
		}
	}

	public object PublicView(ServerProfile p)
	{
		return new
		{
			Id = p.Id,
			Name = p.Name,
			Host = p.Host,
			Port = p.Port,
			User = p.User,
			Auth = p.Auth,
			KeyPath = p.KeyPath,
			Group = p.Group,
			Color = p.Color,
			StartDir = p.StartDir,
			Created = p.Created,
			LastUsed = p.LastUsed,
			hasPassword = HasSecret("pw:" + p.Id),
			hasPassphrase = HasSecret("pp:" + p.Id)
		};
	}

	public List<object> List()
	{
		lock (_lock)
		{
			return _profiles.Select(PublicView).ToList();
		}
	}

	public ServerProfile Get(string id)
	{
		lock (_lock)
		{
			return Clone(_profiles.FirstOrDefault((ServerProfile x) => x.Id == id) ?? throw new ApiException("Подключение не найдено", 404));
		}
	}

	private static ServerProfile Clone(ServerProfile p)
	{
		return JsonSerializer.Deserialize<ServerProfile>(JsonSerializer.Serialize(p, Json.Options), Json.Options);
	}

	public object Save(SaveBody b)
	{
		string host = (b.Host ?? "").Trim();
		string user = (b.User ?? "").Trim();
		if (host.Contains('@') && string.IsNullOrEmpty(user))
		{
			user = host.Substring(0, host.IndexOf('@'));
			string text = host;
			int num = host.IndexOf('@') + 1;
			host = text.Substring(num, text.Length - num);
		}
		int? port = b.Port;
		int num2;
		if (port.HasValue)
		{
			int num = port.GetValueOrDefault();
			if (num > 0 && num < 65536)
			{
				num2 = b.Port.Value;
				goto IL_00cb;
			}
		}
		num2 = 22;
		goto IL_00cb;
		IL_00cb:
		int port2 = num2;
		if (host.Count((char c) => c == ':') == 1)
		{
			string text = host;
			int num = host.IndexOf(':') + 1;
			if (int.TryParse(text.Substring(num, text.Length - num), out var hp))
			{
				port2 = hp;
				host = host.Substring(0, host.IndexOf(':'));
			}
		}
		if (host.StartsWith('[') && host.EndsWith(']'))
		{
			string text = host;
			host = text.Substring(1, text.Length - 1 - 1);
		}
		if (string.IsNullOrWhiteSpace(host))
		{
			throw new ApiException("Укажите адрес сервера");
		}
		if (host.Any(char.IsWhiteSpace))
		{
			throw new ApiException("В адресе сервера не должно быть пробелов");
		}
		if (string.IsNullOrWhiteSpace(user))
		{
			throw new ApiException("Укажите пользователя");
		}
		string auth = ((b.Auth == "key") ? "key" : "password");
		if (auth == "key" && !string.IsNullOrWhiteSpace(b.KeyPath) && !File.Exists(b.KeyPath.Trim()))
		{
			throw new ApiException("Файл ключа не найден: " + b.KeyPath);
		}
		ServerProfile p;
		lock (_lock)
		{
			ServerProfile existing = (string.IsNullOrEmpty(b.Id) ? null : _profiles.FirstOrDefault((ServerProfile x) => x.Id == b.Id));
			p = existing ?? new ServerProfile
			{
				Id = Guid.NewGuid().ToString("N").Substring(0, 12),
				Created = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
			};
			p.Host = host;
			p.Port = port2;
			p.User = user;
			p.Auth = auth;
			p.KeyPath = (string.IsNullOrWhiteSpace(b.KeyPath) ? null : b.KeyPath.Trim());
			p.Group = (string.IsNullOrWhiteSpace(b.Group) ? null : b.Group.Trim());
			p.Color = (string.IsNullOrWhiteSpace(b.Color) ? null : b.Color.Trim());
			p.StartDir = (string.IsNullOrWhiteSpace(b.StartDir) ? null : b.StartDir.Trim());
			p.Name = (string.IsNullOrWhiteSpace(b.Name) ? (user + "@" + host) : b.Name.Trim());
			if (existing == null)
			{
				_profiles.Add(p);
			}
			SaveProfiles();
		}
		if (b.ClearPassword)
		{
			SetSecret("pw:" + p.Id, null);
		}
		else if (!string.IsNullOrEmpty(b.Password))
		{
			SetSecret("pw:" + p.Id, b.Password);
		}
		if (b.ClearPassphrase)
		{
			SetSecret("pp:" + p.Id, null);
		}
		else if (!string.IsNullOrEmpty(b.Passphrase))
		{
			SetSecret("pp:" + p.Id, b.Passphrase);
		}
		return PublicView(p);
	}

	public object Delete(string id)
	{
		lock (_lock)
		{
			_profiles.RemoveAll((ServerProfile x) => x.Id == id);
			SaveProfiles();
		}
		SetSecret("pw:" + id, null);
		SetSecret("pp:" + id, null);
		return new
		{
			ok = true
		};
	}

	public void Touch(string id)
	{
		lock (_lock)
		{
			ServerProfile p = _profiles.FirstOrDefault((ServerProfile x) => x.Id == id);
			if (p != null)
			{
				p.LastUsed = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
				SaveProfiles();
			}
		}
	}

	private void SaveProfiles()
	{
		WriteAtomic(ProfilesFile, JsonSerializer.Serialize(_profiles, Json.Pretty));
	}

	public string? Password(string id)
	{
		return GetSecret("pw:" + id);
	}

	public string? Passphrase(string id)
	{
		return GetSecret("pp:" + id);
	}

	public void SavePassword(string id, string? v)
	{
		SetSecret("pw:" + id, v);
	}

	public void SavePassphrase(string id, string? v)
	{
		SetSecret("pp:" + id, v);
	}

	private bool HasSecret(string key)
	{
		return !string.IsNullOrEmpty(GetSecret(key));
	}

	private string? GetSecret(string key)
	{
		lock (_lock)
		{
			string v;
			return _secrets.TryGetValue(key, out v) ? v : null;
		}
	}

	private void SetSecret(string key, string? value)
	{
		lock (_lock)
		{
			if (string.IsNullOrEmpty(value))
			{
				if (!_secrets.Remove(key))
				{
					return;
				}
			}
			else
			{
				_secrets[key] = value;
			}
			string tmp = SecretsFile + ".tmp";
			File.WriteAllBytes(tmp, UserProtect.Protect(JsonSerializer.SerializeToUtf8Bytes(_secrets), Entropy));
			File.Move(tmp, SecretsFile, overwrite: true);
		}
	}

	private static string HostKey(string host, int port)
	{
		if (port != 22)
		{
			return $"[{host}]:{port}";
		}
		return host;
	}

	public HostKeyInfo CheckHost(string host, int port, string type, string fingerprint, byte[] keyBlob)
	{
		string k = HostKey(host, port);
		lock (_lock)
		{
			if (_hosts.TryGetValue(k, out Dictionary<string, string> known) && known.TryGetValue(type, out var fp))
			{
				return new HostKeyInfo(host, port, type, fingerprint, (fp == fingerprint) ? "trusted" : "changed", (fp == fingerprint) ? null : fp);
			}
		}
		bool? openSsh = OpenSshKnownHosts.Check(host, port, type, keyBlob);
		if (openSsh == true)
		{
			Trust(host, port, type, fingerprint);
			return new HostKeyInfo(host, port, type, fingerprint, "trusted", null);
		}
		if (openSsh == false)
		{
			return new HostKeyInfo(host, port, type, fingerprint, "changed", "(из ~/.ssh/known_hosts)");
		}
		return new HostKeyInfo(host, port, type, fingerprint, "unknown", null);
	}

	public object Trust(string host, int port, string type, string fingerprint)
	{
		if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(type) || string.IsNullOrWhiteSpace(fingerprint))
		{
			throw new ApiException("Нет данных ключа");
		}
		lock (_lock)
		{
			string k = HostKey(host, port);
			if (!_hosts.TryGetValue(k, out Dictionary<string, string> known))
			{
				known = (_hosts[k] = new Dictionary<string, string>());
			}
			known[type] = fingerprint;
			WriteAtomic(HostsFile, JsonSerializer.Serialize(_hosts, Json.Pretty));
		}
		return new
		{
			ok = true
		};
	}

	public object ForgetHost(string host, int port)
	{
		lock (_lock)
		{
			if (_hosts.Remove(HostKey(host, port)))
			{
				WriteAtomic(HostsFile, JsonSerializer.Serialize(_hosts, Json.Pretty));
			}
		}
		return new
		{
			ok = true
		};
	}

	public object Hosts()
	{
		lock (_lock)
		{
			return _hosts.SelectMany((KeyValuePair<string, Dictionary<string, string>> h) => h.Value.Select((KeyValuePair<string, string> t) => new
			{
				host = h.Key,
				type = t.Key,
				fingerprint = t.Value
			})).ToList();
		}
	}

	public JsonNode Tabs()
	{
		try
		{
			if (File.Exists(TabsFile))
			{
				return JsonNode.Parse(File.ReadAllText(TabsFile)) ?? new JsonObject();
			}
		}
		catch (Exception ex)
		{
			Log.Error("Серверы: не прочитался tabs.json", ex);
		}
		return new JsonObject { ["tabs"] = new JsonArray() };
	}

	public object SaveTabs(JsonNode body)
	{
		if (!(body is JsonObject o) || !(o["tabs"] is JsonArray arr))
		{
			throw new ApiException("Ожидается { tabs: [...] }");
		}
		if (arr.Count > 64)
		{
			throw new ApiException("Слишком много вкладок");
		}
		lock (_lock)
		{
			WriteAtomic(TabsFile, o.ToJsonString(Json.Pretty));
		}
		return new
		{
			ok = true
		};
	}

	private static void WriteAtomic(string file, string text)
	{
		string tmp = file + ".tmp";
		File.WriteAllText(tmp, text);
		File.Move(tmp, file, overwrite: true);
	}
}
