using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class LicenseService : IDisposable
{
	private const string PublicKeyPem = "-----BEGIN PUBLIC KEY-----\nMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEJ6yS/LPv+Rz6F20nVt1cpxgnSsyO\nxFmxSpf1Um+kD5D8ro3rChkoALtmka+itm24sZ56TeTLHikrQnhCW3LrNQ==\n-----END PUBLIC KEY-----";

	private static readonly TimeSpan CheckEvery = TimeSpan.FromMinutes(10L);

	private const long ClockSkewMs = 600000L;

	private readonly SecretStore _secrets;

	private readonly EventHub _hub;

	private readonly HttpClient _http = OmniServer.CreateClient(TimeSpan.FromSeconds(20L));

	private readonly ECDsa _pub = ECDsa.Create();

	private readonly object _gate = new object();

	private Timer? _timer;

	private Timer? _expiry;

	private string? _reason;

	private string? _message;

	private JsonObject? _payload;

	private JsonObject? _info;

	private long _lastCheck;

	private bool _offline;

	private const string DenialPrefix = "OmniDesk-deny-v1|";

	public static string ServerUrl => OmniServer.Url;

	public string DeviceId { get; }

	public string ServerBase { get; }

	public bool Valid { get; private set; }

	public bool Bypass { get; }

	public static string AppVersion
	{
		get
		{
			string ev = Environment.GetEnvironmentVariable("OMNI_APP_VERSION");
			if (ev == null || ev.Length <= 0)
			{
				Version v = typeof(LicenseService).Assembly.GetName().Version;
				if ((object)v == null)
				{
					return "0.0.0";
				}
				return $"{v.Major}.{v.Minor}.{v.Build}";
			}
			return ev;
		}
	}

	private static long Now => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

	private long Seen
	{
		get
		{
			if (!long.TryParse(_secrets.Get("license.seen"), out var v))
			{
				return 0L;
			}
			return v;
		}
		set
		{
			_secrets.Set("license.seen", value.ToString());
		}
	}

	public string? StoredKey => _secrets.Get("license.key");

	public event Action<bool>? Changed;

	public LicenseService(SecretStore secrets, EventHub hub)
	{
		_secrets = secrets;
		_hub = hub;
		_pub.ImportFromPem("-----BEGIN PUBLIC KEY-----\nMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEJ6yS/LPv+Rz6F20nVt1cpxgnSsyO\nxFmxSpf1Um+kD5D8ro3rChkoALtmka+itm24sZ56TeTLHikrQnhCW3LrNQ==\n-----END PUBLIC KEY-----");
		DeviceId = ComputeDeviceId();
		ServerBase = ServerUrl;
		_http.DefaultRequestHeaders.UserAgent.ParseAdd("OmniDesk/" + AppVersion);
		try
		{
			_info = JsonNode.Parse(_secrets.Get("license.info") ?? "") as JsonObject;
		}
		catch
		{
		}
		Valid = Bypass || ValidateStored(out _reason, out _message);
	}

	public void Start()
	{
		_timer = new Timer((object? _) =>
		{
			_ = CheckOnline();
		}, null, TimeSpan.FromSeconds(2L), CheckEvery);
		ArmExpiry();
	}

	private static string ComputeDeviceId()
	{
		string guid = "";
		if (OperatingSystem.IsLinux())
		{
			string[] array = new string[2] { "/etc/machine-id", "/var/lib/dbus/machine-id" };
			foreach (string f in array)
			{
				try
				{
					guid = File.ReadAllText(f).Trim();
					if (guid.Length >= 16)
					{
						guid = "linux|" + guid;
						break;
					}
					guid = "";
				}
				catch
				{
				}
			}
		}
		else
		{
			try
			{
				using RegistryKey k = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64).OpenSubKey("SOFTWARE\\Microsoft\\Cryptography");
				guid = (k?.GetValue("MachineGuid") as string) ?? "";
			}
			catch
			{
			}
		}
		if (guid.Length == 0)
		{
			guid = Environment.MachineName + "|" + Environment.UserName;
		}
		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("omnidesk-device|" + guid))).ToLowerInvariant().Substring(0, 40);
	}

	private JsonObject? VerifyToken(string? token)
	{
		if (string.IsNullOrWhiteSpace(token))
		{
			return null;
		}
		int dot = token.IndexOf('.');
		if (dot <= 0)
		{
			return null;
		}
		try
		{
			string body = token.Substring(0, dot);
			int num = dot + 1;
			byte[] sig = FromB64(token.Substring(num, token.Length - num));
			if (!_pub.VerifyData(Encoding.ASCII.GetBytes(body), sig, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation))
			{
				return null;
			}
			return JsonNode.Parse(Encoding.UTF8.GetString(FromB64(body))) as JsonObject;
		}
		catch
		{
			return null;
		}
	}

	private JsonObject? VerifyDenial(string? token, string nonce)
	{
		if (string.IsNullOrWhiteSpace(token))
		{
			return null;
		}
		int dot = token.IndexOf('.');
		if (dot <= 0)
		{
			return null;
		}
		try
		{
			string body = token.Substring(0, dot);
			ECDsa pub = _pub;
			byte[] bytes = Encoding.ASCII.GetBytes("OmniDesk-deny-v1|" + body);
			int num = dot + 1;
			if (!pub.VerifyData(bytes, FromB64(token.Substring(num, token.Length - num)), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation))
			{
				return null;
			}
			JsonObject p = JsonNode.Parse(Encoding.UTF8.GetString(FromB64(body))) as JsonObject;
			if (p?["t"]?.GetValue<string>() != "deny")
			{
				return null;
			}
			if (p["dev"]?.GetValue<string>() != DeviceId)
			{
				return null;
			}
			if (p["nonce"]?.GetValue<string>() != nonce)
			{
				return null;
			}
			return p;
		}
		catch
		{
			return null;
		}
	}

	private static string NewNonce()
	{
		return Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
	}

	private static byte[] FromB64(string s)
	{
		s = s.Replace('-', '+').Replace('_', '/');
		return Convert.FromBase64String(s.PadRight(s.Length + (4 - s.Length % 4) % 4, '='));
	}

	private bool ValidateStored(out string? reason, out string? message)
	{
		reason = null;
		message = null;
		string key = _secrets.Get("license.key");
		if (string.IsNullOrWhiteSpace(key))
		{
			reason = "nokey";
			message = null;
			_payload = null;
			return false;
		}
		JsonObject p = (_payload = VerifyToken(_secrets.Get("license.token")));
		if (p == null)
		{
			reason = "notoken";
			message = "Нужно подключение к интернету, чтобы проверить ключ.";
			return false;
		}
		if (p["dev"]?.GetValue<string>() != DeviceId)
		{
			reason = "device";
			message = "Лицензия выдана другому компьютеру. Введите ключ заново.";
			return false;
		}
		long exp = p["exp"]?.GetValue<long>() ?? 0;
		long now = Now;
		long seen = Seen;
		if (seen > 0 && now < seen - 600000)
		{
			reason = "clock";
			message = "Время на компьютере переведено назад. Исправьте дату и время или подключитесь к интернету.";
			return false;
		}
		if (exp <= Math.Max(now, seen))
		{
			reason = "expired";
			message = $"Срок действия ключа истёк {Local(exp):dd.MM.yyyy HH:mm}.";
			return false;
		}
		if (now > seen)
		{
			Seen = now;
		}
		return true;
	}

	private static DateTime Local(long ms)
	{
		return DateTimeOffset.FromUnixTimeMilliseconds(ms).LocalDateTime;
	}

	private void SetValid(bool valid, string? reason, string? message)
	{
		bool changed;
		lock (_gate)
		{
			changed = Valid != valid;
			Valid = Bypass | valid;
			_reason = reason;
			_message = message;
		}
		ArmExpiry();
		_hub.Publish("license.changed", State());
		if (changed)
		{
			Log.Info("Лицензия: " + (Valid ? "действует" : ("не действует — " + (message ?? reason))));
			Changed?.Invoke(Valid);
		}
	}

	private void ArmExpiry()
	{
		_expiry?.Dispose();
		_expiry = null;
		if (Bypass || !Valid)
		{
			return;
		}
		long? num = _payload?["exp"]?.GetValue<long>();
		if (!num.HasValue)
		{
			return;
		}
		long exp = num.GetValueOrDefault();
		long ms = Math.Max(1000L, exp - Now + 500);
		if (ms > int.MaxValue)
		{
			return;
		}
		_expiry = new Timer((object? _) =>
		{
			if (!ValidateStored(out string reason, out string message))
			{
				SetValid(valid: false, reason, message);
			}
		}, null, ms, -1L);
	}

	private object Body(string key, string? nonce = null)
	{
		return new
		{
			key = key,
			deviceId = DeviceId,
			deviceName = Environment.MachineName,
			os = (OperatingSystem.IsWindows() ? Environment.OSVersion.VersionString : RuntimeInformation.OSDescription),
			version = AppVersion,
			nonce = nonce
		};
	}

	private async Task<JsonObject?> Post(string path, object body, CancellationToken ct)
	{
		using HttpResponseMessage resp = await _http.PostAsJsonAsync(ServerBase + path, body, ct);
		return JsonNode.Parse(await resp.Content.ReadAsStringAsync(ct)) as JsonObject;
	}

	private void Accept(JsonObject r, string key)
	{
		string token = r["token"]?.GetValue<string>();
		JsonObject p = VerifyToken(token) ?? throw new ApiException("Сервер вернул неподписанную лицензию");
		if (p["dev"]?.GetValue<string>() != DeviceId)
		{
			throw new ApiException("Лицензия выдана другому устройству");
		}
		_secrets.Set("license.key", key);
		_secrets.Set("license.token", token);
		long? num = p["iat"]?.GetValue<long>();
		if (num.HasValue)
		{
			long iat = num.GetValueOrDefault();
			if (iat > Seen && iat < Now + 600000)
			{
				Seen = iat;
			}
		}
		SaveInfo(r);
		_payload = p;
		_lastCheck = Now;
		_offline = false;
	}

	private void SaveInfo(JsonObject r)
	{
		if (r["info"] is JsonObject info)
		{
			_info = info.DeepClone() as JsonObject;
			_secrets.Set("license.info", info.ToJsonString());
		}
	}

	public async Task<object> Activate(string key, CancellationToken ct)
	{
		key = new string((from c in key.Trim().ToUpperInvariant()
			where char.IsLetterOrDigit(c) || c == '-'
			select c).ToArray());
		if (key.Length < 10)
		{
			throw new ApiException("Введите ключ полностью: OMNI-XXXXX-XXXXX-XXXXX-XXXXX");
		}
		JsonObject r;
		try
		{
			r = await Post("/api/v1/activate", Body(key), ct);
		}
		catch (Exception ex) when ((ex is HttpRequestException || ex is TaskCanceledException) ? true : false)
		{
			throw new ApiException("Нет связи с сервером активации. Проверьте интернет и попробуйте ещё раз.");
		}
		if (r == null)
		{
			throw new ApiException("Сервер активации не ответил");
		}
		JsonNode? jsonNode = r["valid"];
		if (jsonNode == null || !jsonNode.GetValue<bool>())
		{
			throw new ApiException(r["error"]?.GetValue<string>() ?? "Ключ не подошёл");
		}
		Accept(r, key);
		Log.Info("Лицензия активирована");
		SetValid(ValidateStored(out string reason, out string msg), reason, msg);
		return State();
	}

	public async Task CheckOnline()
	{
		string key = _secrets.Get("license.key");
		if (string.IsNullOrWhiteSpace(key) || Bypass)
		{
			return;
		}
		string nonce = NewNonce();
		JsonObject r = null;
		try
		{
			r = await Post("/api/v1/check", Body(key, nonce), CancellationToken.None);
		}
		catch
		{
		}
		if (r == null)
		{
			AsOffline();
			return;
		}
		if (r["valid"]?.GetValue<bool>() ?? false)
		{
			try
			{
				Accept(r, key);
			}
			catch (Exception ex)
			{
				Log.Error("Лицензия: ответ сервера не подписан", ex);
				AsOffline();
				return;
			}
			_offline = false;
			_lastCheck = Now;
			SetValid(ValidateStored(out string vr, out string vm), vr, vm);
			return;
		}
		string reason = r["reason"]?.GetValue<string>();
		if ((reason == "ratelimit" || reason == "bad" || reason == null) ? true : false)
		{
			_offline = false;
			_lastCheck = Now;
			return;
		}
		JsonObject denial = VerifyDenial(r["denial"]?.GetValue<string>(), nonce);
		if (denial == null)
		{
			Log.Info("Лицензия: неподписанный отказ сервера (" + reason + ") — не доверяем, лицензия действует до своей даты");
			AsOffline();
			return;
		}
		_offline = false;
		_lastCheck = Now;
		SaveInfo(r);
		reason = denial["reason"]?.GetValue<string>() ?? reason;
		_secrets.Set("license.token", null);
		_payload = null;
		SetValid(valid: false, reason, r["error"]?.GetValue<string>());
		void AsOffline()
		{
			_offline = true;
			bool ok = ValidateStored(out string lr, out string lm);
			if (ok != Valid || !ok)
			{
				SetValid(ok, lr, lm);
			}
		}
	}

	public object Deactivate()
	{
		_secrets.Set("license.token", null);
		_secrets.Set("license.key", null);
		_payload = null;
		SetValid(valid: false, "nokey", null);
		return State();
	}

	public object State()
	{
		string key = _secrets.Get("license.key");
		long? exp = _payload?["exp"]?.GetValue<long>();
		bool valid = Valid;
		bool bypass = Bypass;
		string? reason = _reason;
		string? message = _message;
		object key2;
		if (!string.IsNullOrEmpty(key))
		{
			if (key.Length <= 10)
			{
				key2 = key;
			}
			else
			{
				string text = key.Substring(0, 10);
				int length = key.Length;
				int num = length - 5;
				key2 = text + "…" + key.Substring(num, length - num);
			}
		}
		else
		{
			key2 = null;
		}
		long? expiresAt = exp;
		int? daysLeft;
		if (exp.HasValue)
		{
			long e = exp.GetValueOrDefault();
			daysLeft = Math.Max(0, (int)Math.Ceiling((double)(e - Now) / 86400000.0));
		}
		else
		{
			daysLeft = null;
		}
		return new
		{
			valid = valid,
			bypass = bypass,
			reason = reason,
			message = message,
			key = (string)key2,
			expiresAt = expiresAt,
			daysLeft = daysLeft,
			label = _payload?["label"]?.GetValue<string>(),
			maxDevices = _payload?["max"]?.GetValue<int>(),
			lastCheck = ((_lastCheck == 0L) ? ((long?)null) : new long?(_lastCheck)),
			offline = _offline,
			deviceId = DeviceId.Substring(0, 12),
			server = ServerBase,
			info = (_info ?? new JsonObject { ["purchaseText"] = "Ключ можно купить у разработчика." })
		};
	}

	public void Dispose()
	{
		_timer?.Dispose();
		_expiry?.Dispose();
		_http.Dispose();
	}
}
