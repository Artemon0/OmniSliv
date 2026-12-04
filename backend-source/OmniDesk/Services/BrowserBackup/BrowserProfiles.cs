using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Enumeration;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Win32;

namespace OmniDesk.Services.BrowserBackup;

public static class BrowserProfiles
{
	public static readonly CategoryDef[] Categories = new CategoryDef[8]
	{
		new CategoryDef("bookmarks", "Закладки", "Закладки и экспресс-панель", new string[7] { "Bookmarks", "Bookmarks.bak", "BookmarksExtras", "BookmarkMergedSurfaceOrdering", "EncryptedBookmarks", "EncryptedBookmarks2", "EncryptedBookmarks2.bak" }, new string[3] { "places.sqlite", "favicons.sqlite", "bookmarkbackups/" }),
		new CategoryDef("sessions", "Открытые вкладки и сессии", "Окна и вкладки текущей и прошлой сессии", new string[7] { "Sessions/", "Sessions_Encrypted/", "Current Session", "Current Tabs", "Last Session", "Last Tabs", "Session Storage/" }, new string[2] { "sessionstore.jsonlz4", "sessionstore-backups/" }),
		new CategoryDef("history", "История", "Посещённые сайты, частые сайты, значки", new string[6] { "History", "Favicons", "Top Sites", "Shortcuts", "Visited Links", "Network Action Predictor" }, new string[2] { "places.sqlite", "favicons.sqlite" }),
		new CategoryDef("extensions", "Расширения и их данные", "Установленные расширения, их настройки и хранилища", new string[9] { "Extensions/", "Local Extension Settings/", "Sync Extension Settings/", "Managed Extension Settings/", "Extension State/", "Extension Rules/", "Extension Scripts/", "DNR Extension Rules/", "Extension Cookies" }, new string[7] { "extensions/", "extensions.json", "extension-preferences.json", "extension-settings.json", "addonStartup.json.lz4", "browser-extension-data/", "storage/default/moz-extension*/" }),
		new CategoryDef("settings", "Настройки", "Параметры браузера, разрешения сайтов, словарь", new string[5] { "Preferences", "Secure Preferences", "Preferences.backup", "Secure Preferences.backup", "Custom Dictionary.txt" }, new string[8] { "prefs.js", "user.js", "handlers.json", "containers.json", "xulstore.json", "permissions.sqlite", "content-prefs.sqlite", "chrome/" }),
		new CategoryDef("autofill", "Автозаполнение и поиск", "Адреса, данные форм, поисковые системы", new string[2] { "Web Data", "Account Web Data" }, new string[3] { "formhistory.sqlite", "autofill-profiles.json", "search.json.mozlz4" }),
		new CategoryDef("passwords", "Сохранённые пароли", "Зашифрованные файлы браузера — как есть, OmniDesk их не расшифровывает", new string[4] { "Login Data", "Login Data For Account", "Ya Passman Data", "Ya Credit Cards" }, new string[5] { "logins.json", "logins-backup.json", "key4.db", "cert9.db", "pkcs11.txt" }, Secret: true),
		new CategoryDef("cookies", "Cookies и данные сайтов", "Входы на сайты: cookies, localStorage, IndexedDB (зашифрованы браузером)", new string[4] { "Network/Cookies", "Cookies", "Local Storage/", "IndexedDB/" }, new string[3] { "cookies.sqlite", "webappsstore.sqlite", "storage/default/*/!moz-extension*" }, Secret: true)
	};

	public static readonly Dictionary<string, CategoryDef> ById = Categories.ToDictionary((CategoryDef c) => c.Id);

	private static readonly Dictionary<string, string> Ids = new Dictionary<string, string>
	{
		["Google Chrome"] = "chrome",
		["Microsoft Edge"] = "edge",
		["Яндекс Браузер"] = "yandex",
		["Brave"] = "brave",
		["Vivaldi"] = "vivaldi",
		["Chromium"] = "chromium",
		["Atom"] = "atom",
		["Opera"] = "opera",
		["Opera GX"] = "operagx"
	};

	private static readonly string? TestHome;

	private static readonly Dictionary<string, string[]> ExeNames;

