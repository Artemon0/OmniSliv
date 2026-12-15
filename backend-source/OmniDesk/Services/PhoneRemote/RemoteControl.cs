using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading;
using System.Threading.Tasks;
using OmniDesk.Core;
using OmniDesk.Linux;
using OmniDesk.Services.Recorder;
using Windows.Foundation;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace OmniDesk.Services.PhoneRemote;

internal static class RemoteControl
{
	public sealed record Monitor(int Index, string Name, int X, int Y, int W, int H, bool Primary);

	private struct Pt
	{
		public int X;

		public int Y;
	}

	public static void Combo(string combo)
	{
		int[] vks = InputSim.ParseCombo(combo);
		int[] array = vks;
		foreach (int vk in array)
		{
			InputSim.Key(vk, down: true);
		}
		for (int i2 = vks.Length - 1; i2 >= 0; i2--)
		{
			InputSim.Key(vks[i2], down: false);
		}
	}

	public static void Text(string text)
	{
		foreach (char ch in text)
		{
			InputSim.Char(ch);
		}
	}

	public static void Backspace(int n)
	{
		for (int i = 0; i < Math.Clamp(n, 0, 200); i++)
		{
			InputSim.Key(8, down: true);
			InputSim.Key(8, down: false);
		}
	}

	public static void CursorTo(int x, int y)
	{
		if (!OperatingSystem.IsWindows())
		{
			InputSim.MoveTo(x, y);
			return;
		}
		nint prev = SetThreadDpiAwarenessContext(-4);
		try
		{
			if (!SetCursorPos(x, y)) throw new ApiException("Windows не разрешила переместить курсор. Проверьте, разблокирован ли ПК.");
		}
		finally
		{
			SetThreadDpiAwarenessContext(prev);
		}
	}

	public static (int X, int Y) CursorPos()
	{
		if (!OperatingSystem.IsWindows())
		{
			return InputSim.Cursor();
		}
		nint prev = SetThreadDpiAwarenessContext(-4);
		try
		{
			GetCursorPos(out var p);
			return (X: p.X, Y: p.Y);
		}
		finally
		{
			SetThreadDpiAwarenessContext(prev);
		}
	}

	public static void MonitorOff()
	{
		if (!OperatingSystem.IsWindows())
		{
			LinuxDesktop.MonitorOff();
		}
		else
		{
			PostMessageW(65535, 274u, 61808, 2);
		}
	}

	public static void Sleep()
	{
		if (!OperatingSystem.IsWindows())
		{
			LinuxDesktop.Sleep();
			return;
		}
		Task.Run(() =>
		{
			Thread.Sleep(600);
			Native.SetSuspendState(hibernate: false, forceCritical: false, disableWakeEvent: false);
		});
	}

	public static void Shutdown(bool restart, int seconds)
	{
		if (!OperatingSystem.IsWindows())
		{
			LinuxDesktop.Shutdown(restart, seconds);
			return;
		}
		Shell.Run("shutdown", $"{(restart ? "/r" : "/s")} /t {Math.Clamp(seconds, 0, 600)} /c \"OmniDesk: команда с телефона. Отменить: shutdown /a\"", 10000);
	}

	public static bool CancelShutdown()
	{
		if (!OperatingSystem.IsWindows())
		{
			return LinuxDesktop.CancelShutdown();
		}
		return Shell.Run("shutdown", "/a", 10000).Exit == 0;
	}

	public static List<object> Windows()
	{
		long fg = (OperatingSystem.IsWindows() ? GetForegroundWindow() : (LinuxX11.Active()?.Id ?? 0));
		return CaptureTargets.Windows().Take(40).Select((Func<WindowInfo, object>)((WindowInfo w) => new
		{
			h = w.Hwnd,
			title = w.Title,
			exe = w.Exe,
			app = MediaSessionService.FriendlyName(w.Exe),
			min = w.Minimized,
			active = (w.Hwnd == fg)
		}))
			.ToList();
	}

