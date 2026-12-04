using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Text;
using System.Threading;
using OmniDesk.Core;

namespace OmniDesk.Linux;

public static class LinuxX11
{
	private struct XScreenSaverInfo
	{
		public nint Window;

		public int State;

		public int Kind;

		public nuint TilOrSince;

		public nuint Idle;

		public nuint EventMask;
	}

	public sealed record Win(long Id, string Title, int Pid, bool Minimized, int X = 0, int Y = 0, int W = 0, int H = 0);

	private const string X = "libX11.so.6";

	private const string Xtst = "libXtst.so.6";

	private const string Xss = "libXss.so.1";

	private static readonly object Gate = new object();

	private static nint _dpy;

	private static bool _tried;

	private static int _spare = -1;

	public static bool Available
	{
		get
		{
			lock (Gate)
			{
				return Dpy() != 0;
			}
		}
	}

	private static nint Root => XDefaultRootWindow(_dpy);

	[DllImport("libX11.so.6", ExactSpelling = true)]
	private static extern int XInitThreads();

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	private unsafe static nint XOpenDisplay(string? name)
	{
		byte* __name_native = default;
		nint __retVal = 0;
		scoped Utf8StringMarshaller.ManagedToUnmanagedIn __name_native__marshaller = default;
		try
		{
			Span<byte> buffer = stackalloc byte[Utf8StringMarshaller.ManagedToUnmanagedIn.BufferSize];
			__name_native__marshaller.FromManaged(name, buffer);
			__name_native = __name_native__marshaller.ToUnmanaged();
			return __PInvoke(__name_native);
		}
		finally
		{
			__name_native__marshaller.Free();
		}
		[DllImport("libX11.so.6", EntryPoint = "XOpenDisplay", ExactSpelling = true)]
		unsafe static extern nint __PInvoke(byte* __name_native);
	}

	[DllImport("libX11.so.6", ExactSpelling = true)]
	private static extern nint XDefaultRootWindow(nint dpy);

	[DllImport("libX11.so.6", ExactSpelling = true)]
	private static extern int XDefaultScreen(nint dpy);

	[DllImport("libX11.so.6", ExactSpelling = true)]
	private static extern int XDisplayWidth(nint dpy, int screen);

	[DllImport("libX11.so.6", ExactSpelling = true)]
	private static extern int XDisplayHeight(nint dpy, int screen);

	[DllImport("libX11.so.6", ExactSpelling = true)]
	private static extern nint XGetImage(nint dpy, nint drawable, int x, int y, uint w, uint h, nuint planes, int format);

	[DllImport("libX11.so.6", ExactSpelling = true)]
	private static extern int XFree(nint data);

	[DllImport("libX11.so.6", ExactSpelling = true)]
	private static extern int XFlush(nint dpy);

	[DllImport("libX11.so.6", ExactSpelling = true)]
	private static extern int XSync(nint dpy, int discard);

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	[return: MarshalAs(UnmanagedType.Bool)]
	private unsafe static bool XQueryPointer(nint dpy, nint w, out nint root, out nint child, out int rx, out int ry, out int wx, out int wy, out uint mask)
	{
		root = 0;
		child = 0;
		rx = 0;
		ry = 0;
		wx = 0;
		wy = 0;
		mask = 0u;
		int __retVal_native;
		fixed (uint* __mask_native = &mask)
		{
			fixed (int* __wy_native = &wy)
			{
				fixed (int* __wx_native = &wx)
				{
					fixed (int* __ry_native = &ry)
					{
						fixed (int* __rx_native = &rx)
						{
							fixed (nint* __child_native = &child)
							{
								fixed (nint* __root_native = &root)
								{
									__retVal_native = __PInvoke(dpy, w, __root_native, __child_native, __rx_native, __ry_native, __wx_native, __wy_native, __mask_native);
								}
							}
						}
					}
				}
			}
		}
		return __retVal_native != 0;
		[DllImport("libX11.so.6", EntryPoint = "XQueryPointer", ExactSpelling = true)]
		unsafe static extern int __PInvoke(nint __dpy_native, nint __w_native, nint* __root_native, nint* __child_native, int* __rx_native, int* __ry_native, int* __wx_native, int* __wy_native, uint* __mask_native);
	}

	[DllImport("libX11.so.6", ExactSpelling = true)]
	private static extern int XWarpPointer(nint dpy, nint src, nint dst, int sx, int sy, uint sw, uint sh, int dx, int dy);

