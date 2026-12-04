using System;
using System.CodeDom.Compiler;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class HotkeyService(SettingsService settings, EventHub hub) : IHostedService, IDisposable
{
	public sealed record KeyChar(string Lang, string Ch);

	private enum Side
	{
		None,
		Any,
		Left,
		Right
	}

	private sealed record Binding(string Id, Side Ctrl, Side Alt, Side Shift, Side Win, int Vk);

	private delegate nint HookProc(int code, nint wParam, nint lParam);

	private struct KbdLlHookStruct
	{
		public uint VkCode;

		public uint ScanCode;

		public uint Flags;

		public uint Time;

		public nint ExtraInfo;
	}

	private struct KeybdInput
	{
		public ushort Vk;

		public ushort Scan;

		public uint Flags;

		public uint Time;

		public nint ExtraInfo;
	}

	[StructLayout(LayoutKind.Explicit, Size = 40)]
	private struct Input
	{
		[FieldOffset(0)]
		public uint Type;

		[FieldOffset(8)]
		public KeybdInput Ki;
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

	private volatile Binding[] _bindings = Array.Empty<Binding>();

	private readonly Dictionary<string, KeyValuePair<string, string>[]> _extra = new Dictionary<string, KeyValuePair<string, string>[]>();

	private readonly string?[] _swallowId = new string[256];

	private Thread? _thread;

	private uint _threadId;

	private nint _hook;

	private HookProc? _proc;

	private readonly bool[] _down = new bool[256];

	private readonly bool[] _swallow = new bool[256];

	private volatile bool _recording;

	private long _recordUntil;

	private static readonly (string Token, int Vk)[] Keys = BuildKeys();

	private static readonly Dictionary<string, string> KeyAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
	{
		["Escape"] = "Esc",
		["Return"] = "Enter",
		["Del"] = "Delete",
		["Ins"] = "Insert",
		["PgUp"] = "PageUp",
		["PgDn"] = "PageDown",
		["ArrowUp"] = "Up",
		["ArrowDown"] = "Down",
		["ArrowLeft"] = "Left",
		["ArrowRight"] = "Right",
		["Plus"] = "Equal",
		["numadd"] = "NumAdd",
		["numsub"] = "NumSub",
		["nummult"] = "NumMul",
		["numdiv"] = "NumDiv",
		["numdec"] = "NumDecimal",
		["MediaNextTrack"] = "MediaNext",
		["MediaPreviousTrack"] = "MediaPrev",
		["MediaTrackNext"] = "MediaNext",
		["MediaTrackPrevious"] = "MediaPrev",
		["PrintScr"] = "PrintScreen",
		["PrtSc"] = "PrintScreen",
		["-"] = "Minus",
		["="] = "Equal",
		["["] = "BracketLeft",
		["]"] = "BracketRight",
		[";"] = "Semicolon",
		["'"] = "Quote",
		[","] = "Comma",
		["."] = "Period",
		["/"] = "Slash",
		["\\"] = "Backslash",
		["`"] = "Backquote",
		["Calc"] = "LaunchApp2",
		["Calculator"] = "LaunchApp2",
		["Mail"] = "LaunchMail",
		["MyComputer"] = "LaunchApp1",
		["MediaSelect"] = "LaunchMediaSelect",
		["Search"] = "BrowserSearch"
	};

	private readonly BlockingCollection<(string Id, bool Down)> _triggers = new BlockingCollection<(string, bool)>();

	private static readonly int UiPid = (int.TryParse(Environment.GetEnvironmentVariable("OMNI_PARENT_PID"), out var pid) ? pid : (-1));

	private const int WhKeyboardLl = 13;

	private const int WmKeyDown = 256;

	private const int WmSysKeyDown = 260;

	private const int WmQuit = 18;

	private const ushort MaskVk = 232;

	public bool Active => _hook != 0;

	public static event Action<string>? Pressed;

	public event Action<string, bool>? Triggered;

	public void SetExtra(string group, IEnumerable<KeyValuePair<string, string>> items)
	{
		lock (_extra)
		{
			_extra[group] = items.ToArray();
		}
		Reload();
		if (!OperatingSystem.IsWindows())
		{
			hub.Publish("hotkeys.extra", ExtraList());
		}
	}

	public List<object> ExtraList()
	{
		lock (_extra)
		{
			return _extra.Values.SelectMany((KeyValuePair<string, string>[] x) => x).Select((Func<KeyValuePair<string, string>, object>)((KeyValuePair<string, string> kv) => new
			{
				id = kv.Key,
				keys = kv.Value
			})).ToList();
		}
	}

	public void Fire(string id, bool down)
	{
		Triggered?.Invoke(id, down);
	}

	private static (string, int)[] BuildKeys()
	{
		List<(string, int)> list = new List<(string, int)>();
		for (char c = 'A'; c <= 'Z'; c = (char)(c + 1))
		{
			list.Add((c.ToString(), c));
		}
		for (int d = 0; d <= 9; d++)
		{
			list.Add((d.ToString(), 48 + d));
		}
		for (int f = 1; f <= 24; f++)
		{
			list.Add(($"F{f}", 111 + f));
		}
		for (int n = 0; n <= 9; n++)
		{
			list.Add(($"Num{n}", 96 + n));
		}
		list.AddRange(new _003C_003Ez__ReadOnlyArray<(string, int)>(new (string, int)[62]
		{
			("Space", 32),
			("Enter", 13),
			("Tab", 9),
			("Esc", 27),
			("Backspace", 8),
			("Delete", 46),
			("Insert", 45),
			("Home", 36),
			("End", 35),
			("PageUp", 33),
			("PageDown", 34),
			("Left", 37),
			("Up", 38),
			("Right", 39),
			("Down", 40),
			("NumMul", 106),
			("NumAdd", 107),
			("NumSub", 109),
			("NumDecimal", 110),
			("NumDiv", 111),
			("Minus", 189),
			("Equal", 187),
			("BracketLeft", 219),
			("BracketRight", 221),
			("Semicolon", 186),
			("Quote", 222),
			("Comma", 188),
			("Period", 190),
			("Slash", 191),
			("Backslash", 220),
			("Backquote", 192),
			("PrintScreen", 44),
			("Pause", 19),
			("ScrollLock", 145),
			("CapsLock", 20),
			("Apps", 93),
			("LCtrl", 162),
			("RCtrl", 163),
			("LAlt", 164),
			("RAlt", 165),
			("LShift", 160),
			("RShift", 161),
			("LWin", 91),
			("RWin", 92),
			("MediaNext", 176),
			("MediaPrev", 177),
			("MediaStop", 178),
			("MediaPlayPause", 179),
			("VolumeMute", 173),
			("VolumeDown", 174),
			("VolumeUp", 175),
			("LaunchApp2", 183),
			("LaunchApp1", 182),
			("LaunchMail", 180),
			("LaunchMediaSelect", 181),
			("BrowserHome", 172),
			("BrowserSearch", 170),
			("BrowserBack", 166),
			("BrowserForward", 167),
			("BrowserRefresh", 168),
			("BrowserStop", 169),
			("BrowserFavorites", 171)
		}));
		return list.ToArray();
	}

	private static bool IsModifier(int vk)
	{
		switch (vk)
		{
		case 16:
		case 17:
		case 18:
		case 91:
		case 92:
		case 160:
		case 161:
		case 162:
		case 163:
		case 164:
		case 165:
			return true;
		default:
			return false;
		}
	}

	internal static string? TokenOf(int vk)
	{
		return Keys.FirstOrDefault(((string Token, int Vk) k) => k.Vk == vk).Token;
	}

	internal static int VkOf(string token)
	{
		token = token.Trim();
		if (token.StartsWith('#'))
		{
			string text = token;
			if (int.TryParse(text.Substring(1, text.Length - 1), out var raw))
			{
				return raw & 0xFF;
			}
		}
		if (KeyAliases.TryGetValue(token, out string a))
		{
			token = a;
		}
		return Keys.FirstOrDefault(((string Token, int Vk) k) => string.Equals(k.Token, token, StringComparison.OrdinalIgnoreCase)).Vk;
	}

	private static Binding? Parse(string id, string? text)
	{
		if (string.IsNullOrWhiteSpace(text))
		{
			return null;
		}
		Side ctrl = Side.None;
		Side alt = Side.None;
		Side shift = Side.None;
		Side win = Side.None;
		int vk = 0;
		string[] array = text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		foreach (string raw in array)
		{
			switch (raw.ToLowerInvariant())
			{
			case "ctrl":
			case "control":
			case "cmdorctrl":
			case "commandorcontrol":
				ctrl = Side.Any;
				continue;
			case "lctrl":
			case "leftctrl":
				ctrl = Side.Left;
				continue;
			case "rightctrl":
			case "rctrl":
				ctrl = Side.Right;
				continue;
			case "alt":
			case "option":
				alt = Side.Any;
				continue;
			case "lalt":
			case "leftalt":
				alt = Side.Left;
				continue;
			case "ralt":
			case "altgr":
			case "rightalt":
				alt = Side.Right;
				continue;
			case "shift":
				shift = Side.Any;
				continue;
			case "leftshift":
			case "lshift":
				shift = Side.Left;
				continue;
			case "rshift":
			case "rightshift":
				shift = Side.Right;
				continue;
			case "meta":
			case "command":
			case "super":
			case "cmd":
			case "win":
				win = Side.Any;
				continue;
			case "lwin":
			case "leftwin":
				win = Side.Left;
				continue;
			case "rwin":
			case "rightwin":
				win = Side.Right;
				continue;
			}
			string token = (KeyAliases.TryGetValue(raw, out string a) ? a : raw);
			(string, int) key = Keys.FirstOrDefault(((string Token, int Vk) k) => string.Equals(k.Token, token, StringComparison.OrdinalIgnoreCase));
			if (key.Item2 == 0 || IsModifier(key.Item2))
			{
				return null;
			}
			vk = key.Item2;
		}
		if (vk != 0)
		{
			return new Binding(id, ctrl, alt, shift, win, vk);
		}
		return null;
	}

	private void Reload()
	{
		List<Binding> list = new List<Binding>();
		string key;
		if (settings.At("hotkeys") is JsonObject hk)
		{
			foreach (KeyValuePair<string, JsonNode> item in hk)
			{
				item.Deconstruct(out key, out var value);
				string id = key;
				Binding b = Parse(id, value?.GetValue<string>());
				if ((object)b != null)
				{
					list.Add(b);
				}
			}
		}
		lock (_extra)
		{
			foreach (KeyValuePair<string, string> item2 in _extra.Values.SelectMany((KeyValuePair<string, string>[] x) => x))
			{
				item2.Deconstruct(out key, out var value2);
				string id2 = key;
				string text = value2;
				Binding b2 = Parse(id2, text);
				if ((object)b2 != null)
				{
					list.Add(b2);
				}
			}
		}
		_bindings = list.ToArray();
	}

	public List<(string Group, string Id, string Text)> Sources()
	{
		List<(string, string, string)> res = new List<(string, string, string)>();
		string key;
		if (settings.At("hotkeys") is JsonObject hk)
		{
			foreach (KeyValuePair<string, JsonNode> item in hk)
			{
				item.Deconstruct(out key, out var value);
				string id = key;
				JsonNode v = value;
				if (v is JsonValue jv && jv.TryGetValue<string>(out string s) && !string.IsNullOrWhiteSpace(s))
				{
					res.Add(("global", id, s));
				}
			}
		}
		lock (_extra)
		{
			foreach (KeyValuePair<string, KeyValuePair<string, string>[]> item2 in _extra)
			{
				item2.Deconstruct(out key, out var value2);
				string g = key;
				KeyValuePair<string, string>[] items = value2;
				KeyValuePair<string, string>[] array = items;
				foreach (KeyValuePair<string, string> keyValuePair in array)
				{
					keyValuePair.Deconstruct(out key, out var value3);
					string id2 = key;
					string text = value3;
					if (!string.IsNullOrWhiteSpace(text))
					{
						res.Add((g, id2, text));
					}
				}
			}
			return res;
		}
	}

	public static string? Normalize(string? text)
	{
		Binding b = Parse("", text);
		if ((object)b == null)
		{
			return null;
		}
		IEnumerable<string> parts = new string[5]
		{
			S(b.Ctrl, "Ctrl"),
			S(b.Alt, "Alt"),
			S(b.Shift, "Shift"),
			S(b.Win, "Win"),
			TokenOf(b.Vk) ?? $"#{b.Vk}"
		}.Where((string x) => x.Length > 0);
		return string.Join("+", parts);
		static string S(Side s, string name)
		{
			return s switch
			{
				Side.Any => name, 
				Side.Left => "L" + name, 
				Side.Right => "R" + name, 
				_ => "", 
			};
		}
	}

	public List<string[]> Conflicts()
	{
		Binding[] b = _bindings;
		List<string[]> res = new List<string[]>();
		for (int i = 0; i < b.Length; i++)
		{
			for (int j = i + 1; j < b.Length; j++)
			{
				if (b[i] with
				{
					Id = ""
				} == b[j] with
				{
					Id = ""
				})
				{
					res.Add(new string[2]
					{
						b[i].Id,
						b[j].Id
					});
				}
			}
		}
		return res;
	}

	public void Record(bool on)
	{
		_recording = on;
		Interlocked.Exchange(ref _recordUntil, Environment.TickCount64 + 15000);
	}

	private static List<KeyChar> CharsOf(int vk, int scan)
	{
		List<KeyChar> res = new List<KeyChar>();
		int count = GetKeyboardLayoutList(0, null);
		nint[] layouts = new nint[Math.Max(count, 0)];
		if (count > 0)
		{
			GetKeyboardLayoutList(count, layouts);
		}
		byte[] state = new byte[256];
		StringBuilder buf = new StringBuilder(8);
		nint[] array = layouts;
		foreach (nint hkl in array)
		{
			buf.Clear();
			int n = ToUnicodeEx((uint)vk, (uint)scan, state, buf, buf.Capacity, 4u, hkl);
			if (n <= 0)
			{
				continue;
			}
			string ch = buf.ToString(0, n).ToUpperInvariant();
			if (!char.IsControl(ch[0]) && !char.IsWhiteSpace(ch[0]))
			{
				string lang;
				try
				{
					lang = new CultureInfo((int)(hkl & 0xFFFF)).TwoLetterISOLanguageName.ToUpperInvariant();
				}
				catch
				{
					lang = $"{hkl & 0xFFFF:X4}";
				}
				if (!res.Any((KeyChar r) => r.Lang == lang))
				{
					res.Add(new KeyChar(lang, ch));
				}
			}
		}
		return res;
	}

	private nint Proc(int code, nint wParam, nint lParam)
	{
		if (code < 0)
		{
			return CallNextHookEx(0, code, wParam, lParam);
		}
		KbdLlHookStruct k = Marshal.PtrToStructure<KbdLlHookStruct>(lParam);
		int vk = (int)(k.VkCode & 0xFF);
		if (vk == 232 || k.ExtraInfo == InputSim.Tag)
		{
			return CallNextHookEx(0, code, wParam, lParam);
		}
		long num = wParam;
		bool flag = ((num == 256 || num == 260) ? true : false);
		bool down = flag;
		bool repeat = down && _down[vk];
		_down[vk] = down;
		if (_recording)
		{
			if (Environment.TickCount64 <= Interlocked.Read(in _recordUntil))
			{
				if (down && !IsModifier(vk) && !repeat)
				{
					Interlocked.Exchange(ref _recordUntil, Environment.TickCount64 + 1000);
				}
				if (!repeat)
				{
					bool noMods = !Held(162) && !Held(163) && !Held(164) && !Held(165) && !Held(160) && !Held(161) && !Held(91) && !Held(92);
					bool cancel = (down && vk == 27) & noMods;
					int scan = (int)k.ScanCode;
					ThreadPool.QueueUserWorkItem((object? _) =>
					{
						hub.Publish("hotkey.rec", new
						{
							vk = vk,
							token = TokenOf(vk),
							down = down,
							cancel = cancel,
							modifier = IsModifier(vk),
							chars = ((down && !IsModifier(vk)) ? CharsOf(vk, scan) : new List<KeyChar>())
						});
					});
					if (cancel)
					{
						_recording = false;
					}
				}
				return 1;
			}
			_recording = false;
		}
		if (!down)
		{
			if (!_swallow[vk])
			{
				return CallNextHookEx(0, code, wParam, lParam);
			}
			_swallow[vk] = false;
			string released = _swallowId[vk];
			if (released != null)
			{
				_swallowId[vk] = null;
				_triggers.Add((released, false));
			}
			return 1;
		}
		if (IsModifier(vk))
		{
			return CallNextHookEx(0, code, wParam, lParam);
		}
		if (repeat)
		{
			if (!_swallow[vk])
			{
				return CallNextHookEx(0, code, wParam, lParam);
			}
			return 1;
		}
		Binding[] bindings = _bindings;
		foreach (Binding b in bindings)
		{
			if (b.Vk != vk || !Match(b.Ctrl, 162, 163) || !Match(b.Alt, 164, 165) || !Match(b.Shift, 160, 161) || !Match(b.Win, 91, 92))
			{
				continue;
			}
			_swallow[vk] = true;
			_swallowId[vk] = b.Id;
			ThreadPool.QueueUserWorkItem((object? _) =>
			{
				SendMask();
				AllowSetForegroundWindow(UiPid);
				hub.Publish("hotkey", new
				{
					id = b.Id
				});
				try
				{
					Pressed?.Invoke(b.Id);
				}
				catch (Exception ex)
				{
					Log.Error("Горячая клавиша " + b.Id, ex);
				}
			});
			_triggers.Add((b.Id, true));
			return 1;
		}
		_swallow[vk] = false;
		return CallNextHookEx(0, code, wParam, lParam);
	}

	private void DispatchTriggers()
	{
		foreach (var (id, down) in _triggers.GetConsumingEnumerable())
		{
			try
			{
				Triggered?.Invoke(id, down);
			}
			catch (Exception ex)
			{
				Log.Error("Горячая клавиша " + id, ex);
			}
		}
	}

	private static bool Held(int vk)
	{
		return (GetAsyncKeyState(vk) & 0x8000) != 0;
	}

	private static bool Match(Side need, int left, int right)
	{
		bool l = Held(left);
		bool r = Held(right);
		return need switch
		{
			Side.None => !l && !r, 
			Side.Any => l | r, 
			Side.Left => l && !r, 
			Side.Right => r && !l, 
			_ => false, 
		};
	}

	private static void SendMask()
	{
		SendInput(2u, new Input[2]
		{
			new Input
			{
				Type = 1u,
				Ki = new KeybdInput
				{
					Vk = 232
				}
			},
			new Input
			{
				Type = 1u,
				Ki = new KeybdInput
				{
					Vk = 232,
					Flags = 2u
				}
			}
		}, Marshal.SizeOf<Input>());
	}

	public Task StartAsync(CancellationToken ct)
	{
		Reload();
		settings.Changed += (JsonObject _) =>
		{
			Reload();
		};
		ManualResetEventSlim ready = new ManualResetEventSlim();
		_thread = new Thread(() =>
		{
			_threadId = GetCurrentThreadId();
			_proc = Proc;
			_hook = SetWindowsHookExW(13, _proc, GetModuleHandleW(null), 0u);
			if (_hook == 0)
			{
				Log.Error($"Перехват клавиатуры не установлен (ошибка {Marshal.GetLastWin32Error()})");
			}
			ready.Set();
			Msg msg;
			while (GetMessageW(out msg, 0, 0u, 0u) > 0)
			{
			}
			if (_hook != 0)
			{
				UnhookWindowsHookEx(_hook);
			}
			_hook = 0;
		})
		{
			IsBackground = true,
			Name = "hotkeys",
			Priority = ThreadPriority.Highest
		};
		_thread.Start();
		Thread thread = new Thread(DispatchTriggers);
		thread.IsBackground = true;
		thread.Name = "hotkey-triggers";
		thread.Start();
		ready.Wait(3000);
		return Task.CompletedTask;
	}

	public Task StopAsync(CancellationToken ct)
	{
		Dispose();
		return Task.CompletedTask;
	}

	public void Dispose()
	{
		if (_threadId != 0)
		{
			PostThreadMessageW(_threadId, 18u, 0, 0);
		}
		_threadId = 0u;
	}

	[DllImport("user32.dll", SetLastError = true)]
	private static extern nint SetWindowsHookExW(int id, HookProc proc, nint module, uint thread);

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static bool UnhookWindowsHookEx(nint hook)
	{
		int __retVal_native = __PInvoke(hook);
		return __retVal_native != 0;
		[DllImport("user32.dll", EntryPoint = "UnhookWindowsHookEx", ExactSpelling = true)]
		static extern int __PInvoke(nint __hook_native);
	}

	[DllImport("user32.dll", ExactSpelling = true)]
	private static extern nint CallNextHookEx(nint hook, int code, nint wParam, nint lParam);

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	private unsafe static int GetMessageW(out Msg msg, nint hwnd, uint min, uint max)
	{
		msg = default;
		int __retVal;
		fixed (Msg* __msg_native = &msg)
		{
			__retVal = __PInvoke(__msg_native, hwnd, min, max);
		}
		return __retVal;
		[DllImport("user32.dll", EntryPoint = "GetMessageW", ExactSpelling = true)]
		unsafe static extern int __PInvoke(Msg* __msg_native, nint __hwnd_native, uint __min_native, uint __max_native);
	}

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static bool PostThreadMessageW(uint thread, uint msg, nint w, nint l)
	{
		int __retVal_native = __PInvoke(thread, msg, w, l);
		return __retVal_native != 0;
		[DllImport("user32.dll", EntryPoint = "PostThreadMessageW", ExactSpelling = true)]
		static extern int __PInvoke(uint __thread_native, uint __msg_native, nint __w_native, nint __l_native);
	}

	[DllImport("user32.dll", ExactSpelling = true)]
	private static extern short GetAsyncKeyState(int vk);

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	private unsafe static uint SendInput(uint count, [In] Input[] inputs, int size)
	{
		uint __retVal;
		fixed (Input* ptr = &ArrayMarshaller<Input, Input>.ManagedToUnmanagedIn.GetPinnableReference(inputs))
		{
			void* __inputs_native = ptr;
			__retVal = __PInvoke(count, (Input*)__inputs_native, size);
		}
		return __retVal;
		[DllImport("user32.dll", EntryPoint = "SendInput", ExactSpelling = true)]
		unsafe static extern uint __PInvoke(uint __count_native, Input* __inputs_native, int __size_native);
	}

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static bool AllowSetForegroundWindow(int pid)
	{
		int __retVal_native = __PInvoke(pid);
		return __retVal_native != 0;
		[DllImport("user32.dll", EntryPoint = "AllowSetForegroundWindow", ExactSpelling = true)]
		static extern int __PInvoke(int __pid_native);
	}

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	private unsafe static int GetKeyboardLayoutList(int count, [Out] nint[]? list)
	{
		int __retVal;
		fixed (nint* ptr = &ArrayMarshaller<nint, nint>.ManagedToUnmanagedIn.GetPinnableReference(list))
		{
			void* __list_native = ptr;
			__retVal = __PInvoke(count, (nint*)__list_native);
		}
		return __retVal;
		[DllImport("user32.dll", EntryPoint = "GetKeyboardLayoutList", ExactSpelling = true)]
		unsafe static extern int __PInvoke(int __count_native, nint* __list_native);
	}

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern int ToUnicodeEx(uint vk, uint scan, byte[] state, StringBuilder buf, int size, uint flags, nint hkl);

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	private unsafe static nint GetModuleHandleW(string? name)
	{
		nint __retVal;
		fixed (char* ptr = &Utf16StringMarshaller.GetPinnableReference(name))
		{
			void* __name_native = ptr;
			__retVal = __PInvoke((ushort*)__name_native);
		}
		return __retVal;
		[DllImport("kernel32.dll", EntryPoint = "GetModuleHandleW", ExactSpelling = true)]
		unsafe static extern nint __PInvoke(ushort* __name_native);
	}

	[DllImport("kernel32.dll", ExactSpelling = true)]
	private static extern uint GetCurrentThreadId();
}