	public static void Activate(long hwnd)
	{
		if (!OperatingSystem.IsWindows())
		{
			LinuxX11.Activate(hwnd);
			return;
		}
		nint h = (nint)hwnd;
		if (!IsWindow(h))
		{
			throw new ApiException("Окно уже закрыто", 404);
		}
		InputSim.Key(135, down: true);
		InputSim.Key(135, down: false);
		nint fg = GetForegroundWindow();
		uint fgThread = GetWindowThreadProcessId(fg, out var _);
		uint me = GetCurrentThreadId();
		bool attached = fgThread != 0 && fgThread != me && AttachThreadInput(me, fgThread, attach: true);
		try
		{
			if (IsIconic(h))
			{
				ShowWindow(h, 9);
			}
			BringWindowToTop(h);
			SetForegroundWindow(h);
		}
		finally
		{
			if (attached)
			{
				AttachThreadInput(me, fgThread, attach: false);
			}
		}
	}

	public static void WindowCmd(long hwnd, string cmd)
	{
		if (!OperatingSystem.IsWindows())
		{
			switch (cmd)
			{
			case "activate":
				LinuxX11.Activate(hwnd);
				break;
			case "min":
				LinuxX11.Minimize(hwnd);
				break;
			case "max":
				LinuxX11.ToggleMaximize(hwnd);
				LinuxX11.Activate(hwnd);
				break;
			case "close":
				LinuxX11.Close(hwnd);
				break;
			default:
				throw new ApiException("Неизвестная команда окна");
			}
			return;
		}
		nint h = (nint)hwnd;
		if (!IsWindow(h))
		{
			throw new ApiException("Окно уже закрыто", 404);
		}
		switch (cmd)
		{
		case "activate":
			Activate(hwnd);
			break;
		case "min":
			ShowWindow(h, 6);
			break;
		case "max":
			ShowWindow(h, IsZoomed(h) ? 9 : 3);
			Activate(hwnd);
			break;
		case "close":
			PostMessageW(h, 16u, 0, 0);
			break;
		default:
			throw new ApiException("Неизвестная команда окна");
		}
	}

	public static void Open(string target)
	{
		target = Environment.ExpandEnvironmentVariables(target.Trim());
		if (target.Length == 0)
		{
			throw new ApiException("Не указано, что открыть");
		}
		if (!OperatingSystem.IsWindows())
		{
			LinuxDesktop.Open(target);
			return;
		}
		Process.Start(new ProcessStartInfo(target)
		{
			UseShellExecute = true
		})?.Dispose();
	}

	// Enumerating DXGI adapters for every pointer sample can block the receive loop.
	private static readonly object DisplayLock = new();
	private static IReadOnlyList<Monitor> displays = Array.Empty<Monitor>();
	private static long refreshAt;

	public static List<Monitor> Monitors() => CaptureTargets.Outputs().Select((o, i) =>
		new Monitor(i, $"Монитор {i + 1}", o.X, o.Y, o.W, o.H, o.X == 0 && o.Y == 0)).ToList();

	public static IReadOnlyList<Monitor> CachedMonitors()
	{
		lock (DisplayLock)
		{
			if (Environment.TickCount64 >= refreshAt)
			{
				displays = Monitors();
				refreshAt = Environment.TickCount64 + 1000;
			}
			return displays;
		}
	}

