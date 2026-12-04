using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Win32;
using OmniDesk.Core;

namespace OmniDesk.Services.Maintenance;

public sealed class RegistryTools(AppPaths paths)
{
	public sealed record Issue(string Id, string Category, string Title, string Key, string? Value, string Target, bool Machine);

	private readonly Dictionary<string, Issue> _last = new Dictionary<string, Issue>();

	private static readonly object Categories = new
	{
		uninstall = "Остатки удалённых программ в «Установленных»",
		startup = "Автозагрузка без программ",
		apppaths = "Команды запуска (App Paths)",
		openwith = "«Открыть с помощью»",
		shareddlls = "Общие библиотеки (SharedDLLs)",
		muicache = "История запуска (MuiCache)"
	};

	private string BackupDir => paths.Sub("registry-backups");

	private static bool Missing(string? raw)
	{
		string p = StartupManager.ExePath(raw);
		if (string.IsNullOrWhiteSpace(p))
		{
			return false;
		}
		p = Environment.ExpandEnvironmentVariables(p.Trim('"'));
		if (!Path.IsPathFullyQualified(p))
		{
			return false;
		}
		if (p.StartsWith("\\\\"))
		{
			return false;
		}
		try
		{
			return !File.Exists(p) && !Directory.Exists(p);
		}
		catch
		{
			return false;
		}
	}

