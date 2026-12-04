using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Win32;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class StreamerService(EventHub hub, SettingsService settings) : BackgroundService
{
	public sealed record Signal(string Id, string App, string Kind, string? Detail, DateTime? Since);

	private sealed class Config
	{
		public bool Manual;

		public bool Auto = true;

		public bool Discord = true;

		public bool Obs = true;

		public bool AnyCapture;
	}

	private sealed record WgcUse(string Exe, string Path, DateTime Start, DateTime Stop, bool Active, bool Packaged);

	private abstract class TailLog(string file)
	{
		private long _pos = -1L;

		private readonly StringBuilder _partial = new StringBuilder();

		public string File { get; } = file;

		protected virtual long Backlog => 2097152L;

		public void Poll()
		{
			using FileStream fs = new FileStream(File, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
			long len = fs.Length;
			if (_pos < 0 || len < _pos)
			{
				if (_pos >= 0)
				{
					OnRotated();
				}
				_pos = Math.Max(0L, len - Backlog);
				_partial.Clear();
				if (_pos > 0)
				{
					SkipToLine(fs);
				}
			}
			if (len == _pos)
			{
				return;
			}
			fs.Position = _pos;
			byte[] buf = new byte[Math.Min(len - _pos, 4194304L)];
			int n = fs.Read(buf, 0, buf.Length);
			_pos += n;
			_partial.Append(Encoding.UTF8.GetString(buf, 0, n));
			string text = _partial.ToString();
			int last = text.LastIndexOf('\n');
			if (last >= 0)
			{
				_partial.Clear().Append(text, last + 1, text.Length - last - 1);
				string[] array = text.AsSpan(0, last).ToString().Split('\n');
				foreach (string line in array)
				{
					OnLine(line.TrimEnd('\r'));
				}
			}
		}

		private void SkipToLine(FileStream fs)
		{
			fs.Position = _pos;
			int b;
			while ((b = fs.ReadByte()) >= 0)
			{
				_pos++;
				if (b == 10)
				{
					break;
				}
			}
		}

		protected virtual void OnRotated()
		{
		}

		protected abstract void OnLine(string line);
	}

	private sealed class DiscordLog : TailLog
	{
		private bool _awaitConn;

		public bool Streaming { get; private set; }

		public DateTime Since { get; private set; }

		public string? Source { get; private set; }

		public string? Own { get; private set; }

		public DiscordLog(string file)
			: base(file)
		{
		}

		public void Reset()
		{
			Streaming = false;
			Own = null;
			_awaitConn = false;
		}

		protected override void OnLine(string line)
		{
			if (line.Length < 26 || line[0] != '[')
			{
				return;
			}
			if (line.Contains("[startStreamWithSource]"))
			{
				Streaming = true;
				Own = null;
				_awaitConn = true;
				Since = Stamp(line);
				Match m = SourceNameRx.Match(line);
				Source = (m.Success ? m.Groups[1].Value : null);
			}
			else if (line.Contains("[Connection(stream)] capturing "))
			{
				if (!Streaming)
				{
					Streaming = true;
					Own = null;
					_awaitConn = false;
				}
				Since = Stamp(line);
				if (Source == null)
				{
					string text = (Source = (line.Contains("capturing desktop") ? "экран" : "окно"));
				}
			}
			else
			{
				if (!line.Contains("RTCConnection("))
				{
					return;
				}
				Match c = StreamConnRx.Match(line);
				if (!c.Success)
				{
					return;
				}
				string value = c.Groups[1].Value;
				string value2 = c.Groups[2].Value;
				string rest = c.Groups[3].Value;
				string kind = value2;
				string id = value;
				if (kind == "default")
				{
					if (Streaming && rest.StartsWith("Destroy RTCConnection"))
					{
						Reset();
					}
				}
				else if (Streaming)
				{
					if (Own == null && ((_awaitConn && rest.StartsWith("Connecting to RTC server")) || (!_awaitConn && rest.StartsWith("Remote media sink wants"))))
					{
						Own = id;
						_awaitConn = false;
					}
					else if (id == Own && rest.StartsWith("Destroy RTCConnection"))
					{
						Reset();
					}
				}
			}
		}

		private static DateTime Stamp(string line)
		{
			if (!DateTime.TryParseExact(line.AsSpan(1, 23), "yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var t))
			{
				return DateTime.Now;
			}
			return t;
		}
	}

	private sealed class ObsLog : TailLog
	{
		public bool Streaming { get; private set; }

		public bool Recording { get; private set; }

		public DateTime Since { get; private set; }

		protected override long Backlog => 8388608L;

		public ObsLog(string file)
			: base(file)
		{
		}

		protected override void OnLine(string line)
		{
			if (line.Contains("===="))
			{
				if (line.Contains("Streaming Start"))
				{
					Streaming = true;
					Since = DateTime.Now;
				}
				else if (line.Contains("Streaming Stop"))
				{
					Streaming = false;
				}
				else if (line.Contains("Recording Start"))
				{
					Recording = true;
					Since = DateTime.Now;
				}
				else if (line.Contains("Recording Stop"))
				{
					Recording = false;
				}
			}
		}
	}

	private const string WgcKey = "Software\\Microsoft\\Windows\\CurrentVersion\\CapabilityAccessManager\\ConsentStore\\graphicsCaptureProgrammatic";

	private static readonly string[] DiscordFlavors = new string[4] { "discord", "discordcanary", "discordptb", "discorddevelopment" };

	private static readonly HashSet<string> DiscordExe = new HashSet<string>(new _003C_003Ez__ReadOnlyArray<string>(new string[4] { "Discord", "DiscordCanary", "DiscordPTB", "DiscordDevelopment" }), StringComparer.OrdinalIgnoreCase);

	private static readonly HashSet<string> OwnExe = new HashSet<string>(new _003C_003Ez__ReadOnlyArray<string>(new string[3] { "OmniDesk", "OmniDesk.Backend", "electron" }), StringComparer.OrdinalIgnoreCase);

	private static readonly Regex StreamConnRx = new Regex("\\[RTCConnection\\((\\d+), (stream|default)\\)\\] (.*)$", RegexOptions.Compiled);

	private static readonly Regex SourceNameRx = new Regex("and name (.*?) and pid", RegexOptions.Compiled);

	private readonly object _lock = new object();

	private readonly Dictionary<string, DiscordLog> _discord = new Dictionary<string, DiscordLog>();

	private readonly Dictionary<string, ObsLog> _obs = new Dictionary<string, ObsLog>();

	private readonly AutoResetEvent _wake = new AutoResetEvent(initialState: false);

	private Config _cfg = new Config();

	private bool _suppressed;

	private bool _lastDetected;

	private DateTime? _detectGoneAt;

	private List<Signal> _signals = new List<Signal>();

	private string _lastKey = "";

	public bool Active
	{
		get
		{
			lock (_lock)
			{
				return _cfg.Manual || (_cfg.Auto && _lastDetected && !_suppressed);
			}
		}
	}

	public object State()
	{
		lock (_lock)
		{
			return new
			{
				active = (_cfg.Manual || (_cfg.Auto && _lastDetected && !_suppressed)),
				manual = _cfg.Manual,
				auto = _cfg.Auto,
				detected = _lastDetected,
				suppressed = _suppressed,
				signals = _signals
			};
		}
	}

	public object Toggle()
	{
		return Set(!Active);
	}

	public object Set(bool on)
	{
		bool manual;
		lock (_lock)
		{
			if (on)
			{
				manual = true;
				_suppressed = false;
			}
			else
			{
				manual = false;
				_suppressed = _lastDetected;
			}
		}
		if (manual != _cfg.Manual)
		{
			settings.Patch(new JsonObject { ["streamer"] = new JsonObject { ["manual"] = manual } });
		}
		else
		{
			Publish(force: true);
		}
		return State();
	}

	protected override Task ExecuteAsync(CancellationToken ct)
	{
		LoadConfig();
		settings.Changed += (JsonObject _) =>
		{
			LoadConfig();
			_wake.Set();
		};
		Thread t = new Thread(() =>
		{
			Loop(ct);
		})
		{
			IsBackground = true,
			Name = "streamer",
			Priority = ThreadPriority.BelowNormal
		};
		t.Start();
		return Task.CompletedTask;
	}

	private void LoadConfig()
	{
		JsonObject s = settings.At("streamer") as JsonObject;
		lock (_lock)
		{
			_cfg = new Config
			{
				Manual = B("manual", def: false),
				Auto = B("auto", def: true),
				Discord = B("discord", def: true),
				Obs = B("obs", def: true),
				AnyCapture = B("anyCapture", def: false)
			};
		}
		Publish();
		bool B(string k, bool def)
		{
			if (!(s?[k] is JsonValue v) || !v.TryGetValue<bool>(out var b))
			{
				return def;
			}
			return b;
		}
	}

	private void Loop(CancellationToken ct)
	{
		while (!ct.IsCancellationRequested)
		{
			Config cfg = _cfg;
			bool watching = cfg.Auto && (cfg.Discord || cfg.Obs || cfg.AnyCapture);
			try
			{
				if (watching)
				{
					Detect(cfg);
				}
				else
				{
					lock (_lock)
					{
						_signals = new List<Signal>();
						_lastDetected = false;
						_suppressed = false;
					}
				}
				Publish();
			}
			catch (Exception ex)
			{
				Log.Error("Режим стримера: обнаружение", ex);
			}
			WaitHandle.WaitAny(new WaitHandle[2] { _wake, ct.WaitHandle }, watching ? 1000 : 5000);
		}
	}

	private void Publish(bool force = false)
	{
		object state = State();
		string key = JsonSerializer.Serialize(state, Json.Options);
		if (force || !(key == _lastKey))
		{
			_lastKey = key;
			hub.Publish("streamer.changed", state);
		}
	}

	private void Detect(Config cfg)
	{
		lock (_discord)
		{
			DetectLocked(cfg);
		}
	}

	private void DetectLocked(Config cfg)
	{
		List<Signal> signals = new List<Signal>();
		Dictionary<string, DateTime> procs = RunningStarts();
		List<WgcUse> wgc = ReadWgc();
		if (cfg.Discord)
		{
			string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
			string[] discordFlavors = DiscordFlavors;
			foreach (string flavor in discordFlavors)
			{
				string file = Path.Combine(appData, flavor, "logs", "renderer_js.log");
				if (!File.Exists(file))
				{
					continue;
				}
				if (!_discord.TryGetValue(file, out DiscordLog log))
				{
					log = (_discord[file] = new DiscordLog(file));
				}
				log.Poll();
				string exe = flavor switch
				{
					"discordcanary" => "DiscordCanary", 
					"discordptb" => "DiscordPTB", 
					"discorddevelopment" => "DiscordDevelopment", 
					_ => "Discord", 
				};
				string name = flavor switch
				{
					"discordcanary" => "Discord Canary", 
					"discordptb" => "Discord PTB", 
					"discorddevelopment" => "Discord Dev", 
					_ => "Discord", 
				};
				if (!log.Streaming)
				{
					continue;
				}
				if (!procs.TryGetValue(exe, out var started) || log.Since < started.AddSeconds(-5.0))
				{
					log.Reset();
					continue;
				}
				WgcUse w = (from x in wgc
					where x.Exe.Equals(exe, StringComparison.OrdinalIgnoreCase)
					orderby x.Start descending
					select x).FirstOrDefault();
				if ((object)w != null && !w.Active && w.Start >= log.Since.AddSeconds(-3.0) && w.Stop > w.Start && DateTime.Now - w.Stop > TimeSpan.FromSeconds(3L))
				{
					log.Reset();
				}
				else
				{
					signals.Add(new Signal(flavor, name, "stream", log.Source, log.Since));
				}
			}
		}
		foreach (WgcUse w2 in wgc.Where((WgcUse x) => x.Active))
		{
			bool num;
			if (!w2.Packaged)
			{
				if (!procs.TryGetValue(w2.Exe, out var started2))
				{
					continue;
				}
				num = w2.Start < started2.AddSeconds(-5.0);
			}
			else
			{
				num = DateTime.Now - w2.Start > TimeSpan.FromHours(12);
			}
			if (num || OwnExe.Contains(w2.Exe))
			{
				continue;
			}
			bool isDiscord = DiscordExe.Contains(w2.Exe);
			bool isObs = w2.Exe.StartsWith("obs", StringComparison.OrdinalIgnoreCase);
			if (!(isDiscord ? (!cfg.Discord) : (isObs ? (!cfg.Obs) : (!cfg.AnyCapture))))
			{
				string id;
				if (isDiscord)
				{
					id = w2.Exe.ToLowerInvariant();
				}
				else
				{
					id = (isObs ? "obs" : ("capture:" + w2.Exe.ToLowerInvariant()));
				}
				if (!signals.Any((Signal s) => s.Id == id))
				{
					List<Signal> list = signals;
					string id2 = id;
					string app;
					if (isDiscord)
					{
						app = (w2.Exe.Equals("Discord", StringComparison.OrdinalIgnoreCase) ? "Discord" : w2.Exe);
					}
					else
					{
						app = (isObs ? "OBS Studio" : w2.Exe);
					}
					list.Add(new Signal(id2, app, "capture", "захват экрана", w2.Start));
				}
			}
		}
		if (cfg.Obs)
		{
			string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "obs-studio", "logs");
			FileInfo newest = (Directory.Exists(dir) ? (from f in new DirectoryInfo(dir).GetFiles("*.txt")
				orderby f.LastWriteTimeUtc descending
				select f).FirstOrDefault() : null);
			if (newest != null)
			{
				if (!_obs.TryGetValue(newest.FullName, out ObsLog log2))
				{
					_obs.Clear();
					log2 = (_obs[newest.FullName] = new ObsLog(newest.FullName));
				}
				log2.Poll();
				if (procs.Keys.Any((string k) => k.StartsWith("obs", StringComparison.OrdinalIgnoreCase)) && (log2.Streaming || log2.Recording) && !signals.Any((Signal s) => s.Id == "obs"))
				{
					signals.Add(new Signal("obs", "OBS Studio", log2.Streaming ? "stream" : "record", log2.Streaming ? "трансляция" : "запись", log2.Since));
				}
			}
		}
		lock (_lock)
		{
			_signals = signals;
			bool detected = signals.Count > 0;
			if (detected)
			{
				_detectGoneAt = null;
			}
			else
			{
				DateTime valueOrDefault = _detectGoneAt.GetValueOrDefault();
				if (!_detectGoneAt.HasValue)
				{
					valueOrDefault = DateTime.Now;
					_detectGoneAt = valueOrDefault;
				}
				if (_suppressed)
				{
					valueOrDefault = DateTime.Now;
					DateTime? detectGoneAt = _detectGoneAt;
					if (valueOrDefault - detectGoneAt >= TimeSpan.FromSeconds(6L))
					{
						_suppressed = false;
					}
				}
			}
			_lastDetected = detected;
		}
	}

	public object Probe()
	{
		Os.RequireWindows("Отладка стримера");
		Dictionary<string, DateTime> procs = RunningStarts();
		lock (_discord)
		{
			return new
			{
				state = State(),
				wgc = (from w in (from w in ReadWgc()
						orderby w.Start descending
						select w).Take(12)
					select new
					{
						Exe = w.Exe,
						Path = w.Path,
						Start = w.Start,
						stop = (w.Active ? ((DateTime?)null) : new DateTime?(w.Stop)),
						Active = w.Active,
						running = procs.ContainsKey(w.Exe)
					}).ToList(),
				discordLogs = _discord.Values.Select((DiscordLog d) => new { d.File, d.Streaming, d.Since, d.Source, d.Own }).ToList(),
				obsLogs = _obs.Values.Select((ObsLog o) => new { o.File, o.Streaming, o.Recording }).ToList()
			};
		}
	}

	private static Dictionary<string, DateTime> RunningStarts()
	{
		Dictionary<string, DateTime> map = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
		Process[] processes = Process.GetProcesses();
		foreach (Process p in processes)
		{
			try
			{
				string name = p.ProcessName;
				DateTime start;
				try
				{
					start = p.StartTime;
				}
				catch
				{
					start = DateTime.MinValue;
				}
				if (!map.TryGetValue(name, out var cur) || start < cur)
				{
					map[name] = start;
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
		return map;
	}

	private static List<WgcUse> ReadWgc()
	{
		List<WgcUse> list = new List<WgcUse>();
		using (RegistryKey root = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\CapabilityAccessManager\\ConsentStore\\graphicsCaptureProgrammatic"))
		{
			if (root == null)
			{
				return list;
			}
			string[] subKeyNames = root.GetSubKeyNames();
			foreach (string name in subKeyNames)
			{
				using RegistryKey k = root.OpenSubKey(name);
				if (k == null)
				{
					continue;
				}
				if (name == "NonPackaged")
				{
					string[] subKeyNames2 = k.GetSubKeyNames();
					foreach (string sub in subKeyNames2)
					{
						using RegistryKey e = k.OpenSubKey(sub);
						if (e != null)
						{
							Add(e, sub);
						}
					}
				}
				else
				{
					Add(k, name);
				}
			}
			return list;
		}
		void Add(RegistryKey registryKey, string path)
		{
			if (registryKey.GetValue("LastUsedTimeStart") is long start && start > 0)
			{
				long stop = ((registryKey.GetValue("LastUsedTimeStop") is long s) ? s : 0);
				string exe = Path.GetFileNameWithoutExtension(path.Replace('#', '\\'));
				if (!path.Contains('#'))
				{
					exe = path.Split('_')[0];
				}
				list.Add(new WgcUse(exe, path.Replace('#', '\\'), DateTime.FromFileTime(start), (stop > 0) ? DateTime.FromFileTime(stop) : DateTime.MinValue, stop == 0, !path.Contains('#')));
			}
		}
	}
}
