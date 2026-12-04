using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using OmniDesk.Linux;
using OmniDesk.Services.Bots;

namespace OmniDesk.Services.Recorder;

public static class CaptureTargets
{
	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	private struct OutputDesc
	{
		public unsafe fixed char DeviceName[32];

		public int Left;

		public int Top;

		public int Right;

		public int Bottom;

		public int AttachedToDesktop;

		public int Rotation;

		public nint Monitor;
	}

	private struct Rect
	{
		public int Left;

		public int Top;

		public int Right;

		public int Bottom;
	}

	private delegate bool EnumProc(nint hwnd, nint lParam);

	[DllImport("dxgi.dll")]
	private static extern int CreateDXGIFactory1(ref Guid riid, out nint factory);

	public unsafe static List<DxgiOutput> Outputs()
	{
		if (!OperatingSystem.IsWindows())
		{
			return LinuxScreen.Outputs().Select((LinuxScreen.Output output2, int i) => new DxgiOutput(0, i, output2.Name, output2.X, output2.Y, output2.W, output2.H)).ToList();
		}
		List<DxgiOutput> res = new List<DxgiOutput>();
		Guid iid = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");
		if (CreateDXGIFactory1(ref iid, out var factory) != 0)
		{
			return res;
		}
		nint* fvt = *(nint**)factory;
		delegate* unmanaged[Stdcall]<nint, uint, nint*, int> enumAdapters1 = (delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)fvt[12];
		delegate* unmanaged[Stdcall]<nint, uint> releaseF = (delegate* unmanaged[Stdcall]<nint, uint>)fvt[2];
		try
		{
			nint adapter = default;
			nint output = default;
			OutputDesc d = default;
			for (uint a = 0u; a < 16 && enumAdapters1(factory, a, &adapter) == 0; a++)
			{
				nint* avt = *(nint**)adapter;
				delegate* unmanaged[Stdcall]<nint, uint, nint*, int> enumOutputs = (delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)avt[7];
				delegate* unmanaged[Stdcall]<nint, uint> releaseA = (delegate* unmanaged[Stdcall]<nint, uint>)avt[2];
				for (uint o = 0u; o < 16 && enumOutputs(adapter, o, &output) == 0; o++)
				{
					nint* ovt = *(nint**)output;
					delegate* unmanaged[Stdcall]<nint, OutputDesc*, int> getDesc = (delegate* unmanaged[Stdcall]<nint, OutputDesc*, int>)ovt[7];
					delegate* unmanaged[Stdcall]<nint, uint> releaseO = (delegate* unmanaged[Stdcall]<nint, uint>)ovt[2];
					if (getDesc(output, &d) == 0 && d.AttachedToDesktop != 0)
					{
						res.Add(new DxgiOutput((int)a, (int)o, new string(d.DeviceName).TrimEnd('\0'), d.Left, d.Top, d.Right - d.Left, d.Bottom - d.Top));
					}
					releaseO(output);
				}
				releaseA(adapter);
			}
		}
		finally
		{
			releaseF(factory);
		}
		return res;
	}

	public static DxgiOutput? OutputFor(int x, int y, int w, int h)
	{
		List<DxgiOutput> list = Outputs();
		if (list.Count == 0)
		{
			return null;
		}
		long cx = x + w / 2;
		long cy = y + h / 2;
		return list.FirstOrDefault((DxgiOutput o) => cx >= o.X && cx < o.X + o.W && cy >= o.Y && cy < o.Y + o.H) ?? list.OrderBy((DxgiOutput o) => Math.Pow((double)cx - ((double)o.X + (double)o.W / 2.0), 2.0) + Math.Pow((double)cy - ((double)o.Y + (double)o.H / 2.0), 2.0)).First();
	}