	private static readonly HashSet<string> SkipNames;

	private static string Local
	{
		get
		{
			if (TestHome == null)
			{
				return Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
			}
			return Path.Combine(TestHome, "Local");
		}
	}

	private static string Roaming
	{
		get
		{
			if (TestHome == null)
			{
				return Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
			}
			return Path.Combine(TestHome, "Roaming");
		}
	}

	public static string FirefoxRoot => Path.Combine(Roaming, "Mozilla\\Firefox");

	private static List<(string Name, string Root)> ChromiumRoots()
	{
		List<(string, string)> roots = AccountScanService.ChromiumRoots();
		if (TestHome == null)
		{
			return roots;
		}
		string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
		string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
		return roots.Select(((string Name, string Root) r) =>
		{
			var (item, _) = r;
			string item3;
			if (!r.Root.StartsWith(local, StringComparison.OrdinalIgnoreCase))
			{
				string roaming2 = Roaming;
				string item2 = r.Root;
				int length = roaming.Length;
				item3 = roaming2 + item2.Substring(length, item2.Length - length);
			}
			else
			{
				string local2 = Local;
				string item2 = r.Root;
				int length = local.Length;
				item3 = local2 + item2.Substring(length, item2.Length - length);
			}
			return (Name: item, item3);
		}).ToList();
	}

	public static string? RootOf(string browserId)
	{
		return (from x in ChromiumRoots()
			where (Ids.GetValueOrDefault(x.Name) ?? x.Name.ToLowerInvariant().Replace(' ', '-')) == browserId
			select x.Root).FirstOrDefault(Directory.Exists);
	}

	public static List<BrowserProfile> Discover()
	{
		List<BrowserProfile> list = new List<BrowserProfile>();
		foreach (var (name, root) in ChromiumRoots())
		{
			if (!Directory.Exists(root))
			{
				continue;
			}
			string id = Ids.GetValueOrDefault(name) ?? name.ToLowerInvariant().Replace(' ', '-');
			Dictionary<string, string> names = AccountScanService.ProfileNames(root);
			bool running = ChromiumRunning(root);
			string exe = FindExe(id, root);
			if (IsChromiumProfile(root))
			{
				list.Add(new BrowserProfile
				{
					Key = id + ":",
					BrowserId = id,
					Browser = name,
					Root = root,
					Dir = root,
					Name = (names.GetValueOrDefault("Default") ?? "Основной"),
					Running = running,
					Exe = exe
				});
			}
			foreach (string dir in Directory.EnumerateDirectories(root))
			{
				string dn = Path.GetFileName(dir);
				if ((!(dn != "Default") || dn.StartsWith("Profile ")) && IsChromiumProfile(dir))
				{
					list.Add(new BrowserProfile
					{
						Key = id + ":" + dn,
						BrowserId = id,
						Browser = name,
						Root = root,
						Dir = dir,
						ProfileDir = dn,
						Name = (names.GetValueOrDefault(dn) ?? dn),
						Running = running,
						Exe = exe
					});
				}
			}
		}
		string ffExe = FindExe("firefox", null);
		foreach (var (pname, dir2) in FirefoxProfiles())
		{
			if (File.Exists(Path.Combine(dir2, "prefs.js")) || File.Exists(Path.Combine(dir2, "places.sqlite")))
			{
				string dn2 = Path.GetFileName(dir2);
				list.Add(new BrowserProfile
				{
					Key = "firefox:" + dn2,
					BrowserId = "firefox",
					Browser = "Firefox",
					Family = "firefox",
					Root = Path.GetDirectoryName(dir2),
					Dir = dir2,
					ProfileDir = dn2,
					Name = pname,
					Running = FirefoxRunning(dir2),
					Exe = ffExe
				});
			}
		}
		return list;
	}

	private static bool IsChromiumProfile(string dir)
	{
		if (File.Exists(Path.Combine(dir, "Preferences")))
		{
			if (!File.Exists(Path.Combine(dir, "History")) && !File.Exists(Path.Combine(dir, "Bookmarks")))
			{
				return File.Exists(Path.Combine(dir, "Login Data"));
			}
			return true;
		}
		return false;
	}