	public static async Task<byte[]> Frame(Monitor m, int maxW, double quality)
	{
		double scale = Math.Min(1.0, (double)maxW / m.W);
		int width = Math.Max(1, (int)Math.Round(m.W * scale));
		int height = Math.Max(1, (int)Math.Round(m.H * scale));
		// Resize before copying the display into managed memory on Windows.
		bool scaled = OperatingSystem.IsWindows();
		byte[] bgra = scaled
			? ScreenCapture.CaptureScaled(m.X, m.Y, m.W, m.H, width, height)
			: ScreenCapture.Capture(m.X, m.Y, m.W, m.H);
		using InMemoryRandomAccessStream ras = new InMemoryRandomAccessStream();
		BitmapPropertySet props = new BitmapPropertySet { ["ImageQuality"] = new BitmapTypedValue((float)Math.Clamp(quality, 0.2, 0.95), PropertyType.Single) };
		BitmapEncoder enc = await BitmapEncoder.CreateAsync(BitmapEncoder.JpegEncoderId, ras, props);
		enc.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, (uint)(scaled ? width : m.W), (uint)(scaled ? height : m.H), 96.0, 96.0, bgra);
		if (!scaled && scale < 1.0)
		{
			enc.BitmapTransform.ScaledWidth = (uint)Math.Max(1.0, Math.Round((double)m.W * scale));
			enc.BitmapTransform.ScaledHeight = (uint)Math.Max(1.0, Math.Round((double)m.H * scale));
			enc.BitmapTransform.InterpolationMode = BitmapInterpolationMode.Linear;
		}
		await enc.FlushAsync();
		byte[] bytes = new byte[ras.Size];
		ras.Seek(0uL);
		await ras.ReadAsync(bytes.AsBuffer(), (uint)bytes.Length, InputStreamOptions.None);
		return bytes;
	}

	[DllImport("user32.dll", ExactSpelling = true)]
	private static extern nint SetThreadDpiAwarenessContext(nint context);

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static bool SetCursorPos(int x, int y)
	{
		int __retVal_native = __PInvoke(x, y);
		return __retVal_native != 0;
		[DllImport("user32.dll", EntryPoint = "SetCursorPos", ExactSpelling = true)]
		static extern int __PInvoke(int __x_native, int __y_native);
	}

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	[return: MarshalAs(UnmanagedType.Bool)]
	private unsafe static bool GetCursorPos(out Pt p)
	{
		p = default;
		int __retVal_native;
		fixed (Pt* __p_native = &p)
		{
			__retVal_native = __PInvoke(__p_native);
		}
		return __retVal_native != 0;
		[DllImport("user32.dll", EntryPoint = "GetCursorPos", ExactSpelling = true)]
		unsafe static extern int __PInvoke(Pt* __p_native);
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

	[DllImport("user32.dll", ExactSpelling = true)]
	private static extern nint GetForegroundWindow();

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

	[DllImport("kernel32.dll", ExactSpelling = true)]
	private static extern uint GetCurrentThreadId();

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static bool AttachThreadInput(uint from, uint to, [MarshalAs(UnmanagedType.Bool)] bool attach)
	{
		int __attach_native = (attach ? 1 : 0);
		int __retVal_native = __PInvoke(from, to, __attach_native);
		return __retVal_native != 0;
		[DllImport("user32.dll", EntryPoint = "AttachThreadInput", ExactSpelling = true)]
		static extern int __PInvoke(uint __from_native, uint __to_native, int __attach_native);
	}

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
	private static bool BringWindowToTop(nint hwnd)
	{
		int __retVal_native = __PInvoke(hwnd);
		return __retVal_native != 0;
		[DllImport("user32.dll", EntryPoint = "BringWindowToTop", ExactSpelling = true)]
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
	private static bool IsIconic(nint hwnd)
	{
		int __retVal_native = __PInvoke(hwnd);
		return __retVal_native != 0;
		[DllImport("user32.dll", EntryPoint = "IsIconic", ExactSpelling = true)]
		static extern int __PInvoke(nint __hwnd_native);
	}

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static bool IsZoomed(nint hwnd)
	{
		int __retVal_native = __PInvoke(hwnd);
		return __retVal_native != 0;
		[DllImport("user32.dll", EntryPoint = "IsZoomed", ExactSpelling = true)]
		static extern int __PInvoke(nint __hwnd_native);
	}

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static bool IsWindow(nint hwnd)
	{
		int __retVal_native = __PInvoke(hwnd);
		return __retVal_native != 0;
		[DllImport("user32.dll", EntryPoint = "IsWindow", ExactSpelling = true)]
		static extern int __PInvoke(nint __hwnd_native);
	}
}
