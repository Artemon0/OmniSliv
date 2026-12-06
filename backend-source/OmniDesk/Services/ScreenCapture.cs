using System;
using System.Runtime.InteropServices;
using OmniDesk.Core;
using OmniDesk.Linux;

namespace OmniDesk.Services;

public static partial class ScreenCapture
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

	private const int SrcCopy = 0x00CC0020;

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
			bool ok = BitBlt(memDc, 0, 0, width, height, screenDc, x, y, SrcCopy);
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

	[LibraryImport("gdi32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool DeleteDC(nint dc);

	[LibraryImport("gdi32.dll")]
	private static partial nint CreateDIBSection(nint dc, ref BitmapInfoHeader info, uint usage, out nint bits, nint section, uint offset);

	[DllImport("gdi32.dll", ExactSpelling = true)]
	private static extern nint SelectObject(nint dc, nint obj);

	[LibraryImport("gdi32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool DeleteObject(nint obj);

	[LibraryImport("gdi32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool BitBlt(nint dest, int x, int y, int w, int h, nint src, int sx, int sy, int rop);
}
