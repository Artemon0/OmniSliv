using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Generated;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Hosting;
using OmniDesk.Core;
using OmniDesk.Linux;

namespace OmniDesk.Services;

public sealed class ScreenTimeService(AppPaths paths, SettingsService settings, EventHub hub, KeepAwakeService awake) : IHostedService
{
	public sealed class Day
	{
		public long Total { get; set; }

		public long[] H { get; set; } = new long[24];

		public Dictionary<string, long> Apps { get; set; } = new Dictionary<string, long>();

		public Dictionary<string, long[]> AppH { get; set; } = new Dictionary<string, long[]>();

		public int Switches { get; set; }

		public string? First { get; set; }

		public string? Last { get; set; }

		public List<string> Notified { get; set; } = new List<string>();
	}

	public sealed class AppMeta
	{
		public string? Path { get; set; }

		public string? Title { get; set; }
	}

	public sealed class Data
	{
		public int Version { get; set; } = 1;

		public string? Since { get; set; }

		public Dictionary<string, Day> Days { get; set; } = new Dictionary<string, Day>();

		public Dictionary<string, AppMeta> Meta { get; set; } = new Dictionary<string, AppMeta>();
	}

	public sealed record Limit(string App, int Minutes, bool Block);

	private sealed record Cfg(bool Enabled, int IdleSec, HashSet<string> Ignore, Dictionary<string, Limit> Limits, int DailyMin);

	public sealed record ForgetBody(string? App);

	private delegate bool EnumProc(nint hwnd, nint lParam);

	private struct LastInputInfo
	{
		public uint Size;

		public uint Time;
	}

	private struct Rect
	{
		public int L;

		public int T;

		public int R;

		public int B;
	}

	private struct MonitorInfo
	{
		public uint Size;

		public Rect Mon;

		public Rect Work;

		public uint Flags;
	}