	[DllImport("libX11.so.6", ExactSpelling = true)]
	private static extern byte XKeysymToKeycode(nint dpy, nuint keysym);

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	private unsafe static int XDisplayKeycodes(nint dpy, out int min, out int max)
	{
		min = 0;
		max = 0;
		int __retVal;
		fixed (int* __max_native = &max)
		{
			fixed (int* __min_native = &min)
			{
				__retVal = __PInvoke(dpy, __min_native, __max_native);
			}
		}
		return __retVal;
		[DllImport("libX11.so.6", EntryPoint = "XDisplayKeycodes", ExactSpelling = true)]
		unsafe static extern int __PInvoke(nint __dpy_native, int* __min_native, int* __max_native);
	}

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	private unsafe static nint XGetKeyboardMapping(nint dpy, byte first, int count, out int perCode)
	{
		perCode = 0;
		nint __retVal;
		fixed (int* __perCode_native = &perCode)
		{
			__retVal = __PInvoke(dpy, first, count, __perCode_native);
		}
		return __retVal;
		[DllImport("libX11.so.6", EntryPoint = "XGetKeyboardMapping", ExactSpelling = true)]
		unsafe static extern nint __PInvoke(nint __dpy_native, byte __first_native, int __count_native, int* __perCode_native);
	}

	[DllImport("libX11.so.6", ExactSpelling = true)]
	private unsafe static extern int XChangeKeyboardMapping(nint dpy, int first, int perCode, nuint* keysyms, int count);

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	private unsafe static nint XInternAtom(nint dpy, string name, [MarshalAs(UnmanagedType.Bool)] bool onlyIfExists)
	{
		byte* __name_native = default;
		int __onlyIfExists_native = 0;
		nint __retVal = 0;
		scoped Utf8StringMarshaller.ManagedToUnmanagedIn __name_native__marshaller = default;
		try
		{
			__onlyIfExists_native = (onlyIfExists ? 1 : 0);
			Span<byte> buffer = stackalloc byte[Utf8StringMarshaller.ManagedToUnmanagedIn.BufferSize];
			__name_native__marshaller.FromManaged(name, buffer);
			__name_native = __name_native__marshaller.ToUnmanaged();
			return __PInvoke(dpy, __name_native, __onlyIfExists_native);
		}
		finally
		{
			__name_native__marshaller.Free();
		}
		[DllImport("libX11.so.6", EntryPoint = "XInternAtom", ExactSpelling = true)]
		unsafe static extern nint __PInvoke(nint __dpy_native, byte* __name_native, int __onlyIfExists_native);
	}

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	private unsafe static int XGetWindowProperty(nint dpy, nint w, nint prop, nint offset, nint length, [MarshalAs(UnmanagedType.Bool)] bool delete, nint reqType, out nint actualType, out int actualFormat, out nuint nItems, out nuint bytesAfter, out nint data)
	{
		actualType = 0;
		actualFormat = 0;
		nItems = 0u;
		bytesAfter = 0u;
		data = 0;
		int __delete_native = (delete ? 1 : 0);
		int __retVal;
		fixed (nint* __data_native = &data)
		{
			fixed (nuint* __bytesAfter_native = &bytesAfter)
			{
				fixed (nuint* __nItems_native = &nItems)
				{
					fixed (int* __actualFormat_native = &actualFormat)
					{
						fixed (nint* __actualType_native = &actualType)
						{
							__retVal = __PInvoke(dpy, w, prop, offset, length, __delete_native, reqType, __actualType_native, __actualFormat_native, __nItems_native, __bytesAfter_native, __data_native);
						}
					}
				}
			}
		}
		return __retVal;
		[DllImport("libX11.so.6", EntryPoint = "XGetWindowProperty", ExactSpelling = true)]
		unsafe static extern int __PInvoke(nint __dpy_native, nint __w_native, nint __prop_native, nint __offset_native, nint __length_native, int __delete_native, nint __reqType_native, nint* __actualType_native, int* __actualFormat_native, nuint* __nItems_native, nuint* __bytesAfter_native, nint* __data_native);
	}

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	private unsafe static int XGetGeometry(nint dpy, nint d, out nint root, out int x, out int y, out uint w, out uint h, out uint border, out uint depth)
	{
		root = 0;
		x = 0;
		y = 0;
		w = 0u;
		h = 0u;
		border = 0u;
		depth = 0u;
		int __retVal;
		fixed (uint* __depth_native = &depth)
		{
			fixed (uint* __border_native = &border)
			{
				fixed (uint* __h_native = &h)
				{
					fixed (uint* __w_native = &w)
					{
						fixed (int* __y_native = &y)
						{
							fixed (int* __x_native = &x)
							{
								fixed (nint* __root_native = &root)
								{
									__retVal = __PInvoke(dpy, d, __root_native, __x_native, __y_native, __w_native, __h_native, __border_native, __depth_native);
								}
							}
						}
					}
				}
			}
		}
		return __retVal;
		[DllImport("libX11.so.6", EntryPoint = "XGetGeometry", ExactSpelling = true)]
		unsafe static extern int __PInvoke(nint __dpy_native, nint __d_native, nint* __root_native, int* __x_native, int* __y_native, uint* __w_native, uint* __h_native, uint* __border_native, uint* __depth_native);
	}

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	[return: MarshalAs(UnmanagedType.Bool)]
	private unsafe static bool XTranslateCoordinates(nint dpy, nint src, nint dst, int x, int y, out int dx, out int dy, out nint child)
	{
		dx = 0;
		dy = 0;
		child = 0;
		int __retVal_native;
		fixed (nint* __child_native = &child)
		{
			fixed (int* __dy_native = &dy)
			{
				fixed (int* __dx_native = &dx)
				{
					__retVal_native = __PInvoke(dpy, src, dst, x, y, __dx_native, __dy_native, __child_native);
				}
			}
		}
		return __retVal_native != 0;
		[DllImport("libX11.so.6", EntryPoint = "XTranslateCoordinates", ExactSpelling = true)]
		unsafe static extern int __PInvoke(nint __dpy_native, nint __src_native, nint __dst_native, int __x_native, int __y_native, int* __dx_native, int* __dy_native, nint* __child_native);
	}

