using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using OmniDesk.Core;
using OmniDesk.Services.Maintenance;

namespace OmniDesk.Linux;

public static class LinuxAutostart
{
	private static string UserDir
	{
		get
		{
			string x = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
			return Path.Combine((x != null && x.Length > 0) ? x : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config"), "autostart");
		}
	}

	private static IEnumerable<string> SystemDirs
	{
		get
		{
			string d = Environment.GetEnvironmentVariable("XDG_CONFIG_DIRS");
			return from p in ((d != null && d.Length > 0) ? d : "/etc/xdg").Split(':', StringSplitOptions.RemoveEmptyEntries)
				select Path.Combine(p, "autostart");
		}
	}

	private static Dictionary<string, string> Parse(string file)
	{
		Dictionary<string, string> res = new Dictionary<string, string>();
		bool inEntry = false;
		foreach (string raw in File.ReadLines(file))
		{
			string l = raw.Trim();
			if (l.StartsWith('['))
			{
				inEntry = l == "[Desktop Entry]";
			}
			else if (inEntry && !l.StartsWith('#'))
			{
				int i = l.IndexOf('=');
				if (i > 0)
				{
					string key = l.Substring(0, i).Trim();
					string text = l;
					int num = i + 1;
					res.TryAdd(key, text.Substring(num, text.Length - num).Trim());
				}
			}
		}
		return res;
	}

	private static string? Localized(Dictionary<string, string> d, string key)
	{
		return d.GetValueOrDefault(key + "[ru_RU]") ?? d.GetValueOrDefault(key + "[ru]") ?? d.GetValueOrDefault(key);
	}

	private static bool IsOn(Dictionary<string, string> d)
	{
		if (!string.Equals(d.GetValueOrDefault("Hidden"), "true", StringComparison.OrdinalIgnoreCase))
		{
			return !string.Equals(d.GetValueOrDefault("X-GNOME-Autostart-enabled"), "false", StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	private static bool ForThisDesktop(Dictionary<string, string> d)
	{
		string[] cur = (Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP") ?? "").Split(':', StringSplitOptions.RemoveEmptyEntries);
		string only = d.GetValueOrDefault("OnlyShowIn");
		if (only != null && only.Length > 0 && cur.Length != 0 && !only.Split(';').Intersect(cur, StringComparer.OrdinalIgnoreCase).Any())
		{
			return false;
		}
		string not = d.GetValueOrDefault("NotShowIn");
		if (not != null && not.Length > 0 && not.Split(';').Intersect(cur, StringComparer.OrdinalIgnoreCase).Any())
		{
			return false;
		}
		return true;
	}

	private static string? ExePath(string exec)
	{
		string s = exec.Trim();
		if (s.StartsWith("env "))
		{
			s = string.Join(' ', s.Split(' ').Skip(1).SkipWhile((string p) => p.Contains('=')));
		}
		string first = (s.StartsWith('"') ? s.Substring(1, Math.Max(1, s.IndexOf('"', 1)) - 1) : s.Split(' ')[0]);
		if (first.Length == 0)
		{
			return null;
		}
		if (Path.IsPathRooted(first))
		{
			return first;
		}
		return (from p in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(':')
			select Path.Combine(p, first)).FirstOrDefault(File.Exists) ?? first;
	}

	public static List<StartupManager.Item> List()
	{
		List<StartupManager.Item> list = new List<StartupManager.Item>();
		Dictionary<string, string> user = (Directory.Exists(UserDir) ? Directory.GetFiles(UserDir, "*.desktop").ToDictionary(Path.GetFileName, (string f) => f) : new Dictionary<string, string>());
		HashSet<string> seen = new HashSet<string>();
		foreach (KeyValuePair<string, string> item in user)
		{
			var (name, file) = item;
			try
			{
				Dictionary<string, string> d = Parse(file);
				string sys = SystemDirs.Select((string s) => Path.Combine(s, name)).FirstOrDefault(File.Exists);
				seen.Add(name);
				if (sys != null)
				{
					list.Add(Make(name, Parse(sys), d, "machine", "Система (/etc/xdg/autostart)", removable: false));
				}
				else
				{
					list.Add(Make(name, d, d, "user", "Автозагрузка пользователя", removable: true));
				}
			}
			catch
			{
			}
		}
		foreach (string dir in SystemDirs.Where(Directory.Exists))
		{
			string[] files = Directory.GetFiles(dir, "*.desktop");
			foreach (string file2 in files)
			{
				string name2 = Path.GetFileName(file2);
				if (seen.Add(name2))
				{
					try
					{
						list.Add(Make(name2, Parse(file2), null, "machine", "Система (/etc/xdg/autostart)", removable: false));
					}
					catch
					{
					}
				}
			}
		}
		return (from x in list
			where x.Description != "skip"
			orderby !x.Enabled
			select x).ThenBy((StartupManager.Item x) => x.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
	}

	private static StartupManager.Item Make(string file, Dictionary<string, string> d, Dictionary<string, string>? overlay, string scope, string location, bool removable)
	{
		string exec = d.GetValueOrDefault("Exec") ?? "";
		string path = ExePath(exec);
		bool on = IsOn(overlay ?? d) && IsOn(d);
		bool hiddenForDesktop = !ForThisDesktop(d);
		long size = 0L;
		try
		{
			if (path != null && File.Exists(path))
			{
				size = new FileInfo(path).Length;
			}
		}
		catch
		{
		}
		return new StartupManager.Item("xdg|" + file, Localized(d, "Name") ?? Path.GetFileNameWithoutExtension(file), exec, path, location, scope, on, null, hiddenForDesktop ? "skip" : Localized(d, "Comment"), path != null && File.Exists(path), size, "", "", "run", removable);
	}

	private static string UserFile(string name)
	{
		return Path.Combine(UserDir, name);
	}

	public static object SetEnabled(string id, bool on)
	{
		int length = "xdg|".Length;
		string name = Path.GetFileName(id.Substring(length, id.Length - length));
		string user = UserFile(name);
		string sys = SystemDirs.Select((string s) => Path.Combine(s, name)).FirstOrDefault(File.Exists);
		if (((sys != null) & on) && File.Exists(user))
		{
			File.Delete(user);
			return new
			{
				ok = true
			};
		}
		Directory.CreateDirectory(UserDir);
		string src = (File.Exists(user) ? user : (sys ?? throw new ApiException("Запись автозагрузки не найдена", 404)));
		List<string> lines = (from l in File.ReadAllLines(src)
			where !l.StartsWith("Hidden=") && !l.StartsWith("X-GNOME-Autostart-enabled=")
			select l).ToList();
		int at = lines.FindIndex((string l) => l.Trim() == "[Desktop Entry]");
		lines.Insert(at + 1, "Hidden=" + (on ? "false" : "true"));
		lines.Insert(at + 2, "X-GNOME-Autostart-enabled=" + (on ? "true" : "false"));
		File.WriteAllLines(user, lines);
		return new
		{
			ok = true
		};
	}

	public static object Remove(string id)
	{
		int length = "xdg|".Length;
		string name = Path.GetFileName(id.Substring(length, id.Length - length));
		if (SystemDirs.Any((string s) => File.Exists(Path.Combine(s, name))))
		{
			throw new ApiException("Системную запись можно только выключить");
		}
		string user = UserFile(name);
		if (!File.Exists(user))
		{
			throw new ApiException("Запись автозагрузки не найдена", 404);
		}
		File.Delete(user);
		return new
		{
			ok = true
		};
	}

	public static object Add(string path, string? args)
	{
		if (!File.Exists(path))
		{
			throw new ApiException("Файл не найден", 404);
		}
		Directory.CreateDirectory(UserDir);
		string name = Path.GetFileNameWithoutExtension(path);
		string safe = string.Concat(name.Select((char c) =>
		{
			bool flag = char.IsLetterOrDigit(c);
			bool flag2 = flag;
			if (!flag2)
			{
				bool flag3 = ((c == '-' || c == '_') ? true : false);
				flag2 = flag3;
			}
			return (!flag2) ? '-' : c;
		}));
		string q = (path.Contains(' ') ? ("\"" + path + "\"") : path);
		File.WriteAllLines(UserFile("omnidesk-" + safe + ".desktop"), new string[6]
		{
			"[Desktop Entry]",
			"Type=Application",
			"Name=" + name,
			"Exec=" + q + (string.IsNullOrWhiteSpace(args) ? "" : (" " + args.Trim())),
			"X-GNOME-Autostart-enabled=true",
			"Comment=Добавлено в OmniDesk"
		});
		return new
		{
			ok = true
		};
	}

	private static string Home(params string[] p)
	{
		string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
		int num = 0;
		string[] array = new string[1 + p.Length];
		array[num] = folderPath;
		num++;
		ReadOnlySpan<string> readOnlySpan = new ReadOnlySpan<string>(p);
		readOnlySpan.CopyTo(new Span<string>(array).Slice(num, readOnlySpan.Length));
		num += readOnlySpan.Length;
		return Path.Combine(new ReadOnlySpan<string>(array));
	}

	private static string Cache(params string[] p)
	{
		string c = Environment.GetEnvironmentVariable("XDG_CACHE_HOME");
		string text = ((c != null && c.Length > 0) ? c : Home(".cache"));
		int num = 0;
		string[] array = new string[1 + p.Length];
		array[num] = text;
		num++;
		ReadOnlySpan<string> readOnlySpan = new ReadOnlySpan<string>(p);
		readOnlySpan.CopyTo(new Span<string>(array).Slice(num, readOnlySpan.Length));
		num += readOnlySpan.Length;
		return Path.Combine(new ReadOnlySpan<string>(array));
	}

	private static string Config(params string[] p)
	{
		string c = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
		string text = ((c != null && c.Length > 0) ? c : Home(".config"));
		int num = 0;
		string[] array = new string[1 + p.Length];
		array[num] = text;
		num++;
		ReadOnlySpan<string> readOnlySpan = new ReadOnlySpan<string>(p);
		readOnlySpan.CopyTo(new Span<string>(array).Slice(num, readOnlySpan.Length));
		num += readOnlySpan.Length;
		return Path.Combine(new ReadOnlySpan<string>(array));
	}

	private static string[] Electron(string root)
	{
		return new string[6] { "Cache", "Code Cache", "GPUCache", "DawnGraphiteCache", "DawnWebGPUCache", "Service Worker/CacheStorage" }.Select((string c) => Path.Combine(root, c)).ToArray();
	}

	public static List<AppCacheCleaner.Target> CacheTargets()
	{
		int num = 14;
		List<AppCacheCleaner.Target> list = new List<AppCacheCleaner.Target>(num);
		CollectionsMarshal.SetCount(list, num);
		Span<AppCacheCleaner.Target> span = CollectionsMarshal.AsSpan(list);
		int num2 = 0;
		span[num2] = new AppCacheCleaner.Target("discord", "Discord", "message-circle", "Кэш картинок, видео и интерфейса", Electron(Config("discord")), new string[2] { "Discord", "discord" });
		num2++;
		span[num2] = new AppCacheCleaner.Target("telegram", "Telegram Desktop", "send", "Кэш медиа (чаты и вход не трогаются)", new string[2]
		{
			Home(".local", "share", "TelegramDesktop", "tdata", "user_data", "cache"),
			Home(".local", "share", "TelegramDesktop", "tdata", "user_data", "media_cache")
		}, new string[2] { "telegram-desktop", "Telegram" });
		num2++;
		span[num2] = new AppCacheCleaner.Target("steam", "Steam", "gamepad-2", "Кэш магазина, веб-страниц и обложек", new string[4]
		{
			Home(".steam", "steam", "appcache", "httpcache"),
			Home(".steam", "steam", "appcache", "librarycache"),
			Home(".local", "share", "Steam", "appcache", "httpcache"),
			Home(".local", "share", "Steam", "logs")
		}, new string[2] { "steam", "steamwebhelper" });
		num2++;
		span[num2] = new AppCacheCleaner.Target("spotify", "Spotify", "music", "Скачанные кусочки треков (не загруженные офлайн)", new string[1] { Cache("spotify") }, new string[1] { "spotify" });
		num2++;
		span[num2] = new AppCacheCleaner.Target("chrome", "Google Chrome", "chrome", "Кэш страниц (вкладки и пароли не трогаются)", new string[1] { Cache("google-chrome") }, new string[1] { "chrome" });
		num2++;
		span[num2] = new AppCacheCleaner.Target("chromium", "Chromium", "globe", "Кэш страниц", new string[1] { Cache("chromium") }, new string[1] { "chromium" });
		num2++;
		span[num2] = new AppCacheCleaner.Target("yandex", "Яндекс Браузер", "globe", "Кэш страниц", new string[2]
		{
			Cache("yandex-browser"),
			Cache("yandex-browser-beta")
		}, new string[1] { "yandex_browser" });
		num2++;
		span[num2] = new AppCacheCleaner.Target("brave", "Brave", "shield", "Кэш страниц", new string[1] { Cache("BraveSoftware") }, new string[1] { "brave" });
		num2++;
		span[num2] = new AppCacheCleaner.Target("firefox", "Firefox", "globe", "Кэш страниц (профиль, вкладки и пароли не трогаются)", new string[1] { Cache("mozilla", "firefox") }, new string[1] { "firefox" });
		num2++;
		ref AppCacheCleaner.Target reference = ref span[num2];
		string[] array = Electron(Config("Code"));
		int num3 = 0;
		string[] array2 = new string[2 + array.Length];
		ReadOnlySpan<string> readOnlySpan = new ReadOnlySpan<string>(array);
		readOnlySpan.CopyTo(new Span<string>(array2).Slice(num3, readOnlySpan.Length));
		num3 += readOnlySpan.Length;
		array2[num3] = Config("Code", "CachedData");
		num3++;
		array2[num3] = Config("Code", "CachedExtensionVSIXs");
		reference = new AppCacheCleaner.Target("vscode", "Visual Studio Code", "code", "Кэш интерфейса и расширений", array2, new string[1] { "code" });
		num2++;
		span[num2] = new AppCacheCleaner.Target("thumbs", "Миниатюры файлов", "image", "Рабочий стол создаст их заново", new string[1] { Cache("thumbnails") }, Array.Empty<string>());
		num2++;
		span[num2] = new AppCacheCleaner.Target("mesa", "Кэш шейдеров (Mesa, NVIDIA)", "cpu", "Игры пересоберут шейдеры при первом запуске", new string[4]
		{
			Cache("mesa_shader_cache"),
			Cache("mesa_shader_cache_db"),
			Cache("nvidia", "GLCache"),
			Home(".nv", "GLCache")
		}, Array.Empty<string>());
		num2++;
		span[num2] = new AppCacheCleaner.Target("pip", "Кэш pip, npm и yarn", "package", "Скачанные пакеты — при следующей установке скачаются снова", new string[3]
		{
			Cache("pip"),
			Home(".npm", "_cacache"),
			Cache("yarn")
		}, Array.Empty<string>());
		num2++;
		span[num2] = new AppCacheCleaner.Target("trash", "Корзина", "trash-2", "Файлы в корзине удалятся навсегда", new string[2]
		{
			Home(".local", "share", "Trash", "files"),
			Home(".local", "share", "Trash", "info")
		}, Array.Empty<string>());
		return list;
	}
}
