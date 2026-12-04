using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using OmniDesk.Core;
using OmniDesk.Linux;
using OmniDesk.Services.Maintenance;

namespace OmniDesk.Services;

public sealed class ParentalService(AppPaths paths, EventHub hub, SecretStore secrets, ScreenTimeService screen) : IHostedService
{
	public sealed class Day
	{
		public bool On { get; set; } = true;

		public string From { get; set; } = "08:00";

		public string To { get; set; } = "21:00";
	}

	public sealed class Config
	{
		public bool Enabled { get; set; }

		public Dictionary<string, Day> Schedule { get; set; } = new Dictionary<string, Day>();

		public bool ScheduleOn { get; set; }

		public int DailyMinutes { get; set; }

		public int WeekendMinutes { get; set; }

		public List<string> BlockedApps { get; set; } = new List<string>();

		public List<string> BlockedSites { get; set; } = new List<string>();

		public int WarnMinutes { get; set; } = 5;

		public long PausedUntil { get; set; }

		public long BonusDay { get; set; }

		public int BonusMinutes { get; set; }
	}

	private static readonly string[] DayKeys = new string[7] { "sun", "mon", "tue", "wed", "thu", "fri", "sat" };

	public static readonly Dictionary<string, string[]> SitePresets = new Dictionary<string, string[]>
	{
		["Соцсети"] = new string[11]
		{
			"vk.com", "m.vk.com", "tiktok.com", "www.tiktok.com", "instagram.com", "www.instagram.com", "facebook.com", "www.facebook.com", "ok.ru", "x.com",
			"twitter.com"
		},
		["Видео"] = new string[7] { "youtube.com", "www.youtube.com", "m.youtube.com", "twitch.tv", "www.twitch.tv", "rutube.ru", "vkvideo.ru" },
		["Игры в браузере"] = new string[6] { "roblox.com", "www.roblox.com", "poki.com", "crazygames.com", "www.crazygames.com", "friv.com" },
		["Казино и ставки"] = new string[9] { "1xbet.com", "fonbet.ru", "pin-up.casino", "stake.com", "ggbet.com", "betcity.ru", "winline.ru", "ligastavok.ru", "parimatch.com" }
	};

	private const string PinSecret = "parental.pin";

	private readonly object _gate = new object();

	private Config _cfg = new Config();

	private Timer? _timer;

	private readonly Dictionary<string, long> _sessions = new Dictionary<string, long>();

	private int _fails;

	private long _lockedUntil;

	private long _lastLock;

	private long _warnedAt;

