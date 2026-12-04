using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using OmniDesk.Core;
using OmniDesk.Linux;

namespace OmniDesk.Services.Maintenance;

public static class AppCacheCleaner
{
	public sealed record Target(string Id, string App, string Icon, string Note, string[] Dirs, string[] Processes, string? Mask = null, bool Admin = false);

	private static string L(params string[] p)
	{
		string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
		int num = 0;
		string[] array = new string[1 + p.Length];
		array[num] = folderPath;
		num++;
		ReadOnlySpan<string> readOnlySpan = new ReadOnlySpan<string>(p);
		readOnlySpan.CopyTo(new Span<string>(array).Slice(num, readOnlySpan.Length));
		num += readOnlySpan.Length;
		return Path.Combine(new ReadOnlySpan<string>(array));
	}

	private static string R(params string[] p)
	{
		string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
		int num = 0;
		string[] array = new string[1 + p.Length];
		array[num] = folderPath;
		num++;
		ReadOnlySpan<string> readOnlySpan = new ReadOnlySpan<string>(p);
		readOnlySpan.CopyTo(new Span<string>(array).Slice(num, readOnlySpan.Length));
		num += readOnlySpan.Length;
		return Path.Combine(new ReadOnlySpan<string>(array));
	}

	private static string PD(params string[] p)
	{
		string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
		int num = 0;
		string[] array = new string[1 + p.Length];
		array[num] = folderPath;
		num++;
		ReadOnlySpan<string> readOnlySpan = new ReadOnlySpan<string>(p);
		readOnlySpan.CopyTo(new Span<string>(array).Slice(num, readOnlySpan.Length));
		num += readOnlySpan.Length;
		return Path.Combine(new ReadOnlySpan<string>(array));
	}