	[DllImport("libX11.so.6", ExactSpelling = true)]
	private static extern nint XSetErrorHandler(nint handler);

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	private static int XTestFakeKeyEvent(nint dpy, uint keycode, [MarshalAs(UnmanagedType.Bool)] bool down, nuint delay)
	{
		int __down_native = (down ? 1 : 0);
		return __PInvoke(dpy, keycode, __down_native, delay);
		[DllImport("libXtst.so.6", EntryPoint = "XTestFakeKeyEvent", ExactSpelling = true)]
		static extern int __PInvoke(nint __dpy_native, uint __keycode_native, int __down_native, nuint __delay_native);
	}

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	private static int XTestFakeButtonEvent(nint dpy, uint button, [MarshalAs(UnmanagedType.Bool)] bool down, nuint delay)
	{
		int __down_native = (down ? 1 : 0);
		return __PInvoke(dpy, button, __down_native, delay);
		[DllImport("libXtst.so.6", EntryPoint = "XTestFakeButtonEvent", ExactSpelling = true)]
		static extern int __PInvoke(nint __dpy_native, uint __button_native, int __down_native, nuint __delay_native);
	}

	[DllImport("libXtst.so.6", ExactSpelling = true)]
	private static extern int XTestFakeRelativeMotionEvent(nint dpy, int dx, int dy, nuint delay);

	[DllImport("libXss.so.1", ExactSpelling = true)]
	private static extern nint XScreenSaverAllocInfo();

	[DllImport("libXss.so.1", ExactSpelling = true)]
	private static extern int XScreenSaverQueryInfo(nint dpy, nint drawable, nint info);

	private static int IgnoreErrors(nint d, nint e)
	{
		return 0;
	}

	private unsafe static nint Dpy()
	{
		if (_dpy != 0 || _tried)
		{
			return _dpy;
		}
		_tried = true;
		if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")))
		{
			return 0;
		}
		try
		{
			XInitThreads();
			_dpy = XOpenDisplay(null);
			if (_dpy != 0)
			{
				XSetErrorHandler((nint)(delegate* unmanaged<nint, nint, int>)(&IgnoreErrorsExport));
			}
		}
		catch (Exception ex)
		{
			Log.Error("X11 недоступен", ex);
			_dpy = 0;
		}
		return _dpy;
	}

	[UnmanagedCallersOnly]
	private static int IgnoreErrorsExport(nint d, nint e)
	{
		return 0;
	}

