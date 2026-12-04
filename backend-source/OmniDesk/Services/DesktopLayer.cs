using System;
using System.CodeDom.Compiler;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using OmniDesk.Core;

namespace OmniDesk.Services;

public static class DesktopLayer
{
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

	private delegate bool EnumProc(nint hwnd, nint lParam);

	private const int GwlStyle = -16;

	private const int GwlpHwndParent = -8;

	private const long WsChild = 1073741824L;

	private const long WsPopup = 2147483648L;

	private const uint SwpNoSize = 1u;

	private const uint SwpNoMove = 2u;

	private const uint SwpNoZOrder = 4u;

	private const uint SwpNoActivate = 16u;

	private const uint SwpFrameChanged = 32u;

	private const uint SwpShowWindow = 64u;

	private const uint SmtoNormal = 0u;

	private const uint RdwInvalidate = 1u;

	private const uint RdwErase = 4u;

	private const uint RdwFrame = 1024u;

	private const uint RdwAllChildren = 128u;

	private const uint RdwUpdateNow = 256u;

	private static readonly nint HwndNoTopmost = -2;

	private static readonly nint PerMonitorAwareV2 = -4;

	public static object Set(long hwndValue, string layer)
	{
		nint hwnd = (nint)hwndValue;
		if (!IsWindow(hwnd))
		{
			throw new ApiException("Окно не найдено", 404);
		}
		nint prev = SetThreadDpiAwarenessContext(PerMonitorAwareV2);
		try
		{
			GetWindowRect(hwnd, out var screen);
			if ((layer == "below" || layer == "desktop") ? true : false)
			{
				(nint, nint, nint, bool, nint) host = Host();
				if (host.Item2 == 0)
				{
					throw new ApiException("Не найден рабочий стол Explorer");
				}
				if (layer == "below")
				{
					nint num;
					if (host.Item4)
					{
						(num, _, _, _, _) = host;
					}
					else
					{
						num = host.Item5;
					}
					nint parent = num;
					if (parent == 0)
					{
						throw new ApiException("Не найден слой обоев рабочего стола");
					}
					SetOwner(hwnd, 0);
					SetParent(hwnd, parent);
					SetChildStyle(hwnd, child: true);
					PlaceInParent(hwnd, parent, screen);
					if (host.Item4)
					{
						SetWindowPos(hwnd, host.Item3, 0, 0, 0, 0, 19u);
					}
					return new
					{
						layer = layer,
						child = true
					};
				}
				Detach(hwnd, screen);
				SetOwner(hwnd, host.Item1);
				SetWindowPos(hwnd, HwndNoTopmost, 0, 0, 0, 0, 19u);
				return new
				{
					layer = layer,
					child = false,
					icons = (long)host.Item2,
					progman = (long)host.Item1
				};
			}
			Detach(hwnd, screen);
			SetOwner(hwnd, 0);
			return new
			{
				layer = "normal",
				child = false
			};
		}
		finally
		{
			SetThreadDpiAwarenessContext(prev);
		}
	}

	public static object Icons()
	{
		(nint, nint, nint, bool, nint) host = Host(spawn: false);
		return new
		{
			icons = (long)host.Item2,
			progman = (long)host.Item1,
			modern = host.Item4
		};
	}

	public static void Repaint()
	{
		(nint, nint, nint, bool, nint) host = Host(spawn: false);
		try
		{
			DesktopWallpaper.Refresh();
		}
		catch (Exception ex)
		{
			Log.Info("Обои не перерисованы через IDesktopWallpaper: " + ex.Message);
		}
		if (host.Item5 != 0)
		{
			RedrawWindow(host.Item5, 0, 0, 1413u);
		}
		if (host.Item1 != 0)
		{
			RedrawWindow(host.Item1, 0, 0, 1413u);
		}
	}

	public static object Place(long hwndValue, int x, int y, int w, int h)
	{
		nint hwnd = (nint)hwndValue;
		if (!IsWindow(hwnd))
		{
			throw new ApiException("Окно не найдено", 404);
		}
		nint prev = SetThreadDpiAwarenessContext(PerMonitorAwareV2);
		try
		{
			nint parent = GetParent(hwnd);
			Point p = new Point
			{
				X = x,
				Y = y
			};
			if (parent != 0 && (GetWindowLongPtrW(hwnd, -16) & 0x40000000) != 0L)
			{
				ScreenToClient(parent, ref p);
			}
			SetWindowPos(hwnd, 0, p.X, p.Y, w, h, 20u);
			return new
			{
				ok = true
			};
		}
		finally
		{
			SetThreadDpiAwarenessContext(prev);
		}
	}

	private static void Detach(nint hwnd, Rect screen)
	{
		if ((GetWindowLongPtrW(hwnd, -16) & 0x40000000) != 0L)
		{
			SetParent(hwnd, 0);
			SetChildStyle(hwnd, child: false);
			SetWindowPos(hwnd, 0, screen.Left, screen.Top, screen.Right - screen.Left, screen.Bottom - screen.Top, 52u);
			Repaint();
		}
	}

	private static void SetChildStyle(nint hwnd, bool child)
	{
		long style = GetWindowLongPtrW(hwnd, -16);
		style = (child ? ((style | 0x40000000) & -2147483649L) : ((style & -1073741825) | 0x80000000u));
		SetWindowLongPtrW(hwnd, -16, style);
	}