	public object Scan()
	{
		List<Issue> list = new List<Issue>();
		(RegistryHive, RegistryView, string)[] array = new (RegistryHive, RegistryView, string)[3]
		{
			(RegistryHive.LocalMachine, RegistryView.Registry64, "HKLM"),
			(RegistryHive.LocalMachine, RegistryView.Registry32, "HKLM32"),
			(RegistryHive.CurrentUser, RegistryView.Registry64, "HKCU")
		};
		for (int i = 0; i < array.Length; i++)
		{
			var (hive, view, prefix) = array[i];
			using RegistryKey b = RegistryKey.OpenBaseKey(hive, view);
			using RegistryKey root = b.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall");
			string[] array2 = root?.GetSubKeyNames() ?? Array.Empty<string>();
			foreach (string sub in array2)
			{
				using RegistryKey k = root.OpenSubKey(sub);
				string name = k?.GetValue("DisplayName") as string;
				string un = k?.GetValue("UninstallString") as string;
				if (!string.IsNullOrEmpty(name) && !string.IsNullOrEmpty(un) && !un.Contains("msiexec", StringComparison.OrdinalIgnoreCase))
				{
					string loc = (k.GetValue("InstallLocation") as string)?.Trim().Trim('"');
					if (Missing(un) && (string.IsNullOrEmpty(loc) || !Directory.Exists(loc)))
					{
						string keyPath = ((prefix == "HKLM32") ? ("HKLM\\Software\\WOW6432Node\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\" + sub) : (prefix + "\\Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\" + sub));
						Add("uninstall", "«" + name + "» в списке программ, но её файлов нет", keyPath, null, StartupManager.ExePath(un) ?? un);
					}
				}
			}
		}
		(RegistryKey, string, string)[] array3 = new (RegistryKey, string, string)[3]
		{
			(Registry.CurrentUser, "Software\\Microsoft\\Windows\\CurrentVersion\\Run", "HKCU"),
			(Registry.LocalMachine, "Software\\Microsoft\\Windows\\CurrentVersion\\Run", "HKLM"),
			(Registry.LocalMachine, "Software\\WOW6432Node\\Microsoft\\Windows\\CurrentVersion\\Run", "HKLM")
		};
		for (int l = 0; l < array3.Length; l++)
		{
			var (hive2, key, prefix2) = array3[l];
			using RegistryKey k2 = hive2.OpenSubKey(key);
			string[] array4 = k2?.GetValueNames() ?? Array.Empty<string>();
			foreach (string v in array4)
			{
				if (k2.GetValue(v) is string cmd && Missing(cmd))
				{
					Add("startup", "Автозагрузка «" + v + "»: программа удалена", prefix2 + "\\" + key, v, StartupManager.ExePath(cmd) ?? cmd);
				}
			}
		}
		(RegistryKey, string)[] array5 = new (RegistryKey, string)[2]
		{
			(Registry.CurrentUser, "HKCU"),
			(Registry.LocalMachine, "HKLM")
		};
		for (int n = 0; n < array5.Length; n++)
		{
			var (hive3, prefix3) = array5[n];
			using RegistryKey k3 = hive3.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\App Paths");
			string[] array6 = k3?.GetSubKeyNames() ?? Array.Empty<string>();
			foreach (string sub2 in array6)
			{
				using RegistryKey s = k3.OpenSubKey(sub2);
				if (s?.GetValue(null) is string p && Missing(p))
				{
					Add("apppaths", "Команда «" + sub2 + "» ведёт к удалённой программе", $"{prefix3}\\{"Software\\Microsoft\\Windows\\CurrentVersion\\App Paths"}\\{sub2}", null, p);
				}
			}
		}
		using (RegistryKey k4 = Registry.CurrentUser.OpenSubKey("Software\\Classes\\Applications"))
		{
			string[] array7 = k4?.GetSubKeyNames() ?? Array.Empty<string>();
			foreach (string sub3 in array7)
			{
				using RegistryKey c = k4.OpenSubKey(sub3 + "\\shell\\open\\command");
				if (c?.GetValue(null) is string cmd2 && Missing(cmd2))
				{
					Add("openwith", "«Открыть с помощью " + sub3 + "»: программы нет", "HKCU\\Software\\Classes\\Applications\\" + sub3, null, StartupManager.ExePath(cmd2) ?? cmd2);
				}
			}
		}
		using (RegistryKey k5 = Registry.LocalMachine.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\SharedDLLs"))
		{
			string[] array8 = k5?.GetValueNames() ?? Array.Empty<string>();
			foreach (string v2 in array8)
			{
				if (Path.IsPathFullyQualified(v2) && !v2.StartsWith("\\\\") && !File.Exists(v2))
				{
					Add("shareddlls", "Общая библиотека " + Path.GetFileName(v2) + " удалена", "HKLM\\Software\\Microsoft\\Windows\\CurrentVersion\\SharedDLLs", v2, v2);
				}
			}
		}
		using (RegistryKey k6 = Registry.CurrentUser.OpenSubKey("Software\\Classes\\Local Settings\\Software\\Microsoft\\Windows\\Shell\\MuiCache"))
		{
			string[] array9 = k6?.GetValueNames() ?? Array.Empty<string>();
			foreach (string v3 in array9)
			{
				string p2 = Regex.Replace(v3, "\\.(FriendlyAppName|ApplicationCompany)$", "");
				if (p2.Length > 3 && Path.IsPathFullyQualified(p2) && !p2.StartsWith("\\\\") && !File.Exists(p2))
				{
					Add("muicache", "Запись о запуске " + Path.GetFileName(p2) + " (файла нет)", "HKCU\\Software\\Classes\\Local Settings\\Software\\Microsoft\\Windows\\Shell\\MuiCache", v3, p2);
				}
			}
		}
		lock (_last)
		{
			_last.Clear();
			foreach (Issue i2 in list)
			{
				_last[i2.Id] = i2;
			}
		}
		return new
		{
			items = list,
			categories = Categories
		};
		void Add(string cat, string title, string text, string? value, string target)
		{
			bool machine = text.StartsWith("HKLM");
			list.Add(new Issue(Guid.NewGuid().ToString("N").Substring(0, 12), cat, title, text, value, target, machine));
		}
	}

	private static (RegistryKey Hive, string Sub) Split(string key)
	{
		string text;
		if (!key.StartsWith("HKLM\\"))
		{
			RegistryKey currentUser = Registry.CurrentUser;
			text = key;
			return (Hive: currentUser, Sub: text.Substring(5, text.Length - 5));
		}
		RegistryKey localMachine = Registry.LocalMachine;
		text = key;
		return (Hive: localMachine, Sub: text.Substring(5, text.Length - 5));
	}

	public async Task<object> Fix(List<string> ids)
	{
		List<Issue> chosen;
		lock (_last)
		{
			chosen = ids.Select((string id) => _last.GetValueOrDefault(id)).OfType<Issue>().ToList();
		}
		if (chosen.Count == 0)
		{
			throw new ApiException("Список устарел — проверьте реестр ещё раз");
		}
		string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
		int fixedCount = 0;
		List<object> elevated = new List<object>();
		foreach (var item in chosen.Select((Issue x, int item) => (x: x, i: item)))
		{
			Issue it = item.x;
			int i = item.i;
			string backup = Path.Combine(BackupDir, $"{stamp}-{i:000}-{it.Category}.reg");
			if (it.Machine)
			{
				elevated.Add(new
				{
					kind = ((it.Value == null) ? "reg" : "regvalue"),
					path = it.Key,
					value = it.Value,
					backup = backup
				});
			}
			else
			{
				if (Shell.Run("reg.exe", $"export \"{it.Key}\" \"{backup}\" /y", 30000).Exit != 0)
				{
					continue;
				}
				var (hive, sub) = Split(it.Key);
				if (it.Value == null)
				{
					using RegistryKey parent = hive.OpenSubKey(Path.GetDirectoryName(sub), writable: true);
					parent?.DeleteSubKeyTree(Path.GetFileName(sub), throwOnMissingSubKey: false);
				}
				else
				{
					using RegistryKey k = hive.OpenSubKey(sub, writable: true);
					k?.DeleteValue(it.Value, throwOnMissingValue: false);
				}
				fixedCount++;
			}
		}
		if (elevated.Count > 0)
		{
			JsonNode r = await Elevated.Run("reg", new
			{
				items = elevated
			});
			fixedCount += ((int?)r?["keys"]).GetValueOrDefault() + ((int?)r?["values"]).GetValueOrDefault();
		}
		return new
		{
			ok = true,
			fixedCount = fixedCount,
			backups = BackupDir
		};
	}

	public object Backups()
	{
		return (from f in Directory.EnumerateFiles(BackupDir, "*.reg")
			select new FileInfo(f) into f
			orderby f.LastWriteTimeUtc descending
			group f by (f.Name.Length <= 15) ? f.Name : f.Name.Substring(0, 15) into g
			select new
			{
				session = g.Key,
				when = g.Max((FileInfo f) => f.LastWriteTimeUtc),
				files = g.Select((FileInfo f) => f.FullName).ToList(),
				count = g.Count()
			}).ToList();
	}

	public async Task<object> Restore(string session)
	{
		List<string> files = Directory.EnumerateFiles(BackupDir, session + "*.reg").ToList();
		if (files.Count == 0)
		{
			throw new ApiException("Резервная копия не найдена", 404);
		}
		List<string> machine = new List<string>();
		foreach (string f in files)
		{
			string head = File.ReadAllText(f);
			if (head.Contains("[HKEY_LOCAL_MACHINE", StringComparison.OrdinalIgnoreCase))
			{
				machine.Add(f);
			}
			else
			{
				Shell.Run("reg.exe", "import \"" + f + "\"", 30000);
			}
		}
		if (machine.Count > 0)
		{
			await Elevated.Run("reg", new
			{
				items = machine.Select((string path) => new
				{
					kind = "import",
					path = path
				}).ToList()
			});
		}
		return new
		{
			ok = true,
			restored = files.Count
		};
	}

	public static void ElevatedReg(JsonObject a, ElevatedOut o)
	{
		int keys = 0;
		int values = 0;
		int dirs = 0;
		foreach (JsonNode n in (a["items"] as JsonArray) ?? new JsonArray())
		{
			string kind = (string?)n?["kind"];
			string path = ((string?)n?["path"]) ?? "";
			string backup = (string?)n?["backup"];
			try
			{
				switch (kind)
				{
				case "dir":
				{
					if (path.Length < 4 || !Path.IsPathFullyQualified(path))
					{
						throw new Exception("Неверный путь");
					}
					string full = Path.GetFullPath(path).TrimEnd('\\');
					string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
					if (full.Length <= 3 || full.StartsWith(win, StringComparison.OrdinalIgnoreCase))
					{
						throw new Exception("Системную папку удалять нельзя");
					}
					string[] roots = new string[4]
					{
						Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
						Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
						Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
						Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
					};
					if (!roots.Any((string r) => r.Length > 3 && full.StartsWith(r.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase) && full.Length > r.TrimEnd('\\').Length + 1))
					{
						throw new Exception("Удалять можно только папки программ");
					}
					if (Directory.Exists(full))
					{
						Trash.Send(new _003C_003Ez__ReadOnlySingleElementList<string>(full));
						if (Directory.Exists(full))
						{
							Directory.Delete(full, recursive: true);
						}
						dirs++;
					}
					break;
				}
				case "reg":
				case "regvalue":
					if (!path.StartsWith("HKLM\\") && !path.StartsWith("HKCU\\"))
					{
						throw new Exception("Неверная ветка");
					}
					if (backup != null && Shell.Run("reg.exe", $"export \"{path}\" \"{backup}\" /y", 30000).Exit != 0)
					{
						throw new Exception("Не удалось сделать резервную копию");
					}
					var (hive, sub) = Split(path);
					if (kind == "reg")
					{
						if (sub.Count((char c) => c == '\\') < 2)
						{
							throw new Exception("Слишком общая ветка");
						}
						using RegistryKey parent = hive.OpenSubKey(Path.GetDirectoryName(sub), writable: true);
						parent?.DeleteSubKeyTree(Path.GetFileName(sub), throwOnMissingSubKey: false);
						keys++;
					}
					else
					{
						using RegistryKey k = hive.OpenSubKey(sub, writable: true);
						k?.DeleteValue(((string?)n?["value"]) ?? "", throwOnMissingValue: false);
						values++;
					}
					break;
				case "import":
					if (!path.EndsWith(".reg", StringComparison.OrdinalIgnoreCase) || !File.Exists(path))
					{
						throw new Exception("Файл .reg не найден");
					}
					Shell.Run("reg.exe", "import \"" + path + "\"", 60000);
					keys++;
					break;
				}
			}
			catch (Exception ex)
			{
				o.Text(path + ": " + ex.Message);
			}
		}
		o.Result(new { keys, values, dirs });
	}
}
