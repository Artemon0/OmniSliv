using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.WebSockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Generated;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Hosting;
using OmniDesk.Core;
using OmniDesk.Linux;

namespace OmniDesk.Services;

public sealed class KeyStatsService(AppPaths paths, SettingsService settings, EventHub hub) : IHostedService
{
	public sealed class Day
	{
		public Dictionary<int, long> K { get; set; } = new Dictionary<int, long>();

		public long[] H { get; set; } = new long[24];

		public Dictionary<string, long> Apps { get; set; } = new Dictionary<string, long>();

		public long Keys { get; set; }

		public long Clicks { get; set; }

		public long Wheel { get; set; }

		public double Dist { get; set; }

		public int Peak { get; set; }
	}

	public sealed class Record
	{
		public long N { get; set; }

		public string? At { get; set; }
	}

	public sealed class Data
	{
		public int Version { get; set; } = 1;

		public string? Since { get; set; }

		public Dictionary<string, Day> Days { get; set; } = new Dictionary<string, Day>();

		public Dictionary<string, Record> Records { get; set; } = new Dictionary<string, Record>();
	}

	private sealed record Cfg(bool Count, bool Injected, double Dpi, bool Sound, string Mode, bool MuteFs, bool Mouse, bool Release, HashSet<string> MuteApps);

	public sealed record ImportBody(string Path);

	public sealed record ResetBody(string? Range);

	private delegate nint WndProc(nint hwnd, uint msg, nint wParam, nint lParam);

	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	private struct WndClassEx
	{
		public uint Size;

		public uint Style;

		public nint WndProc;

		public int ClsExtra;

		public int WndExtra;

		public nint Instance;

		public nint Icon;

		public nint Cursor;

		public nint Background;

		public string? MenuName;

		public string ClassName;

		public nint IconSm;
	}

	private struct RawInputDevice
	{
		public ushort UsagePage;

		public ushort Usage;

		public uint Flags;

		public nint Target;
	}

	private struct RawInputHeader
	{
		public uint Type;

		public uint Size;

		public nint Device;

		public nint WParam;
	}

	private struct RawKeyboard
	{
		public ushort MakeCode;

		public ushort Flags;

		public ushort Reserved;

		public ushort VKey;

		public uint Message;

		public uint Extra;
	}

	[StructLayout(LayoutKind.Explicit)]
	private struct RawMouse
	{
		[FieldOffset(0)]
		public ushort Flags;

		[FieldOffset(4)]
		public ushort ButtonFlags;

		[FieldOffset(6)]
		public ushort ButtonData;

		[FieldOffset(8)]
		public uint RawButtons;

		[FieldOffset(12)]
		public int LastX;

		[FieldOffset(16)]
		public int LastY;

		[FieldOffset(20)]
		public uint Extra;
	}

	private struct Msg
	{
		public nint Hwnd;

		public uint Message;

		public nint WParam;

		public nint LParam;

		public uint Time;

		public int X;

		public int Y;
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

	public const int NumEnter = 269;

	public const int WheelUp = 257;

	public const int WheelDown = 258;

	public const int WheelLeft = 259;

	public const int WheelRight = 260;

	public const int MouseL = 1;

	public const int MouseR = 2;

	public const int MouseM = 4;

	public const int MouseX1 = 5;

	public const int MouseX2 = 6;

	private const int Codes = 512;

	private readonly object _gate = new object();

	private Data _data = new Data();

	private string _todayKey = "";

	private Day _today = new Day();

	private bool _dirty;

	private readonly bool[] _down = new bool[512];

	private readonly int[] _secKeys = new int[60];

	private readonly int[] _secClicks = new int[60];

	private long _sec;

	private volatile Cfg _cfg = new Cfg(Count: true, Injected: false, 800.0, Sound: false, "global", MuteFs: true, Mouse: false, Release: true, new HashSet<string>());

	private nint _fg;

	private volatile string _app = "";

	private volatile bool _own;

	private volatile bool _fullscreen;

	private readonly Dictionary<uint, string> _pidNames = new Dictionary<uint, string>();

	private static readonly int UiPid = (int.TryParse(Environment.GetEnvironmentVariable("OMNI_PARENT_PID"), out var pid) ? pid : (-1));

	private readonly ConcurrentDictionary<Guid, Channel<string>> _sinks = new ConcurrentDictionary<Guid, Channel<string>>();

	private Thread? _thread;

	private uint _threadId;

	private Timer? _ticker;

	private WndProc? _wndProc;

	private LinuxEvdev? _evdev;

	private long _fgCheckedAt;

	private readonly nint _buf = Marshal.AllocHGlobal(256);

	private int _saveIn = 30;

	private string _lastLive = "";

	private static readonly Dictionary<int, string> Names = new Dictionary<int, string>
	{
		[8] = "Backspace",
		[9] = "Tab",
		[13] = "Enter",
		[269] = "Num Enter",
		[19] = "Pause",
		[20] = "CapsLock",
		[27] = "Esc",
		[32] = "Space",
		[33] = "PageUp",
		[34] = "PageDown",
		[35] = "End",
		[36] = "Home",
		[37] = "Left",
		[38] = "Up",
		[39] = "Right",
		[40] = "Down",
		[44] = "PrintScreen",
		[45] = "Insert",
		[46] = "Delete",
		[91] = "LWin",
		[92] = "RWin",
		[93] = "Menu",
		[106] = "Num *",
		[107] = "Num +",
		[109] = "Num -",
		[110] = "Num .",
		[111] = "Num /",
		[144] = "NumLock",
		[145] = "ScrollLock",
		[160] = "LShift",
		[161] = "RShift",
		[162] = "LCtrl",
		[163] = "RCtrl",
		[164] = "LAlt",
		[165] = "RAlt",
		[166] = "Browser Back",
		[167] = "Browser Forward",
		[172] = "Browser Home",
		[173] = "Mute",
		[174] = "Volume Down",
		[175] = "Volume Up",
		[176] = "Next Track",
		[177] = "Prev Track",
		[178] = "Stop",
		[179] = "Play/Pause",
		[180] = "Mail",
		[181] = "Media",
		[182] = "App1",
		[183] = "App2",
		[186] = ";",
		[187] = "=",
		[188] = ",",
		[189] = "-",
		[190] = ".",
		[191] = "/",
		[192] = "`",
		[219] = "[",
		[220] = "\\",
		[221] = "]",
		[222] = "'",
		[226] = "\\ (ISO)",
		[1] = "Mouse Left",
		[2] = "Mouse Right",
		[4] = "Mouse Middle",
		[5] = "Mouse X1",
		[6] = "Mouse X2",
		[257] = "Wheel Up",
		[258] = "Wheel Down",
		[259] = "Wheel Left",
		[260] = "Wheel Right"
	};