	public static List<(string Name, string Dir)> FirefoxProfiles()
	{
		List<(string, string)> r = new List<(string, string)>();
		string root = FirefoxRoot;
		string ini = Path.Combine(root, "profiles.ini");
		string name;
		string path;
		bool rel;
		if (File.Exists(ini))
		{
			name = null;
			path = null;
			rel = true;
			string[] array = File.ReadAllLines(ini);
			foreach (string raw in array)
			{
				string line = raw.Trim();
				if (line.StartsWith('['))
				{
					Flush();
					if (!line.StartsWith("[Profile", StringComparison.OrdinalIgnoreCase))
					{
						path = null;
					}
					continue;
				}
				int eq = line.IndexOf('=');
				if (eq >= 0)
				{
					string k = line.Substring(0, eq);
					string text = line;
					int num = eq + 1;
					string v = text.Substring(num, text.Length - num);
					switch (k)
					{
					case "Name":
						name = v;
						break;
					case "Path":
						path = v;
						break;
					case "IsRelative":
						rel = v != "0";
						break;
					}
				}
			}
			Flush();
		}
		string pdir = Path.Combine(root, "Profiles");
		if (Directory.Exists(pdir))
		{
			foreach (string d in Directory.EnumerateDirectories(pdir))
			{
				if (!r.Any(((string, string) x) => string.Equals(x.Item2, d, StringComparison.OrdinalIgnoreCase)))
				{
					r.Add((Path.GetFileName(d).Split('.', 2).Last(), d));
				}
			}
		}
		return r;
		void Flush()
		{
			if (path != null)
			{
				string full = (rel ? Path.GetFullPath(Path.Combine(root, path.Replace('/', '\\'))) : path);
				if (Directory.Exists(full))
				{
					r.Add((name ?? Path.GetFileName(full), full));
				}
			}
			name = null;
			path = null;
			rel = true;
		}
	}

	public static bool ChromiumRunning(string root)
	{
		string lf = Path.Combine(root, "lockfile");
		if (!File.Exists(lf))
		{
			return false;
		}
		try
		{
			using (new FileStream(lf, FileMode.Open, FileAccess.Read, FileShare.None))
			{
				return false;
			}
		}
		catch (IOException)
		{
			return true;
		}
		catch (UnauthorizedAccessException)
		{
			return true;
		}
	}

	public static bool FirefoxRunning(string dir)
	{
		string lf = Path.Combine(dir, "parent.lock");
		if (!File.Exists(lf))
		{
			return false;
		}
		try
		{
			using (new FileStream(lf, FileMode.Open, FileAccess.Read, FileShare.None))
			{
				return false;
			}
		}
		catch (IOException)
		{
			return true;
		}
		catch (UnauthorizedAccessException)
		{
			return true;
		}
	}

	public static bool IsRunning(BrowserProfile p)
	{
		if (!(p.Family == "firefox"))
		{
			return ChromiumRunning(p.Root);
		}
		return FirefoxRunning(p.Dir);
	}