	private static void SetOwner(nint hwnd, nint owner)
	{
		SetWindowLongPtrW(hwnd, -8, owner);
	}

	private static void PlaceInParent(nint hwnd, nint parent, Rect screen)
	{
		Point p = new Point
		{
			X = screen.Left,
			Y = screen.Top
		};
		ScreenToClient(parent, ref p);
		SetWindowPos(hwnd, 0, p.X, p.Y, screen.Right - screen.Left, screen.Bottom - screen.Top, 116u);
	}

	private static (nint Progman, nint Icons, nint DefView, bool Modern, nint Wallpaper) Host(bool spawn = true)
	{
		nint progman = FindWindowW("Progman", null);
		if (progman == 0)
		{
			return (Progman: 0, Icons: 0, DefView: 0, Modern: false, Wallpaper: 0);
		}
		if (spawn)
		{
			SendMessageTimeoutW(progman, 1324u, 0, 0, 0u, 1000u, out var _);
		}
		nint defView = FindWindowExW(progman, 0, "SHELLDLL_DefView", null);
		if (defView != 0)
		{
			nint inner = FindWindowExW(progman, 0, "WorkerW", null);
			return (Progman: progman, Icons: progman, DefView: defView, Modern: inner != 0, Wallpaper: inner);
		}
		nint icons = 0;
		EnumWindows((nint h, nint _) =>
		{
			nint num = FindWindowExW(h, 0, "SHELLDLL_DefView", null);
			if (num == 0)
			{
				return true;
			}
			icons = h;
			defView = num;
			return false;
		}, 0);
		return (Progman: progman, Icons: icons, DefView: defView, Modern: false, Wallpaper: (icons == 0) ? 0 : FindWindowExW(0, icons, "WorkerW", null));
	}

	[DllImport("user32.dll")]
	private static extern bool EnumWindows(EnumProc proc, nint lParam);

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
	private unsafe static nint SendMessageTimeoutW(nint hwnd, uint msg, nint w, nint l, uint flags, uint timeout, out nint result)
	{
		result = 0;
		nint __retVal;
		fixed (nint* __result_native = &result)
		{
			__retVal = __PInvoke(hwnd, msg, w, l, flags, timeout, __result_native);
		}
		return __retVal;
		[DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW", ExactSpelling = true)]
		unsafe static extern nint __PInvoke(nint __hwnd_native, uint __msg_native, nint __w_native, nint __l_native, uint __flags_native, uint __timeout_native, nint* __result_native);
	}

	[DllImport("user32.dll", ExactSpelling = true)]
	private static extern nint SetParent(nint child, nint parent);

	[DllImport("user32.dll", ExactSpelling = true)]
	private static extern nint GetParent(nint hwnd);

	[DllImport("user32.dll", ExactSpelling = true)]
	private static extern nint GetWindow(nint hwnd, uint cmd);

	[DllImport("user32.dll", ExactSpelling = true)]
	private static extern long GetWindowLongPtrW(nint hwnd, int index);

	[DllImport("user32.dll", ExactSpelling = true)]
	private static extern long SetWindowLongPtrW(nint hwnd, int index, long value);

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static bool SetWindowPos(nint hwnd, nint after, int x, int y, int w, int h, uint flags)
	{
		int __retVal_native = __PInvoke(hwnd, after, x, y, w, h, flags);
		return __retVal_native != 0;
		[DllImport("user32.dll", EntryPoint = "SetWindowPos", ExactSpelling = true)]
		static extern int __PInvoke(nint __hwnd_native, nint __after_native, int __x_native, int __y_native, int __w_native, int __h_native, uint __flags_native);
	}

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	[return: MarshalAs(UnmanagedType.Bool)]
	private unsafe static bool GetWindowRect(nint hwnd, out Rect rect)
	{
		rect = default;
		int __retVal_native;
		fixed (Rect* __rect_native = &rect)
		{
			__retVal_native = __PInvoke(hwnd, __rect_native);
		}
		return __retVal_native != 0;
		[DllImport("user32.dll", EntryPoint = "GetWindowRect", ExactSpelling = true)]
		unsafe static extern int __PInvoke(nint __hwnd_native, Rect* __rect_native);
	}

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	[return: MarshalAs(UnmanagedType.Bool)]
	private unsafe static bool ScreenToClient(nint hwnd, ref Point p)
	{
		int __retVal_native;
		fixed (Point* __p_native = &p)
		{
			__retVal_native = __PInvoke(hwnd, __p_native);
		}
		return __retVal_native != 0;
		[DllImport("user32.dll", EntryPoint = "ScreenToClient", ExactSpelling = true)]
		unsafe static extern int __PInvoke(nint __hwnd_native, Point* __p_native);
	}

	[DllImport("user32.dll", ExactSpelling = true)]
	private static extern nint SetThreadDpiAwarenessContext(nint context);

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static bool RedrawWindow(nint hwnd, nint rect, nint region, uint flags)
	{
		int __retVal_native = __PInvoke(hwnd, rect, region, flags);
		return __retVal_native != 0;
		[DllImport("user32.dll", EntryPoint = "RedrawWindow", ExactSpelling = true)]
		static extern int __PInvoke(nint __hwnd_native, nint __rect_native, nint __region_native, uint __flags_native);
	}
}