	public static List<WindowInfo> Windows(bool includeOwn = false)
	{
		if (!OperatingSystem.IsWindows())
		{
			return (from w in LinuxX11.Windows()
				select new WindowInfo(w.Id, w.Title, PcNative.ProcName(w.Pid), w.Pid, w.X, w.Y, w.W, w.H, w.Minimized)).Where((WindowInfo w) =>
			{
				bool flag = includeOwn;
				bool flag2 = flag;
				if (!flag2)
				{
					bool flag3 = w.Pid != Environment.ProcessId;
					bool flag4 = flag3;
					if (flag4)
					{
						bool flag5;
						switch (w.Exe)
						{
						case "omnidesk":
						case "OmniDesk":
						case "electron":
							flag5 = true;
							break;
						default:
							flag5 = false;
							break;
						}
						flag4 = !flag5;
					}
					flag2 = flag4;
				}
				return flag2;
			}).ToList();
		}
		List<WindowInfo> res = new List<WindowInfo>();
		int own = Environment.ProcessId;
		nint prev = SetThreadDpiAwarenessContext(-4);
		Dictionary<int, string> names = new Dictionary<int, string>();
		try
		{
			EnumWindows((nint hwnd, nint _) =>
			{
				if (!IsWindowVisible(hwnd))
				{
					return true;
				}
				if (DwmGetWindowAttribute(hwnd, 14, out int value, 4) == 0 && value != 0)
				{
					return true;
				}
				nint windowLongPtrW = GetWindowLongPtrW(hwnd, -20);
				if ((windowLongPtrW & 0x80) != 0 && (windowLongPtrW & 0x40000) == 0)
				{
					return true;
				}
				if ((windowLongPtrW & 0x20) != 0 && (windowLongPtrW & 0x80000) != 0)
				{
					return true;
				}
				int windowTextLengthW = GetWindowTextLengthW(hwnd);
				if (windowTextLengthW == 0)
				{
					return true;
				}
				StringBuilder stringBuilder = new StringBuilder(windowTextLengthW + 1);
				GetWindowTextW(hwnd, stringBuilder, stringBuilder.Capacity);
				string text = stringBuilder.ToString();
				GetWindowThreadProcessId(hwnd, out var pid);
				if (DwmGetWindowAttribute(hwnd, 9, out Rect value2, 16) != 0)
				{
					GetWindowRect(hwnd, out value2);
				}
				if (value2.Right - value2.Left < 40 || value2.Bottom - value2.Top < 30)
				{
					return true;
				}
				if (!names.TryGetValue(pid, out string value3))
				{
					try
					{
						using Process process = Process.GetProcessById(pid);
						value3 = process.ProcessName;
					}
					catch
					{
						value3 = "";
					}
					names[pid] = value3;
				}
				bool flag = !includeOwn;
				bool flag2 = flag;
				bool flag5;
				if (flag2)
				{
					bool flag3 = pid == own;
					bool flag4 = flag3;
					if (!flag4)
					{
						flag5 = ((value3 == "OmniDesk" || value3 == "electron") ? true : false);
						flag4 = flag5;
					}
					flag2 = flag4;
				}
				if (flag2)
				{
					return true;
				}
				switch (value3)
				{
				case "TextInputHost":
				case "ShellExperienceHost":
				case "SearchHost":
				case "StartMenuExperienceHost":
					flag5 = true;
					break;
				default:
					flag5 = false;
					break;
				}
				if (flag5)
				{
					return true;
				}
				if (text == "Program Manager")
				{
					return true;
				}
				res.Add(new WindowInfo(hwnd, text, value3, pid, value2.Left, value2.Top, value2.Right - value2.Left, value2.Bottom - value2.Top, IsIconic(hwnd)));
				return true;
			}, 0);
		}
		finally
		{
			SetThreadDpiAwarenessContext(prev);
		}
		return res;
	}

	public static WindowInfo? Window(long hwnd)
	{
		return Windows(includeOwn: true).FirstOrDefault((WindowInfo w) => w.Hwnd == hwnd);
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
		SetForegroundWindow((nint)hwnd);
	}

	[DllImport("user32.dll")]
	private static extern bool EnumWindows(EnumProc proc, nint lParam);

	[DllImport("user32.dll")]
	private static extern bool IsWindowVisible(nint hwnd);

	[DllImport("user32.dll")]
	private static extern bool IsIconic(nint hwnd);

	[DllImport("user32.dll")]
	private static extern bool ShowWindow(nint hwnd, int cmd);

	[DllImport("user32.dll")]
	private static extern bool SetForegroundWindow(nint hwnd);

	[DllImport("user32.dll")]
	private static extern nint GetWindowLongPtrW(nint hwnd, int index);

	[DllImport("user32.dll")]
	private static extern int GetWindowTextLengthW(nint hwnd);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern int GetWindowTextW(nint hwnd, StringBuilder sb, int max);

	[DllImport("user32.dll")]
	private static extern int GetWindowThreadProcessId(nint hwnd, out int pid);

	[DllImport("user32.dll")]
	private static extern bool GetWindowRect(nint hwnd, out Rect r);

	[DllImport("user32.dll")]
	private static extern nint SetThreadDpiAwarenessContext(nint ctx);

	[DllImport("dwmapi.dll")]
	private static extern int DwmGetWindowAttribute(nint hwnd, int attr, out Rect value, int size);

	[DllImport("dwmapi.dll")]
	private static extern int DwmGetWindowAttribute(nint hwnd, int attr, out int value, int size);
}
