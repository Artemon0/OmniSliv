using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Threading;
using System.Threading.Tasks;
using OmniDesk.Linux;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace OmniDesk.Services.Bots;

public static class PcNative
{
	public sealed record WinInfo(long Hwnd, string Title, string Process, int Pid);

	public sealed record Match(int X, int Y, int W, int H, double Score);

	private delegate bool EnumProc(nint hwnd, nint lParam);

	private struct LastInputInfo
	{
		public uint Size;

		public uint Time;
	}

	private static readonly Dictionary<int, (string Name, long At)> NameCache = new Dictionary<int, (string, long)>();

	public static List<WinInfo> ListWindows()
	{
		if (!OperatingSystem.IsWindows())
		{
			return (from w in LinuxX11.Windows()
				select new WinInfo(w.Id, w.Title, ProcName(w.Pid), w.Pid)).ToList();
		}
		List<WinInfo> list = new List<WinInfo>();
		EnumWindows((nint hwnd, nint _) =>
		{
			if (!IsWindowVisible(hwnd))
			{
				return true;
			}
			int windowTextLengthW = GetWindowTextLengthW(hwnd);
			if (windowTextLengthW == 0)
			{
				return true;
			}
			char[] array = new char[windowTextLengthW + 1];
			int windowTextW = GetWindowTextW(hwnd, array, array.Length);
			GetWindowThreadProcessId(hwnd, out var pid);
			list.Add(new WinInfo(hwnd, new string(array, 0, windowTextW), ProcName((int)pid), (int)pid));
			return true;
		}, 0);
		return list;
	}

	public static string ProcName(int pid)
	{
		lock (NameCache)
		{
			if (NameCache.TryGetValue(pid, out (string, long) c) && Environment.TickCount64 - c.Item2 < 30000)
			{
				return c.Item1;
			}
		}
		string name;
		try
		{
			using Process p = Process.GetProcessById(pid);
			name = p.ProcessName;
		}
		catch
		{
			name = "";
		}
		lock (NameCache)
		{
			if (NameCache.Count > 500)
			{
				NameCache.Clear();
			}
			NameCache[pid] = (name, Environment.TickCount64);
			return name;
		}
	}

	public static WinInfo? Foreground()
	{
		if (!OperatingSystem.IsWindows())
		{
			LinuxX11.Win a = LinuxX11.Active();
			if ((object)a == null)
			{
				return null;
			}
			return new WinInfo(a.Id, a.Title, ProcName(a.Pid), a.Pid);
		}
		nint hwnd = GetForegroundWindow();
		if (hwnd == 0)
		{
			return null;
		}
		int len = GetWindowTextLengthW(hwnd);
		char[] sb = new char[len + 1];
		int n = GetWindowTextW(hwnd, sb, sb.Length);
		GetWindowThreadProcessId(hwnd, out var pid);
		return new WinInfo(hwnd, new string(sb, 0, Math.Max(0, n)), ProcName((int)pid), (int)pid);
	}

	public static void Activate(long hwnd)
	{
		if (!OperatingSystem.IsWindows())
		{
			LinuxX11.Activate(hwnd);
			return;
		}
		if (IsIconic((nint)hwnd))
		{
			ShowWindow((nint)hwnd, 9);
		}
		InputSim.Key(164, down: true);
		InputSim.Key(164, down: false);
		SetForegroundWindow((nint)hwnd);
	}

	public static void Show(long hwnd, int cmd)
	{
		if (!OperatingSystem.IsWindows())
		{
			if ((cmd == 2 || (uint)(cmd - 6) <= 1u) ? true : false)
			{
				LinuxX11.Minimize(hwnd);
			}
			else if (cmd == 3)
			{
				LinuxX11.ToggleMaximize(hwnd);
			}
			else
			{
				LinuxX11.Activate(hwnd);
			}
		}
		else
		{
			ShowWindow((nint)hwnd, cmd);
		}
	}

	public static void Close(long hwnd)
	{
		if (!OperatingSystem.IsWindows())
		{
			LinuxX11.Close(hwnd);
		}
		else
		{
			PostMessageW((nint)hwnd, 16u, 0, 0);
		}
	}

	public static double IdleSeconds()
	{
		if (!OperatingSystem.IsWindows())
		{
			return (double)Math.Max(0L, LinuxX11.IdleMs()) / 1000.0;
		}
		LastInputInfo info = new LastInputInfo
		{
			Size = (uint)Marshal.SizeOf<LastInputInfo>()
		};
		if (!GetLastInputInfo(ref info))
		{
			return 0.0;
		}
		return (double)((uint)Environment.TickCount - info.Time) / 1000.0;
	}

	public static uint ClipboardSeq()
	{
		if (!OperatingSystem.IsWindows())
		{
			return (uint)(ClipboardText()?.GetHashCode() ?? 0);
		}
		return GetClipboardSequenceNumber();
	}

