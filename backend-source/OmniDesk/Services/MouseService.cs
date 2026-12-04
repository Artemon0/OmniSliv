using System;
using System.Runtime.InteropServices;
using OmniDesk.Core;
using OmniDesk.Linux;

namespace OmniDesk.Services;

public sealed class MouseService(EventHub hub)
{
	private const uint SPI_GETMOUSESPEED = 112u;

	private const uint SPI_SETMOUSESPEED = 113u;

	private const uint SPI_GETMOUSE = 3u;

	private const uint SPI_SETMOUSE = 4u;

	private const uint SPI_GETWHEELSCROLLLINES = 104u;

	private const uint SPI_SETWHEELSCROLLLINES = 105u;

	private const uint SPIF_UPDATEINIFILE = 1u;

	private const uint SPIF_SENDCHANGE = 2u;

	private const int SM_SWAPBUTTON = 23;

	[DllImport("user32.dll", SetLastError = true)]
	private static extern bool SystemParametersInfo(uint uiAction, uint uiParam, ref int pvParam, uint fWinIni);

	[DllImport("user32.dll", SetLastError = true)]
	private static extern bool SystemParametersInfo(uint uiAction, uint uiParam, nint pvParam, uint fWinIni);

	[DllImport("user32.dll", SetLastError = true)]
	private static extern bool SystemParametersInfo(uint uiAction, uint uiParam, [In][Out] int[] pvParam, uint fWinIni);

	[DllImport("user32.dll")]
	private static extern int GetSystemMetrics(int nIndex);

	[DllImport("user32.dll")]
	private static extern int SwapMouseButton(int bSwap);

	[DllImport("user32.dll")]
	private static extern uint GetDoubleClickTime();

	[DllImport("user32.dll")]
	private static extern bool SetDoubleClickTime(uint uInterval);

	public MouseState GetState()
	{
		if (!OperatingSystem.IsWindows())
		{
			return LinuxMouse.State();
		}
		int speed = 10;
		try
		{
			SystemParametersInfo(112u, 0u, ref speed, 0u);
		}
		catch
		{
		}
		speed = Math.Clamp(speed, 1, 20);
		bool precision = false;
		try
		{
			int[] m = new int[3];
			if (SystemParametersInfo(3u, 0u, m, 0u))
			{
				precision = m[2] != 0;
			}
		}
		catch
		{
		}
		int scroll = 3;
		try
		{
			SystemParametersInfo(104u, 0u, ref scroll, 0u);
		}
		catch
		{
		}
		scroll = Math.Clamp(scroll, 1, 30);
		bool swap = false;
		try
		{
			swap = GetSystemMetrics(23) != 0;
		}
		catch
		{
		}
		int dc = 500;
		try
		{
			dc = (int)GetDoubleClickTime();
		}
		catch
		{
		}
		return new MouseState(speed, precision, scroll, swap, dc);
	}

	public MouseState SetSpeed(int speed)
	{
		speed = Math.Clamp(speed, 1, 20);
		if (!OperatingSystem.IsWindows())
		{
			LinuxMouse.SetSpeed(speed);
		}
		else
		{
			SystemParametersInfo(113u, 0u, speed, 3u);
		}
		MouseState st = GetState();
		hub.Publish("mouse.changed", st);
		return st;
	}

	public MouseState SetPrecision(bool enabled)
	{
		int[] m = ((!enabled) ? new int[3] : new int[3] { 6, 10, 1 });
		if (!OperatingSystem.IsWindows())
		{
			LinuxMouse.SetPrecision(enabled);
		}
		else
		{
			SystemParametersInfo(4u, 0u, m, 3u);
		}
		MouseState st = GetState();
		hub.Publish("mouse.changed", st);
		return st;
	}

	public MouseState SetScrollLines(int lines)
	{
		lines = Math.Clamp(lines, 1, 30);
		if (!OperatingSystem.IsWindows())
		{
			throw new ApiException("В Linux число строк прокрутки задаёт сама программа (GNOME это не настраивает)", 501);
		}
		SystemParametersInfo(105u, (uint)lines, IntPtr.Zero, 3u);
		MouseState st = GetState();
		hub.Publish("mouse.changed", st);
		return st;
	}

	public MouseState SetSwapButtons(bool swap)
	{
		if (!OperatingSystem.IsWindows())
		{
			LinuxMouse.SetSwap(swap);
		}
		else
		{
			SwapMouseButton(swap ? 1 : 0);
		}
		MouseState st = GetState();
		hub.Publish("mouse.changed", st);
		return st;
	}

	public MouseState SetDoubleClickTimeMs(int ms)
	{
		ms = Math.Clamp(ms, 150, 1000);
		if (!OperatingSystem.IsWindows())
		{
			LinuxMouse.SetDoubleClick(ms);
		}
		else
		{
			SetDoubleClickTime((uint)ms);
		}
		MouseState st = GetState();
		hub.Publish("mouse.changed", st);
		return st;
	}
}