	private string File_ => Path.Combine(paths.Data, "keystats.json");

	private string PacksDir => paths.Sub("keysounds");

	public bool Active { get; private set; }

	public string? LinuxError { get; private set; }

	private static bool IsMouse(int code)
	{
		if ((uint)(code - 1) <= 1u || (uint)(code - 4) <= 2u)
		{
			return true;
		}
		return false;
	}

	private static bool IsWheel(int code)
	{
		if (code >= 257)
		{
			return code <= 260;
		}
		return false;
	}

	public HashSet<int> SeenKeys()
	{
		lock (_gate)
		{
			return _data.Days.Values.SelectMany((Day d) => d.K.Keys).ToHashSet();
		}
	}

	public Task StartAsync(CancellationToken ct)
	{
		Load();
		ReadCfg();
		settings.Changed += (JsonObject _) =>
		{
			ReadCfg();
		};
		if (!OperatingSystem.IsWindows())
		{
			_evdev = new LinuxEvdev(OnEvdev);
			Active = _evdev.Devices > 0;
			LinuxError = _evdev.Error;
			if (!Active)
			{
				Log.Info("Счётчик клавиш: " + _evdev.Error);
			}
			_ticker = new Timer((object? _) =>
			{
				Tick();
			}, null, 1000, 1000);
			return Task.CompletedTask;
		}
		ManualResetEventSlim ready = new ManualResetEventSlim();
		_thread = new Thread(() =>
		{
			RawLoop(ready);
		})
		{
			IsBackground = true,
			Name = "keystats-raw",
			Priority = ThreadPriority.AboveNormal
		};
		_thread.Start();
		ready.Wait(3000);
		_ticker = new Timer((object? _) =>
		{
			Tick();
		}, null, 1000, 1000);
		return Task.CompletedTask;
	}

	public Task StopAsync(CancellationToken ct)
	{
		_ticker?.Dispose();
		_evdev?.Dispose();
		if (_threadId != 0)
		{
			PostThreadMessageW(_threadId, 18u, 0, 0);
		}
		Save();
		return Task.CompletedTask;
	}

	private void ReadCfg()
	{
		JsonObject k = settings.At("keys") as JsonObject;
		JsonObject s = settings.At("keysound") as JsonObject;
		HashSet<string> mute = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		if (s?["muteApps"] is JsonArray arr)
		{
			foreach (JsonNode a in arr)
			{
				if (a is JsonValue v && v.TryGetValue<string>(out string name) && !string.IsNullOrWhiteSpace(name))
				{
					mute.Add(Path.GetFileNameWithoutExtension(name.Trim()));
				}
			}
		}
		double dpi = ((k?["dpi"] is JsonValue dv && dv.TryGetValue<double>(out var d) && d > 50.0) ? d : 800.0);
		_cfg = new Cfg(B(k, "enabled", def: true), B(k, "countInjected", def: false), dpi, B(s, "enabled", def: false), s.Str("mode") ?? "global", B(s, "muteFullscreen", def: true), B(s, "mouse", def: false), B(s, "release", def: true), mute);
		static bool B(JsonObject? o, string key, bool def)
		{
			if (!(o?[key] is JsonValue v2) || !v2.TryGetValue<bool>(out var b))
			{
				return def;
			}
			return b;
		}
	}

	private void OnEvdev(int type, int code, int value)
	{
		Cfg cfg = _cfg;
		if (!cfg.Count && !cfg.Sound)
		{
			return;
		}
		if (type == 2)
		{
			if (!cfg.Count)
			{
				return;
			}
			switch (code)
			{
			case 6:
			case 8:
				if (value != 0)
				{
					int wc;
					if (code != 8)
					{
						wc = ((value > 0) ? 260 : 259);
					}
					else
					{
						wc = ((value > 0) ? 257 : 258);
					}
					int notches = Math.Abs(value);
					lock (_gate)
					{
						Today().K[wc] = Today().K.GetValueOrDefault(wc) + notches;
						_today.Wheel += notches;
						_dirty = true;
						break;
					}
				}
				break;
			case 0:
			case 1:
				lock (_gate)
				{
					Today().Dist += Math.Abs(value);
					_dirty = true;
					break;
				}
			}
		}
		else
		{
			if (value == 2)
			{
				return;
			}
			bool down = value == 1;
			int num;
			int b;
			int bit;
			switch (code)
			{
			case 272:
				num = 1;
				goto IL_0170;
			case 273:
				num = 2;
				goto IL_0170;
			case 274:
				num = 4;
				goto IL_0170;
			case 275:
				num = 5;
				goto IL_0170;
			case 276:
				{
					num = 6;
					goto IL_0170;
				}
				IL_0170:
				b = num;
				UpdateForegroundLinux();
				bit = (down ? 1 : 2);
				Btn(bit, 1, 2, b, cfg);
				return;
			}
			int vk = ((code == 96) ? 269 : LinuxInput.EvToVk.GetValueOrDefault(code));
			if (vk == 0 || vk >= 512)
			{
				return;
			}
			var (make, e0) = LinuxEvdev.Scan(code);
			if (!down)
			{
				if (_down[vk])
				{
					_down[vk] = false;
					if (cfg.Sound && cfg.Release)
					{
						Emit($"u,{vk},{make},{(e0 ? 1 : 0)}");
					}
				}
			}
			else if (!_down[vk])
			{
				_down[vk] = true;
				UpdateForegroundLinux();
				if (cfg.Count)
				{
					Count(vk, mouse: false);
				}
				if (cfg.Sound)
				{
					Emit($"d,{vk},{make},{(e0 ? 1 : 0)}");
				}
			}
		}
	}

