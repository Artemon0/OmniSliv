using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.IO.Hashing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class ClipboardService(AppPaths paths, SettingsService settings, EventHub hub) : IHostedService
{
	private sealed record Captured(string Kind, string? Text, List<string>? Files, byte[]? Png, byte[]? Dib);

	private sealed record OriginMark(string App, long Until);

	private delegate nint WndProc(nint hwnd, uint msg, nint w, nint l);

	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	private struct WndClassEx
	{
		public uint cbSize;

		public uint style;

		public WndProc lpfnWndProc;

		public int cbClsExtra;

		public int cbWndExtra;

		public nint hInstance;

		public nint hIcon;

		public nint hCursor;

		public nint hbrBackground;

		public string? lpszMenuName;

		public string lpszClassName;

		public nint hIconSm;
	}

	private struct Msg
	{
		public nint hwnd;

		public uint message;

		public nint wParam;

		public nint lParam;

		public uint time;

		public int x;

		public int y;

		public uint lPrivate;
	}

	private const int MaxTextChars = 1000000;

	private const long MaxImagePixels = 60000000L;

	private static readonly Regex DateRx = new Regex("^\\d{4}-\\d{2}-\\d{2}$", RegexOptions.Compiled);

	private readonly string _dir = paths.Sub("clipboard");

	private readonly object _lock = new object();

	private readonly object _storeGate = new object();

	private readonly Dictionary<string, ClipDay> _summaries = new Dictionary<string, ClipDay>();

	private string _todayKey = "";

	private List<ClipEntry> _today = new List<ClipEntry>();

	private Thread? _thread;

	private uint _threadId;

	private nint _hwnd;

	private WndProc? _proc;

	private uint _fmtPng;

	private uint _fmtExclude;

	private uint _fmtHistory;

	private uint _fmtIgnore;

	private uint _fmtDropEffect;

	private volatile bool _enabled = true;

	private volatile bool _images = true;

	private volatile string[] _ignoreApps = Array.Empty<string>();

	private int _keepDays;

	private static readonly SemaphoreSlim OcrGate = new SemaphoreSlim(1, 1);

	private (string Date, string Id, long Until)? _pendingImage;

	private long _ingestAt;

	private volatile OriginMark? _origin;

	private const uint WmClipboardUpdate = 797u;

	private const uint WmTimer = 275u;

	private const uint WmQuit = 18u;

	private const uint CfUnicodeText = 13u;

	private const uint CfHdrop = 15u;

	private const uint CfDib = 8u;

	private const uint GmemMoveable = 2u;

	private static readonly nint HwndMessage = -3;

	private string ImgDir => Directory.CreateDirectory(Path.Combine(_dir, "img")).FullName;

	public event Action<string, ClipEntry, bool>? Stored;

	private static string Today()
	{
		return DateTime.Now.ToString("yyyy-MM-dd");
	}

	public Task StartAsync(CancellationToken ct)
	{
		ApplySettings();
		settings.Changed += (JsonObject _) =>
		{
			ApplySettings();
			hub.Publish("clipboard.state", State());
		};
		lock (_lock)
		{
			EnsureToday();
		}
		ThreadPool.QueueUserWorkItem((object? _) =>
		{
			try
			{
				Cleanup();
			}
			catch (Exception ex)
			{
				Log.Error("Очистка буфера", ex);
			}
		});
		if (!OperatingSystem.IsWindows())
		{
			return Task.CompletedTask;
		}
		ManualResetEventSlim ready = new ManualResetEventSlim();
		_thread = new Thread(() =>
		{
			_threadId = GetCurrentThreadId();
			try
			{
				CreateWindow();
			}
			catch (Exception ex)
			{
				Log.Error("Буфер обмена: не удалось подписаться", ex);
			}
			ready.Set();
			if (_hwnd != 0)
			{
				Msg msg;
				while (GetMessageW(out msg, 0, 0u, 0u) > 0)
				{
					TranslateMessage(ref msg);
					DispatchMessageW(ref msg);
				}
				RemoveClipboardFormatListener(_hwnd);
				DestroyWindow(_hwnd);
				_hwnd = 0;
			}
		})
		{
			IsBackground = true,
			Name = "clipboard"
		};
		_thread.SetApartmentState(ApartmentState.STA);
		_thread.Start();
		ready.Wait(3000);
		return Task.CompletedTask;
	}

	public Task StopAsync(CancellationToken ct)
	{
		if (_threadId != 0)
		{
			PostThreadMessageW(_threadId, 18u, 0, 0);
		}
		return Task.CompletedTask;
	}

	private void ApplySettings()
	{
		JsonObject c = settings.At("clipboard") as JsonObject;
		_enabled = c.Bool("enabled", def: true);
		_images = c.Bool("images", def: true);
		_keepDays = (int)c.Long("keepDays").GetValueOrDefault();
		_ignoreApps = ((c?["ignoreApps"] is JsonArray arr) ? (from x in arr
			select x?.GetValue<string>()?.Trim().ToLowerInvariant().Replace(".exe", "") ?? "" into x
			where x != ""
			select x).ToArray() : Array.Empty<string>());
	}

	public object State()
	{
		int today;
		lock (_lock)
		{
			EnsureToday();
			today = _today.Count;
		}
		bool listening = _hwnd != 0 || Environment.TickCount64 - Volatile.Read(in _ingestAt) < 15000;
		return new
		{
			enabled = _enabled,
			listening = listening,
			images = _images,
			keepDays = _keepDays,
			ignoreApps = _ignoreApps,
			today = today,
			dir = _dir
		};
	}

	private void CreateWindow()
	{
		_fmtPng = RegisterClipboardFormatW("PNG");
		_fmtExclude = RegisterClipboardFormatW("ExcludeClipboardContentFromMonitorProcessing");
		_fmtHistory = RegisterClipboardFormatW("CanIncludeInClipboardHistory");
		_fmtIgnore = RegisterClipboardFormatW("Clipboard Viewer Ignore");
		_fmtDropEffect = RegisterClipboardFormatW("Preferred DropEffect");
		_proc = Proc;
		string cls = "OmniDeskClipboard_" + Environment.ProcessId;
		WndClassEx wc = new WndClassEx
		{
			cbSize = (uint)Marshal.SizeOf<WndClassEx>(),
			lpfnWndProc = _proc,
			hInstance = GetModuleHandleW(null),
			lpszClassName = cls
		};
		if (RegisterClassExW(ref wc) == 0)
		{
			throw new InvalidOperationException($"RegisterClassEx: {Marshal.GetLastWin32Error()}");
		}
		_hwnd = CreateWindowExW(0u, cls, "OmniDesk Clipboard", 0u, 0, 0, 0, 0, HwndMessage, 0, wc.hInstance, 0);
		if (_hwnd == 0)
		{
			throw new InvalidOperationException($"CreateWindowEx: {Marshal.GetLastWin32Error()}");
		}
		if (!AddClipboardFormatListener(_hwnd))
		{
			throw new InvalidOperationException($"AddClipboardFormatListener: {Marshal.GetLastWin32Error()}");
		}
		Log.Info("Буфер обмена: слежение включено");
	}

	private nint Proc(nint hwnd, uint msg, nint w, nint l)
	{
		switch (msg)
		{
		case 797u:
			SetTimer(hwnd, 1u, 150u, 0);
			return 0;
		case 275u:
			if (w == 1)
			{
				KillTimer(hwnd, 1u);
				try
				{
					Capture();
				}
				catch (Exception ex)
				{
					Log.Error("Буфер обмена: чтение", ex);
				}
				return 0;
			}
			break;
		}
		return DefWindowProcW(hwnd, msg, w, l);
	}

	private void Capture()
	{
		if (!_enabled)
		{
			return;
		}
		nint owner = GetClipboardOwner();
		(string, string) tuple = AppOf(owner);
		string app = tuple.Item1;
		string exe = tuple.Item2;
		OriginMark o = _origin;
		if ((object)o != null && owner == _hwnd && o.Until > Environment.TickCount64)
		{
			app = o.App;
			exe = "phone";
			_origin = null;
		}
		else if (app == null)
		{
			(app, exe) = AppOf(GetForegroundWindow());
		}
		if (exe != null && _ignoreApps.Contains(exe.ToLowerInvariant()))
		{
			return;
		}
		if (!OpenWithRetry(_hwnd, 24))
		{
			Log.Info("Буфер обмена: занят другой программой — запись пропущена");
			return;
		}
		Captured c = null;
		try
		{
			if ((_fmtExclude != 0 && IsClipboardFormatAvailable(_fmtExclude)) || (_fmtIgnore != 0 && IsClipboardFormatAvailable(_fmtIgnore)))
			{
				return;
			}
			if (_fmtHistory != 0 && IsClipboardFormatAvailable(_fmtHistory))
			{
				byte[] hb = ReadBytes(_fmtHistory);
				if (hb != null && hb.Length >= 4 && BitConverter.ToInt32(hb) == 0)
				{
					return;
				}
			}
			if (IsClipboardFormatAvailable(15u))
			{
				c = new Captured("files", null, ReadFiles(), null, null);
			}
			else if (IsClipboardFormatAvailable(13u))
			{
				c = new Captured("text", ReadText(), null, null, null);
			}
			else if (_images && _fmtPng != 0 && IsClipboardFormatAvailable(_fmtPng))
			{
				c = new Captured("image", null, null, ReadBytes(_fmtPng), null);
			}
			else if (_images && IsClipboardFormatAvailable(8u))
			{
				c = new Captured("image", null, null, null, ReadBytes(8u));
			}
		}
		finally
		{
			CloseClipboard();
		}
		if (c == null)
		{
			return;
		}
		ThreadPool.QueueUserWorkItem((object? _) =>
		{
			try
			{
				Store(c, app, exe);
			}
			catch (Exception ex)
			{
				Log.Error("Буфер обмена: сохранение", ex);
			}
		});
	}

	private static bool OpenWithRetry(nint hwnd, int tries = 8)
	{
		for (int i = 0; i < tries; i++)
		{
			if (OpenClipboard(hwnd))
			{
				return true;
			}
			Thread.Sleep(25);
		}
		return false;
	}

	private static string? ReadText()
	{
		nint h = GetClipboardData(13u);
		if (h == 0)
		{
			return null;
		}
		nint p = GlobalLock(h);
		if (p == 0)
		{
			return null;
		}
		try
		{
			int max = (int)Math.Min((long)GlobalSize(h) / 2L, 1000001L);
			string s = Marshal.PtrToStringUni(p, max);
			int z = s.IndexOf('\0');
			return (z >= 0) ? s.Substring(0, z) : s;
		}
		finally
		{
			GlobalUnlock(h);
		}
	}

	private static byte[]? ReadBytes(uint fmt)
	{
		nint h = GetClipboardData(fmt);
		if (h == 0)
		{
			return null;
		}
		long size = (long)GlobalSize(h);
		if (size <= 0 || size > 419430400)
		{
			return null;
		}
		nint p = GlobalLock(h);
		if (p == 0)
		{
			return null;
		}
		try
		{
			byte[] buf = new byte[size];
			Marshal.Copy(p, buf, 0, (int)size);
			return buf;
		}
		finally
		{
			GlobalUnlock(h);
		}
	}

	private static List<string> ReadFiles()
	{
		List<string> res = new List<string>();
		nint h = GetClipboardData(15u);
		if (h == 0)
		{
			return res;
		}
		uint n = DragQueryFileW(h, uint.MaxValue, null, 0u);
		for (uint i = 0u; i < n && i < 5000; i++)
		{
			uint len = DragQueryFileW(h, i, null, 0u);
			StringBuilder sb = new StringBuilder((int)(len + 1));
			DragQueryFileW(h, i, sb, len + 1);
			res.Add(sb.ToString());
		}
		return res;
	}

	private static (string? App, string? Exe) AppOf(nint hwnd)
	{
		if (hwnd == 0)
		{
			return (App: null, Exe: null);
		}
		GetWindowThreadProcessId(hwnd, out var pid);
		if (pid == 0)
		{
			return (App: null, Exe: null);
		}
		try
		{
			using Process p = Process.GetProcessById((int)pid);
			string exe = p.ProcessName;
			string desc = null;
			try
			{
				desc = p.MainModule?.FileVersionInfo.FileDescription;
			}
			catch
			{
			}
			return (App: string.IsNullOrWhiteSpace(desc) ? exe : desc.Trim(), Exe: exe);
		}
		catch
		{
			return (App: null, Exe: null);
		}
	}

	private void Store(Captured c, string? app, string? exe)
	{
		lock (_storeGate)
		{
			ClipEntry e = new ClipEntry
			{
				Kind = c.Kind,
				App = app,
				Exe = exe
			};
			byte[] png = null;
			switch (c.Kind)
			{
			default:
				return;
			case "text":
			{
				string text = c.Text;
				if (string.IsNullOrWhiteSpace(text))
				{
					return;
				}
				if (text.Length > 1000000)
				{
					text = text.Substring(0, 1000000);
					e.Truncated = true;
				}
				e.Text = text;
				e.Size = text.Length;
				e.Hash = Hash(MemoryMarshal.AsBytes<char>(text));
				break;
			}
			case "files":
			{
				List<string> files = c.Files;
				if (files == null || files.Count <= 0)
				{
					return;
				}
				e.Files = c.Files;
				e.Size = c.Files.Count;
				e.Hash = Hash(Encoding.UTF8.GetBytes(string.Join('\n', c.Files)));
				break;
			}
			case "image":
				{
					byte[] png2 = c.Png;
					if (png2 != null && png2.Length > 24)
					{
						(int, int)? tuple = PngSize(c.Png);
						if (tuple.HasValue)
						{
							(int, int) ps = tuple.GetValueOrDefault();
							png = c.Png;
							(e.W, e.H) = ps;
							goto IL_0231;
						}
					}
					if (c.Dib != null)
					{
						(byte[], int, int)? tuple3 = DibToPng(c.Dib);
						if (tuple3.HasValue)
						{
							(byte[], int, int) conv = tuple3.GetValueOrDefault();
							(png, _, _) = conv;
							e.W = conv.Item2;
							e.H = conv.Item3;
						}
					}
					goto IL_0231;
				}
				IL_0231:
				if (png == null)
				{
					return;
				}
				e.Size = png.Length;
				e.Hash = Hash(c.Dib ?? png);
				break;
			}
			long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
			string date;
			ClipEntry saved;
			bool added;
			lock (_lock)
			{
				EnsureToday();
				date = _todayKey;
				ClipEntry same = null;
				if (e.Kind == "image")
				{
					(string, string, long)? pendingImage = _pendingImage;
					if (pendingImage.HasValue)
					{
						(string, string, long) valueOrDefault = pendingImage.GetValueOrDefault();
						string pd = valueOrDefault.Item1;
						string pid = valueOrDefault.Item2;
						long until = valueOrDefault.Item3;
						_pendingImage = null;
						if (until > Environment.TickCount64 && pd == date)
						{
							same = _today.FirstOrDefault((ClipEntry x) => x.Id == pid);
						}
					}
				}
				if (same == null)
				{
					same = _today.FirstOrDefault((ClipEntry x) => x.Hash == e.Hash && x.Kind == e.Kind);
				}
				if (same != null)
				{
					same.Time = now;
					same.Count++;
					if (app != null)
					{
						same.App = app;
						same.Exe = exe;
					}
					saved = same;
					added = false;
				}
				else
				{
					e.Id = DocStore.NewId();
					ClipEntry clipEntry3 = e;
					long time = (e.First = now);
					clipEntry3.Time = time;
					if (png != null)
					{
						e.Image = e.Id + ".png";
						File.WriteAllBytes(Path.Combine(ImgDir, e.Image), png);
					}
					_today.Add(e);
					saved = e;
					added = true;
				}
				Save(date, _today);
			}
			hub.Publish(added ? "clipboard.added" : "clipboard.updated", new
			{
				date = date,
				entry = saved
			});
			if (added && saved.Kind == "image")
			{
				string sid = saved.Id;
				Task.Run(async () =>
				{
					try
					{
						await ImageText(date, sid);
					}
					catch
					{
					}
				});
			}
			try
			{
				Stored?.Invoke(date, Clone(saved), added);
			}
			catch (Exception ex)
			{
				Log.Error("Буфер обмена: подписчик", ex);
			}
		}
	}

	private static string Hash(ReadOnlySpan<byte> data)
	{
		return XxHash64.HashToUInt64(data, 0L).ToString("x16");
	}

	private void EnsureToday()
	{
		string key = Today();
		if (key == _todayKey)
		{
			return;
		}
		bool rolled = _todayKey != "";
		_todayKey = key;
		_today = ReadFile(key);
		if (!rolled)
		{
			return;
		}
		ThreadPool.QueueUserWorkItem((object? _) =>
		{
			try
			{
				Cleanup();
			}
			catch
			{
			}
		});
	}

	private string FileOf(string date)
	{
		return Path.Combine(_dir, date + ".json");
	}

	private List<ClipEntry> ReadFile(string date)
	{
		string f = FileOf(date);
		if (!File.Exists(f))
		{
			return new List<ClipEntry>();
		}
		try
		{
			return JsonSerializer.Deserialize<List<ClipEntry>>(File.ReadAllText(f), Json.Options) ?? new List<ClipEntry>();
		}
		catch (Exception ex)
		{
			Log.Error("Повреждён файл буфера " + f, ex);
			return new List<ClipEntry>();
		}
	}

	private void Save(string date, List<ClipEntry> list)
	{
		_summaries.Remove(date);
		string f = FileOf(date);
		if (list.Count == 0)
		{
			if (File.Exists(f))
			{
				File.Delete(f);
			}
		}
		else
		{
			File.WriteAllText(f + ".tmp", JsonSerializer.Serialize(list, Json.Options));
			File.Move(f + ".tmp", f, overwrite: true);
		}
	}

	private List<ClipEntry> DayList(string date)
	{
		if (!DateRx.IsMatch(date))
		{
			throw new ApiException("Неверная дата");
		}
		EnsureToday();
		if (!(date == _todayKey))
		{
			return ReadFile(date);
		}
		return _today;
	}

	private static ClipDay Summary(string date, List<ClipEntry> l)
	{
		return new ClipDay(date, l.Count, Enumerable.Count(l, (ClipEntry x) => x.Pinned), Enumerable.Count(l, (ClipEntry x) => x.Kind == "text"), Enumerable.Count(l, (ClipEntry x) => x.Kind == "image"), Enumerable.Count(l, (ClipEntry x) => x.Kind == "files"));
	}

	private IEnumerable<string> AllDates()
	{
		return (from d in Directory.EnumerateFiles(_dir, "*.json").Select(Path.GetFileNameWithoutExtension)
			where d != null && DateRx.IsMatch(d)
			select (d)).OrderByDescending((string d) => d, StringComparer.Ordinal);
	}

	public List<ClipDay> Days()
	{
		lock (_lock)
		{
			EnsureToday();
			List<ClipDay> res = new List<ClipDay>();
			foreach (string d in AllDates())
			{
				if (!_summaries.TryGetValue(d, out ClipDay s))
				{
					s = (_summaries[d] = Summary(d, DayList(d)));
				}
				if (s.Count > 0)
				{
					res.Add(s);
				}
			}
			return res;
		}
	}

	public List<ClipEntry> Day(string date)
	{
		lock (_lock)
		{
			return (from x in DayList(date)
				orderby x.Time descending
				select x).Select(Clone).ToList();
		}
	}

	public List<ClipGroup> Pinned()
	{
		List<ClipGroup> res = new List<ClipGroup>();
		foreach (ClipDay d in from clipDay in Days()
			where clipDay.Pinned > 0
			select clipDay)
		{
			lock (_lock)
			{
				res.Add(new ClipGroup(d.Date, (from x in DayList(d.Date)
					where x.Pinned
					orderby x.Time descending
					select x).Select(Clone).ToList()));
			}
		}
		return res;
	}

	public List<ClipGroup> Search(string? q, string? kind, int limit = 600)
	{
		q = q?.Trim();
		List<ClipGroup> res = new List<ClipGroup>();
		int total = 0;
		foreach (string d in from x in Days()
			select x.Date)
		{
			List<ClipEntry> items;
			lock (_lock)
			{
				items = (from x in DayList(d)
					where Match(x, q, kind)
					orderby x.Time descending
					select x).Select(Clone).ToList();
			}
			if (items.Count != 0)
			{
				if (total + items.Count > limit)
				{
					items = items.Take(limit - total).ToList();
				}
				res.Add(new ClipGroup(d, items));
				total += items.Count;
				if (total >= limit)
				{
					break;
				}
			}
		}
		return res;
	}

	private static bool Match(ClipEntry e, string? q, string? kind)
	{
		if (!string.IsNullOrEmpty(kind) && kind != "all")
		{
			if (kind == "pinned")
			{
				if (!e.Pinned)
				{
					return false;
				}
			}
			else if (e.Kind != kind)
			{
				return false;
			}
		}
		if (string.IsNullOrEmpty(q))
		{
			return true;
		}
		string? text = e.Text;
		if (text == null || !text.Contains(q, StringComparison.OrdinalIgnoreCase))
		{
			List<string>? files = e.Files;
			if (files == null || !files.Any((string f) => f.Contains(q, StringComparison.OrdinalIgnoreCase)))
			{
				string? app = e.App;
				if (app == null || !app.Contains(q, StringComparison.OrdinalIgnoreCase))
				{
					return e.Ocr?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false;
				}
			}
		}
		return true;
	}

	private static ClipEntry Clone(ClipEntry e)
	{
		return JsonSerializer.Deserialize<ClipEntry>(JsonSerializer.Serialize(e, Json.Options), Json.Options);
	}

	private ClipEntry Mutate(string date, string id, Action<ClipEntry> fn)
	{
		ClipEntry copy;
		lock (_lock)
		{
			List<ClipEntry> list = DayList(date);
			ClipEntry e = list.FirstOrDefault((ClipEntry x) => x.Id == id) ?? throw new ApiException("Запись не найдена", 404);
			fn(e);
			Save(date, list);
			copy = Clone(e);
		}
		hub.Publish("clipboard.changed", new { date });
		return copy;
	}

	public async Task<string> ImageText(string date, string id)
	{
		ClipEntry e;
		lock (_lock)
		{
			e = DayList(date).FirstOrDefault((ClipEntry x) => x.Id == id);
		}
		if (e == null || e.Kind != "image")
		{
			throw new ApiException("Картинка не найдена", 404);
		}
		if (e.Ocr != null)
		{
			return e.Ocr;
		}
		await OcrGate.WaitAsync();
		try
		{
			lock (_lock)
			{
				e = DayList(date).FirstOrDefault((ClipEntry x) => x.Id == id);
			}
			if (e != null && e.Ocr != null)
			{
				return e.Ocr;
			}
			string text = (await ScreenOcrService.TextOf(await File.ReadAllBytesAsync(ImagePath(date, id)))).Trim();
			if (text.Length > 4000)
			{
				text = text.Substring(0, 4000);
			}
			lock (_lock)
			{
				List<ClipEntry> list = DayList(date);
				ClipEntry cur = list.FirstOrDefault((ClipEntry x) => x.Id == id);
				if (cur != null)
				{
					cur.Ocr = text;
					Save(date, list);
				}
			}
			return text;
		}
		finally
		{
			OcrGate.Release();
		}
	}

	public ClipEntry SetPinned(string date, string id, bool pinned)
	{
		return Mutate(date, id, (ClipEntry e) =>
		{
			e.Pinned = pinned;
		});
	}

	public bool Delete(string date, string id)
	{
		lock (_lock)
		{
			List<ClipEntry> list = DayList(date);
			ClipEntry e = list.FirstOrDefault((ClipEntry x) => x.Id == id);
			if (e == null)
			{
				return false;
			}
			list.Remove(e);
			DeleteImage(e);
			Save(date, list);
		}
		hub.Publish("clipboard.changed", new { date });
		return true;
	}

	public int ClearDay(string date, bool all)
	{
		int removed;
		lock (_lock)
		{
			List<ClipEntry> list = DayList(date);
			List<ClipEntry> gone = list.Where((ClipEntry x) => all || !x.Pinned).ToList();
			foreach (ClipEntry e in gone)
			{
				list.Remove(e);
				DeleteImage(e);
			}
			removed = gone.Count;
			Save(date, list);
		}
		hub.Publish("clipboard.changed", new { date });
		return removed;
	}

	private void DeleteImage(ClipEntry e)
	{
		if (e.Image == null)
		{
			return;
		}
		try
		{
			File.Delete(Path.Combine(ImgDir, e.Image));
		}
		catch
		{
		}
	}

	public string ImagePath(string date, string id)
	{
		string name;
		lock (_lock)
		{
			name = DayList(date).FirstOrDefault((ClipEntry x) => x.Id == id)?.Image;
		}
		string p = ((name == null) ? null : Path.Combine(ImgDir, name));
		if (p == null || !File.Exists(p))
		{
			throw new ApiException("Картинка не найдена", 404);
		}
		return p;
	}

	public void Ingest(string kind, string? text, List<string>? files, byte[]? png)
	{
		Volatile.Write(ref _ingestAt, Environment.TickCount64);
		if (!_enabled || kind == "ping")
		{
			return;
		}
		string app = null;
		string exe = null;
		OriginMark o = _origin;
		if ((object)o != null && o.Until > Environment.TickCount64)
		{
			app = o.App;
			exe = "phone";
			_origin = null;
		}
		Captured captured;
		switch (kind)
		{
		case "text":
			if (!string.IsNullOrEmpty(text))
			{
				captured = new Captured("text", (text.Length > 1000001) ? text.Substring(0, 1000001) : text, null, null, null);
				break;
			}
			goto default;
		case "files":
			if (files != null && files.Count > 0)
			{
				captured = new Captured("files", null, files.Take(5000).ToList(), null, null);
				break;
			}
			goto default;
		case "image":
			if (_images && png != null && png.Length > 0)
			{
				captured = new Captured("image", null, null, png, null);
				break;
			}
			goto default;
		default:
			captured = null;
			break;
		}
		Captured c = captured;
		if (c == null)
		{
			return;
		}
		ThreadPool.QueueUserWorkItem((object? _) =>
		{
			try
			{
				Store(c, app, exe);
			}
			catch (Exception ex)
			{
				Log.Error("Буфер обмена: сохранение", ex);
			}
		});
	}

	private void WriteViaElectron(object payload)
	{
		if (Environment.TickCount64 - Volatile.Read(in _ingestAt) > 15000)
		{
			throw new ApiException("Буфер обмена недоступен: окно OmniDesk ещё не подключилось", 503);
		}
		hub.Publish("clipboard.write", payload);
	}

	public void PutText(string text, string origin)
	{
		_origin = new OriginMark(origin, Environment.TickCount64 + 3000);
		SetText(text);
	}

	public void PutImage(byte[] bgra, int w, int h, byte[]? png, string origin)
	{
		if (w <= 0 || h <= 0 || bgra.Length < (long)w * (long)h * 4)
		{
			throw new ApiException("Неверная картинка");
		}
		if (png == null)
		{
			png = PngFromBgra(bgra, w, h);
		}
		if (!OperatingSystem.IsWindows())
		{
			_origin = new OriginMark(origin, Environment.TickCount64 + 4000);
			WriteViaElectron(new
			{
				png = Convert.ToBase64String(png)
			});
			return;
		}
		byte[] dib = new byte[40 + (long)w * (long)h * 4];
		BitConverter.GetBytes(40).CopyTo(dib, 0);
		BitConverter.GetBytes(w).CopyTo(dib, 4);
		BitConverter.GetBytes(h).CopyTo(dib, 8);
		BitConverter.GetBytes((ushort)1).CopyTo(dib, 12);
		BitConverter.GetBytes((ushort)32).CopyTo(dib, 14);
		BitConverter.GetBytes(w * h * 4).CopyTo(dib, 20);
		int row = w * 4;
		for (int y = 0; y < h; y++)
		{
			Buffer.BlockCopy(bgra, y * row, dib, 40 + (h - 1 - y) * row, row);
		}
		_origin = new OriginMark(origin, Environment.TickCount64 + 4000);
		WithClipboard(() =>
		{
			SetData(8u, dib);
			if (_fmtPng != 0)
			{
				SetData(_fmtPng, png);
			}
		});
	}

	public List<(string Date, ClipEntry Entry)> Recent(int n)
	{
		List<(string, ClipEntry)> res = new List<(string, ClipEntry)>();
		foreach (ClipDay d in Days())
		{
			foreach (ClipEntry e in Day(d.Date))
			{
				res.Add((d.Date, e));
				if (res.Count >= n)
				{
					return res;
				}
			}
		}
		return res;
	}

	internal static byte[] PngFromBgra(byte[] bgra, int w, int h)
	{
		int rowLen = w * 4;
		byte[] raw = new byte[(long)(rowLen + 1) * (long)h];
		long pos = 0L;
		for (int y = 0; y < h; y++)
		{
			raw[pos++] = 0;
			int x = 0;
			int i = y * rowLen;
			while (x < w)
			{
				raw[pos++] = bgra[i + 2];
				raw[pos++] = bgra[i + 1];
				raw[pos++] = bgra[i];
				raw[pos++] = bgra[i + 3];
				x++;
				i += 4;
			}
		}
		return EncodePng(w, h, alpha: true, raw);
	}

	public string Copy(string date, string id)
	{
		ClipEntry e;
		lock (_lock)
		{
			e = Clone(DayList(date).FirstOrDefault((ClipEntry x) => x.Id == id) ?? throw new ApiException("Запись не найдена", 404));
			if (e.Kind == "image")
			{
				_pendingImage = (date, id, Environment.TickCount64 + 4000);
			}
		}
		string kind = e.Kind;
		if (!(kind == "text"))
		{
			if (kind == "files")
			{
				SetFiles(e.Files ?? new List<string>());
				return "backend";
			}
			return "image";
		}
		SetText(e.Text ?? "");
		return "backend";
	}

	private void SetText(string text)
	{
		if (!OperatingSystem.IsWindows())
		{
			WriteViaElectron(new { text });
			return;
		}
		byte[] bytes = Encoding.Unicode.GetBytes(text + "\0");
		WithClipboard(() =>
		{
			SetData(13u, bytes);
		});
	}

	private void SetFiles(List<string> files)
	{
		List<string> missing = files.Where((string f) => !File.Exists(f) && !Directory.Exists(f)).ToList();
		if (missing.Count == files.Count)
		{
			throw new ApiException("Этих файлов больше нет на диске");
		}
		if (!OperatingSystem.IsWindows())
		{
			WriteViaElectron(new
			{
				files = files.Except(missing).ToList()
			});
			return;
		}
		byte[] list = Encoding.Unicode.GetBytes(string.Join('\0', files.Except(missing)) + "\0\0");
		byte[] drop = new byte[20 + list.Length];
		BitConverter.GetBytes(20).CopyTo(drop, 0);
		BitConverter.GetBytes(1).CopyTo(drop, 16);
		list.CopyTo(drop, 20);
		WithClipboard(() =>
		{
			SetData(15u, drop);
			if (_fmtDropEffect != 0)
			{
				SetData(_fmtDropEffect, BitConverter.GetBytes(1));
			}
		});
	}

	private void WithClipboard(Action fill)
	{
		if (!OpenWithRetry(_hwnd))
		{
			throw new ApiException("Буфер обмена занят другой программой", 409);
		}
		try
		{
			EmptyClipboard();
			fill();
		}
		finally
		{
			CloseClipboard();
		}
	}

	private static void SetData(uint fmt, byte[] data)
	{
		nint h = GlobalAlloc(2u, (nuint)data.Length);
		if (h == 0)
		{
			throw new ApiException("Не хватает памяти для буфера обмена", 500);
		}
		nint p = GlobalLock(h);
		Marshal.Copy(data, 0, p, data.Length);
		GlobalUnlock(h);
		if (SetClipboardData(fmt, h) == 0)
		{
			GlobalFree(h);
		}
	}

	private void Cleanup()
	{
		if (_keepDays <= 0)
		{
			return;
		}
		string border = DateTime.Now.Date.AddDays(-_keepDays).ToString("yyyy-MM-dd");
		foreach (string d in (from strA in AllDates()
			where string.CompareOrdinal(strA, border) < 0
			select strA).ToList())
		{
			lock (_lock)
			{
				List<ClipEntry> list = DayList(d);
				foreach (ClipEntry e in list.Where((ClipEntry x) => !x.Pinned).ToList())
				{
					list.Remove(e);
					DeleteImage(e);
				}
				Save(d, list);
			}
		}
	}

	private static (int, int)? PngSize(byte[] png)
	{
		if (png[0] != 137 || png[1] != 80)
		{
			return null;
		}
		int w = (png[16] << 24) | (png[17] << 16) | (png[18] << 8) | png[19];
		int h = (png[20] << 24) | (png[21] << 16) | (png[22] << 8) | png[23];
		if (w <= 0 || h <= 0)
		{
			return null;
		}
		return (w, h);
	}

	private static (byte[] Png, int W, int H)? DibToPng(byte[] dib)
	{
		if (dib.Length < 40)
		{
			return null;
		}
		int hs = BitConverter.ToInt32(dib, 0);
		int w = BitConverter.ToInt32(dib, 4);
		int hRaw = BitConverter.ToInt32(dib, 8);
		int bpp = BitConverter.ToUInt16(dib, 14);
		int comp = BitConverter.ToInt32(dib, 16);
		int clrUsed = BitConverter.ToInt32(dib, 32);
		if (w <= 0 || hRaw == 0 || (bpp != 24 && bpp != 32) || (comp != 0 && comp != 3))
		{
			return null;
		}
		bool topDown = hRaw < 0;
		int h = Math.Abs(hRaw);
		if ((long)w * (long)h > 60000000)
		{
			return null;
		}
		int offset = hs + ((comp == 3 && hs == 40) ? 12 : 0) + Math.Max(0, clrUsed) * 4;
		int stride = (w * bpp + 31) / 32 * 4;
		if (offset + (long)stride * (long)h > dib.Length)
		{
			return null;
		}
		int bp = bpp / 8;
		bool alpha = false;
		if (bpp == 32)
		{
			for (int y = 0; y < h; y++)
			{
				if (alpha)
				{
					break;
				}
				int x = 0;
				int i = offset + y * stride + 3;
				while (x < w)
				{
					if (dib[i] != 0)
					{
						alpha = true;
						break;
					}
					x++;
					i += 4;
				}
			}
		}
		int ch = (alpha ? 4 : 3);
		int rowLen = w * ch;
		byte[] raw = new byte[(long)(rowLen + 1) * (long)h];
		byte[] prev = new byte[rowLen];
		byte[] cur = new byte[rowLen];
		long pos = 0L;
		for (int j = 0; j < h; j++)
		{
			int src = offset + (topDown ? j : (h - 1 - j)) * stride;
			int x2 = 0;
			int o = 0;
			int i2 = src;
			while (x2 < w)
			{
				cur[o++] = dib[i2 + 2];
				cur[o++] = dib[i2 + 1];
				cur[o++] = dib[i2];
				if (alpha)
				{
					cur[o++] = dib[i2 + 3];
				}
				x2++;
				i2 += bp;
			}
			raw[pos++] = 2;
			for (int k = 0; k < rowLen; k++)
			{
				raw[pos++] = (byte)(cur[k] - prev[k]);
			}
			byte[] array = cur;
			cur = prev;
			prev = array;
		}
		return (EncodePng(w, h, alpha, raw), w, h);
	}

	private static byte[] EncodePng(int w, int h, bool alpha, byte[] filtered)
	{
		using MemoryStream ms = new MemoryStream();
		ms.Write(new byte[8] { 137, 80, 78, 71, 13, 10, 26, 10 });
		byte[] ihdr = new byte[13];
		BE(ihdr, 0, (uint)w);
		BE(ihdr, 4, (uint)h);
		ihdr[8] = 8;
		ihdr[9] = (byte)(alpha ? 6u : 2u);
		Chunk(ms, "IHDR", ihdr);
		using (MemoryStream z = new MemoryStream())
		{
			using (ZLibStream zs = new ZLibStream(z, CompressionLevel.Optimal, leaveOpen: true))
			{
				zs.Write(filtered);
			}
			Chunk(ms, "IDAT", z.ToArray());
		}
		Chunk(ms, "IEND", Array.Empty<byte>());
		return ms.ToArray();
	}

	private static void Chunk(Stream s, string type, byte[] data)
	{
		byte[] head = new byte[8];
		BE(head, 0, (uint)data.Length);
		Encoding.ASCII.GetBytes(type, 0, 4, head, 4);
		s.Write(head);
		s.Write(data);
		Crc32 crc = new Crc32();
		crc.Append(head.AsSpan(4));
		crc.Append(data);
		byte[] tail = new byte[4];
		BE(tail, 0, crc.GetCurrentHashAsUInt32());
		s.Write(tail);
	}

	private static void BE(byte[] b, int at, uint v)
	{
		b[at] = (byte)(v >> 24);
		b[at + 1] = (byte)(v >> 16);
		b[at + 2] = (byte)(v >> 8);
		b[at + 3] = (byte)v;
	}

	[DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern ushort RegisterClassExW(ref WndClassEx wc);

	[DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern nint CreateWindowExW(uint ex, string cls, string name, uint style, int x, int y, int w, int h, nint parent, nint menu, nint inst, nint param);

	[DllImport("user32.dll")]
	private static extern nint DefWindowProcW(nint hwnd, uint msg, nint w, nint l);

	[DllImport("user32.dll")]
	private static extern bool DestroyWindow(nint hwnd);

	[DllImport("user32.dll", SetLastError = true)]
	private static extern bool AddClipboardFormatListener(nint hwnd);

	[DllImport("user32.dll")]
	private static extern bool RemoveClipboardFormatListener(nint hwnd);

	[DllImport("user32.dll")]
	private static extern int GetMessageW(out Msg msg, nint hwnd, uint min, uint max);

	[DllImport("user32.dll")]
	private static extern bool TranslateMessage(ref Msg msg);

	[DllImport("user32.dll")]
	private static extern nint DispatchMessageW(ref Msg msg);

	[DllImport("user32.dll")]
	private static extern bool PostThreadMessageW(uint thread, uint msg, nint w, nint l);

	[DllImport("user32.dll")]
	private static extern nuint SetTimer(nint hwnd, nuint id, uint ms, nint proc);

	[DllImport("user32.dll")]
	private static extern bool KillTimer(nint hwnd, nuint id);

	[DllImport("user32.dll", SetLastError = true)]
	private static extern bool OpenClipboard(nint hwnd);

	[DllImport("user32.dll")]
	private static extern bool CloseClipboard();

	[DllImport("user32.dll")]
	private static extern bool EmptyClipboard();

	[DllImport("user32.dll")]
	private static extern bool IsClipboardFormatAvailable(uint fmt);

	[DllImport("user32.dll")]
	private static extern nint GetClipboardData(uint fmt);

	[DllImport("user32.dll")]
	private static extern nint SetClipboardData(uint fmt, nint h);

	[DllImport("user32.dll")]
	private static extern nint GetClipboardOwner();

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern uint RegisterClipboardFormatW(string name);

	[DllImport("user32.dll")]
	private static extern nint GetForegroundWindow();

	[DllImport("user32.dll")]
	private static extern uint GetWindowThreadProcessId(nint hwnd, out uint pid);

	[DllImport("kernel32.dll")]
	private static extern nint GlobalLock(nint h);

	[DllImport("kernel32.dll")]
	private static extern bool GlobalUnlock(nint h);

	[DllImport("kernel32.dll")]
	private static extern nuint GlobalSize(nint h);

	[DllImport("kernel32.dll")]
	private static extern nint GlobalAlloc(uint flags, nuint bytes);

	[DllImport("kernel32.dll")]
	private static extern nint GlobalFree(nint h);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
	private static extern nint GetModuleHandleW(string? name);

	[DllImport("kernel32.dll")]
	private static extern uint GetCurrentThreadId();

	[DllImport("shell32.dll", CharSet = CharSet.Unicode)]
	private static extern uint DragQueryFileW(nint hDrop, uint i, StringBuilder? buf, uint size);
}