	public static string? FindExe(string id, string? root)
	{
		try
		{
			if (root != null && File.Exists(Path.Combine(root, "Last Browser")))
			{
				string p = Encoding.Unicode.GetString(File.ReadAllBytes(Path.Combine(root, "Last Browser"))).Trim(new char[4] { '\0', ' ', '\r', '\n' });
				if (File.Exists(p))
				{
					return p;
				}
			}
		}
		catch
		{
		}
		string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
		string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
		string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
		string[] array = id switch
		{
			"chrome" => new string[2]
			{
				Path.Combine(pf, "Google\\Chrome\\Application\\chrome.exe"),
				Path.Combine(local, "Google\\Chrome\\Application\\chrome.exe")
			}, 
			"edge" => new string[2]
			{
				Path.Combine(pf86, "Microsoft\\Edge\\Application\\msedge.exe"),
				Path.Combine(pf, "Microsoft\\Edge\\Application\\msedge.exe")
			}, 
			"yandex" => new string[1] { Path.Combine(local, "Yandex\\YandexBrowser\\Application\\browser.exe") }, 
			"brave" => new string[2]
			{
				Path.Combine(pf, "BraveSoftware\\Brave-Browser\\Application\\brave.exe"),
				Path.Combine(local, "BraveSoftware\\Brave-Browser\\Application\\brave.exe")
			}, 
			"vivaldi" => new string[2]
			{
				Path.Combine(local, "Vivaldi\\Application\\vivaldi.exe"),
				Path.Combine(pf, "Vivaldi\\Application\\vivaldi.exe")
			}, 
			"opera" => new string[2]
			{
				Path.Combine(local, "Programs\\Opera\\opera.exe"),
				Path.Combine(local, "Programs\\Opera\\launcher.exe")
			}, 
			"operagx" => new string[2]
			{
				Path.Combine(local, "Programs\\Opera GX\\opera.exe"),
				Path.Combine(local, "Programs\\Opera GX\\launcher.exe")
			}, 
			"firefox" => new string[2]
			{
				Path.Combine(pf, "Mozilla Firefox\\firefox.exe"),
				Path.Combine(pf86, "Mozilla Firefox\\firefox.exe")
			}, 
			"chromium" => new string[1] { Path.Combine(local, "Chromium\\Application\\chrome.exe") }, 
			_ => Array.Empty<string>(), 
		};
		foreach (string k in array)
		{
			if (File.Exists(k))
			{
				return k;
			}
		}
		if ((id == "opera" || id == "operagx") ? true : false)
		{
			return null;
		}
		string[] array2 = ExeNames.GetValueOrDefault(id) ?? Array.Empty<string>();
		foreach (string exe in array2)
		{
			RegistryKey[] array3 = new RegistryKey[2]
			{
				Registry.CurrentUser,
				Registry.LocalMachine
			};
			foreach (RegistryKey hive in array3)
			{
				try
				{
					using RegistryKey k2 = hive.OpenSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\App Paths\\" + exe);
					if (k2?.GetValue(null) is string p2 && File.Exists(p2.Trim('"')))
					{
						return p2.Trim('"');
					}
				}
				catch
				{
				}
			}
		}
		return null;
	}

	public static string[] Patterns(string family, string cat)
	{
		if (!ById.TryGetValue(cat, out CategoryDef c))
		{
			return Array.Empty<string>();
		}
		if (!(family == "firefox"))
		{
			return c.Chromium;
		}
		return c.Firefox;
	}

