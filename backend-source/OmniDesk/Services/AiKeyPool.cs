using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class AiKeyPool
{
	public sealed record KeyEntry(string Id, string Key, string? Label, bool Enabled = true)
	{
		public string Name => Label ?? Mask(Key);
	}

	private sealed class Stats
	{
		public long Requests { get; set; }

		public long Successes { get; set; }

		public long Failures { get; set; }

		public long LastUsedAt { get; set; }

		public string? LastError { get; set; }

		public long LastErrorAt { get; set; }

		public long CooldownUntil { get; set; }

		public string? CooldownReason { get; set; }
	}

	public static readonly KeyEntry NoKey = new KeyEntry("", "", "без ключа");

	private readonly SecretStore _secrets;

	private readonly SettingsService _settings;

	private readonly string _statsFile;

	private readonly object _lock = new object();

	private readonly Dictionary<string, Stats> _stats;

	private readonly Dictionary<string, int> _rr = new Dictionary<string, int>();

	private readonly Dictionary<string, long> _modelPause = new Dictionary<string, long>();

	public static readonly string[] Strategies = new string[3] { "failover", "roundrobin", "leastused" };

	private static long Now => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

	public string Strategy
	{
		get
		{
			string s = _settings.Str("ai.rotation.strategy", "failover");
			if (!Strategies.Contains(s))
			{
				return "failover";
			}
			return s;
		}
	}

	public AiKeyPool(SecretStore secrets, SettingsService settings, AppPaths paths)
	{
		_secrets = secrets;
		_settings = settings;
		_statsFile = Path.Combine(paths.Data, "ai-keys.json");
		try
		{
			_stats = (File.Exists(_statsFile) ? (JsonSerializer.Deserialize<Dictionary<string, Stats>>(File.ReadAllText(_statsFile), Json.Options) ?? new Dictionary<string, Stats>()) : new Dictionary<string, Stats>());
		}
		catch
		{
			_stats = new Dictionary<string, Stats>();
		}
	}

	public static string Mask(string key)
	{
		if (key.Length > 10)
		{
			string text = key.Substring(0, 4);
			int length = key.Length;
			int num = length - 4;
			return text + "…" + key.Substring(num, length - num);
		}
		return "••••";
	}

	private static string Secret(string provider)
	{
		return "ai." + provider + ".keys";
	}

	public List<KeyEntry> Load(string provider)
	{
		lock (_lock)
		{
			List<KeyEntry> keys = new List<KeyEntry>();
			string raw = _secrets.Get(Secret(provider));
			if (!string.IsNullOrEmpty(raw))
			{
				try
				{
					keys = JsonSerializer.Deserialize<List<KeyEntry>>(raw, Json.Options) ?? new List<KeyEntry>();
				}
				catch
				{
					keys = new List<KeyEntry>();
				}
			}
			string legacy = _secrets.Get("ai." + provider);
			if (!string.IsNullOrWhiteSpace(legacy))
			{
				if (!keys.Any((KeyEntry k) => k.Key == legacy))
				{
					keys.Insert(0, new KeyEntry(NewId(), legacy.Trim(), null));
				}
				SaveLocked(provider, keys);
				_secrets.Set("ai." + provider, null);
			}
			return keys;
		}
	}

	private void SaveLocked(string provider, List<KeyEntry> keys)
	{
		_secrets.Set(Secret(provider), (keys.Count == 0) ? null : JsonSerializer.Serialize(keys, Json.Options));
	}

	private void Save(string provider, List<KeyEntry> keys)
	{
		lock (_lock)
		{
			SaveLocked(provider, keys);
		}
	}

	private static string NewId()
	{
		return Convert.ToHexString(RandomNumberGenerator.GetBytes(6)).ToLowerInvariant();
	}

	public bool Has(string provider)
	{
		return Load(provider).Any((KeyEntry k) => k.Enabled);
	}

	public KeyEntry? Find(string provider, string id)
	{
		return Load(provider).FirstOrDefault((KeyEntry k) => k.Id == id);
	}

	public JsonObject Public(string provider, KeyEntry k)
	{
		Stats s;
		lock (_lock)
		{
			s = _stats.GetValueOrDefault(StatId(provider, k.Id)) ?? new Stats();
		}
		bool cooling = s.CooldownUntil > Now;
		return new JsonObject
		{
			["id"] = k.Id,
			["label"] = k.Label,
			["masked"] = Mask(k.Key),
			["enabled"] = k.Enabled,
			["requests"] = s.Requests,
			["successes"] = s.Successes,
			["failures"] = s.Failures,
			["lastUsedAt"] = ((s.LastUsedAt == 0L) ? null : ((JsonNode)s.LastUsedAt)),
			["lastError"] = s.LastError,
			["lastErrorAt"] = ((s.LastErrorAt == 0L) ? null : ((JsonNode)s.LastErrorAt)),
			["cooldownUntil"] = (cooling ? ((JsonNode)s.CooldownUntil) : null),
			["cooldownReason"] = (cooling ? s.CooldownReason : null)
		};
	}

	public List<JsonObject> List(string provider)
	{
		return (from k in Load(provider)
			select Public(provider, k)).ToList();
	}

	public List<KeyEntry> Add(string provider, AiKeysBody body, Func<string, bool>? validate = null, string? hint = null)
	{
		List<string> parts = (from s in (body.Keys ?? "").Split(new char[6] { ' ', '\n', '\r', '\t', ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
			select s.Trim(new char[2] { '"', '\'' }) into s
			where s.Length > 0
			select s).Distinct().ToList();
		if (parts.Count == 0)
		{
			throw new ApiException("Вставьте хотя бы один ключ");
		}
		if (validate != null)
		{
			List<string> bad = parts.Where((string arg) => !validate(arg)).ToList();
			if (bad.Count > 0)
			{
				throw new ApiException(("Не похоже на ключ: " + string.Join(", ", bad.Select(Mask)) + ". " + hint).Trim());
			}
		}
		string label = (string.IsNullOrWhiteSpace(body.Label) ? null : body.Label.Trim());
		lock (_lock)
		{
			List<KeyEntry> keys = Load(provider);
			List<KeyEntry> added = new List<KeyEntry>();
			foreach (string p in parts)
			{
				if (!keys.Any((KeyEntry k) => k.Key == p))
				{
					KeyEntry e = new KeyEntry(NewId(), p, (parts.Count == 1) ? label : null);
					keys.Add(e);
					added.Add(e);
				}
			}
			SaveLocked(provider, keys);
			return added;
		}
	}

	public void Patch(string provider, string id, AiKeyPatchBody body)
	{
		lock (_lock)
		{
			List<KeyEntry> keys = Load(provider);
			int i = keys.FindIndex((KeyEntry keyEntry) => keyEntry.Id == id);
			if (i < 0)
			{
				throw new ApiException("Ключ не найден", 404);
			}
			KeyEntry k = keys[i];
			if (body.Label != null)
			{
				k = k with
				{
					Label = (string.IsNullOrWhiteSpace(body.Label) ? null : body.Label.Trim())
				};
			}
			bool? enabled = body.Enabled;
			if (enabled.HasValue)
			{
				bool en = enabled == true;
				k = k with
				{
					Enabled = en
				};
				if (en)
				{
					Reset(provider, id);
				}
			}
			keys[i] = k;
			SaveLocked(provider, keys);
		}
	}

	public void Remove(string provider, string id)
	{
		lock (_lock)
		{
			List<KeyEntry> keys = Load(provider);
			keys.RemoveAll((KeyEntry k) => k.Id == id);
			SaveLocked(provider, keys);
			_stats.Remove(StatId(provider, id));
			SaveStatsLocked();
		}
	}

	public void Reorder(string provider, List<string> ids)
	{
		lock (_lock)
		{
			List<KeyEntry> keys = Load(provider);
			List<KeyEntry> ordered = keys.OrderBy((KeyEntry k) =>
			{
				int num = ids.IndexOf(k.Id);
				return (num >= 0) ? num : int.MaxValue;
			}).ToList();
			SaveLocked(provider, ordered);
		}
	}

	public void Reset(string provider, string id)
	{
		lock (_lock)
		{
			foreach (string mk in _modelPause.Keys.Where((string x) => x.StartsWith(StatId(provider, id) + "/")).ToList())
			{
				_modelPause.Remove(mk);
			}
			if (_stats.TryGetValue(StatId(provider, id), out Stats s))
			{
				s.CooldownUntil = 0L;
				s.CooldownReason = null;
				s.LastError = null;
				SaveStatsLocked();
			}
		}
	}

	public bool IsCooling(string provider, string id)
	{
		lock (_lock)
		{
			Stats s;
			return _stats.TryGetValue(StatId(provider, id), out s) && s.CooldownUntil > Now;
		}
	}

	public List<KeyEntry> Candidates(string provider, string? model = null, bool includeCooling = false)
	{
		List<KeyEntry> all = (from k in Load(provider)
			where k.Enabled
			select k).ToList();
		if (all.Count == 0)
		{
			return new List<KeyEntry>();
		}
		long now = Now;
		Dictionary<string, Stats> snap;
		Dictionary<string, long> until;
		lock (_lock)
		{
			snap = all.ToDictionary((KeyEntry k) => k.Id, (KeyEntry k) => _stats.GetValueOrDefault(StatId(provider, k.Id)) ?? new Stats());
			until = all.ToDictionary((KeyEntry k) => k.Id, (KeyEntry k) => Math.Max(snap[k.Id].CooldownUntil, (model == null) ? 0 : _modelPause.GetValueOrDefault(StatId(provider, k.Id) + "/" + model)));
		}
		if (includeCooling)
		{
			return all.OrderBy((KeyEntry k) => until[k.Id]).ToList();
		}
		List<KeyEntry> healthy = all.Where((KeyEntry k) => until[k.Id] <= now).ToList();
		if (healthy.Count <= 1)
		{
			return healthy;
		}
		string strategy = Strategy;
		if (!(strategy == "roundrobin"))
		{
			if (strategy == "leastused")
			{
				return (from k in healthy
					orderby snap[k.Id].Requests, snap[k.Id].LastUsedAt
					select k).ToList();
			}
			string preferred = _settings.Str("ai.providers." + provider + ".keyId");
			return healthy.OrderByDescending((KeyEntry k) => k.Id == preferred).ToList();
		}
		int start;
		lock (_lock)
		{
			start = _rr.GetValueOrDefault(provider);
			_rr[provider] = start + 1;
		}
		start %= healthy.Count;
		return healthy.Skip(start).Concat(healthy.Take(start)).ToList();
	}

	public void MarkSuccess(string provider, KeyEntry k)
	{
		if (k.Id.Length == 0)
		{
			return;
		}
		lock (_lock)
		{
			Stats s = Get(provider, k.Id);
			s.Requests++;
			s.Successes++;
			s.LastUsedAt = Now;
			s.CooldownUntil = 0L;
			s.CooldownReason = null;
			SaveStatsLocked();
		}
	}

	public TimeSpan MarkFailure(string provider, KeyEntry k, AiCallException ex, string? model = null)
	{
		if (k.Id.Length == 0)
		{
			return TimeSpan.Zero;
		}
		double baseSec = Num("ai.rotation.cooldownSec", 60.0);
		TimeSpan timeSpan2;
		TimeSpan timeSpan;
		switch (ex.Kind)
		{
		case AiFailKind.RateLimit:
		{
			TimeSpan? retryAfter = ex.RetryAfter;
			if (retryAfter.HasValue)
			{
				TimeSpan ra = retryAfter.GetValueOrDefault();
				if (ra > TimeSpan.Zero)
				{
					timeSpan2 = ra;
					goto IL_007c;
				}
			}
			timeSpan2 = TimeSpan.FromSeconds(baseSec);
			goto IL_007c;
		}
		case AiFailKind.Quota:
			timeSpan = TimeSpan.FromMinutes(Num("ai.rotation.quotaCooldownMin", 60.0));
			break;
		case AiFailKind.Auth:
			timeSpan = TimeSpan.FromHours(24);
			break;
		case AiFailKind.Transient:
			timeSpan = TimeSpan.FromSeconds(Math.Min(baseSec, 20.0));
			break;
		default:
			{
				timeSpan = TimeSpan.Zero;
				break;
			}
			IL_007c:
			timeSpan = timeSpan2;
			break;
		}
		TimeSpan cool = timeSpan;
		if (cool > TimeSpan.FromDays(1))
		{
			cool = TimeSpan.FromDays(1);
		}
		lock (_lock)
		{
			Stats s = Get(provider, k.Id);
			s.Requests++;
			s.Failures++;
			s.LastUsedAt = Now;
			s.LastError = ex.Message;
			s.LastErrorAt = Now;
			if (cool > TimeSpan.Zero && ex.Kind == AiFailKind.Transient && model != null)
			{
				_modelPause[StatId(provider, k.Id) + "/" + model] = Now + (long)cool.TotalMilliseconds;
			}
			else if (cool > TimeSpan.Zero)
			{
				s.CooldownUntil = Now + (long)cool.TotalMilliseconds;
				Stats stats = s;
				stats.CooldownReason = ex.Kind switch
				{
					AiFailKind.RateLimit => "лимит запросов", 
					AiFailKind.Quota => "квота исчерпана", 
					AiFailKind.Auth => "ключ не принят", 
					_ => "сбой сервера", 
				};
			}
			SaveStatsLocked();
			return cool;
		}
	}

	private double Num(string path, double def)
	{
		if (!(_settings.At(path) is JsonValue v) || !v.TryGetValue<double>(out var d) || !(d >= 0.0))
		{
			return def;
		}
		return d;
	}

	private static string StatId(string provider, string id)
	{
		return provider + "/" + id;
	}

	private Stats Get(string provider, string id)
	{
		string sid = StatId(provider, id);
		if (!_stats.TryGetValue(sid, out Stats s))
		{
			s = (_stats[sid] = new Stats());
		}
		return s;
	}

	private void SaveStatsLocked()
	{
		try
		{
			File.WriteAllText(_statsFile + ".tmp", JsonSerializer.Serialize(_stats, Json.Options));
			File.Move(_statsFile + ".tmp", _statsFile, overwrite: true);
		}
		catch (Exception ex)
		{
			Log.Error("ai-keys.json", ex);
		}
	}
}
