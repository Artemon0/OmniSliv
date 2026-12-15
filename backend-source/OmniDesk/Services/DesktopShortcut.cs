using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Text;
using System.Threading;
using OmniDesk.Core;

namespace OmniDesk.Services;

public static class DesktopShortcut
{
	private struct LvItem
	{
		public uint Mask;

		public int Item;

		public int SubItem;

		public uint State;

		public uint StateMask;

		public nint Text;

		public int TextMax;

		public int Image;

		public nint Param;

		public int Indent;

		public int GroupId;

		public uint Columns;

		public nint ColFmt;

		public nint PuColumns;

		public int Group;
	}

	private struct Rect
	{
		public int Left;

		public int Top;

		public int Right;

		public int Bottom;
	}

	private struct Point
	{
		public int X;

		public int Y;
	}

	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	private struct MonitorInfoEx
	{
		public int Size;

		public Rect Monitor;

		public Rect Work;

		public uint Flags;

		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
		public string Device;
	}

	private delegate bool MonitorEnumProc(nint monitor, nint dc, nint rect, nint data);

	private const int LvmGetItemCount = 4100;

	private const int LvmGetItemRect = 4110;

	private const int LvmSetItemPosition = 4111;

	private const int LvmGetItemTextW = 4211;

	private const uint LvifText = 1u;

	private const int LvirBounds = 0;

	private const uint ProcessVmOperation = 8u;

	private const uint ProcessVmRead = 16u;

	private const uint ProcessVmWrite = 32u;

	private const uint MemCommit = 4096u;

	private const uint MemReserve = 8192u;

	private const uint MemRelease = 32768u;

	private const uint PageReadWrite = 4u;

	private static readonly nint PerMonitorAwareV2 = -4;