	public static string? ClipboardText()
	{
		if (!OperatingSystem.IsWindows())
		{
			return LinuxDesktop.ClipboardText();
		}
		for (int i = 0; i < 10; i++)
		{
			if (OpenClipboard(0))
			{
				try
				{
					nint hData = GetClipboardData(13u);
					if (hData == 0)
					{
						return null;
					}
					nint ptr = GlobalLock(hData);
					if (ptr != 0)
					{
						try
						{
							return Marshal.PtrToStringUni(ptr);
						}
						finally
						{
							GlobalUnlock(hData);
						}
					}
					return null;
				}
				finally
				{
					CloseClipboard();
				}
			}
			Thread.Sleep(30);
		}
		throw new BotException("Буфер обмена занят другой программой");
	}

	public static void SetClipboardText(string text)
	{
		if (!OperatingSystem.IsWindows())
		{
			LinuxDesktop.SetClipboardText(text);
			return;
		}
		for (int i = 0; i < 10; i++)
		{
			if (OpenClipboard(0))
			{
				try
				{
					EmptyClipboard();
					int bytes = (text.Length + 1) * 2;
					nint h = GlobalAlloc(2u, (nuint)bytes);
					nint ptr = GlobalLock(h);
					char[] chars = (text + "\0").ToCharArray();
					Marshal.Copy(chars, 0, ptr, chars.Length);
					GlobalUnlock(h);
					if (SetClipboardData(13u, h) == 0)
					{
						throw new BotException("Не удалось записать в буфер обмена");
					}
					return;
				}
				finally
				{
					CloseClipboard();
				}
			}
			Thread.Sleep(30);
		}
		throw new BotException("Буфер обмена занят другой программой");
	}

	public static (int X, int Y, int W, int H) VirtualScreen()
	{
		if (!OperatingSystem.IsWindows())
		{
			return LinuxScreen.Virtual();
		}
		nint prev = SetThreadDpiAwarenessContext(-4);
		try
		{
			return (X: GetSystemMetrics(76), Y: GetSystemMetrics(77), W: GetSystemMetrics(78), H: GetSystemMetrics(79));
		}
		finally
		{
			SetThreadDpiAwarenessContext(prev);
		}
	}

	public static (int X, int Y, int W, int H) PrimaryScreen()
	{
		if (!OperatingSystem.IsWindows())
		{
			return LinuxScreen.Primary();
		}
		nint prev = SetThreadDpiAwarenessContext(-4);
		try
		{
			return (X: 0, Y: 0, W: GetSystemMetrics(0), H: GetSystemMetrics(1));
		}
		finally
		{
			SetThreadDpiAwarenessContext(prev);
		}
	}

