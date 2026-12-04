using System.Runtime.InteropServices;
using System.Threading.Tasks;
using OmniDesk.Core;

namespace OmniDesk.Services;

public static class ClipPopup
{
	private struct Rect
	{
		public int L;

		public int T;

		public int R;

		public int B;
	}

	private struct Point
	{
		public int X;

		public int Y;
	}

	private struct GuiThreadInfo
	{
		public int cbSize;

		public int flags;

		public nint hwndActive;

		public nint hwndFocus;

		public nint hwndCapture;

		public nint hwndMenuOwner;

		public nint hwndMoveSize;

		public nint hwndCaret;

		public Rect rcCaret;
	}

	[DllImport("user32.dll")]
	private static extern nint GetForegroundWindow();

	[DllImport("user32.dll")]
	private static extern uint GetWindowThreadProcessId(nint hwnd, out uint pid);

	[DllImport("user32.dll")]
	private static extern bool GetGUIThreadInfo(uint thread, ref GuiThreadInfo info);

	[DllImport("user32.dll")]
	private static extern bool ClientToScreen(nint hwnd, ref Point p);

	[DllImport("user32.dll")]
	private static extern bool GetCursorPos(out Point p);

	[DllImport("user32.dll")]
	private static extern bool SetForegroundWindow(nint hwnd);

	[DllImport("user32.dll")]
	private static extern bool IsWindow(nint hwnd);

	[DllImport("user32.dll", SetLastError = true)]
	private static extern bool SetThreadDpiAwarenessContext(nint ctx);

	public static object Caret()
	{
		SetThreadDpiAwarenessContext(-4);
		nint fg = GetForegroundWindow();
		uint tid = GetWindowThreadProcessId(fg, out var _);
		GuiThreadInfo gti = new GuiThreadInfo
		{
			cbSize = Marshal.SizeOf<GuiThreadInfo>()
		};
		if (fg != 0 && GetGUIThreadInfo(tid, ref gti) && gti.hwndCaret != 0 && gti.rcCaret.B > gti.rcCaret.T)
		{
			Point p = new Point
			{
				X = gti.rcCaret.L,
				Y = gti.rcCaret.B
			};
			if (ClientToScreen(gti.hwndCaret, ref p))
			{
				return new
				{
					x = p.X,
					y = p.Y,
					h = gti.rcCaret.B - gti.rcCaret.T,
					caret = true,
					hwnd = (long)fg
				};
			}
		}
		GetCursorPos(out var c);
		return new
		{
			x = c.X,
			y = c.Y,
			h = 0,
			caret = false,
			hwnd = (long)fg
		};
	}

	[DllImport("user32.dll")]
	private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool attach);

	[DllImport("user32.dll")]
	private static extern bool BringWindowToTop(nint hwnd);

	[DllImport("user32.dll")]
	private static extern bool IsIconic(nint hwnd);

	[DllImport("user32.dll")]
	private static extern bool ShowWindow(nint hwnd, int cmd);

	[DllImport("kernel32.dll")]
	private static extern uint GetCurrentThreadId();

	public static async Task<bool> Paste(long hwnd)
	{
		nint h = (nint)hwnd;
		await Task.Delay(60);
		if (h != 0 && IsWindow(h))
		{
			for (int i = 0; i < 8; i++)
			{
				if (GetForegroundWindow() == h)
				{
					break;
				}
				Focus(h);
				await Task.Delay(40);
			}
			if (GetForegroundWindow() != h)
			{
				Log.Info("Буфер обмена: не удалось вернуть фокус окну — запись в буфере, вставьте Ctrl+V");
				return false;
			}
		}
		InputSim.Key(17, down: true);
		InputSim.Key(86, down: true);
		InputSim.Key(86, down: false);
		InputSim.Key(17, down: false);
		return true;
	}

	public static void Focus(nint h)
	{
		InputSim.Key(232, down: true);
		InputSim.Key(232, down: false);
		if (IsIconic(h))
		{
			ShowWindow(h, 9);
		}
		uint fgThread = GetWindowThreadProcessId(GetForegroundWindow(), out var _);
		uint me = GetCurrentThreadId();
		bool attached = fgThread != 0 && fgThread != me && AttachThreadInput(me, fgThread, attach: true);
		try
		{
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
}