	private void UpdateForegroundLinux()
	{
		long now = Environment.TickCount64;
		if (now - _fgCheckedAt < 300)
		{
			return;
		}
		_fgCheckedAt = now;
		if (!LinuxX11.Available)
		{
			return;
		}
		LinuxX11.Win a = LinuxX11.Active();
		if (a == null || a.Id == _fg)
		{
			return;
		}
		_fg = (nint)a.Id;
		_own = UiPid > 0 && a.Pid == UiPid;
		try
		{
			using Process p = Process.GetProcessById(a.Pid);
			_app = (_own ? "OmniDesk" : p.ProcessName);
		}
		catch
		{
			_app = "";
		}
		_fullscreen = LinuxX11.ActiveFullscreen();
	}

	private void RawLoop(ManualResetEventSlim ready)
	{
		try
		{
			_threadId = GetCurrentThreadId();
			_wndProc = Proc;
			nint hInst = GetModuleHandleW(null);
			WndClassEx cls = new WndClassEx
			{
				Size = (uint)Marshal.SizeOf<WndClassEx>(),
				WndProc = Marshal.GetFunctionPointerForDelegate(_wndProc),
				Instance = hInst,
				ClassName = "OmniDeskKeyStats"
			};
			RegisterClassExW(ref cls);
			nint hwnd = CreateWindowExW(0u, "OmniDeskKeyStats", "", 0u, 0, 0, 0, 0, -3, 0, hInst, 0);
			RawInputDevice[] devs = new RawInputDevice[2]
			{
				new RawInputDevice
				{
					UsagePage = 1,
					Usage = 6,
					Flags = 256u,
					Target = hwnd
				},
				new RawInputDevice
				{
					UsagePage = 1,
					Usage = 2,
					Flags = 256u,
					Target = hwnd
				}
			};
			Active = hwnd != 0 && RegisterRawInputDevices(devs, 2u, (uint)Marshal.SizeOf<RawInputDevice>());
			if (!Active)
			{
				Log.Error($"Raw Input для счётчика клавиш не зарегистрирован (ошибка {Marshal.GetLastWin32Error()})");
			}
		}
		catch (Exception ex)
		{
			Log.Error("Счётчик клавиш", ex);
		}
		finally
		{
			ready.Set();
		}
		Msg msg;
		while (GetMessageW(out msg, 0, 0u, 0u) > 0)
		{
			TranslateMessage(ref msg);
			DispatchMessageW(ref msg);
		}
	}

	private nint Proc(nint hwnd, uint msg, nint wParam, nint lParam)
	{
		if (msg == 255)
		{
			try
			{
				OnInput(lParam);
			}
			catch (Exception ex)
			{
				Log.Error("Raw Input", ex);
			}
		}
		return DefWindowProcW(hwnd, msg, wParam, lParam);
	}

	private unsafe void OnInput(nint hRaw)
	{
		uint size = 256u;
		uint hdr = (uint)sizeof(RawInputHeader);
		if (GetRawInputData(hRaw, 268435459u, _buf, ref size, hdr) == uint.MaxValue)
		{
			return;
		}
		RawInputHeader* h = (RawInputHeader*)_buf;
		Cfg cfg = _cfg;
		if ((!cfg.Count && !cfg.Sound) || (h->Device == 0 && !cfg.Injected))
		{
			return;
		}
		byte* p = (byte*)((nuint)_buf + (nuint)hdr);
		UpdateForeground();
		if (h->Type == 1)
		{
			RawKeyboard* kb = (RawKeyboard*)p;
			int vk = kb->VKey;
			int make = kb->MakeCode;
			int fl = kb->Flags;
			bool e0 = (fl & 2) != 0;
			bool up = (fl & 1) != 0;
			bool flag = ((vk == 0 || vk == 232 || vk == 255) ? true : false);
			if (flag || ((fl & 4) != 0 && vk != 19) || ((vk == 16) & e0))
			{
				return;
			}
			int code = Normalize(vk, make, e0);
			if (up)
			{
				if (_down[code])
				{
					_down[code] = false;
					if (cfg.Sound && cfg.Release)
					{
						Emit($"u,{code},{make},{(e0 ? 1 : 0)}");
					}
				}
			}
			else if (!_down[code])
			{
				_down[code] = true;
				if (cfg.Count)
				{
					Count(code, mouse: false);
				}
				if (cfg.Sound)
				{
					Emit($"d,{code},{make},{(e0 ? 1 : 0)}");
				}
			}
		}
		else
		{
			if (h->Type != 0)
			{
				return;
			}
			RawMouse* m = (RawMouse*)p;
			int bf = m->ButtonFlags;
			if (bf != 0)
			{
				Btn(bf, 1, 2, 1, cfg);
				Btn(bf, 4, 8, 2, cfg);
				Btn(bf, 16, 32, 4, cfg);
				Btn(bf, 64, 128, 5, cfg);
				Btn(bf, 256, 512, 6, cfg);
				if ((bf & 0xC00) != 0 && cfg.Count)
				{
					short delta = (short)m->ButtonData;
					int notches = Math.Max(1, Math.Abs(delta) / 120);
					int code2;
					if ((bf & 0x400) != 0)
					{
						code2 = ((delta > 0) ? 257 : 258);
					}
					else
					{
						code2 = ((delta > 0) ? 260 : 259);
					}
					lock (_gate)
					{
						Today().K[code2] = Today().K.GetValueOrDefault(code2) + notches;
						_today.Wheel += notches;
						_dirty = true;
					}
				}
			}
			if (cfg.Count && (m->LastX != 0 || m->LastY != 0) && (m->Flags & 1) == 0)
			{
				double d = Math.Sqrt((double)m->LastX * (double)m->LastX + (double)m->LastY * (double)m->LastY);
				lock (_gate)
				{
					Today().Dist += d;
					_dirty = true;
				}
			}
		}
	}