	public static (int W, int H) ScreenSize()
	{
		lock (Gate)
		{
			if (Dpy() == 0)
			{
				return (W: 0, H: 0);
			}
			int s = XDefaultScreen(_dpy);
			return (W: XDisplayWidth(_dpy, s), H: XDisplayHeight(_dpy, s));
		}
	}

	public unsafe static byte[] Capture(int x, int y, int w, int h)
	{
		lock (Gate)
		{
			if (Dpy() == 0)
			{
				throw new ApiException("Снимок экрана: нет X11 (DISPLAY)", 501);
			}
			nint img = XGetImage(_dpy, Root, x, y, (uint)w, (uint)h, UIntPtr.MaxValue, 2);
			if (img == 0)
			{
				throw new ApiException("Не удалось снять экран");
			}
			try
			{
				byte* p = (byte*)img;
				byte* data = *(byte**)(p + 16);
				int bpl = ((int*)p)[11];
				int bpp = ((int*)p)[12];
				if (bpp != 32)
				{
					throw new ApiException($"Снимок экрана: глубина {bpp} бит не поддерживается", 501);
				}
				byte[] res = new byte[w * h * 4];
				fixed (byte* dst = res)
				{
					for (int row = 0; row < h; row++)
					{
						Buffer.MemoryCopy(data + (long)row * (long)bpl, dst + (long)row * (long)w * 4, w * 4, w * 4);
						for (int i = 3; i < w * 4; i += 4)
						{
							dst[(long)row * (long)w * 4 + i] = byte.MaxValue;
						}
					}
				}
				XFree((nint)data);
				return res;
			}
			finally
			{
				XFree(img);
			}
		}
	}

	public static (int X, int Y) Cursor()
	{
		lock (Gate)
		{
			if (Dpy() == 0)
			{
				return (X: 0, Y: 0);
			}
			XQueryPointer(_dpy, Root, out var _, out var _, out var rx, out var ry, out var _, out var _, out var _);
			return (X: rx, Y: ry);
		}
	}

	public static (int X, int Y, uint Mask) Pointer()
	{
		lock (Gate)
		{
			if (Dpy() == 0)
			{
				return (X: 0, Y: 0, Mask: 0u);
			}
			XQueryPointer(_dpy, Root, out var _, out var _, out var rx, out var ry, out var _, out var _, out var mask);
			return (X: rx, Y: ry, Mask: mask);
		}
	}

	public static void MoveTo(int x, int y)
	{
		lock (Gate)
		{
			if (Dpy() != 0)
			{
				XWarpPointer(_dpy, 0, Root, 0, 0, 0u, 0u, x, y);
				XFlush(_dpy);
			}
		}
	}

	public static void MoveBy(int dx, int dy)
	{
		lock (Gate)
		{
			if (Dpy() != 0)
			{
				XTestFakeRelativeMotionEvent(_dpy, dx, dy, 0u);
				XFlush(_dpy);
			}
		}
	}

	public static void Button(uint button, bool down)
	{
		lock (Gate)
		{
			if (Dpy() != 0)
			{
				XTestFakeButtonEvent(_dpy, button, down, 0u);
				XFlush(_dpy);
			}
		}
	}

	public static bool Key(nuint keysym, bool down)
	{
		lock (Gate)
		{
			if (Dpy() == 0)
			{
				return false;
			}
			byte kc = XKeysymToKeycode(_dpy, keysym);
			if (kc == 0)
			{
				return false;
			}
			XTestFakeKeyEvent(_dpy, kc, down, 0u);
			XFlush(_dpy);
			return true;
		}
	}