	private static readonly HashSet<string> ShellHosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "ShellExperienceHost", "StartMenuExperienceHost", "SearchHost", "SearchApp", "SearchUI", "ShellHost", "TextInputHost", "Shell_TrayWnd" };

	public const string WindowsApp = "Windows";

	private static readonly int UiPid = (int.TryParse(Environment.GetEnvironmentVariable("OMNI_PARENT_PID"), out var pid) ? pid : (-1));

	private readonly object _gate = new object();

	private Data _data = new Data();

	private volatile Cfg _cfg = new Cfg(Enabled: true, 300, new HashSet<string>(StringComparer.OrdinalIgnoreCase), new Dictionary<string, Limit>(StringComparer.OrdinalIgnoreCase), 0);

	private readonly Dictionary<uint, (string Name, string? Path)> _pids = new Dictionary<uint, (string, string)>();

	private readonly List<(string Day, string App, int Hour)> _pending = new List<(string, string, int)>();

	private Timer? _timer;

	private int _busy;

	private bool _dirty;

	private int _saveIn = 60;

	private string _app = "";

	private string _current = "";

	private bool _away;

	private int _liveIn;

	private DateTime _lastBlock;

	private string File_ => Path.Combine(paths.Data, "screentime.json");

	public Task StartAsync(CancellationToken ct)
	{
		Load();
		ReadCfg();
		settings.Changed += (JsonObject _) =>
		{
			ReadCfg();
		};
		_timer = new Timer((object? _) =>
		{
			Tick();
		}, null, 1000, 1000);
		return Task.CompletedTask;
	}

	public Task StopAsync(CancellationToken ct)
	{
		_timer?.Dispose();
		lock (_gate)
		{
			Commit();
		}
		Save();
		return Task.CompletedTask;
	}

	private void ReadCfg()
	{
		JsonObject o = settings.At("screentime") as JsonObject;
		HashSet<string> ignore = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		if (o?["ignore"] is JsonArray ia)
		{
			foreach (JsonNode a in ia)
			{
				if (a is JsonValue v && v.TryGetValue<string>(out string s) && !string.IsNullOrWhiteSpace(s))
				{
					ignore.Add(s.Trim());
				}
			}
		}
		Dictionary<string, Limit> limits = new Dictionary<string, Limit>(StringComparer.OrdinalIgnoreCase);
		if (o?["limits"] is JsonArray la)
		{
			foreach (JsonNode l in la)
			{
				string app = l.Str("app");
				int min = (int)l.Long("minutes").GetValueOrDefault();
				if (!string.IsNullOrWhiteSpace(app) && min > 0)
				{
					limits[app] = new Limit(app, min, l.Bool("block"));
				}
			}
		}
		int idle = (int)(o.Long("idleMinutes") ?? 5);
		_cfg = new Cfg(o.Bool("enabled", def: true), Math.Clamp(idle, 1, 120) * 60, ignore, limits, (int)Math.Max(0L, o.Long("dailyMinutes").GetValueOrDefault()));
	}

	private void Tick()
	{
		if (Interlocked.Exchange(ref _busy, 1) == 1)
		{
			return;
		}
		try
		{
			Cfg cfg = _cfg;
			DateTime now = DateTime.Now;
			string app;
			string path;
			long idle;
			bool present;
			if (OperatingSystem.IsWindows())
			{
				nint fg = GetForegroundWindow();
				if (fg != 0)
				{
					(app, path) = Resolve(fg);
				}
				else
				{
					app = "";
					path = null;
				}
				idle = IdleSeconds();
				present = IsFullscreen(fg) || DisplayRequiredByOthers();
			}
			else
			{
				LinuxX11.Win a = (LinuxX11.Available ? LinuxX11.Active() : null);
				if ((object)a != null && a.Pid > 0)
				{
					(app, path) = ByPid((uint)a.Pid);
				}
				else
				{
					app = "";
					path = null;
				}
				long ms = LinuxX11.IdleMs();
				idle = ((ms < 0) ? 0 : (ms / 1000));
				present = LinuxX11.Available && LinuxX11.ActiveFullscreen();
			}
			if (app != _current)
			{
				_current = app;
				_liveIn = 0;
			}
			string limitHit = null;
			lock (_gate)
			{
				bool flag = !cfg.Enabled;
				bool flag2 = flag;
				if (!flag2)
				{
					bool flag3 = (((app != null && app.Length == 0) || app == "LockApp") ? true : false);
					flag2 = flag3;
				}
				if (flag2 || cfg.Ignore.Contains(app))
				{
					if (idle >= cfg.IdleSec)
					{
						_pending.Clear();
					}
					else
					{
						Commit();
					}
				}
				else
				{
					if (path != null && (!_data.Meta.TryGetValue(app, out AppMeta m) || m.Path != path))
					{
						_data.Meta[app] = new AppMeta
						{
							Path = path,
							Title = (Describe(path) ?? app)
						};
						_dirty = true;
					}
					string key = now.ToString("yyyy-MM-dd");
					if (present || idle < 60)
					{
						Commit();
						Add(key, app, now.Hour);
						_away = false;
					}
					else if (idle < cfg.IdleSec)
					{
						_pending.Add((key, app, now.Hour));
					}
					else
					{
						_pending.Clear();
						_away = true;
					}
					if (!_away)
					{
						limitHit = CheckLimits(cfg, key, app);
					}
				}
			}
			if (limitHit != null)
			{
				Block(limitHit);
			}
			if (--_liveIn <= 0)
			{
				_liveIn = 5;
				hub.Publish("screentime.live", Live());
			}
			if (--_saveIn <= 0)
			{
				_saveIn = 60;
				Save();
			}
		}
		catch (Exception ex)
		{
			Log.Error("Экранное время: таймер", ex);
		}
		finally
		{
			Volatile.Write(ref _busy, 0);
		}
	}

	private void Commit()
	{
		foreach (var (d, a, hr) in _pending)
		{
			Add(d, a, hr);
		}
		_pending.Clear();
	}

	public long TodaySeconds()
	{
		lock (_gate)
		{
			Day d;
			return _data.Days.TryGetValue(DateTime.Now.ToString("yyyy-MM-dd"), out d) ? d.Total : 0;
		}
	}

	private void Add(string dayKey, string app, int hour)
	{
		if (!_data.Days.TryGetValue(dayKey, out Day d))
		{
			d = (_data.Days[dayKey] = new Day());
		}
		Data data = _data;
		if (data.Since == null)
		{
			string text = (data.Since = dayKey);
		}
		d.Total++;
		d.H[hour]++;
		d.Apps[app] = d.Apps.GetValueOrDefault(app) + 1;
		if (!d.AppH.TryGetValue(app, out long[] ah) || ah.Length != 24)
		{
			ah = (d.AppH[app] = new long[24]);
		}
		ah[hour]++;
		if (app != _app)
		{
			if (_app != "")
			{
				d.Switches++;
			}
			_app = app;
		}
		string hm = DateTime.Now.ToString("HH:mm");
		Day day2 = d;
		if (day2.First == null)
		{
			string text = (day2.First = hm);
		}
		d.Last = hm;
		_dirty = true;
	}

	private string? CheckLimits(Cfg cfg, string key, string app)
	{
		if (!_data.Days.TryGetValue(key, out Day d))
		{
			return null;
		}
		string block = null;
		if (cfg.Limits.TryGetValue(app, out Limit lim))
		{
			long used = d.Apps.GetValueOrDefault(app);
			string title = Title(app);
			long limSec = (long)lim.Minutes * 60L;
			if (limSec > 600 && used >= limSec - 300 && used < limSec && Once(d, "warn:" + app))
			{
				hub.Notify("Скоро лимит", $"{title}: осталось {Fmt(limSec - used)} из {Fmt(limSec)} на сегодня", "screentime", "warning");
			}
			if (used >= limSec)
			{
				if (Once(d, "limit:" + app))
				{
					hub.Notify("Лимит исчерпан", lim.Block ? (title + ": " + Fmt(limSec) + " на сегодня вышли — программа будет закрываться до завтра") : $"{title}: сегодня уже {Fmt(used)} — лимит {Fmt(limSec)}", "screentime", "warning");
				}
				if (lim.Block)
				{
					block = app;
				}
			}
		}
		if (cfg.DailyMin > 0)
		{
			long limSec2 = (long)cfg.DailyMin * 60L;
			if (limSec2 > 600 && d.Total >= limSec2 - 300 && d.Total < limSec2 && Once(d, "warn:*"))
			{
				hub.Notify("Скоро дневной лимит", $"Осталось {Fmt(limSec2 - d.Total)} из {Fmt(limSec2)} за компьютером", "screentime", "warning");
			}
			if (d.Total >= limSec2 && Once(d, "limit:*"))
			{
				hub.Notify("Дневной лимит", "За компьютером сегодня уже " + Fmt(d.Total) + " — пора отдохнуть", "screentime", "warning");
			}
		}
		return block;
	}

	private static bool Once(Day d, string tag)
	{
		if (d.Notified.Contains(tag))
		{
			return false;
		}
		d.Notified.Add(tag);
		return true;
	}

	private void Block(string app)
	{
		if ((DateTime.Now - _lastBlock).TotalSeconds < 3.0)
		{
			return;
		}
		_lastBlock = DateTime.Now;
		Process[] processesByName = Process.GetProcessesByName(app);
		foreach (Process p in processesByName)
		{
			if (!OperatingSystem.IsWindows())
			{
				LinuxDesktop.Terminate(p.Id);
				p.Dispose();
				continue;
			}
			try
			{
				if (p.MainWindowHandle != 0)
				{
					p.CloseMainWindow();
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

	private (string Name, string? Path) Resolve(nint hwnd)
	{
		GetWindowThreadProcessId(hwnd, out var pid);
		(string, string) r = ByPid(pid);
		if (string.Equals(r.Item1, "ApplicationFrameHost", StringComparison.OrdinalIgnoreCase))
		{
			uint child = 0u;
			EnumChildWindows(hwnd, (nint h, nint _) =>
			{
				GetWindowThreadProcessId(h, out var pid2);
				if (pid2 != pid && pid2 != 0)
				{
					child = pid2;
					return false;
				}
				return true;
			}, 0);
			if (child != 0)
			{
				r = ByPid(child);
			}
		}
		if (ShellHosts.Contains(r.Item1))
		{
			return (Name: "Windows", Path: null);
		}
		if (string.Equals(r.Item1, "explorer", StringComparison.OrdinalIgnoreCase))
		{
			StringBuilder cls = new StringBuilder(64);
			GetClassNameW(hwnd, cls, 64);
			bool flag;
			switch (cls.ToString())
			{
			case "Progman":
			case "WorkerW":
			case "Shell_TrayWnd":
			case "Shell_SecondaryTrayWnd":
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (flag)
			{
				return (Name: "Windows", Path: null);
			}
		}
		return r;
	}

	private (string Name, string? Path) ByPid(uint pid)
	{
		if (pid == 0)
		{
			return (Name: "", Path: null);
		}
		lock (_pids)
		{
			if (_pids.TryGetValue(pid, out (string, string) n))
			{
				return n;
			}
			if (_pids.Count > 500)
			{
				_pids.Clear();
			}
			string name = "";
			string path = "";
			if (!OperatingSystem.IsWindows())
			{
				try
				{
					path = new FileInfo($"/proc/{pid}/exe").ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? "";
				}
				catch
				{
				}
				try
				{
					using Process p = Process.GetProcessById((int)pid);
					name = p.ProcessName;
				}
				catch
				{
					name = Path.GetFileName(path);
				}
				if (UiPid > 0 && pid == (uint)UiPid)
				{
					name = "OmniDesk";
				}
				return _pids[pid] = (name, (path == "") ? null : path);
			}
			nint hp = OpenProcess(4096u, inherit: false, pid);
			if (hp != 0)
			{
				StringBuilder sb = new StringBuilder(1024);
				int len = sb.Capacity;
				if (QueryFullProcessImageNameW(hp, 0, sb, ref len))
				{
					path = sb.ToString();
					name = Path.GetFileNameWithoutExtension(path);
				}
				CloseHandle(hp);
			}
			if (UiPid > 0 && pid == (uint)UiPid)
			{
				name = "OmniDesk";
			}
			return _pids[pid] = (name, (path == "") ? null : path);
		}
	}

	private static string? Describe(string path)
	{
		try
		{
			string d = FileVersionInfo.GetVersionInfo(path).FileDescription?.Trim();
			return (string.IsNullOrWhiteSpace(d) || d.Length > 60) ? null : d;
		}
		catch
		{
			return null;
		}
	}

	private string Title(string app)
	{
		string text;
		if (!(app == "Windows"))
		{
			text = _data.Meta.GetValueOrDefault(app)?.Title;
			if (text == null)
			{
				return app;
			}
		}
		else
		{
			text = "Windows (рабочий стол, Пуск, поиск)";
		}
		return text;
	}

	private static string Fmt(long sec)
	{
		long h = sec / 3600;
		long m = sec % 3600 / 60;
		if (h > 0)
		{
			if (m > 0)
			{
				return $"{h} ч {m} мин";
			}
			return $"{h} ч";
		}
		return $"{Math.Max(1L, m)} мин";
	}

	private static long IdleSeconds()
	{
		LastInputInfo li = new LastInputInfo
		{
			Size = (uint)Marshal.SizeOf<LastInputInfo>()
		};
		if (!GetLastInputInfo(ref li))
		{
			return 0L;
		}
		return Math.Max(0u, (uint)Environment.TickCount - li.Time) / 1000;
	}

	private bool DisplayRequiredByOthers()
	{
		if (awake.Enabled)
		{
			return false;
		}
		if (CallNtPowerInformation(16, 0, 0, out var st, 4) == 0)
		{
			return (st & 2) != 0;
		}
		return false;
	}

	private unsafe static bool IsFullscreen(nint hwnd)
	{
		if (hwnd == 0)
		{
			return false;
		}
		StringBuilder cls = new StringBuilder(64);
		GetClassNameW(hwnd, cls, 64);
		bool flag;
		switch (cls.ToString())
		{
		case "Progman":
		case "WorkerW":
		case "Shell_TrayWnd":
		case "Shell_SecondaryTrayWnd":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (flag)
		{
			return false;
		}
		if (!GetWindowRect(hwnd, out var r))
		{
			return false;
		}
		nint mon = MonitorFromWindow(hwnd, 2u);
		MonitorInfo mi = new MonitorInfo
		{
			Size = (uint)sizeof(MonitorInfo)
		};
		if (!GetMonitorInfoW(mon, ref mi))
		{
			return false;
		}
		if (r.L <= mi.Mon.L && r.T <= mi.Mon.T && r.R >= mi.Mon.R)
		{
			return r.B >= mi.Mon.B;
		}
		return false;
	}

	private void Load()
	{
		try
		{
			if (File.Exists(File_))
			{
				_data = JsonSerializer.Deserialize<Data>(File.ReadAllText(File_), Json.Options) ?? new Data();
			}
		}
		catch (Exception ex)
		{
			Log.Error("screentime.json не прочитан — начинаем заново (старый файл сохранён как .bad)", ex);
			try
			{
				File.Copy(File_, File_ + ".bad", overwrite: true);
			}
			catch
			{
			}
			_data = new Data();
		}
		foreach (Day d in _data.Days.Values)
		{
			long[] h = d.H;
			if (h == null || h.Length != 24)
			{
				d.H = new long[24];
			}
		}
	}

	private void Save()
	{
		string json;
		lock (_gate)
		{
			if (!_dirty)
			{
				return;
			}
			_dirty = false;
			json = JsonSerializer.Serialize(_data, Json.Options);
		}
		try
		{
			File.WriteAllText(File_ + ".tmp", json);
			File.Move(File_ + ".tmp", File_, overwrite: true);
		}
		catch (Exception ex)
		{
			Log.Error("screentime.json не сохранён", ex);
		}
	}

	public object Live()
	{
		lock (_gate)
		{
			Day d = _data.Days.GetValueOrDefault(DateTime.Today.ToString("yyyy-MM-dd"));
			string app = _current;
			bool counted = app != "" && !_cfg.Ignore.Contains(app) && app != "LockApp";
			return new
			{
				enabled = _cfg.Enabled,
				away = _away,
				app = (counted ? app : null),
				title = (counted ? Title(app) : null),
				appToday = ((!counted) ? 0 : (d?.Apps.GetValueOrDefault(app) ?? 0)),
				today = (d?.Total ?? 0)
			};
		}
	}

	private static (DateTime From, DateTime To) Range(string? range, string? day)
	{
		DateTime t = DateTime.Today;
		if (DateTime.TryParse(day, out var one))
		{
			return (From: one.Date, To: one.Date);
		}
		return range switch
		{
			"yesterday" => (From: t.AddDays(-1.0), To: t.AddDays(-1.0)), 
			"week" => (From: t.AddDays(-6.0), To: t), 
			"month" => (From: t.AddDays(-29.0), To: t), 
			"all" => (From: DateTime.MinValue, To: t), 
			_ => (From: t, To: t), 
		};
	}

	public object Stats(string? range, string? day, string? app)
	{
		lock (_gate)
		{
			var (from, to) = Range(range, day);
			if (from == DateTime.MinValue)
			{
				from = _data.Days.Keys.Select((string k) => (!DateTime.TryParse(k, out var result)) ? DateTime.Today : result).DefaultIfEmpty(DateTime.Today).Min();
			}
			if ((to - from).TotalDays > 400.0)
			{
				from = to.AddDays(-400.0);
			}
			List<object> days = new List<object>();
			long[] hours = new long[24];
			Dictionary<string, long> apps = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
			long total = 0L;
			int switches = 0;
			int active = 0;
			string first = null;
			string last = null;
			DateTime dt = from;
			while (dt <= to)
			{
				string key = dt.ToString("yyyy-MM-dd");
				Day d = _data.Days.GetValueOrDefault(key);
				long dayTotal = 0L;
				if (d != null)
				{
					if (app != null)
					{
						dayTotal = d.Apps.GetValueOrDefault(app);
						if (d.AppH.TryGetValue(app, out long[] ah))
						{
							for (int i = 0; i < 24 && i < ah.Length; i++)
							{
								hours[i] += ah[i];
							}
						}
					}
					else
					{
						dayTotal = d.Total;
						for (int i2 = 0; i2 < 24; i2++)
						{
							hours[i2] += d.H[i2];
						}
						foreach (var (a, s) in d.Apps)
						{
							apps[a] = apps.GetValueOrDefault(a) + s;
						}
						switches += d.Switches;
						first = d.First;
						last = d.Last;
					}
				}
				if (dayTotal > 0)
				{
					active++;
				}
				total += dayTotal;
				days.Add(new
				{
					date = key,
					total = dayTotal
				});
				dt = dt.AddDays(1.0);
			}
			Cfg cfg = _cfg;
			return new
			{
				from = from.ToString("yyyy-MM-dd"),
				to = to.ToString("yyyy-MM-dd"),
				total = total,
				avg = ((active > 0) ? (total / active) : 0),
				activeDays = active,
				switches = switches,
				first = ((from == to) ? first : null),
				last = ((from == to) ? last : null),
				hours = hours,
				days = days,
				apps = from kv in apps
					orderby kv.Value descending
					select new
					{
						app = kv.Key,
						title = Title(kv.Key),
						path = _data.Meta.GetValueOrDefault(kv.Key)?.Path,
						sec = kv.Value,
						limit = cfg.Limits.GetValueOrDefault(kv.Key)
					},
				since = _data.Since
			};
		}
	}

	public object Apps()
	{
		lock (_gate)
		{
			return _data.Meta.Select((KeyValuePair<string, AppMeta> kv) => new
			{
				app = kv.Key,
				title = (kv.Value.Title ?? kv.Key),
				path = kv.Value.Path
			}).Append(new
			{
				app = "Windows",
				title = Title("Windows"),
				path = (string)null
			}).OrderBy(a => a.title, StringComparer.CurrentCultureIgnoreCase)
				.ToList();
		}
	}

	public object Forget(string? app)
	{
		lock (_gate)
		{
			_pending.Clear();
			if (string.IsNullOrWhiteSpace(app))
			{
				_data = new Data();
			}
			else
			{
				foreach (Day d in _data.Days.Values)
				{
					if (!d.Apps.Remove(app, out var sec))
					{
						continue;
					}
					d.Total = Math.Max(0L, d.Total - sec);
					if (d.AppH.Remove(app, out long[] ah))
					{
						for (int i = 0; i < 24 && i < ah.Length; i++)
						{
							d.H[i] = Math.Max(0L, d.H[i] - ah[i]);
						}
					}
				}
				_data.Meta.Remove(app);
			}
			_dirty = true;
		}
		Save();
		return new
		{
			ok = true
		};
	}

	public string Csv()
	{
		StringBuilder sb = new StringBuilder("Дата;Программа;Описание;Минут\r\n");
		lock (_gate)
		{
			foreach (KeyValuePair<string, Day> item in _data.Days.OrderBy((KeyValuePair<string, Day> kv) => kv.Key))
			{
				item.Deconstruct(out var key, out var value);
				string day = key;
				Day d = value;
				foreach (KeyValuePair<string, long> item2 in d.Apps.OrderByDescending((KeyValuePair<string, long> kv) => kv.Value))
				{
					item2.Deconstruct(out key, out var value2);
					string a = key;
					long s = value2;
					sb.Append(day).Append(';').Append(a)
						.Append(';')
						.Append(Title(a).Replace(';', ','))
						.Append(';')
						.Append(Math.Round((double)s / 60.0, 1).ToString(CultureInfo.InvariantCulture))
						.Append("\r\n");
				}
			}
		}
		return sb.ToString();
	}

	public static void Map(RouteGroupBuilder api)
	{
		api.MapGet482("/screentime/live", (Func<ScreenTimeService, object>)((ScreenTimeService s) => s.Live()));
		api.MapGet483("/screentime/stats", (Func<string, string, string, ScreenTimeService, object>)((string? range, string? day, string? app, ScreenTimeService s) => s.Stats(range, day, app)));
		api.MapGet482("/screentime/apps", (Func<ScreenTimeService, object>)((ScreenTimeService s) => s.Apps()));
		api.MapPost484("/screentime/forget", (Func<ForgetBody, ScreenTimeService, object>)((ForgetBody b, ScreenTimeService s) => s.Forget(b.App)));
		api.MapGet485("/screentime/export.csv", (Func<ScreenTimeService, IResult>)((ScreenTimeService s) => Results.File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(s.Csv())).ToArray(), "text/csv", $"omnidesk-screentime-{DateTime.Now:yyyy-MM-dd}.csv")));
	}

	[DllImport("user32.dll")]
	private static extern nint GetForegroundWindow();

	[DllImport("user32.dll")]
	private static extern uint GetWindowThreadProcessId(nint hwnd, out uint pid);

	[DllImport("user32.dll")]
	private static extern bool EnumChildWindows(nint parent, EnumProc proc, nint lParam);

	[DllImport("user32.dll")]
	private static extern bool GetLastInputInfo(ref LastInputInfo li);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern int GetClassNameW(nint hwnd, StringBuilder name, int max);

	[DllImport("user32.dll")]
	private static extern bool GetWindowRect(nint hwnd, out Rect r);

	[DllImport("user32.dll")]
	private static extern nint MonitorFromWindow(nint hwnd, uint flags);

	[DllImport("user32.dll")]
	private static extern bool GetMonitorInfoW(nint mon, ref MonitorInfo mi);

	[DllImport("kernel32.dll")]
	private static extern nint OpenProcess(uint access, bool inherit, uint pid);

	[DllImport("kernel32.dll")]
	private static extern bool CloseHandle(nint h);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
	private static extern bool QueryFullProcessImageNameW(nint h, int flags, StringBuilder name, ref int size);

	[DllImport("powrprof.dll")]
	private static extern uint CallNtPowerInformation(int level, nint input, int inputLen, out uint output, int outputLen);
}