	private static bool Skip(string rel)
	{
		string name = Path.GetFileName(rel);
		if (SkipNames.Contains(name) || name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}
		if (rel.Contains("/cache/", StringComparison.OrdinalIgnoreCase))
		{
			return rel.StartsWith("storage/", StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	public static IEnumerable<string> Files(string dir, string family, string cat)
	{
		string[] array = Patterns(family, cat);
		foreach (string pat in array)
		{
			if (pat.Contains('*'))
			{
				object obj;
				string text;
				int num;
				if (!pat.Contains('!'))
				{
					obj = null;
				}
				else
				{
					text = pat;
					num = pat.IndexOf('!') + 1;
					obj = text.Substring(num, text.Length - num);
				}
				string excl = (string)obj;
				string p = (pat.Contains('!') ? pat.Substring(0, pat.IndexOf('!')) : pat);
				int slash = p.TrimEnd('/').LastIndexOf('/');
				string parent = p.Substring(0, slash);
				text = p;
				num = slash + 1;
				string mask = text.Substring(num, text.Length - num).TrimEnd('/');
				string pdir = Path.Combine(dir, parent.Replace('/', '\\'));
				if (!Directory.Exists(pdir))
				{
					continue;
				}
				foreach (string d in SafeDirs(pdir))
				{
					string n = Path.GetFileName(d);
					if (!FileSystemName.MatchesSimpleExpression(mask, n) || (excl != null && FileSystemName.MatchesSimpleExpression(excl, n)))
					{
						continue;
					}
					foreach (string item in DirFiles(dir, d))
					{
						yield return item;
					}
				}
				continue;
			}
			if (pat.EndsWith('/'))
			{
				string d2 = Path.Combine(dir, pat.TrimEnd('/').Replace('/', '\\'));
				if (!Directory.Exists(d2))
				{
					continue;
				}
				foreach (string item2 in DirFiles(dir, d2))
				{
					yield return item2;
				}
				continue;
			}
			string[] array2 = new string[3] { "", "-journal", "-wal" };
			foreach (string suffix in array2)
			{
				string rel = pat + suffix;
				if (File.Exists(Path.Combine(dir, rel.Replace('/', '\\'))))
				{
					yield return rel;
				}
			}
		}
	}

	private static IEnumerable<string> SafeDirs(string d)
	{
		try
		{
			return Directory.GetDirectories(d);
		}
		catch
		{
			return Array.Empty<string>();
		}
	}

	private static IEnumerable<string> DirFiles(string baseDir, string d)
	{
		EnumerationOptions opts = new EnumerationOptions
		{
			RecurseSubdirectories = true,
			IgnoreInaccessible = true,
			AttributesToSkip = FileAttributes.ReparsePoint
		};
		IEnumerable<string> files;
		try
		{
			files = Directory.EnumerateFiles(d, "*", opts).ToList();
		}
		catch
		{
			yield break;
		}
		foreach (string f in files)
		{
			string rel = Path.GetRelativePath(baseDir, f).Replace('\\', '/');
			if (!Skip(rel))
			{
				yield return rel;
			}
		}
	}

	public static Dictionary<string, List<string>> Collect(BrowserProfile p, IEnumerable<string> cats)
	{
		Dictionary<string, List<string>> map = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
		foreach (string c in cats)
		{
			foreach (string f in Files(p.Dir, p.Family, c))
			{
				if (!map.TryGetValue(f, out var l))
				{
					l = (map[f] = new List<string>());
				}
				if (!l.Contains(c))
				{
					l.Add(c);
				}
			}
		}
		return map;
	}

	public static Dictionary<string, long> Sizes(BrowserProfile p)
	{
		Dictionary<string, long> r = new Dictionary<string, long>();
		CategoryDef[] categories = Categories;
		foreach (CategoryDef c in categories)
		{
			long sum = 0L;
			foreach (string f in Files(p.Dir, p.Family, c.Id))
			{
				try
				{
					sum += new FileInfo(Path.Combine(p.Dir, f.Replace('/', '\\'))).Length;
				}
				catch
				{
				}
			}
			r[c.Id] = sum;
		}
		return r;
	}

	public static FileStream OpenShared(string path)
	{
		return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 65536, FileOptions.SequentialScan);
	}

	public static string? KeyFingerprint(JsonNode? localState)
	{
		JsonNode oc = localState?["os_crypt"];
		if (oc == null)
		{
			return null;
		}
		string s = oc["encrypted_key"]?.ToString() + "|" + oc["app_bound_encrypted_key"];
		if (s == "|")
		{
			return null;
		}
		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s))).Substring(0, 16);
	}

	public static JsonNode? ReadJson(string path)
	{
		try
		{
			using FileStream fs = OpenShared(path);
			return JsonNode.Parse(fs);
		}
		catch
		{
			return null;
		}
	}

	static BrowserProfiles()
	{
		string h = Environment.GetEnvironmentVariable("OMNI_BROWSER_HOME");
		TestHome = ((h != null && h.Length > 0) ? h : null);
		ExeNames = new Dictionary<string, string[]>
		{
			["chrome"] = new string[1] { "chrome.exe" },
			["edge"] = new string[1] { "msedge.exe" },
			["yandex"] = new string[1] { "browser.exe" },
			["brave"] = new string[1] { "brave.exe" },
			["vivaldi"] = new string[1] { "vivaldi.exe" },
			["opera"] = new string[2] { "opera.exe", "launcher.exe" },
			["operagx"] = new string[2] { "opera.exe", "launcher.exe" },
			["firefox"] = new string[1] { "firefox.exe" },
			["chromium"] = new string[1] { "chrome.exe" },
			["atom"] = new string[1] { "atom.exe" }
		};
		SkipNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "LOCK", "lockfile", "parent.lock", ".parentlock", "SingletonLock", "SingletonCookie", "SingletonSocket" };
	}
}
