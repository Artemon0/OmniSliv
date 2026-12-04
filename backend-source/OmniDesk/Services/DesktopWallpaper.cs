using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace OmniDesk.Services;

public static class DesktopWallpaper
{
	private struct Rect
	{
		public int Left;

		public int Top;

		public int Right;

		public int Bottom;
	}

	[ComImport]
	[Guid("C2CF3110-460E-4fc1-B9D0-8A1C0C9CC4BD")]
	private class DesktopWallpaperClass
	{
	}

	[ComImport]
	[Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B")]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	private interface IDesktopWallpaper
	{
		void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string? monitorId, [MarshalAs(UnmanagedType.LPWStr)] string path);

		void GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string? monitorId, [MarshalAs(UnmanagedType.LPWStr)] out string path);

		void GetMonitorDevicePathAt(uint index, [MarshalAs(UnmanagedType.LPWStr)] out string monitorId);

		void GetMonitorDevicePathCount(out uint count);

		void GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string monitorId, out Rect rect);

		void SetBackgroundColor(uint color);

		void GetBackgroundColor(out uint color);

		void SetPosition(int position);

		void GetPosition(out int position);
	}

	private static readonly string[] Positions = new string[6] { "center", "tile", "stretch", "fit", "fill", "span" };

	public static WallpaperInfo Info()
	{
		IDesktopWallpaper wp = (IDesktopWallpaper)new DesktopWallpaperClass();
		try
		{
			List<WallpaperMonitor> list = new List<WallpaperMonitor>();
			wp.GetMonitorDevicePathCount(out var count);
			for (uint i = 0u; i < count; i++)
			{
				wp.GetMonitorDevicePathAt(i, out string id);
				if (!string.IsNullOrEmpty(id))
				{
					try
					{
						wp.GetMonitorRECT(id, out var r);
						wp.GetWallpaper(id, out string path);
						list.Add(new WallpaperMonitor(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top, (string.IsNullOrEmpty(path) || !File.Exists(path)) ? null : path));
					}
					catch (COMException)
					{
					}
				}
			}
			wp.GetPosition(out var pos);
			wp.GetBackgroundColor(out var color);
			string hex = $"#{color & 0xFF:x2}{(color >> 8) & 0xFF:x2}{(color >> 16) & 0xFF:x2}";
			return new WallpaperInfo(Positions[Math.Clamp(pos, 0, Positions.Length - 1)], hex, list);
		}
		finally
		{
			Marshal.ReleaseComObject(wp);
		}
	}

	public static void Refresh()
	{
		IDesktopWallpaper wp = (IDesktopWallpaper)new DesktopWallpaperClass();
		try
		{
			wp.GetMonitorDevicePathCount(out var count);
			for (uint i = 0u; i < count; i++)
			{
				wp.GetMonitorDevicePathAt(i, out string id);
				if (string.IsNullOrEmpty(id))
				{
					continue;
				}
				try
				{
					wp.GetWallpaper(id, out string path);
					if (!string.IsNullOrEmpty(path) && File.Exists(path))
					{
						wp.SetWallpaper(id, path);
					}
				}
				catch (COMException)
				{
				}
			}
		}
		finally
		{
			Marshal.ReleaseComObject(wp);
		}
	}
}