	public unsafe static void Char(char ch)
	{
		nuint ks = ch switch
		{
			'\n' => 65293u, 
			'\t' => 65289u, 
			'\b' => 65288u, 
			_ => (nuint)((ch >= 'Ā') ? (0x1000000 | ch) : ch), 
		};
		lock (Gate)
		{
			if (Dpy() == 0)
			{
				return;
			}
			if (_spare < 0)
			{
				XDisplayKeycodes(_dpy, out var min, out var max);
				nint map = XGetKeyboardMapping(_dpy, (byte)min, max - min + 1, out var per);
				_spare = 0;
				int kc = max;
				while (kc >= min && map != 0)
				{
					bool any = false;
					for (int j = 0; j < per; j++)
					{
						if (*(IntPtr*)(map + (nint)((kc - min) * per + j) * (nint)sizeof(nuint)) != (IntPtr)0)
						{
							any = true;
							break;
						}
					}
					if (!any)
					{
						_spare = kc;
						break;
					}
					kc--;
				}
				if (map != 0)
				{
					XFree(map);
				}
			}
			if (_spare != 0)
			{
				nuint* ptr = stackalloc nuint[2];
				*ptr = ks;
				ptr[1] = ks;
				nuint* syms = ptr;
				XChangeKeyboardMapping(_dpy, _spare, 2, syms, 1);
				XSync(_dpy, 0);
				XTestFakeKeyEvent(_dpy, (uint)_spare, down: true, 0u);
				XTestFakeKeyEvent(_dpy, (uint)_spare, down: false, 0u);
				XSync(_dpy, 0);
				Thread.Sleep(4);
				nuint* ptr2 = stackalloc nuint[2];
				*ptr2 = 0u;
				ptr2[1] = 0u;
				nuint* clear = ptr2;
				XChangeKeyboardMapping(_dpy, _spare, 2, clear, 1);
				XFlush(_dpy);
			}
		}
	}

	private static nint Atom(string name)
	{
		return XInternAtom(_dpy, name, onlyIfExists: false);
	}

	private unsafe static long[] PropLongs(nint w, string prop)
	{
		if (XGetWindowProperty(_dpy, w, Atom(prop), 0, 1024, delete: false, 0, out var _, out var fmt, out var n, out var _, out var data) != 0 || data == 0)
		{
			return Array.Empty<long>();
		}
		try
		{
			if (fmt != 32)
			{
				return Array.Empty<long>();
			}
			long[] res = new long[(uint)n];
			for (int i = 0; i < (int)n; i++)
			{
				res[i] = *(nint*)(data + (nint)i * (nint)sizeof(nint));
			}
			return res;
		}
		finally
		{
			XFree(data);
		}
	}

	private unsafe static string? PropString(nint w, string prop)
	{
		if (XGetWindowProperty(_dpy, w, Atom(prop), 0, 4096, delete: false, 0, out var _, out var fmt, out var n, out var _, out var data) != 0 || data == 0)
		{
			return null;
		}
		try
		{
			return (fmt == 8) ? Encoding.UTF8.GetString((byte*)data, (int)n) : null;
		}
		finally
		{
			XFree(data);
		}
	}

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	private unsafe static int XSendEvent(nint dpy, nint w, [MarshalAs(UnmanagedType.Bool)] bool propagate, nint mask, byte* ev)
	{
		int __propagate_native = (propagate ? 1 : 0);
		return __PInvoke(dpy, w, __propagate_native, mask, ev);
		[DllImport("libX11.so.6", EntryPoint = "XSendEvent", ExactSpelling = true)]
		unsafe static extern int __PInvoke(nint __dpy_native, nint __w_native, int __propagate_native, nint __mask_native, byte* __ev_native);
	}

	[DllImport("libX11.so.6", ExactSpelling = true)]
	private static extern int XIconifyWindow(nint dpy, nint w, int screen);

	private unsafe static void ClientMessage(nint w, string type, params long[] data)
	{
		byte* ev = stackalloc byte[192];
		new Span<byte>(ev, 192).Clear();
		*(int*)ev = 33;
		((int*)ev)[4] = 1;
		*(nint*)(ev + 24) = _dpy;
		*(nint*)(ev + 32) = w;
		*(nint*)(ev + 40) = Atom(type);
		((int*)ev)[12] = 32;
		for (int i = 0; i < data.Length && i < 5; i++)
		{
			*(IntPtr*)(ev + 56 + i * 8) = (nint)data[i];
		}
		XSendEvent(_dpy, Root, propagate: false, 1572864, ev);
		XFlush(_dpy);
	}

	public static void Activate(long id)
	{
		lock (Gate)
		{
			if (Dpy() != 0)
			{
				ClientMessage((nint)id, "_NET_ACTIVE_WINDOW", 2L, 0L, 0L);
			}
		}
	}

	public static void Close(long id)
	{
		lock (Gate)
		{
			if (Dpy() != 0)
			{
				ClientMessage((nint)id, "_NET_CLOSE_WINDOW", 0L, 2L);
			}
		}
	}