	private void Btn(int flags, int downBit, int upBit, int code, Cfg cfg)
	{
		if ((flags & downBit) != 0 && !_down[code])
		{
			_down[code] = true;
			if (cfg.Count)
			{
				Count(code, mouse: true);
			}
			if (cfg.Sound && cfg.Mouse)
			{
				Emit($"m,{code}");
			}
		}
		if ((flags & upBit) != 0 && _down[code])
		{
			_down[code] = false;
			if (cfg.Sound && cfg.Mouse && cfg.Release)
			{
				Emit($"n,{code}");
			}
		}
	}

	private static int Normalize(int vk, int make, bool e0)
	{
		switch (vk)
		{
		case 16:
			if (make != 54)
			{
				return 160;
			}
			return 161;
		case 17:
			if (!e0)
			{
				return 162;
			}
			return 163;
		case 18:
			if (!e0)
			{
				return 164;
			}
			return 165;
		case 13:
			if (!e0)
			{
				return 13;
			}
			return 269;
		default:
			if (!e0)
			{
				switch (vk)
				{
				case 45:
					return 96;
				case 35:
					return 97;
				case 40:
					return 98;
				case 34:
					return 99;
				case 37:
					return 100;
				case 12:
					return 101;
				case 39:
					return 102;
				case 36:
					return 103;
				case 38:
					return 104;
				case 33:
					return 105;
				case 46:
					return 110;
				}
			}
			return vk & 0xFF;
		}
	}

	private void Count(int code, bool mouse)
	{
		lock (_gate)
		{
			Day d = Today();
			d.K[code] = d.K.GetValueOrDefault(code) + 1;
			d.H[DateTime.Now.Hour]++;
			if (mouse)
			{
				d.Clicks++;
			}
			else
			{
				d.Keys++;
			}
			string app = _app;
			if (app.Length > 0)
			{
				d.Apps[app] = d.Apps.GetValueOrDefault(app) + 1;
			}
			Advance();
			int slot = (int)(_sec % 60);
			if (mouse)
			{
				_secClicks[slot]++;
			}
			else
			{
				_secKeys[slot]++;
			}
			_dirty = true;
		}
	}

	private Day Today()
	{
		string key = DateTime.Now.ToString("yyyy-MM-dd");
		if (key == _todayKey)
		{
			return _today;
		}
		_todayKey = key;
		if (!_data.Days.TryGetValue(key, out Day d))
		{
			d = (_data.Days[key] = new Day());
		}
		Data data = _data;
		if (data.Since == null)
		{
			string text = (data.Since = key);
		}
		return _today = d;
	}

	private void Advance()
	{
		long now = Environment.TickCount64 / 1000;
		if (now != _sec)
		{
			long steps = Math.Min(60L, now - _sec);
			for (long i = 1L; i <= steps; i++)
			{
				int s = (int)((_sec + i) % 60);
				_secKeys[s] = 0;
				_secClicks[s] = 0;
			}
			_sec = now;
		}
	}

	private void Emit(string line)
	{
		if (_sinks.IsEmpty)
		{
			return;
		}
		Cfg cfg = _cfg;
		if ((cfg.Mode == "omnidesk" && !_own) || (cfg.MuteFs && _fullscreen && !_own) || (cfg.MuteApps.Count > 0 && cfg.MuteApps.Contains(_app)))
		{
			return;
		}
		foreach (Channel<string> ch in _sinks.Values)
		{
			ch.Writer.TryWrite(line);
		}
	}

	private void UpdateForeground()
	{
		nint fg = GetForegroundWindow();
		if (fg != _fg)
		{
			_fg = fg;
			GetWindowThreadProcessId(fg, out var pid);
			_own = UiPid > 0 && pid == (uint)UiPid;
			_app = AppName(pid);
			_fullscreen = IsFullscreen(fg);
		}
	}

	private string AppName(uint pid)
	{
		if (pid == 0)
		{
			return "";
		}
		lock (_pidNames)
		{
			if (_pidNames.TryGetValue(pid, out string n))
			{
				return n;
			}
			if (_pidNames.Count > 500)
			{
				_pidNames.Clear();
			}
			string name = "";
			nint hp = OpenProcess(4096u, inherit: false, pid);
			if (hp != 0)
			{
				StringBuilder sb = new StringBuilder(1024);
				int len = sb.Capacity;
				if (QueryFullProcessImageNameW(hp, 0, sb, ref len))
				{
					name = Path.GetFileNameWithoutExtension(sb.ToString());
				}
				CloseHandle(hp);
			}
			if (UiPid > 0 && pid == (uint)UiPid)
			{
				name = "OmniDesk";
			}
			return _pidNames[pid] = name;
		}
	}