	public static string DesktopDir => Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);

	public static List<MonitorInfo> Monitors()
	{
		if (Os.IsLinux)
			return Linux.LinuxScreen.Outputs().Select((m, i) =>
				new MonitorInfo(i + 1, m.Name, m.Primary, m.X, m.Y, m.W, m.H)).ToList();
		nint prev = SetThreadDpiAwarenessContext(PerMonitorAwareV2);
		try
		{
			List<MonitorInfo> list = new List<MonitorInfo>();
			EnumDisplayMonitors(0, 0, (nint h, nint _, nint _, nint _) =>
			{
				MonitorInfoEx info = new MonitorInfoEx
				{
					Size = Marshal.SizeOf<MonitorInfoEx>()
				};
				if (GetMonitorInfoW(h, ref info))
				{
					string device = info.Device;
					int number = (int.TryParse(new string(device.SkipWhile((char c) => !char.IsDigit(c)).ToArray()), out var result) ? result : (list.Count + 1));
					list.Add(new MonitorInfo(number, device, (info.Flags & 1) != 0, info.Monitor.Left, info.Monitor.Top, info.Monitor.Right - info.Monitor.Left, info.Monitor.Bottom - info.Monitor.Top));
				}
				return true;
			}, 0);
			return list.OrderBy((MonitorInfo m) => m.Number).ToList();
		}
		finally
		{
			SetThreadDpiAwarenessContext(prev);
		}
	}

	public static ShortcutResult Create(string name, string target, string? args, string? workDir, string? icon, int? monitor)
	{
		if (string.IsNullOrWhiteSpace(name) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
		{
			throw new ApiException("Неверное имя ярлыка");
		}
		if (!File.Exists(target))
		{
			throw new ApiException("Не найден файл " + target);
		}
		string path = Path.Combine(DesktopDir, name + ".lnk");
		WriteLink(path, target, args, workDir, icon);
		if (!monitor.HasValue)
		{
			return new ShortcutResult(path, null, null, Placed: false, null);
		}
		MonitorInfo m = Monitors().FirstOrDefault((MonitorInfo monitorInfo) => monitorInfo.Number == monitor) ?? throw new ApiException($"Монитор {monitor} не найден");
		Exception last = null;
		for (int attempt = 0; attempt < 30; attempt++)
		{
			try
			{
				var (x, y) = Place(name, m.X + m.Width / 2, m.Y + m.Height / 2);
				return new ShortcutResult(path, x, y, Placed: true, null);
			}
			catch (ApiException ex) when (ex.Status == 404)
			{
				last = ex;
				Thread.Sleep(200);
			}
		}
		return new ShortcutResult(path, null, null, Placed: false, last?.Message);
	}

	private static void WriteLink(string path, string target, string? args, string? workDir, string? icon)
	{
		Type type = Type.GetTypeFromProgID("WScript.Shell") ?? throw new ApiException("WScript.Shell недоступен");
		object shell = Activator.CreateInstance(type);
		try
		{
			object link = type.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[1] { path });
			Type lt = link.GetType();
			Set("TargetPath", target);
			if (!string.IsNullOrEmpty(args))
			{
				Set("Arguments", args);
			}
			Set("WorkingDirectory", workDir ?? Path.GetDirectoryName(target));
			if (!string.IsNullOrEmpty(icon))
			{
				Set("IconLocation", icon + ",0");
			}
			Set("Description", "OmniDesk — всё в одном");
			lt.InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
			Marshal.FinalReleaseComObject(link);
			void Set(string prop, object value)
			{
				lt.InvokeMember(prop, BindingFlags.SetProperty, null, link, new object[1] { value });
			}
		}
		finally
		{
			Marshal.FinalReleaseComObject(shell);
		}
	}

	private static (int X, int Y) Place(string label, int cx, int cy)
	{
		nint prev = SetThreadDpiAwarenessContext(PerMonitorAwareV2);
		try
		{
			return PlaceCore(label, cx, cy);
		}
		finally
		{
			SetThreadDpiAwarenessContext(prev);
		}
	}

	private static (int X, int Y) PlaceCore(string label, int cx, int cy)
	{
		nint list = FindDesktopList();
		GetWindowThreadProcessId(list, out var pid);
		nint proc = OpenProcess(56u, inherit: false, pid);
		if (proc == 0)
		{
			throw new ApiException("Нет доступа к процессу рабочего стола");
		}
		int itemSize = Marshal.SizeOf<LvItem>();
		nint remote = VirtualAllocEx(proc, 0, (nuint)(itemSize + 520 + 64), 12288u, 4u);
		try
		{
			int index = -1;
			int count = (int)SendMessageW(list, 4100, 0, 0);
			for (int i = 0; i < count; i++)
			{
				if (index >= 0)
				{
					break;
				}
				LvItem item = new LvItem
				{
					Mask = 1u,
					SubItem = 0,
					Text = remote + itemSize,
					TextMax = 260
				};
				Write(proc, remote, item);
				int len = (int)SendMessageW(list, 4211, i, remote);
				byte[] buf = new byte[Math.Max(0, len) * 2];
				if (len > 0)
				{
					ReadProcessMemory(proc, remote + itemSize, buf, (nuint)buf.Length, out var _);
				}
				if (string.Equals(Encoding.Unicode.GetString(buf), label, StringComparison.OrdinalIgnoreCase))
				{
					index = i;
				}
			}
			if (index < 0)
			{
				throw new ApiException("Значок «" + label + "» пока не появился на рабочем столе", 404);
			}
			Point origin = default;
			ClientToScreen(list, ref origin);
			nint rectPtr = remote + itemSize + 520;
			Rect r = Bounds();
			int x = cx - origin.X - (r.Right - r.Left) / 2;
			int y = cy - origin.Y - (r.Bottom - r.Top) / 2;
			for (int pass = 0; pass < 3; pass++)
			{
				SendMessageW(list, 4111, index, MakeLParam(x, y));
				r = Bounds();
				int dx = cx - origin.X - (r.Left + r.Right) / 2;
				int dy = cy - origin.Y - (r.Top + r.Bottom) / 2;
				if (Math.Abs(dx) <= 1 && Math.Abs(dy) <= 1)
				{
					break;
				}
				x += dx;
				y += dy;
			}
			return (X: origin.X + (r.Left + r.Right) / 2, Y: origin.Y + (r.Top + r.Bottom) / 2);
			Rect Bounds()
			{
				Write(proc, rectPtr, new Rect
				{
					Left = 0
				});
				SendMessageW(list, 4110, index, rectPtr);
				return Read<Rect>(proc, rectPtr);
			}
		}
		finally
		{
			VirtualFreeEx(proc, remote, 0u, 32768u);
			CloseHandle(proc);
		}
	}

	private static nint FindDesktopList()
	{
		nint defView = FindWindowExW(FindWindowW("Progman", null), 0, "SHELLDLL_DefView", null);
		nint w = FindWindowExW(0, 0, "WorkerW", null);
		while (defView == 0 && w != 0)
		{
			defView = FindWindowExW(w, 0, "SHELLDLL_DefView", null);
			w = FindWindowExW(0, w, "WorkerW", null);
		}
		nint list = ((defView == 0) ? 0 : FindWindowExW(defView, 0, "SysListView32", null));
		if (list == 0)
		{
			throw new ApiException("Не найден рабочий стол Explorer");
		}
		return list;
	}

	private static nint MakeLParam(int x, int y)
	{
		return (y << 16) | (x & 0xFFFF);
	}

	private static void Write<T>(nint proc, nint addr, T value) where T : struct
	{
		int size = Marshal.SizeOf<T>();
		byte[] buf = new byte[size];
		GCHandle h = GCHandle.Alloc(buf, GCHandleType.Pinned);
		try
		{
			Marshal.StructureToPtr(value, h.AddrOfPinnedObject(), fDeleteOld: false);
		}
		finally
		{
			h.Free();
		}
		WriteProcessMemory(proc, addr, buf, (nuint)size, out var _);
	}

	private static T Read<T>(nint proc, nint addr) where T : struct
	{
		byte[] buf = new byte[Marshal.SizeOf<T>()];
		ReadProcessMemory(proc, addr, buf, (nuint)buf.Length, out var _);
		GCHandle h = GCHandle.Alloc(buf, GCHandleType.Pinned);
		try
		{
			return Marshal.PtrToStructure<T>(h.AddrOfPinnedObject());
		}
		finally
		{
			h.Free();
		}
	}

	[DllImport("user32.dll")]
	private static extern bool EnumDisplayMonitors(nint dc, nint clip, MonitorEnumProc proc, nint data);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern bool GetMonitorInfoW(nint monitor, ref MonitorInfoEx info);

	[DllImport("user32.dll", ExactSpelling = true)]
	private static extern nint SetThreadDpiAwarenessContext(nint context);

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	private unsafe static nint FindWindowW(string? cls, string? title)
	{
		nint __retVal;
		fixed (char* ptr = &Utf16StringMarshaller.GetPinnableReference(title))
		{
			void* __title_native = ptr;
			fixed (char* ptr2 = &Utf16StringMarshaller.GetPinnableReference(cls))
			{
				void* __cls_native = ptr2;
				__retVal = __PInvoke((ushort*)__cls_native, (ushort*)__title_native);
			}
		}
		return __retVal;
		[DllImport("user32.dll", EntryPoint = "FindWindowW", ExactSpelling = true)]
		unsafe static extern nint __PInvoke(ushort* __cls_native, ushort* __title_native);
	}

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	private unsafe static nint FindWindowExW(nint parent, nint after, string? cls, string? title)
	{
		nint __retVal;
		fixed (char* ptr = &Utf16StringMarshaller.GetPinnableReference(title))
		{
			void* __title_native = ptr;
			fixed (char* ptr2 = &Utf16StringMarshaller.GetPinnableReference(cls))
			{
				void* __cls_native = ptr2;
				__retVal = __PInvoke(parent, after, (ushort*)__cls_native, (ushort*)__title_native);
			}
		}
		return __retVal;
		[DllImport("user32.dll", EntryPoint = "FindWindowExW", ExactSpelling = true)]
		unsafe static extern nint __PInvoke(nint __parent_native, nint __after_native, ushort* __cls_native, ushort* __title_native);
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
	private static extern nint SendMessageW(nint hwnd, int msg, nint wParam, nint lParam);

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	[return: MarshalAs(UnmanagedType.Bool)]
	private unsafe static bool ClientToScreen(nint hwnd, ref Point p)
	{
		int __retVal_native;
		fixed (Point* __p_native = &p)
		{
			__retVal_native = __PInvoke(hwnd, __p_native);
		}
		return __retVal_native != 0;
		[DllImport("user32.dll", EntryPoint = "ClientToScreen", ExactSpelling = true)]
		unsafe static extern int __PInvoke(nint __hwnd_native, Point* __p_native);
	}

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	private static nint OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint pid)
	{
		int __inherit_native = (inherit ? 1 : 0);
		return __PInvoke(access, __inherit_native, pid);
		[DllImport("kernel32.dll", EntryPoint = "OpenProcess", ExactSpelling = true)]
		static extern nint __PInvoke(uint __access_native, int __inherit_native, uint __pid_native);
	}

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static bool CloseHandle(nint h)
	{
		int __retVal_native = __PInvoke(h);
		return __retVal_native != 0;
		[DllImport("kernel32.dll", EntryPoint = "CloseHandle", ExactSpelling = true)]
		static extern int __PInvoke(nint __h_native);
	}

	[DllImport("kernel32.dll", ExactSpelling = true)]
	private static extern nint VirtualAllocEx(nint proc, nint addr, nuint size, uint type, uint protect);

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static bool VirtualFreeEx(nint proc, nint addr, nuint size, uint type)
	{
		int __retVal_native = __PInvoke(proc, addr, size, type);
		return __retVal_native != 0;
		[DllImport("kernel32.dll", EntryPoint = "VirtualFreeEx", ExactSpelling = true)]
		static extern int __PInvoke(nint __proc_native, nint __addr_native, nuint __size_native, uint __type_native);
	}

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	[return: MarshalAs(UnmanagedType.Bool)]
	private unsafe static bool ReadProcessMemory(nint proc, nint addr, byte[] buf, nuint size, out nuint read)
	{
		read = 0u;
		int __retVal_native;
		fixed (nuint* __read_native = &read)
		{
			fixed (byte* ptr = &ArrayMarshaller<byte, byte>.ManagedToUnmanagedIn.GetPinnableReference(buf))
			{
				void* __buf_native = ptr;
				__retVal_native = __PInvoke(proc, addr, (byte*)__buf_native, size, __read_native);
			}
		}
		return __retVal_native != 0;
		[DllImport("kernel32.dll", EntryPoint = "ReadProcessMemory", ExactSpelling = true)]
		unsafe static extern int __PInvoke(nint __proc_native, nint __addr_native, byte* __buf_native, nuint __size_native, nuint* __read_native);
	}

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	[return: MarshalAs(UnmanagedType.Bool)]
	private unsafe static bool WriteProcessMemory(nint proc, nint addr, byte[] buf, nuint size, out nuint written)
	{
		written = 0u;
		int __retVal_native;
		fixed (nuint* __written_native = &written)
		{
			fixed (byte* ptr = &ArrayMarshaller<byte, byte>.ManagedToUnmanagedIn.GetPinnableReference(buf))
			{
				void* __buf_native = ptr;
				__retVal_native = __PInvoke(proc, addr, (byte*)__buf_native, size, __written_native);
			}
		}
		return __retVal_native != 0;
		[DllImport("kernel32.dll", EntryPoint = "WriteProcessMemory", ExactSpelling = true)]
		unsafe static extern int __PInvoke(nint __proc_native, nint __addr_native, byte* __buf_native, nuint __size_native, nuint* __written_native);
	}
}