	public static async Task<byte[]> EncodePng(byte[] bgra, int w, int h)
	{
		using InMemoryRandomAccessStream ms = new InMemoryRandomAccessStream();
		BitmapEncoder enc = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, ms);
		enc.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, (uint)w, (uint)h, 96.0, 96.0, bgra);
		await enc.FlushAsync();
		byte[] bytes = new byte[ms.Size];
		using DataReader reader = new DataReader(ms.GetInputStreamAt(0uL));
		await reader.LoadAsync((uint)ms.Size);
		reader.ReadBytes(bytes);
		return bytes;
	}

	public static async Task<(byte[] Bgra, int W, int H)> DecodeImage(byte[] data)
	{
		using InMemoryRandomAccessStream ms = new InMemoryRandomAccessStream();
		using (DataWriter writer = new DataWriter(ms.GetOutputStreamAt(0uL)))
		{
			writer.WriteBytes(data);
			await writer.StoreAsync();
			await writer.FlushAsync();
			writer.DetachStream();
		}
		ms.Seek(0uL);
		BitmapDecoder dec = await BitmapDecoder.CreateAsync(ms);
		return (Bgra: (await dec.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, new BitmapTransform(), ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage)).DetachPixelData(), W: (int)dec.PixelWidth, H: (int)dec.PixelHeight);
	}

	public static async Task<byte[]> ScreenshotPng(bool all)
	{
		int x;
		int y;
		int w;
		int h;
		if (all)
		{
			(x, y, w, h) = VirtualScreen();
		}
		else
		{
			(x, y, w, h) = PrimaryScreen();
		}
		byte[] px = ScreenCapture.Capture(x, y, w, h);
		return await EncodePng(px, w, h);
	}

	private static byte[] Gray(byte[] bgra, int w, int h)
	{
		byte[] g = new byte[w * h];
		int i = 0;
		int p = 0;
		while (i < g.Length)
		{
			g[i] = (byte)(bgra[p] * 29 + bgra[p + 1] * 150 + bgra[p + 2] * 77 >> 8);
			i++;
			p += 4;
		}
		return g;
	}

	private static byte[] Down(byte[] g, int w, int h, int s, out int dw, out int dh)
	{
		dw = w / s;
		dh = h / s;
		byte[] r = new byte[dw * dh];
		int area = s * s;
		for (int y = 0; y < dh; y++)
		{
			for (int x = 0; x < dw; x++)
			{
				int sum = 0;
				for (int yy = 0; yy < s; yy++)
				{
					int row = (y * s + yy) * w + x * s;
					for (int xx = 0; xx < s; xx++)
					{
						sum += g[row + xx];
					}
				}
				r[y * dw + x] = (byte)(sum / area);
			}
		}
		return r;
	}

	private static long Sad(byte[] img, int iw, byte[] tpl, int tw, int th, int ox, int oy, long limit)
	{
		long sum = 0L;
		for (int y = 0; y < th; y++)
		{
			int ir = (oy + y) * iw + ox;
			int tr = y * tw;
			for (int x = 0; x < tw; x++)
			{
				sum += Math.Abs(img[ir + x] - tpl[tr + x]);
			}
			if (sum > limit)
			{
				return long.MaxValue;
			}
		}
		return sum;
	}

	public static Match? FindOnScreen(byte[] tplBgra, int tw, int th, double threshold, (int X, int Y, int W, int H)? region)
	{
		var (sx, sy, sw, sh) = region ?? VirtualScreen();
		if (tw > sw || th > sh)
		{
			return null;
		}
		byte[] screen = Gray(ScreenCapture.Capture(sx, sy, sw, sh), sw, sh);
		byte[] tpl = Gray(tplBgra, tw, th);
		double maxMad = (1.0 - Math.Clamp(threshold, 0.3, 1.0)) * 255.0;
		int s = Math.Clamp(Math.Min(tw, th) / 10, 1, 8);
		byte[] cs = Down(screen, sw, sh, s, out var cw, out var ch);
		byte[] ct = Down(tpl, tw, th, s, out var ctw, out var cth);
		List<(long, int, int)> cands = new List<(long, int, int)>();
		long coarseLimit = (long)((maxMad + 12.0) * (double)ctw * (double)cth);
		for (int y = 0; y + cth <= ch; y++)
		{
			for (int x = 0; x + ctw <= cw; x++)
			{
				long num;
				if (cands.Count < 8)
				{
					num = coarseLimit;
				}
				else
				{
					num = Math.Min(coarseLimit, cands[cands.Count - 1].Item1);
				}
				long limit = num;
				long v = Sad(cs, cw, ct, ctw, cth, x, y, limit);
				if (v != long.MaxValue)
				{
					cands.Add((v, x, y));
					cands.Sort(((long Sad, int X, int Y) a, (long Sad, int X, int Y) b) => a.Sad.CompareTo(b.Sad));
					if (cands.Count > 8)
					{
						cands.RemoveAt(8);
					}
				}
			}
		}
		Match best = null;
		long fullLimit = (long)(maxMad * (double)tw * (double)th);
		foreach (var item in cands)
		{
			int cx = item.Item2;
			int cy = item.Item3;
			for (int y2 = Math.Max(0, cy * s - s); y2 <= Math.Min(sh - th, cy * s + s); y2++)
			{
				for (int x2 = Math.Max(0, cx * s - s); x2 <= Math.Min(sw - tw, cx * s + s); x2++)
				{
					long v2 = Sad(screen, sw, tpl, tw, th, x2, y2, fullLimit);
					if (v2 != long.MaxValue)
					{
						double score = 1.0 - (double)v2 / (double)(tw * th) / 255.0;
						if (best == null || score > best.Score)
						{
							best = new Match(sx + x2, sy + y2, tw, th, score);
						}
						fullLimit = Math.Min(fullLimit, v2);
					}
				}
			}
		}
		if (!(best != null) || !(best.Score >= threshold))
		{
			return null;
		}
		return best;
	}

	[DllImport("user32.dll")]
	private static extern bool EnumWindows(EnumProc proc, nint lParam);

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static bool IsWindowVisible(nint hwnd)
	{
		int __retVal_native = __PInvoke(hwnd);
		return __retVal_native != 0;
		[DllImport("user32.dll", EntryPoint = "IsWindowVisible", ExactSpelling = true)]
		static extern int __PInvoke(nint __hwnd_native);
	}

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static bool IsIconic(nint hwnd)
	{
		int __retVal_native = __PInvoke(hwnd);
		return __retVal_native != 0;
		[DllImport("user32.dll", EntryPoint = "IsIconic", ExactSpelling = true)]
		static extern int __PInvoke(nint __hwnd_native);
	}

	[DllImport("user32.dll", ExactSpelling = true)]
	private static extern int GetWindowTextLengthW(nint hwnd);

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	private unsafe static int GetWindowTextW(nint hwnd, [Out] char[] text, int max)
	{
		int __retVal;
		fixed (char* ptr = &ArrayMarshaller<char, char>.ManagedToUnmanagedIn.GetPinnableReference(text))
		{
			void* __text_native = ptr;
			__retVal = __PInvoke(hwnd, (char*)__text_native, max);
		}
		return __retVal;
		[DllImport("user32.dll", EntryPoint = "GetWindowTextW", ExactSpelling = true)]
		unsafe static extern int __PInvoke(nint __hwnd_native, char* __text_native, int __max_native);
	}

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	private unsafe static uint GetWindowThreadProcessId(nint hwnd, out uint pid)
	{
		pid = 0u;
		uint __retVal;
		fixed (uint* __pid_native = &pid)
		{
			__retVal = __PInvoke(hwnd, __pid_native);
		}
		return __retVal;
		[DllImport("user32.dll", EntryPoint = "GetWindowThreadProcessId", ExactSpelling = true)]
		unsafe static extern uint __PInvoke(nint __hwnd_native, uint* __pid_native);
	}

	[DllImport("user32.dll", ExactSpelling = true)]
	private static extern nint GetForegroundWindow();

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static bool SetForegroundWindow(nint hwnd)
	{
		int __retVal_native = __PInvoke(hwnd);
		return __retVal_native != 0;
		[DllImport("user32.dll", EntryPoint = "SetForegroundWindow", ExactSpelling = true)]
		static extern int __PInvoke(nint __hwnd_native);
	}

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static bool ShowWindow(nint hwnd, int cmd)
	{
		int __retVal_native = __PInvoke(hwnd, cmd);
		return __retVal_native != 0;
		[DllImport("user32.dll", EntryPoint = "ShowWindow", ExactSpelling = true)]
		static extern int __PInvoke(nint __hwnd_native, int __cmd_native);
	}

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static bool PostMessageW(nint hwnd, uint msg, nint w, nint l)
	{
		int __retVal_native = __PInvoke(hwnd, msg, w, l);
		return __retVal_native != 0;
		[DllImport("user32.dll", EntryPoint = "PostMessageW", ExactSpelling = true)]
		static extern int __PInvoke(nint __hwnd_native, uint __msg_native, nint __w_native, nint __l_native);
	}

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	[return: MarshalAs(UnmanagedType.Bool)]
	private unsafe static bool GetLastInputInfo(ref LastInputInfo info)
	{
		int __retVal_native;
		fixed (LastInputInfo* __info_native = &info)
		{
			__retVal_native = __PInvoke(__info_native);
		}
		return __retVal_native != 0;
		[DllImport("user32.dll", EntryPoint = "GetLastInputInfo", ExactSpelling = true)]
		unsafe static extern int __PInvoke(LastInputInfo* __info_native);
	}

	[DllImport("user32.dll", ExactSpelling = true)]
	private static extern uint GetClipboardSequenceNumber();

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static bool OpenClipboard(nint owner)
	{
		int __retVal_native = __PInvoke(owner);
		return __retVal_native != 0;
		[DllImport("user32.dll", EntryPoint = "OpenClipboard", ExactSpelling = true)]
		static extern int __PInvoke(nint __owner_native);
	}

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static bool CloseClipboard()
	{
		int __retVal_native = __PInvoke();
		return __retVal_native != 0;
		[DllImport("user32.dll", EntryPoint = "CloseClipboard", ExactSpelling = true)]
		static extern int __PInvoke();
	}

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static bool EmptyClipboard()
	{
		int __retVal_native = __PInvoke();
		return __retVal_native != 0;
		[DllImport("user32.dll", EntryPoint = "EmptyClipboard", ExactSpelling = true)]
		static extern int __PInvoke();
	}

	[DllImport("user32.dll", ExactSpelling = true)]
	private static extern nint GetClipboardData(uint format);

	[DllImport("user32.dll", ExactSpelling = true)]
	private static extern nint SetClipboardData(uint format, nint data);

	[DllImport("kernel32.dll", ExactSpelling = true)]
	private static extern nint GlobalAlloc(uint flags, nuint bytes);

	[DllImport("kernel32.dll", ExactSpelling = true)]
	private static extern nint GlobalLock(nint h);

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static bool GlobalUnlock(nint h)
	{
		int __retVal_native = __PInvoke(h);
		return __retVal_native != 0;
		[DllImport("kernel32.dll", EntryPoint = "GlobalUnlock", ExactSpelling = true)]
		static extern int __PInvoke(nint __h_native);
	}

	[DllImport("user32.dll", ExactSpelling = true)]
	private static extern int GetSystemMetrics(int index);

	[DllImport("user32.dll", ExactSpelling = true)]
	private static extern nint SetThreadDpiAwarenessContext(nint context);
}
