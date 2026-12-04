using System;
using System.Globalization;
using OmniDesk.Core;
using OmniDesk.Services;

namespace OmniDesk.Linux;

public static class LinuxMouse
{
	private const string Mouse = "org.gnome.desktop.peripherals.mouse";

	private static string? Get(string schema, string key)
	{
		if (!Os.Has("gsettings"))
		{
			return null;
		}
		var (c, o) = Os.Run("gsettings", new _003C_003Ez__ReadOnlyArray<string>(new string[3] { "get", schema, key }), 3000);
		if (c != 0)
		{
			return null;
		}
		return o.Trim().Trim('\'');
	}

	private static void Set(string schema, string key, string value)
	{
		if (!Os.Has("gsettings"))
		{
			throw new ApiException("Настройки мыши в Linux меняются через gsettings (GNOME) — в этом окружении его нет", 501);
		}
		if (Os.Run("gsettings", new _003C_003Ez__ReadOnlyArray<string>(new string[4] { "set", schema, key, value }), 3000).Exit != 0)
		{
			throw new ApiException("Рабочий стол не принял настройку мыши");
		}
	}

	public static MouseState State()
	{
		double sp = (double.TryParse(Get("org.gnome.desktop.peripherals.mouse", "speed"), NumberStyles.Float, CultureInfo.InvariantCulture, out var s) ? s : 0.0);
		int speed = Math.Clamp((int)Math.Round(sp * 10.0 + 10.0), 1, 20);
		bool precision = !(Get("org.gnome.desktop.peripherals.mouse", "accel-profile") == "flat");
		bool swap = Get("org.gnome.desktop.peripherals.mouse", "left-handed") == "true";
		int dc = (int.TryParse(Get("org.gnome.desktop.peripherals.mouse", "double-click"), out var d) ? d : 400);
		return new MouseState(speed, precision, 3, swap, dc);
	}

	public static void SetSpeed(int speed)
	{
		Set("org.gnome.desktop.peripherals.mouse", "speed", ((double)(Math.Clamp(speed, 1, 20) - 10) / 10.0).ToString("0.##", CultureInfo.InvariantCulture));
	}

	public static void SetPrecision(bool on)
	{
		Set("org.gnome.desktop.peripherals.mouse", "accel-profile", on ? "adaptive" : "flat");
	}

	public static void SetSwap(bool swap)
	{
		Set("org.gnome.desktop.peripherals.mouse", "left-handed", swap ? "true" : "false");
	}

	public static void SetDoubleClick(int ms)
	{
		Set("org.gnome.desktop.peripherals.mouse", "double-click", Math.Clamp(ms, 150, 1000).ToString());
	}
}