	private readonly Dictionary<string, long> _appNotified = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);

	private string? _lastReason;

	private static readonly HashSet<string> Protected = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		"explorer", "svchost", "csrss", "winlogon", "lsass", "dwm", "services", "smss", "wininit", "taskmgr",
		"OmniDesk", "OmniDesk.Backend", "ctfmon", "sihost", "fontdrvhost", "LockApp", "SearchHost", "StartMenuExperienceHost", "ShellExperienceHost"
	};

	private const string HostsBegin = "# >>> OmniDesk: родительский контроль";

	private const string HostsEnd = "# <<< OmniDesk";

	private string File_ => Path.Combine(paths.Data, "parental.bin");

	public bool HasPin => !string.IsNullOrEmpty(secrets.Get("parental.pin"));

	private static string HostsPath => Path.Combine(Environment.SystemDirectory, "drivers", "etc", "hosts");

	private static long Now()
	{
		return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
	}

	public Task StartAsync(CancellationToken ct)
	{
		Load();
		_timer = new Timer((object? _) =>
		{
			try
			{
				Tick();
			}
			catch (Exception ex)
			{
				Log.Error("Родительский контроль", ex);
			}
		}, null, 5000, 5000);
		return Task.CompletedTask;
	}

	public Task StopAsync(CancellationToken ct)
	{
		_timer?.Dispose();
		return Task.CompletedTask;
	}

	private void Load()
	{
		try
		{
			if (File.Exists(File_))
			{
				_cfg = JsonSerializer.Deserialize<Config>(UserProtect.Unprotect(File.ReadAllBytes(File_)), Json.Options) ?? new Config();
			}
		}
		catch (Exception ex)
		{
			Log.Error("Родительский контроль: настройки повреждены", ex);
		}
		string[] dayKeys = DayKeys;
		foreach (string k in dayKeys)
		{
			Dictionary<string, Day> schedule = _cfg.Schedule;
			string key = k;
			Day day = new Day();
			day.From = "08:00";
			Day day2 = day;
			bool flag = ((k == "fri" || k == "sat") ? true : false);
			day2.To = (flag ? "22:00" : "21:00");
			schedule.TryAdd(key, day);
		}
	}

	private void Save()
	{
		byte[] data = UserProtect.Protect(JsonSerializer.SerializeToUtf8Bytes(_cfg, Json.Options));
		File.WriteAllBytes(File_ + ".tmp", data);
		File.Move(File_ + ".tmp", File_, overwrite: true);
	}

	private static string Hash(string pin, byte[] salt)
	{
		return Convert.ToHexString(Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(pin), salt, 200000, HashAlgorithmName.SHA256, 32));
	}

	private bool CheckPin(string? pin)
	{
		if (Now() < _lockedUntil)
		{
			throw new ApiException($"Слишком много неверных PIN — подождите {(int)Math.Ceiling((double)(_lockedUntil - Now()) / 60000.0)} мин.", 429);
		}
		string stored = secrets.Get("parental.pin");
		if (string.IsNullOrEmpty(stored) || string.IsNullOrEmpty(pin))
		{
			return false;
		}
		string[] parts = stored.Split(':');
		bool ok = parts.Length == 2 && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Hash(pin, Convert.FromHexString(parts[0]))), Encoding.ASCII.GetBytes(parts[1]));
		if (!ok && ++_fails >= 5)
		{
			_lockedUntil = Now() + 300000;
			_fails = 0;
			hub.Notify("Родительский контроль", "Пять неверных PIN подряд — ввод заблокирован на 5 минут", "parental", "warning");
		}
		if (ok)
		{
			_fails = 0;
		}
		return ok;
	}

	public object SetPin(string? oldPin, string pin)
	{
		if (HasPin && !CheckPin(oldPin))
		{
			throw new ApiException("Неверный текущий PIN", 403);
		}
		if (!Regex.IsMatch(pin ?? "", "^\\d{4,8}$"))
		{
			throw new ApiException("PIN — от 4 до 8 цифр");
		}
		byte[] salt = RandomNumberGenerator.GetBytes(16);
		secrets.Set("parental.pin", Convert.ToHexString(salt) + ":" + Hash(pin, salt));
		return State(Unlock(pin).token);
	}

	public (string token, long until) Unlock(string pin)
	{
		if (!CheckPin(pin))
		{
			throw new ApiException("Неверный PIN", 403);
		}
		string token = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
		long until = Now() + 900000;
		lock (_gate)
		{
			foreach (string k in (from kv in _sessions
				where kv.Value < Now()
				select kv.Key).ToList())
			{
				_sessions.Remove(k);
			}
			_sessions[token] = until;
		}
		return (token: token, until: until);
	}

	private void Require(string? token)
	{
		lock (_gate)
		{
			if (token == null || !_sessions.TryGetValue(token, out var until) || until < Now())
			{
				throw new ApiException("Введите PIN", 401);
			}
		}
	}

	private int Today()
	{
		return int.Parse(DateTime.Now.ToString("yyyyMMdd"));
	}

	private int LimitToday()
	{
		DayOfWeek dayOfWeek = DateTime.Now.DayOfWeek;
		bool flag = ((dayOfWeek == DayOfWeek.Sunday || dayOfWeek == DayOfWeek.Saturday) ? true : false);
		int lim = ((flag && _cfg.WeekendMinutes > 0) ? _cfg.WeekendMinutes : _cfg.DailyMinutes);
		if (lim <= 0)
		{
			return 0;
		}
		return lim + ((_cfg.BonusDay == Today()) ? _cfg.BonusMinutes : 0);
	}

	private (string? Reason, int? MinutesLeft) Status()
	{
		if (!_cfg.Enabled || _cfg.PausedUntil > Now())
		{
			return (Reason: null, MinutesLeft: null);
		}
		int? left = null;
		if (_cfg.ScheduleOn && _cfg.Schedule.TryGetValue(DayKeys[(int)DateTime.Now.DayOfWeek], out Day d))
		{
			if (!d.On)
			{
				return (Reason: "сегодня компьютер по расписанию не разрешён", MinutesLeft: 0);
			}
			if (TimeSpan.TryParse(d.From, CultureInfo.InvariantCulture, out var from) && TimeSpan.TryParse(d.To, CultureInfo.InvariantCulture, out var to))
			{
				TimeSpan t = DateTime.Now.TimeOfDay;
				if (t < from || t >= to)
				{
					return (Reason: "разрешённое время — с " + d.From + " до " + d.To, MinutesLeft: 0);
				}
				left = (int)(to - t).TotalMinutes;
			}
		}
		int lim = LimitToday();
		if (lim > 0)
		{
			int used = (int)(screen.TodaySeconds() / 60);
			if (used >= lim)
			{
				return (Reason: $"дневной лимит {lim} мин исчерпан", MinutesLeft: 0);
			}
			left = Math.Min(left ?? int.MaxValue, lim - used);
		}
		return (Reason: null, MinutesLeft: left);
	}

	public object State(string? token = null)
	{
		(string? Reason, int? MinutesLeft) tuple = Status();
		string reason = tuple.Reason;
		int? left = tuple.MinutesLeft;
		bool unlocked = false;
		if (token != null)
		{
			lock (_gate)
			{
				unlocked = _sessions.TryGetValue(token, out var u) && u > Now();
			}
		}
		return new
		{
			hasPin = HasPin,
			enabled = _cfg.Enabled,
			blockedNow = reason,
			minutesLeft = left,
			usedToday = (int)(screen.TodaySeconds() / 60),
			limitToday = LimitToday(),
			pausedUntil = ((_cfg.PausedUntil > Now()) ? _cfg.PausedUntil : 0),
			unlocked = unlocked,
			token = (unlocked ? token : null),
			config = (unlocked ? _cfg : null),
			presets = SitePresets
		};
	}

	public object Configure(string? token, JsonNode b)
	{
		Require(token);
		Config c = b.Deserialize<Config>(Json.Options) ?? throw new ApiException("Неверные настройки");
		lock (_gate)
		{
			c.PausedUntil = _cfg.PausedUntil;
			c.BonusDay = _cfg.BonusDay;
			c.BonusMinutes = _cfg.BonusMinutes;
			c.DailyMinutes = Math.Clamp(c.DailyMinutes, 0, 1440);
			c.WeekendMinutes = Math.Clamp(c.WeekendMinutes, 0, 1440);
			c.WarnMinutes = Math.Clamp(c.WarnMinutes, 0, 30);
			c.BlockedApps = (from a in c.BlockedApps
				select Path.GetFileNameWithoutExtension(a.Trim()) into a
				where a.Length > 0 && !Protected.Contains(a)
				select a).Distinct(StringComparer.OrdinalIgnoreCase).Take(200).ToList();
			c.BlockedSites = c.BlockedSites.Select(CleanHost).OfType<string>().Distinct()
				.Take(500)
				.ToList();
			string[] dayKeys = DayKeys;
			foreach (string k in dayKeys)
			{
				c.Schedule.TryAdd(k, new Day());
			}
			_cfg = c;
			Save();
		}
		hub.Publish("parental.state", State());
		return State(token);
	}

	private static string? CleanHost(string s)
	{
		s = s.Trim().ToLowerInvariant();
		s = Regex.Replace(s, "^[a-z]+://", "");
		s = s.Split('/', '?', '#')[0].Split(':')[0];
		if (!Regex.IsMatch(s, "^[a-z0-9-]+(\\.[a-z0-9-]+)+$") || s.Length > 253)
		{
			return null;
		}
		return s;
	}

	public object Extend(string pin, int minutes, bool pause)
	{
		if (!CheckPin(pin))
		{
			throw new ApiException("Неверный PIN", 403);
		}
		minutes = Math.Clamp(minutes, 5, 1440);
		lock (_gate)
		{
			if (pause)
			{
				_cfg.PausedUntil = Now() + (long)minutes * 60000L;
			}
			else
			{
				if (_cfg.BonusDay != Today())
				{
					_cfg.BonusDay = Today();
					_cfg.BonusMinutes = 0;
				}
				_cfg.BonusMinutes += minutes;
			}
			Save();
		}
		hub.Publish("parental.state", State());
		return State();
	}

	public static IEnumerable<string> SiteVariants(string host)
	{
		if (host.StartsWith("www."))
		{
			string[] array = new string[2] { host, null };
			array[1] = host.Substring(4, host.Length - 4);
			return array;
		}
		return new string[2]
		{
			host,
			"www." + host
		};
	}

	public async Task<object> ApplySites(string? token)
	{
		Require(token);
		List<string> hosts = (_cfg.Enabled ? _cfg.BlockedSites.SelectMany(SiteVariants).Distinct().ToList() : new List<string>());
		if (!OperatingSystem.IsWindows())
		{
			List<string> list = hosts.Select(CleanHost).OfType<string>().Distinct()
				.Take(2000)
				.ToList();
			string text = ((!File.Exists("/etc/hosts")) ? "" : (await File.ReadAllTextAsync("/etc/hosts")));
			string text2 = HostsText(text, list, "\n");
			await Task.Run(() =>
			{
				LinuxDesktop.WriteAsRoot("/etc/hosts", text2);
			});
			LinuxNet.FlushDns();
			return new
			{
				ok = true,
				count = list.Count
			};
		}
		await Elevated.Run("hosts", new { hosts });
		Shell.Run("ipconfig.exe", "/flushdns");
		return new
		{
			ok = true,
			count = hosts.Count
		};
	}

	private static string HostsText(string text, List<string> list, string nl)
	{
		int start = text.IndexOf("# >>> OmniDesk: родительский контроль", StringComparison.Ordinal);
		if (start >= 0)
		{
			int end = text.IndexOf("# <<< OmniDesk", start, StringComparison.Ordinal);
			text = ((end > start) ? text.Remove(start, end + "# <<< OmniDesk".Length - start) : text.Substring(0, start));
		}
		text = text.TrimEnd(new char[2] { '\r', '\n' }) + nl;
		if (list.Count > 0)
		{
			text = text + "# >>> OmniDesk: родительский контроль" + nl + string.Join(nl, list.Select((string h) => "0.0.0.0 " + h)) + nl + "# <<< OmniDesk" + nl;
		}
		return text;
	}

	public static void ElevatedHosts(JsonObject a, ElevatedOut o)
	{
		JsonArray obj = a["hosts"] as JsonArray;
		List<string> list = ((obj != null) ? obj.Select((JsonNode x) => CleanHost(((string?)x) ?? "")).OfType<string>().Distinct()
			.Take(2000)
			.ToList() : null) ?? new List<string>();
		string text = HostsText(File.Exists(HostsPath) ? File.ReadAllText(HostsPath) : "", list, "\r\n");
		File.Copy(HostsPath, HostsPath + ".omnidesk.bak", overwrite: true);
		File.WriteAllText(HostsPath, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
		o.Result(new
		{
			ok = true,
			count = list.Count
		});
	}

	[DllImport("user32.dll")]
	private static extern bool LockWorkStation();

	private void Tick()
	{
		if (!_cfg.Enabled)
		{
			return;
		}
		var (reason, left) = Status();
		if (reason != null)
		{
			if (Now() - _lastLock > 30000)
			{
				_lastLock = Now();
				if (_lastReason != reason)
				{
					hub.Notify("Родительский контроль", "Время за компьютером закончилось: " + reason, "parental", "warning");
				}
				_lastReason = reason;
				Native.Lock();
			}
		}
		else
		{
			_lastReason = null;
			if (left.HasValue)
			{
				int l = left.GetValueOrDefault();
				if (_cfg.WarnMinutes > 0 && l <= _cfg.WarnMinutes && Now() - _warnedAt > 600000)
				{
					_warnedAt = Now();
					hub.Notify("Родительский контроль", $"Осталось {l} мин — потом компьютер заблокируется", "parental", "warning");
				}
			}
		}
		if (_cfg.BlockedApps.Count <= 0 || _cfg.PausedUntil > Now())
		{
			return;
		}
		HashSet<string> blocked = _cfg.BlockedApps.ToHashSet(StringComparer.OrdinalIgnoreCase);
		Process[] processes = Process.GetProcesses();
		foreach (Process p in processes)
		{
			try
			{
				if (blocked.Contains(p.ProcessName))
				{
					if (!p.CloseMainWindow() || !p.WaitForExit(1500))
					{
						p.Kill(entireProcessTree: true);
					}
					if (!_appNotified.TryGetValue(p.ProcessName, out var at) || Now() - at > 60000)
					{
						_appNotified[p.ProcessName] = Now();
						hub.Notify("Родительский контроль", "Программа «" + p.ProcessName + "» запрещена", "parental", "warning");
					}
				}
			}
			catch
			{
			}
			finally
			{
				p.Dispose();
			}
		}
	}
}
