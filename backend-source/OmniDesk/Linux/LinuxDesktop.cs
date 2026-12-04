using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using OmniDesk.Core;

namespace OmniDesk.Linux;

public static class LinuxDesktop
{
	public static void Lock()
	{
		if (Os.Run("loginctl", new _003C_003Ez__ReadOnlySingleElementList<string>("lock-session")).Exit != 0 && Os.Has("xdg-screensaver"))
		{
			Os.Run("xdg-screensaver", new _003C_003Ez__ReadOnlySingleElementList<string>("lock"));
		}
	}

	public static void Sleep()
	{
		Task.Run(() =>
		{
			Thread.Sleep(600);
			Os.Run("systemctl", new _003C_003Ez__ReadOnlySingleElementList<string>("suspend"), 10000);
		});
	}

	public static void Shutdown(bool restart, int seconds)
	{
		int min = (int)Math.Ceiling((double)Math.Clamp(seconds, 0, 600) / 60.0);
		if (Os.Run("shutdown", new _003C_003Ez__ReadOnlyArray<string>(new string[3]
		{
			restart ? "-r" : "-h",
			(min == 0) ? "now" : $"+{min}",
			"OmniDesk: команда с телефона. Отменить: shutdown -c"
		}), 10000).Exit != 0)
		{
			Os.Run("systemctl", new _003C_003Ez__ReadOnlySingleElementList<string>(restart ? "reboot" : "poweroff"), 10000);
		}
	}

	public static bool CancelShutdown()
	{
		return Os.Run("shutdown", new _003C_003Ez__ReadOnlySingleElementList<string>("-c"), 10000).Exit == 0;
	}

	public static void MonitorOff()
	{
		if ((Os.Wayland || !Os.Has("xset") || Os.Run("xset", new _003C_003Ez__ReadOnlyArray<string>(new string[3] { "dpms", "force", "off" })).Exit != 0) && Os.Run("busctl", new _003C_003Ez__ReadOnlyArray<string>(new string[8] { "--user", "call", "org.gnome.ScreenSaver", "/org/gnome/ScreenSaver", "org.gnome.ScreenSaver", "SetActive", "b", "true" })).Exit != 0)
		{
			Os.Run("busctl", new _003C_003Ez__ReadOnlyArray<string>(new string[8] { "--user", "call", "org.kde.kglobalaccel", "/component/org_kde_powerdevil", "org.kde.kglobalaccel.Component", "invokeShortcut", "s", "Turn Off Screen" }));
		}
	}

	public static void Open(string target)
	{
		if (string.IsNullOrWhiteSpace(target))
		{
			throw new ApiException("Не указано, что открыть");
		}
		Process.Start(new ProcessStartInfo("xdg-open")
		{
			ArgumentList = { target.Trim() },
			UseShellExecute = false,
			CreateNoWindow = true
		})?.Dispose();
	}

	public static string? ClipboardText()
	{
		if (Os.Wayland && Os.Has("wl-paste"))
		{
			var (c, t) = Os.Run("wl-paste", new _003C_003Ez__ReadOnlySingleElementList<string>("--no-newline"), 3000);
			if (c != 0)
			{
				return null;
			}
			return t;
		}
		if (Os.Has("xclip"))
		{
			var (c2, t2) = Os.Run("xclip", new _003C_003Ez__ReadOnlyArray<string>(new string[3] { "-selection", "clipboard", "-o" }), 3000);
			if (c2 != 0)
			{
				return null;
			}
			return t2;
		}
		if (Os.Has("xsel"))
		{
			var (c3, t3) = Os.Run("xsel", new _003C_003Ez__ReadOnlyArray<string>(new string[2] { "--clipboard", "--output" }), 3000);
			if (c3 != 0)
			{
				return null;
			}
			return t3;
		}
		throw new ApiException("Для буфера обмена в ботах нужен wl-clipboard (Wayland) или xclip (X11)", 501);
	}

	public static void SetClipboardText(string text)
	{
		if (Os.Wayland && Os.Has("wl-copy"))
		{
			Pipe("wl-copy", Array.Empty<string>(), text);
			return;
		}
		if (Os.Has("xclip"))
		{
			Pipe("xclip", new string[3] { "-selection", "clipboard", "-i" }, text);
			return;
		}
		if (Os.Has("xsel"))
		{
			Pipe("xsel", new string[2] { "--clipboard", "--input" }, text);
			return;
		}
		throw new ApiException("Для буфера обмена в ботах нужен wl-clipboard (Wayland) или xclip (X11)", 501);
	}

	private static void Pipe(string file, string[] args, string input)
	{
		ProcessStartInfo psi = new ProcessStartInfo(file)
		{
			UseShellExecute = false,
			CreateNoWindow = true,
			RedirectStandardInput = true
		};
		foreach (string a in args)
		{
			psi.ArgumentList.Add(a);
		}
		using Process p = Process.Start(psi);
		p.StandardInput.Write(input);
		p.StandardInput.Close();
		p.WaitForExit(3000);
	}

	public static void WriteAsRoot(string path, string content)
	{
		if (!Os.Has("pkexec"))
		{
			throw new ApiException("Нужен polkit (pkexec) — без него системные файлы не изменить", 501);
		}
		int code = Os.Run("pkexec", new _003C_003Ez__ReadOnlyArray<string>(new string[2] { "tee", path }), 180000, content).Exit;
		string message;
		switch (code)
		{
		default:
			message = $"Не удалось записать {path} (код {code})";
			break;
		case 126:
			message = "Отменено: нужны права администратора";
			break;
		case 0:
			return;
		}
		throw new ApiException(message);
	}

	public static void Terminate(int pid)
	{
		if (pid > 0)
		{
			Os.Run("kill", new _003C_003Ez__ReadOnlyArray<string>(new string[2]
			{
				"-TERM",
				pid.ToString()
			}), 3000);
		}
	}
}