	private unsafe static bool IsFullscreen(nint hwnd)
	{
		if (hwnd == 0)
		{
			return false;
		}
		if (SHQueryUserNotificationState(out var st) == 0 && st == 3)
		{
			return true;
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

	private void Tick()
	{
		try
		{
			if (OperatingSystem.IsWindows())
			{
				nint fg = GetForegroundWindow();
				if (fg == _fg)
				{
					_fullscreen = IsFullscreen(fg);
				}
			}
			else if (LinuxX11.Available)
			{
				_fullscreen = LinuxX11.ActiveFullscreen();
			}
			object live;
			lock (_gate)
			{
				Advance();
				Day d = Today();
				int kpm = 0;
				int cpm = 0;
				for (int i = 0; i < 60; i++)
				{
					kpm += _secKeys[i];
					cpm += _secClicks[i];
				}
				if (kpm > d.Peak)
				{
					d.Peak = kpm;
				}
				if (kpm > (_data.Records.GetValueOrDefault("minute")?.N ?? 0))
				{
					_data.Records["minute"] = new Record
					{
						N = kpm,
						At = DateTime.Now.ToString("s")
					};
				}
				Record day = _data.Records.GetValueOrDefault("day");
				if (d.Keys > (day?.N ?? 0))
				{
					_data.Records["day"] = new Record
					{
						N = d.Keys,
						At = _todayKey
					};
				}
				Record cday = _data.Records.GetValueOrDefault("clicksDay");
				if (d.Clicks > (cday?.N ?? 0))
				{
					_data.Records["clicksDay"] = new Record
					{
						N = d.Clicks,
						At = _todayKey
					};
				}
				live = new
				{
					kpm = kpm,
					apm = kpm + cpm,
					today = d.Keys,
					clicks = d.Clicks,
					wheel = d.Wheel,
					meters = Meters(d.Dist),
					peak = d.Peak,
					app = _app,
					fullscreen = _fullscreen
				};
			}
			string json = JsonSerializer.Serialize(live, Json.Options);
			if (json != _lastLive)
			{
				_lastLive = json;
				hub.Publish("keys.live", live);
			}
			if (--_saveIn <= 0)
			{
				_saveIn = 30;
				Save();
			}
		}
		catch (Exception ex)
		{
			Log.Error("Счётчик клавиш: таймер", ex);
		}
	}

	private double Meters(double counts)
	{
		return Math.Round(counts / _cfg.Dpi * 0.0254, 2);
	}

	public object Live()
	{
		lock (_gate)
		{
			Advance();
			Day d = Today();
			int kpm = 0;
			int cpm = 0;
			for (int i = 0; i < 60; i++)
			{
				kpm += _secKeys[i];
				cpm += _secClicks[i];
			}
			return new
			{
				kpm = kpm,
				apm = kpm + cpm,
				today = d.Keys,
				clicks = d.Clicks,
				wheel = d.Wheel,
				meters = Meters(d.Dist),
				peak = d.Peak,
				app = _app,
				fullscreen = _fullscreen,
				active = Active,
				hint = LinuxError
			};
		}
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
			Log.Error("keystats.json не прочитан — начинаем заново (старый файл сохранён как .bad)", ex);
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
			Log.Error("keystats.json не сохранён", ex);
		}
	}

	private static (DateTime From, DateTime To) Range(string range)
	{
		DateTime t = DateTime.Today;
		return range switch
		{
			"today" => (From: t, To: t), 
			"yesterday" => (From: t.AddDays(-1.0), To: t.AddDays(-1.0)), 
			"week" => (From: t.AddDays(-6.0), To: t), 
			"month" => (From: t.AddDays(-29.0), To: t), 
			"year" => (From: t.AddDays(-364.0), To: t), 
			_ => (From: DateTime.MinValue, To: t), 
		};
	}

	public object Stats(string? range)
	{
		if (range == null)
		{
			range = "today";
		}
		var (from, to) = Range(range);
		lock (_gate)
		{
			Today();
			Dictionary<int, long> perKey = new Dictionary<int, long>();
			Dictionary<string, long> apps = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
			long[] hours = new long[24];
			long[][] week = new long[7][];
			for (int i = 0; i < 7; i++)
			{
				week[i] = new long[24];
			}
			List<object> days = new List<object>();
			long keys = 0L;
			long clicks = 0L;
			long wheel = 0L;
			double dist = 0.0;
			int peak = 0;
			foreach (KeyValuePair<string, Day> item in _data.Days.OrderBy((KeyValuePair<string, Day> x) => x.Key, StringComparer.Ordinal))
			{
				item.Deconstruct(out var key, out var value);
				string key2 = key;
				Day d = value;
				if (!DateTime.TryParse(key2, out var date) || date < from || date > to)
				{
					continue;
				}
				long value2;
				foreach (KeyValuePair<int, long> item2 in d.K)
				{
					item2.Deconstruct(out var key3, out value2);
					int c = key3;
					long n = value2;
					perKey[c] = perKey.GetValueOrDefault(c) + n;
				}
				foreach (KeyValuePair<string, long> app in d.Apps)
				{
					app.Deconstruct(out key, out value2);
					string a = key;
					long n2 = value2;
					apps[a] = apps.GetValueOrDefault(a) + n2;
				}
				int wd = (int)(date.DayOfWeek + 6) % 7;
				for (int hr = 0; hr < 24; hr++)
				{
					hours[hr] += d.H[hr];
					week[wd][hr] += d.H[hr];
				}
				keys += d.Keys;
				clicks += d.Clicks;
				wheel += d.Wheel;
				dist += d.Dist;
				peak = Math.Max(peak, d.Peak);
				days.Add(new
				{
					date = key2,
					keys = d.Keys,
					clicks = d.Clicks,
					meters = Meters(d.Dist)
				});
			}
			var top = from x in (from x in perKey
					where !IsMouse(x.Key) && !IsWheel(x.Key)
					orderby x.Value descending
					select x).Take(10)
				select new
				{
					code = x.Key,
					name = KeyName(x.Key),
					n = x.Value
				};
			return new
			{
				range = range,
				from = ((from == DateTime.MinValue) ? _data.Since : from.ToString("yyyy-MM-dd")),
				to = to.ToString("yyyy-MM-dd"),
				keys = keys,
				clicks = clicks,
				wheel = wheel,
				meters = Meters(dist),
				peak = peak,
				perKey = perKey.ToDictionary((KeyValuePair<int, long> x) => x.Key.ToString(), (KeyValuePair<int, long> x) => x.Value),
				top = top,
				apps = from x in apps.OrderByDescending((KeyValuePair<string, long> x) => x.Value).Take(40)
					select new
					{
						app = x.Key,
						n = x.Value
					},
				hours = hours,
				week = week,
				days = days,
				records = _data.Records,
				since = _data.Since,
				live = Live()
			};
		}
	}

	public object Reset(string? range)
	{
		lock (_gate)
		{
			if (range == "today")
			{
				_data.Days.Remove(DateTime.Now.ToString("yyyy-MM-dd"));
			}
			else
			{
				_data = new Data();
			}
			_todayKey = "";
			Array.Clear(_secKeys);
			Array.Clear(_secClicks);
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
		StringBuilder sb = new StringBuilder();
		sb.AppendLine("date,type,name,code,count");
		lock (_gate)
		{
			foreach (KeyValuePair<string, Day> item in _data.Days.OrderBy((KeyValuePair<string, Day> x) => x.Key, StringComparer.Ordinal))
			{
				item.Deconstruct(out var key, out var value);
				string date = key;
				Day d = value;
				StringBuilder stringBuilder = sb;
				StringBuilder stringBuilder2 = stringBuilder;
				StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(13, 2, stringBuilder);
				handler.AppendFormatted(date);
				handler.AppendLiteral(",total,keys,,");
				handler.AppendFormatted(d.Keys);
				stringBuilder2.AppendLine(ref handler);
				stringBuilder = sb;
				StringBuilder stringBuilder3 = stringBuilder;
				handler = new StringBuilder.AppendInterpolatedStringHandler(15, 2, stringBuilder);
				handler.AppendFormatted(date);
				handler.AppendLiteral(",total,clicks,,");
				handler.AppendFormatted(d.Clicks);
				stringBuilder3.AppendLine(ref handler);
				stringBuilder = sb;
				StringBuilder stringBuilder4 = stringBuilder;
				handler = new StringBuilder.AppendInterpolatedStringHandler(14, 2, stringBuilder);
				handler.AppendFormatted(date);
				handler.AppendLiteral(",total,wheel,,");
				handler.AppendFormatted(d.Wheel);
				stringBuilder4.AppendLine(ref handler);
				stringBuilder = sb;
				StringBuilder stringBuilder5 = stringBuilder;
				handler = new StringBuilder.AppendInterpolatedStringHandler(16, 2, stringBuilder);
				handler.AppendFormatted(date);
				handler.AppendLiteral(",total,mouse_m,,");
				handler.AppendFormatted(Meters(d.Dist).ToString(CultureInfo.InvariantCulture));
				stringBuilder5.AppendLine(ref handler);
				for (int hr = 0; hr < 24; hr++)
				{
					if (d.H[hr] > 0)
					{
						stringBuilder = sb;
						StringBuilder stringBuilder6 = stringBuilder;
						handler = new StringBuilder.AppendInterpolatedStringHandler(8, 3, stringBuilder);
						handler.AppendFormatted(date);
						handler.AppendLiteral(",hour,");
						handler.AppendFormatted(hr, "00");
						handler.AppendLiteral(",,");
						handler.AppendFormatted(d.H[hr]);
						stringBuilder6.AppendLine(ref handler);
					}
				}
				long value2;
				foreach (KeyValuePair<int, long> item2 in d.K.OrderBy((KeyValuePair<int, long> x) => x.Key))
				{
					item2.Deconstruct(out var key2, out value2);
					int c = key2;
					long n = value2;
					stringBuilder = sb;
					StringBuilder stringBuilder7 = stringBuilder;
					handler = new StringBuilder.AppendInterpolatedStringHandler(7, 4, stringBuilder);
					handler.AppendFormatted(date);
					handler.AppendLiteral(",key,");
					handler.AppendFormatted(Csv(KeyName(c)));
					handler.AppendLiteral(",");
					handler.AppendFormatted(c);
					handler.AppendLiteral(",");
					handler.AppendFormatted(n);
					stringBuilder7.AppendLine(ref handler);
				}
				foreach (KeyValuePair<string, long> item3 in d.Apps.OrderByDescending((KeyValuePair<string, long> x) => x.Value))
				{
					item3.Deconstruct(out key, out value2);
					string a = key;
					long n2 = value2;
					stringBuilder = sb;
					StringBuilder stringBuilder8 = stringBuilder;
					handler = new StringBuilder.AppendInterpolatedStringHandler(7, 3, stringBuilder);
					handler.AppendFormatted(date);
					handler.AppendLiteral(",app,");
					handler.AppendFormatted(Csv(a));
					handler.AppendLiteral(",,");
					handler.AppendFormatted(n2);
					stringBuilder8.AppendLine(ref handler);
				}
			}
		}
		return sb.ToString();
	}

	private static string Csv(string s)
	{
		if (!s.Contains(',') && !s.Contains('"'))
		{
			return s;
		}
		return "\"" + s.Replace("\"", "\"\"") + "\"";
	}

	public static string KeyName(int code)
	{
		if (Names.TryGetValue(code, out string n))
		{
			return n;
		}
		bool flag;
		switch (code)
		{
		case 48:
		case 49:
		case 50:
		case 51:
		case 52:
		case 53:
		case 54:
		case 55:
		case 56:
		case 57:
		case 65:
		case 66:
		case 67:
		case 68:
		case 69:
		case 70:
		case 71:
		case 72:
		case 73:
		case 74:
		case 75:
		case 76:
		case 77:
		case 78:
		case 79:
		case 80:
		case 81:
		case 82:
		case 83:
		case 84:
		case 85:
		case 86:
		case 87:
		case 88:
		case 89:
		case 90:
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (flag)
		{
			return ((char)code).ToString();
		}
		if (code >= 96 && code <= 105)
		{
			return $"Num {code - 96}";
		}
		if (code >= 112 && code <= 135)
		{
			return $"F{code - 111}";
		}
		return $"0x{code:X2}";
	}

	private static string SafeId(string s)
	{
		string id = new string(s.Where((char c) =>
		{
			bool flag = char.IsLetterOrDigit(c);
			bool flag2 = flag;
			if (!flag2)
			{
				bool flag3 = ((c == '-' || c == '_') ? true : false);
				flag2 = flag3;
			}
			return flag2;
		}).ToArray());
		if (!string.IsNullOrEmpty(id))
		{
			return id.Substring(0, Math.Min(48, id.Length));
		}
		return "pack";
	}

	public List<object> Packs()
	{
		List<object> list = new List<object>();
		string[] directories = Directory.GetDirectories(PacksDir);
		foreach (string dir in directories)
		{
			try
			{
				JsonNode cfg = JsonNode.Parse(File.ReadAllText(Path.Combine(dir, "config.json")));
				list.Add(new
				{
					id = Path.GetFileName(dir),
					name = (cfg.Str("name") ?? Path.GetFileName(dir)),
					type = (cfg.Str("key_define_type") ?? "single")
				});
			}
			catch
			{
			}
		}
		return list;
	}

	public object ImportPack(string path)
	{
		if (string.IsNullOrWhiteSpace(path))
		{
			throw new ApiException("Не указан путь");
		}
		string tmp = null;
		string src;
		if (File.Exists(path) && path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
		{
			tmp = Path.Combine(Path.GetTempPath(), "omni-pack-" + Guid.NewGuid().ToString("N"));
			ZipFile.ExtractToDirectory(path, tmp);
			src = tmp;
		}
		else if (Directory.Exists(path))
		{
			src = path;
		}
		else
		{
			if (!File.Exists(path) || !Path.GetFileName(path).Equals("config.json", StringComparison.OrdinalIgnoreCase))
			{
				throw new ApiException("Выберите папку набора Mechvibes, его config.json или .zip");
			}
			src = Path.GetDirectoryName(path);
		}
		try
		{
			string config = (from text in Directory.GetFiles(src, "config.json", SearchOption.AllDirectories)
				orderby text.Length
				select text).FirstOrDefault() ?? throw new ApiException("В наборе нет config.json (формат Mechvibes)");
			string root = Path.GetDirectoryName(config);
			JsonObject node = (JsonNode.Parse(File.ReadAllText(config)) as JsonObject) ?? throw new ApiException("config.json повреждён");
			if (!(node["defines"] is JsonObject))
			{
				throw new ApiException("В config.json нет раздела defines — это не набор Mechvibes");
			}
			string name = node.Str("name") ?? Path.GetFileName(root);
			string id = SafeId(node.Str("id") ?? name);
			string dest = Path.Combine(PacksDir, id);
			if (Directory.Exists(dest))
			{
				Directory.Delete(dest, recursive: true);
			}
			Directory.CreateDirectory(dest);
			long total = 0L;
			string[] files = Directory.GetFiles(root, "*", SearchOption.AllDirectories);
			foreach (string f in files)
			{
				bool flag;
				switch (Path.GetExtension(f).ToLowerInvariant())
				{
				case ".flac":
				case ".json":
				case ".webm":
				case ".ogg":
				case ".mp3":
				case ".txt":
				case ".m4a":
				case ".wav":
				case ".md":
					flag = true;
					break;
				default:
					flag = false;
					break;
				}
				if (flag)
				{
					total += new FileInfo(f).Length;
					if (total > 209715200)
					{
						throw new ApiException("Набор больше 200 МБ");
					}
					string rel = Path.GetRelativePath(root, f);
					string to = Path.Combine(dest, rel);
					Directory.CreateDirectory(Path.GetDirectoryName(to));
					File.Copy(f, to, overwrite: true);
				}
			}
			return new
			{
				id = id,
				name = name,
				type = (node.Str("key_define_type") ?? "single")
			};
		}
		finally
		{
			if (tmp != null)
			{
				try
				{
					Directory.Delete(tmp, recursive: true);
				}
				catch
				{
				}
			}
		}
	}

	public string PackFile(string id, string file)
	{
		string dir = Path.GetFullPath(Path.Combine(PacksDir, SafeId(id)));
		string full = Path.GetFullPath(Path.Combine(dir, file));
		if (!full.StartsWith(dir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || !File.Exists(full))
		{
			throw new FileNotFoundException("Файл набора не найден");
		}
		return full;
	}

	public object DeletePack(string id)
	{
		string dir = Path.Combine(PacksDir, SafeId(id));
		if (Directory.Exists(dir))
		{
			Directory.Delete(dir, recursive: true);
		}
		return new
		{
			ok = true
		};
	}

	public async Task SoundSocket(HttpContext ctx)
	{
		if (!ctx.WebSockets.IsWebSocketRequest)
		{
			ctx.Response.StatusCode = 400;
			return;
		}
		WebSocket ws = await ctx.WebSockets.AcceptWebSocketAsync();
		try
		{
			Guid id = Guid.NewGuid();
			Channel<string> ch = Channel.CreateBounded<string>(new BoundedChannelOptions(256)
			{
				FullMode = BoundedChannelFullMode.DropOldest,
				SingleReader = true
			});
			_sinks[id] = ch;
			CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ctx.RequestAborted);
			try
			{
				Task.Run(async () =>
				{
					byte[] b = new byte[64];
					try
					{
						bool flag2;
						do
						{
							bool flag = ws.State == WebSocketState.Open;
							flag2 = flag;
							if (flag2)
							{
								flag2 = !(await ws.ReceiveAsync(b, cts.Token)).CloseStatus.HasValue;
							}
						}
						while (flag2);
					}
					catch
					{
					}
					cts.Cancel();
				});
				try
				{
					await foreach (string line in ch.Reader.ReadAllAsync(cts.Token))
					{
						await ws.SendAsync(Encoding.ASCII.GetBytes(line), WebSocketMessageType.Text, endOfMessage: true, cts.Token);
					}
				}
				catch
				{
				}
				finally
				{
					_sinks.TryRemove(id, out Channel<string> _);
				}
			}
			finally
			{
				if (cts != null)
				{
					((IDisposable)cts).Dispose();
				}
			}
		}
		finally
		{
			if (ws != null)
			{
				((IDisposable)ws).Dispose();
			}
		}
	}

	public static void Map(RouteGroupBuilder api)
	{
		api.MapGet389("/keys/live", (Func<KeyStatsService, object>)((KeyStatsService k) => k.Live()));
		api.MapGet390("/keys/stats", (Func<string, KeyStatsService, object>)((string? range, KeyStatsService k) => k.Stats(range)));
		api.MapPost391("/keys/reset", (Func<ResetBody, KeyStatsService, object>)((ResetBody b, KeyStatsService k) => k.Reset(b.Range)));
		api.MapGet392("/keys/export.csv", (Func<KeyStatsService, IResult>)((KeyStatsService k) => Results.File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(k.Csv())).ToArray(), "text/csv", $"omnidesk-keys-{DateTime.Now:yyyy-MM-dd}.csv")));
		api.MapGet393("/keys/packs", (Func<KeyStatsService, List<object>>)((KeyStatsService k) => k.Packs()));
		api.MapPost394("/keys/packs/import", (Func<ImportBody, KeyStatsService, object>)((ImportBody b, KeyStatsService k) => k.ImportPack(b.Path)));
		api.MapDelete395("/keys/packs/{id}", (Func<string, KeyStatsService, object>)((string id, KeyStatsService k) => k.DeletePack(id)));
		api.MapGet396("/keys/packs/{id}/file/{**file}", (Func<string, string, KeyStatsService, IResult>)((string id, string file, KeyStatsService k) =>
		{
			string path = k.PackFile(id, file);
			string text = Path.GetExtension(path).ToLowerInvariant();
			if (text == null)
			{
				goto IL_0128;
			}
			int length = text.Length;
			string text2;
			if (length != 4)
			{
				if (length != 5)
				{
					goto IL_0128;
				}
				char c = text[1];
				if (c != 'f')
				{
					if (c != 'j')
					{
						if (c != 'w' || !(text == ".webm"))
						{
							goto IL_0128;
						}
						text2 = "audio/webm";
					}
					else
					{
						if (!(text == ".json"))
						{
							goto IL_0128;
						}
						text2 = "application/json";
					}
				}
				else
				{
					if (!(text == ".flac"))
					{
						goto IL_0128;
					}
					text2 = "audio/flac";
				}
			}
			else
			{
				char c = text[2];
				if ((uint)c <= 97u)
				{
					if (c != '4')
					{
						if (c != 'a' || !(text == ".wav"))
						{
							goto IL_0128;
						}
						text2 = "audio/wav";
					}
					else
					{
						if (!(text == ".m4a"))
						{
							goto IL_0128;
						}
						text2 = "audio/mp4";
					}
				}
				else if (c != 'g')
				{
					if (c != 'p' || !(text == ".mp3"))
					{
						goto IL_0128;
					}
					text2 = "audio/mpeg";
				}
				else
				{
					if (!(text == ".ogg"))
					{
						goto IL_0128;
					}
					text2 = "audio/ogg";
				}
			}
			goto IL_012e;
			IL_0128:
			text2 = "application/octet-stream";
			goto IL_012e;
			IL_012e:
			string contentType = text2;
			return Results.File(path, contentType);
		}));
		api.Map397("/keys/ws", (Func<HttpContext, KeyStatsService, Task>)((HttpContext ctx, KeyStatsService k) => k.SoundSocket(ctx)));
	}

	[DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern ushort RegisterClassExW(ref WndClassEx cls);

	[DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern nint CreateWindowExW(uint exStyle, string cls, string name, uint style, int x, int y, int w, int h, nint parent, nint menu, nint inst, nint param);

	[DllImport("user32.dll")]
	private static extern nint DefWindowProcW(nint hwnd, uint msg, nint wParam, nint lParam);

	[DllImport("user32.dll", SetLastError = true)]
	private static extern bool RegisterRawInputDevices(RawInputDevice[] devs, uint n, uint size);

	[DllImport("user32.dll")]
	private static extern uint GetRawInputData(nint hRaw, uint cmd, nint data, ref uint size, uint headerSize);

	[DllImport("user32.dll")]
	private static extern int GetMessageW(out Msg msg, nint hwnd, uint min, uint max);

	[DllImport("user32.dll")]
	private static extern bool TranslateMessage(ref Msg msg);

	[DllImport("user32.dll")]
	private static extern nint DispatchMessageW(ref Msg msg);

	[DllImport("user32.dll")]
	private static extern bool PostThreadMessageW(uint thread, uint msg, nint wParam, nint lParam);

	[DllImport("kernel32.dll")]
	private static extern uint GetCurrentThreadId();

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
	private static extern nint GetModuleHandleW(string? name);

	[DllImport("user32.dll")]
	private static extern nint GetForegroundWindow();

	[DllImport("user32.dll")]
	private static extern uint GetWindowThreadProcessId(nint hwnd, out uint pid);

	[DllImport("kernel32.dll")]
	private static extern nint OpenProcess(uint access, bool inherit, uint pid);

	[DllImport("kernel32.dll")]
	private static extern bool CloseHandle(nint h);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
	private static extern bool QueryFullProcessImageNameW(nint h, int flags, StringBuilder name, ref int size);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern int GetClassNameW(nint hwnd, StringBuilder name, int max);

	[DllImport("user32.dll")]
	private static extern bool GetWindowRect(nint hwnd, out Rect r);

	[DllImport("user32.dll")]
	private static extern nint MonitorFromWindow(nint hwnd, uint flags);

	[DllImport("user32.dll")]
	private static extern bool GetMonitorInfoW(nint mon, ref MonitorInfo mi);

	[DllImport("shell32.dll")]
	private static extern int SHQueryUserNotificationState(out int state);
}