	private static string LL(params string[] p)
	{
		List<string> list = new List<string>();
		list.Add(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
		list.Add("AppData");
		list.Add("LocalLow");
		list.AddRange(p);
		return Path.Combine(new ReadOnlySpan<string>(list.ToArray()));
	}

	private static string[] Chromium(string root)
	{
		return new string[8] { "Cache", "Code Cache", "GPUCache", "DawnGraphiteCache", "DawnWebGPUCache", "GrShaderCache", "ShaderCache", "Service Worker\\CacheStorage" }.SelectMany((string c) => from p in ProfileDirs(root)
			select Path.Combine(p, c)).Concat(new string[2]
		{
			Path.Combine(root, "ShaderCache"),
			Path.Combine(root, "GrShaderCache")
		}).ToArray();
	}

	private static IEnumerable<string> ProfileDirs(string userData)
	{
		if (!Directory.Exists(userData))
		{
			return Array.Empty<string>();
		}
		try
		{
			return Directory.EnumerateDirectories(userData).Where((string d) =>
			{
				string fileName = Path.GetFileName(d);
				return ((fileName == "Default" || fileName == "Guest Profile") ? true : false) || Path.GetFileName(d).StartsWith("Profile ");
			}).ToList();
		}
		catch
		{
			return Array.Empty<string>();
		}
	}

	private static string[] Electron(string root)
	{
		return new string[6] { "Cache", "Code Cache", "GPUCache", "DawnGraphiteCache", "DawnWebGPUCache", "Service Worker\\CacheStorage" }.Select((string c) => Path.Combine(root, c)).ToArray();
	}

	public static List<Target> Targets()
	{
		if (OperatingSystem.IsWindows())
		{
			int num = 19;
			List<Target> list = new List<Target>(num);
			CollectionsMarshal.SetCount(list, num);
			Span<Target> span = CollectionsMarshal.AsSpan(list);
			int num2 = 0;
			span[num2] = new Target("discord", "Discord", "message-circle", "Кэш картинок, видео и интерфейса", Electron(R("discord")), new string[1] { "Discord" });
			num2++;
			span[num2] = new Target("telegram", "Telegram Desktop", "send", "Кэш медиа (чаты и вход не трогаются)", new string[3]
			{
				R("Telegram Desktop", "tdata", "user_data", "cache"),
				R("Telegram Desktop", "tdata", "user_data", "media_cache"),
				R("Telegram Desktop", "tdata", "emoji")
			}, new string[1] { "Telegram" });
			num2++;
			span[num2] = new Target("steam", "Steam", "gamepad-2", "Кэш магазина, веб-страниц и обложек", new string[5]
			{
				L("Steam", "htmlcache"),
				Path.Combine(SteamDir() ?? "", "appcache", "httpcache"),
				Path.Combine(SteamDir() ?? "", "appcache", "librarycache"),
				Path.Combine(SteamDir() ?? "", "logs"),
				Path.Combine(SteamDir() ?? "", "dumps")
			}, new string[2] { "steam", "steamwebhelper" });
			num2++;
			span[num2] = new Target("epic", "Epic Games Launcher", "gamepad", "Веб-кэш лаунчера", new string[4]
			{
				L("EpicGamesLauncher", "Saved", "webcache"),
				L("EpicGamesLauncher", "Saved", "webcache_4147"),
				L("EpicGamesLauncher", "Saved", "webcache_4430"),
				L("EpicGamesLauncher", "Saved", "Logs")
			}, new string[1] { "EpicGamesLauncher" });
			num2++;
			span[num2] = new Target("battlenet", "Battle.net", "swords", "Кэш лаунчера", new string[3]
			{
				PD("Battle.net", "Agent", "data", "cache"),
				L("Battle.net", "BrowserCache"),
				L("Blizzard Entertainment", "Battle.net", "Cache")
			}, new string[2] { "Battle.net", "Agent" });
			num2++;
			span[num2] = new Target("spotify", "Spotify", "music", "Скачанные кусочки треков (не загруженные офлайн)", new string[2]
			{
				L("Spotify", "Data"),
				L("Spotify", "Browser", "Cache")
			}, new string[1] { "Spotify" });
			num2++;
			span[num2] = new Target("yandexmusic", "Яндекс Музыка", "music-2", "Кэш интерфейса", Electron(R("YandexMusic")), new string[1] { "Яндекс Музыка" });
			num2++;
			span[num2] = new Target("chrome", "Google Chrome", "chrome", "Кэш страниц и шейдеров (вкладки и пароли не трогаются)", Chromium(L("Google", "Chrome", "User Data")), new string[1] { "chrome" });
			num2++;
			span[num2] = new Target("edge", "Microsoft Edge", "globe", "Кэш страниц и шейдеров", Chromium(L("Microsoft", "Edge", "User Data")), new string[1] { "msedge" });
			num2++;
			span[num2] = new Target("yandex", "Яндекс Браузер", "globe", "Кэш страниц и шейдеров", Chromium(L("Yandex", "YandexBrowser", "User Data")), new string[1] { "browser" });
			num2++;
			ref Target reference = ref span[num2];
			string[] array = Electron(L("Opera Software", "Opera Stable"));
			string[] array2 = Electron(L("Opera Software", "Opera GX Stable"));
			int num3 = 0;
			string[] array3 = new string[1 + (array.Length + array2.Length)];
			ReadOnlySpan<string> readOnlySpan = new ReadOnlySpan<string>(array);
			readOnlySpan.CopyTo(new Span<string>(array3).Slice(num3, readOnlySpan.Length));
			num3 += readOnlySpan.Length;
			ReadOnlySpan<string> readOnlySpan2 = new ReadOnlySpan<string>(array2);
			readOnlySpan2.CopyTo(new Span<string>(array3).Slice(num3, readOnlySpan2.Length));
			num3 += readOnlySpan2.Length;
			array3[num3] = R("Opera Software", "Opera GX Stable", "ShaderCache");
			reference = new Target("opera", "Opera / Opera GX", "globe", "Кэш страниц", array3, new string[1] { "opera" });
			num2++;
			span[num2] = new Target("brave", "Brave", "shield", "Кэш страниц и шейдеров", Chromium(L("BraveSoftware", "Brave-Browser", "User Data")), new string[1] { "brave" });
			num2++;
			ref Target reference2 = ref span[num2];
			array3 = Electron(R("Code"));
			num3 = 0;
			array2 = new string[2 + array3.Length];
			readOnlySpan2 = new ReadOnlySpan<string>(array3);
			readOnlySpan2.CopyTo(new Span<string>(array2).Slice(num3, readOnlySpan2.Length));
			num3 += readOnlySpan2.Length;
			array2[num3] = R("Code", "CachedData");
			num3++;
			array2[num3] = R("Code", "CachedExtensionVSIXs");
			reference2 = new Target("vscode", "Visual Studio Code", "code", "Кэш интерфейса и расширений", array2, new string[1] { "Code" });
			num2++;
			ref Target reference3 = ref span[num2];
			array2 = Electron(R("Microsoft", "Teams"));
			num3 = 0;
			array3 = new string[1 + array2.Length];
			readOnlySpan2 = new ReadOnlySpan<string>(array2);
			readOnlySpan2.CopyTo(new Span<string>(array3).Slice(num3, readOnlySpan2.Length));
			num3 += readOnlySpan2.Length;
			array3[num3] = L("Packages", "MSTeams_8wekyb3d8bbwe", "LocalCache");
			reference3 = new Target("teams", "Microsoft Teams", "users", "Кэш интерфейса", array3, new string[2] { "Teams", "ms-teams" });
			num2++;
			span[num2] = new Target("nvidia", "Кэш шейдеров NVIDIA", "cpu", "Игры пересоберут шейдеры при первом запуске (первые минуты возможны подтормаживания)", new string[4]
			{
				L("NVIDIA", "DXCache"),
				L("NVIDIA", "GLCache"),
				LL("NVIDIA", "PerDriverVersion", "DXCache"),
				L("NVIDIA Corporation", "NV_Cache")
			}, Array.Empty<string>());
			num2++;
			span[num2] = new Target("amd", "Кэш шейдеров AMD", "cpu", "Игры пересоберут шейдеры при первом запуске", new string[4]
			{
				L("AMD", "DxCache"),
				L("AMD", "DxcCache"),
				L("AMD", "GLCache"),
				L("AMD", "VkCache")
			}, Array.Empty<string>());
			num2++;
			span[num2] = new Target("d3d", "Кэш шейдеров DirectX", "layers", "Общий кэш DirectX (D3DSCache)", new string[1] { L("D3DSCache") }, Array.Empty<string>());
			num2++;
			span[num2] = new Target("wintemp", "Временные файлы Windows", "folder-clock", "%TEMP% пользователя — файлы, занятые программами, пропускаются", new string[1] { Path.GetTempPath() }, Array.Empty<string>());
			num2++;
			span[num2] = new Target("crash", "Отчёты об ошибках", "bug", "Дампы сбоев и отчёты Windows (WER)", new string[3]
			{
				L("CrashDumps"),
				L("Microsoft", "Windows", "WER", "ReportArchive"),
				L("Microsoft", "Windows", "WER", "ReportQueue")
			}, Array.Empty<string>());
			return list;
		}
		return LinuxAutostart.CacheTargets();
	}

	private static string? SteamDir()
	{
		try
		{
			using RegistryKey k = Registry.CurrentUser.OpenSubKey("Software\\Valve\\Steam");
			return (k?.GetValue("SteamPath") as string)?.Replace('/', '\\');
		}
		catch
		{
			return null;
		}
	}

	private static bool Usable(string d)
	{
		if (d.Length > 3 && Path.IsPathFullyQualified(d) && Directory.Exists(d))
		{
			return !string.Equals(d.TrimEnd('\\'), Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	private static IEnumerable<FileInfo> Files(string dir)
	{
		if (string.IsNullOrEmpty(dir) || dir.Length < 4 || !Directory.Exists(dir))
		{
			return Array.Empty<FileInfo>();
		}
		try
		{
			return new DirectoryInfo(dir).EnumerateFiles("*", new EnumerationOptions
			{
				RecurseSubdirectories = true,
				IgnoreInaccessible = true,
				AttributesToSkip = FileAttributes.ReparsePoint
			});
		}
		catch
		{
			return Array.Empty<FileInfo>();
		}
	}

	public static object Scan()
	{
		HashSet<string> running = Process.GetProcesses().Select((Process p) =>
		{
			try
			{
				return p.ProcessName;
			}
			catch
			{
				return "";
			}
		}).ToHashSet(StringComparer.OrdinalIgnoreCase);
		return (from x in Targets().AsParallel().Select((Target t) =>
			{
				List<string> list = t.Dirs.Where(Usable).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
				long num = 0L;
				long num2 = 0L;
				foreach (FileInfo current in list.SelectMany(Files))
				{
					try
					{
						num += current.Length;
						num2++;
					}
					catch
					{
					}
				}
				return new
				{
					Id = t.Id,
					App = t.App,
					Icon = t.Icon,
					Note = t.Note,
					Admin = t.Admin,
					size = num,
					count = num2,
					found = (list.Count > 0),
					running = t.Processes.Any(running.Contains),
					dirs = list
				};
			})
			where x.found
			orderby x.size descending
			select x).ToList();
	}

	public static object Clean(List<string> ids)
	{
		long freed = 0L;
		int deleted = 0;
		int skipped = 0;
		foreach (Target t in from target in Targets()
			where ids.Contains(target.Id) && !target.Admin
			select target)
		{
			foreach (string dir in t.Dirs.Where(Usable).Distinct(StringComparer.OrdinalIgnoreCase))
			{
				foreach (FileInfo f in Files(dir).ToList())
				{
					try
					{
						long len = f.Length;
						f.Delete();
						freed += len;
						deleted++;
					}
					catch
					{
						skipped++;
					}
				}
				try
				{
					foreach (string d in from x in Directory.EnumerateDirectories(dir, "*", SearchOption.AllDirectories)
						orderby x.Length descending
						select x)
					{
						try
						{
							if (!Directory.EnumerateFileSystemEntries(d).Any())
							{
								Directory.Delete(d);
							}
						}
						catch
						{
						}
					}
				}
				catch
				{
				}
			}
		}
		Log.Info($"Очистка кэша приложений: освобождено {freed / 1048576} МБ, файлов {deleted}, пропущено {skipped}");
		return new { freed, deleted, skipped };
	}
}
