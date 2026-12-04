using System;
using System.CodeDom.Compiler;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using OmniDesk.Core;
using OmniDesk.Linux;

namespace OmniDesk.Services;

public static class ScreenCapture
{
	private struct BitmapInfoHeader
	{
		public int Size;

		public int Width;

		public int Height;

		public short Planes;

		public short BitCount;

		public int Compression;

		public int SizeImage;

		public int XPelsPerMeter;

		public int YPelsPerMeter;

		public int ClrUsed;

		public int ClrImportant;
	}

	private const int SrcCopy = 13369376;

	private static readonly nint PerMonitorAwareV2 = -4;

	public static byte[] Capture(int x, int y, int width, int height)
	{
		if (width <= 0 || height <= 0 || width > 16384 || height > 16384)
		{
			throw new ApiException("Неверный размер области");
		}
		if (!OperatingSystem.IsWindows())
		{
			return LinuxScreen.Capture(x, y, width, height);
		}
		nint prevDpi = SetThreadDpiAwarenessContext(PerMonitorAwareV2);
		nint screenDc = GetDC(0);
		nint memDc = CreateCompatibleDC(screenDc);
		BitmapInfoHeader info = new BitmapInfoHeader
		{
			Size = Marshal.SizeOf<BitmapInfoHeader>(),
			Width = width,
			Height = -height,
			Planes = 1,
			BitCount = 32
		};
		nint bmp = CreateDIBSection(screenDc, ref info, 0u, out var bits, 0, 0u);
		try
		{
			if (bmp == 0)
			{
				throw new ApiException("Не удалось создать буфер для снимка экрана");
			}
			nint old = SelectObject(memDc, bmp);
			bool ok = BitBlt(memDc, 0, 0, width, height, screenDc, x, y, 13369376);
			SelectObject(memDc, old);
			if (!ok)
			{
				throw new ApiException("Не удалось снять экран");
			}
			byte[] data = new byte[width * height * 4];
			Marshal.Copy(bits, data, 0, data.Length);
			return data;
		}
		finally
		{
			if (bmp != 0)
			{
				DeleteObject(bmp);
			}
			DeleteDC(memDc);
			ReleaseDC(0, screenDc);
			SetThreadDpiAwarenessContext(prevDpi);
		}
	}

	[DllImport("user32.dll", ExactSpelling = true)]
	private static extern nint SetThreadDpiAwarenessContext(nint context);

	[DllImport("user32.dll", ExactSpelling = true)]
	private static extern nint GetDC(nint hwnd);

	[DllImport("user32.dll", ExactSpelling = true)]
	private static extern int ReleaseDC(nint hwnd, nint dc);

	[DllImport("gdi32.dll", ExactSpelling = true)]
	private static extern nint CreateCompatibleDC(nint dc);

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static bool DeleteDC(nint dc)
	{
		int __retVal_native = __PInvoke(dc);
		return __retVal_native != 0;
		[DllImport("gdi32.dll", EntryPoint = "DeleteDC", ExactSpelling = true)]
		static extern int __PInvoke(nint __dc_native);
	}

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	private unsafe static nint CreateDIBSection(nint dc, ref BitmapInfoHeader info, uint usage, out nint bits, nint section, uint offset)
	{
		bits = 0;
		nint __retVal;
		fixed (nint* __bits_native = &bits)
		{
			fixed (BitmapInfoHeader* __info_native = &info)
			{
				__retVal = __PInvoke(dc, __info_native, usage, __bits_native, section, offset);
			}
		}
		return __retVal;
		[DllImport("gdi32.dll", EntryPoint = "CreateDIBSection", ExactSpelling = true)]
		unsafe static extern nint __PInvoke(nint __dc_native, BitmapInfoHeader* __info_native, uint __usage_native, nint* __bits_native, nint __section_native, uint __offset_native);
	}

	[DllImport("gdi32.dll", ExactSpelling = true)]
	private static extern nint SelectObject(nint dc, nint obj);

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static bool DeleteObject(nint obj)
	{
		int __retVal_native = __PInvoke(obj);
		return __retVal_native != 0;
		[DllImport("gdi32.dll", EntryPoint = "DeleteObject", ExactSpelling = true)]
		static extern int __PInvoke(nint __obj_native);
	}

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static bool BitBlt(nint dest, int x, int y, int w, int h, nint src, int sx, int sy, int rop)
	{
		int __retVal_native = __PInvoke(dest, x, y, w, h, src, sx, sy, rop);
		return __retVal_native != 0;
		[DllImport("gdi32.dll", EntryPoint = "BitBlt", ExactSpelling = true)]
		static extern int __PInvoke(nint __dest_native, int __x_native, int __y_native, int __w_native, int __h_native, nint __src_native, int __sx_native, int __sy_native, int __rop_native);
	}
}
