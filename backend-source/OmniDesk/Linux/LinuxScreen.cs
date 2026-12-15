using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using OmniDesk.Core;

namespace OmniDesk.Linux;

public static class LinuxScreen
{
	public sealed record Output(string Name, int X, int Y, int W, int H, bool Primary);

	public static List<Output> Outputs()
	{
		List<Output> list = new List<Output>();
		if (Os.Has("xrandr"))
		{
			string[] array = Os.Run("xrandr", new _003C_003Ez__ReadOnlySingleElementList<string>("--listmonitors"), 3000).Out.Split('\n');
			foreach (string l in array)
			{
				Match m = Regex.Match(l, @"^\s*\d+:\s+\+?(\*?)(\S+)\s+(\d+)/\d+x(\d+)/\d+(\+-?\d+|-\d+)(\+-?\d+|-\d+)");
				if (m.Success)
				{
					list.Add(new Output(m.Groups[2].Value, int.Parse(m.Groups[5].Value.TrimStart('+')), int.Parse(m.Groups[6].Value.TrimStart('+')), int.Parse(m.Groups[3].Value), int.Parse(m.Groups[4].Value), m.Groups[1].Value == "*"));
				}
			}
		}
		if (list.Count == 0)
		{
			var (w, h) = LinuxX11.ScreenSize();
			if (w > 0)
			{
				list.Add(new Output("Экран", 0, 0, w, h, Primary: true));
			}
		}
		if (list.Count > 0 && !list.Any((Output o) => o.Primary))
		{
			list[0] = list[0] with
			{
				Primary = true
			};
		}
		return list;
	}

	public static (int X, int Y, int W, int H) Virtual()
	{
		List<Output> o = Outputs();
		if (o.Count == 0)
		{
			return (X: 0, Y: 0, W: 1920, H: 1080);
		}
		int x0 = o.Min((Output m) => m.X);
		int y0 = o.Min((Output m) => m.Y);
		int x1 = o.Max((Output m) => m.X + m.W);
		int y1 = o.Max((Output m) => m.Y + m.H);
		return (X: x0, Y: y0, W: x1 - x0, H: y1 - y0);
	}

	public static (int X, int Y, int W, int H) Primary()
	{
		Output p = Outputs().FirstOrDefault((Output m) => m.Primary);
		if (!(p == null))
		{
			return (X: p.X, Y: p.Y, W: p.W, H: p.H);
		}
		return Virtual();
	}

	public static byte[] Capture(int x, int y, int w, int h)
	{
		if (w <= 0 || h <= 0 || w > 16384 || h > 16384)
		{
			throw new ApiException("Неверный размер области");
		}
		if (LinuxX11.Available)
		{
			return LinuxX11.Capture(x, y, w, h);
		}
		throw new ApiException("Снимок экрана в этом сеансе Wayland недоступен: установите grim (Sway/Hyprland) или войдите в сеанс X11", 501);
	}

	internal static byte[] Fit((byte[] Bgra, int W, int H) img, int w, int h)
	{
		if (img.W != w || img.H != h)
		{
			return Crop(img.Bgra, img.W, img.H, 0, 0, w, h);
		}
		return img.Bgra;
	}

	private static byte[] Crop(byte[] src, int sw, int sh, int x, int y, int w, int h)
	{
		byte[] dst = new byte[w * h * 4];
		for (int row = 0; row < h; row++)
		{
			int sy = y + row;
			if (sy >= 0 && sy < sh)
			{
				int sx0 = Math.Max(0, x);
				int sx1 = Math.Min(sw, x + w);
				if (sx1 > sx0)
				{
					Buffer.BlockCopy(src, (sy * sw + sx0) * 4, dst, (row * w + (sx0 - x)) * 4, (sx1 - sx0) * 4);
				}
			}
		}
		return dst;
	}
}