	public static void Minimize(long id)
	{
		lock (Gate)
		{
			if (Dpy() != 0)
			{
				XIconifyWindow(_dpy, (nint)id, XDefaultScreen(_dpy));
				XFlush(_dpy);
			}
		}
	}

	public static void ToggleMaximize(long id)
	{
		lock (Gate)
		{
			if (Dpy() != 0)
			{
				ClientMessage((nint)id, "_NET_WM_STATE", 2L, Atom("_NET_WM_STATE_MAXIMIZED_VERT"), Atom("_NET_WM_STATE_MAXIMIZED_HORZ"), 2L);
			}
		}
	}

	private static (int X, int Y, int W, int H) Geometry(nint w)
	{
		if (XGetGeometry(_dpy, w, out var root, out var _, out var _, out var ww, out var hh, out var _, out var _) == 0)
		{
			return (X: 0, Y: 0, W: 0, H: 0);
		}
		XTranslateCoordinates(_dpy, w, Root, 0, 0, out var x2, out var y2, out root);
		return (X: x2, Y: y2, W: (int)ww, H: (int)hh);
	}

	public static Win? Active()
	{
		lock (Gate)
		{
			if (Dpy() == 0)
			{
				return null;
			}
			long[] a = PropLongs(Root, "_NET_ACTIVE_WINDOW");
			if (a.Length == 0 || a[0] == 0L)
			{
				return null;
			}
			nint w = (nint)a[0];
			long[] p = PropLongs(w, "_NET_WM_PID");
			int pid = (int)((p != null && p.Length > 0) ? p[0] : 0);
			return new Win(a[0], PropString(w, "_NET_WM_NAME") ?? PropString(w, "WM_NAME") ?? "", pid, Minimized: false);
		}
	}

	public static List<Win> Windows()
	{
		lock (Gate)
		{
			if (Dpy() == 0)
			{
				return new List<Win>();
			}
			nint hidden = Atom("_NET_WM_STATE_HIDDEN");
			nint skip = Atom("_NET_WM_STATE_SKIP_TASKBAR");
			List<Win> list = new List<Win>();
			foreach (long id in PropLongs(Root, "_NET_CLIENT_LIST_STACKING").Reverse())
			{
				nint w = (nint)id;
				long[] state = PropLongs(w, "_NET_WM_STATE");
				if (!state.Contains(skip))
				{
					string title = PropString(w, "_NET_WM_NAME") ?? PropString(w, "WM_NAME") ?? "";
					if (title.Length != 0)
					{
						long[] p = PropLongs(w, "_NET_WM_PID");
						int pid = (int)((p != null && p.Length > 0) ? p[0] : 0);
						var (x, y, ww, hh) = Geometry(w);
						list.Add(new Win(id, title, pid, state.Contains(hidden), x, y, ww, hh));
					}
				}
			}
			return list;
		}
	}

	public static bool ActiveFullscreen()
	{
		lock (Gate)
		{
			if (Dpy() == 0)
			{
				return false;
			}
			long[] a = PropLongs(Root, "_NET_ACTIVE_WINDOW");
			return a.Length != 0 && a[0] != 0L && PropLongs((nint)a[0], "_NET_WM_STATE").Contains(Atom("_NET_WM_STATE_FULLSCREEN"));
		}
	}

	public unsafe static long IdleMs()
	{
		if (!Os.Wayland)
		{
			lock (Gate)
			{
				try
				{
					if (Dpy() != 0)
					{
						nint info = XScreenSaverAllocInfo();
						if (info != 0)
						{
							try
							{
								if (XScreenSaverQueryInfo(_dpy, Root, info) != 0)
								{
									return (long)((XScreenSaverInfo*)info)->Idle;
								}
							}
							finally
							{
								XFree(info);
							}
						}
					}
				}
				catch (DllNotFoundException)
				{
				}
			}
		}
		var (code, text) = Os.Run("busctl", new _003C_003Ez__ReadOnlyArray<string>(new string[6] { "--user", "call", "org.gnome.Mutter.IdleMonitor", "/org/gnome/Mutter/IdleMonitor/Core", "org.gnome.Mutter.IdleMonitor", "GetIdletime" }), 2000);
		if (code == 0)
		{
			string[] array = text.Split(' ');
			if (array != null && array.Length >= 2)
			{
				string v = array[1];
				if (long.TryParse(v.Trim(), out var ms))
				{
					return ms;
				}
			}
		}
		return -1L;
	}
}
