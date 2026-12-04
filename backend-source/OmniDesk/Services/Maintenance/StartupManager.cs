using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Security.Principal;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Win32;
using OmniDesk.Core;
using OmniDesk.Linux;
using Windows.ApplicationModel;
using Windows.Management.Deployment;

namespace OmniDesk.Services.Maintenance;

public static class StartupManager
{
	public sealed record Item(string Id, string Name, string Command, string? Path, string Location, string Scope, bool Enabled, string? Publisher, string? Description, bool Exists, long Size, string ApprovedKey, string ApprovedValue, string Kind = "run", bool Removable = true);

	public sealed class ElevationNeeded : Exception
	{
		public ElevationNeeded()
			: base("Нужны права администратора")
		{
		}
	}

	private const string RunKey = "Software\\Microsoft\\Windows\\CurrentVersion\\Run";

	private const string Run32Key = "Software\\WOW6432Node\\Microsoft\\Windows\\CurrentVersion\\Run";

	private const string Approved = "Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\StartupApproved";

	private const int TriggerBoot = 8;

	private const int TriggerLogon = 9;

	private const string ServicesKey = "SYSTEM\\CurrentControlSet\\Services";

	private const string OffMark = "OmniDeskStartupOff";

	private const string StoreKey = "Software\\Classes\\Local Settings\\Software\\Microsoft\\Windows\\CurrentVersion\\AppModel\\SystemAppData";

	private static string UserStartup => Environment.GetFolderPath(Environment.SpecialFolder.Startup);

	private static string CommonStartup => Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup);

	public static List<Item> List()
	{
		if (!OperatingSystem.IsWindows())
		{
			return LinuxAutostart.List();
		}
		List<Item> list = new List<Item>();
		FromRun(Registry.CurrentUser, "Software\\Microsoft\\Windows\\CurrentVersion\\Run", "user", "Реестр пользователя (Run)", "Run");
		FromRun(Registry.LocalMachine, "Software\\Microsoft\\Windows\\CurrentVersion\\Run", "machine", "Реестр компьютера (Run)", "Run");
		FromRun(Registry.LocalMachine, "Software\\WOW6432Node\\Microsoft\\Windows\\CurrentVersion\\Run", "machine", "Реестр компьютера (Run, 32 бит)", "Run32");
		FromFolder(UserStartup, "user", "Папка «Автозагрузка»");
		FromFolder(CommonStartup, "machine", "Общая папка «Автозагрузка»");
		try
		{
			list.AddRange(Tasks());
		}
		catch (Exception ex)
		{
			Log.Info("Автозагрузка: задания планировщика не прочитаны (" + ex.Message + ")");
		}
		try
		{
			list.AddRange(Services());
		}
		catch (Exception ex2)
		{
			Log.Info("Автозагрузка: службы не прочитаны (" + ex2.Message + ")");
		}
		try
		{
			list.AddRange(StoreApps());
		}
		catch (Exception ex3)
		{
			Log.Info("Автозагрузка: приложения Store не прочитаны (" + ex3.Message + ")");
		}
		return list.OrderBy((Item x) => !x.Enabled).ThenBy((Item x) => x.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
		void FromFolder(string dir, string scope, string location)
		{
			if (!Directory.Exists(dir))
			{
				return;
			}
			foreach (string f in Directory.EnumerateFiles(dir))
			{
				string name = Path.GetFileName(f);
				if (!name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase))
				{
					RegistryKey hive = ((scope == "user") ? Registry.CurrentUser : Registry.LocalMachine);
					list.Add(Make(scope + "|folder|" + f, Path.GetFileNameWithoutExtension(name), f, location, scope, Enabled(hive, "StartupFolder", name), "Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\StartupApproved\\StartupFolder", name));
				}
			}
		}
		void FromRun(RegistryKey hive, string key, string scope, string location, string approvedSub)
		{
			using RegistryKey k = hive.OpenSubKey(key);
			if (k != null)
			{
				string[] valueNames = k.GetValueNames();
				foreach (string name in valueNames)
				{
					if (!string.IsNullOrEmpty(name))
					{
						string cmd = k.GetValue(name)?.ToString() ?? "";
						list.Add(Make($"{scope}|{key}|{name}", name, cmd, location, scope, Enabled(hive, approvedSub, name), "Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\StartupApproved\\" + approvedSub, name));
					}
				}
			}
		}
	}

	private static dynamic TaskService()
	{
		Type t = Type.GetTypeFromCLSID(new Guid("0F87369F-A4E5-4CFC-BD3E-73E6154572DD"));
		dynamic svc = Activator.CreateInstance(t);
		svc.Connect();
		return svc;
	}

	private static List<Item> Tasks()
	{
		List<Item> res = new List<Item>();
		dynamic svc = TaskService();
		Walk((object)svc.GetFolder("\\"));
		return res;
		void Walk(dynamic folder)
		{
			string fpath = folder.Path;
			if (!fpath.StartsWith("\\Microsoft", StringComparison.OrdinalIgnoreCase))
			{
				dynamic tasks = folder.GetTasks(1);
				for (int i = 1; i <= (int)tasks.Count; i++)
				{
					try
					{
						dynamic task = tasks[i];
						dynamic def = task.Definition;
						bool atStart = false;
						dynamic trs = def.Triggers;
						for (int j = 1; j <= (int)trs.Count; j++)
						{
							int num = (int)trs[j].Type;
							if ((uint)(num - 8) <= 1u)
							{
								atStart = true;
								break;
							}
						}
						if (atStart)
						{
							string exe = null;
							string args = null;
							dynamic acts = def.Actions;
							for (int k = 1; k <= (int)acts.Count; k++)
							{
								dynamic a = acts[k];
								if ((int)a.Type == 0)
								{
									exe = (string)a.Path;
									args = (string)a.Arguments;
									break;
								}
							}
							if (!string.IsNullOrWhiteSpace(exe))
							{
								exe = exe.Trim().Trim('"');
								string cmd = (string.IsNullOrWhiteSpace(args) ? ("\"" + exe + "\"") : ("\"" + exe + "\" " + args));
								string path = task.Path;
								string name = task.Name;
								Item it = Make("task|" + path, name, cmd, "Планировщик заданий", "user", (bool)task.Enabled, "", "");
								res.Add(it with
								{
									Kind = "task",
									Removable = false
								});
							}
						}
					}
					catch
					{
					}
				}
				dynamic subs = folder.GetFolders(0);
				for (int l = 1; l <= (int)subs.Count; l++)
				{
					Walk((object)subs[l]);
				}
			}
		}
	}

	private static void SetTask(string path, bool on)
	{
		dynamic svc = TaskService();
		int i = path.LastIndexOf('\\');
		dynamic folder = svc.GetFolder((i <= 0) ? "\\" : path.Substring(0, i));
		int num = i + 1;
		dynamic task = folder.GetTask(path.Substring(num, path.Length - num));
		task.Enabled = on;
	}

	private static List<Item> Services()
	{
		List<Item> res = new List<Item>();
		using RegistryKey root = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Services");
		if (root == null)
		{
			return res;
		}
		string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
		string[] subKeyNames = root.GetSubKeyNames();
		foreach (string n in subKeyNames)
		{
			try
			{
				using RegistryKey k = root.OpenSubKey(n);
				if (!(k?.GetValue("Type") is int type) || (type & 0x30) == 0 || !(k.GetValue("Start") is int start))
				{
					continue;
				}
				bool off = start == 3 && k.GetValue("OmniDeskStartupOff") is int m && m == 1;
				if (start != 2 && !off)
				{
					continue;
				}
				string image = k.GetValue("ImagePath")?.ToString();
				string exe = ExePath(image);
				if (exe == null || exe.Contains("svchost", StringComparison.OrdinalIgnoreCase))
				{
					continue;
				}
				Item it = Make("svc|" + n, n, image, "Служба Windows", "machine", !off, "", "");
				string? publisher = it.Publisher;
				if ((publisher == null || !publisher.Contains("Microsoft", StringComparison.OrdinalIgnoreCase)) && (!exe.StartsWith(win, StringComparison.OrdinalIgnoreCase) || !SystemOwned(exe)))
				{
					if (it.Publisher != null || !it.Exists)
					{
						goto IL_01c8;
					}
					string signer = Signer(exe);
					if (signer == null)
					{
						goto IL_01c8;
					}
					if (!signer.Contains("Microsoft", StringComparison.OrdinalIgnoreCase))
					{
						it = it with
						{
							Publisher = signer
						};
						goto IL_01c8;
					}
				}
				goto end_IL_0049;
				IL_01c8:
				string display = k.GetValue("DisplayName")?.ToString();
				if (!string.IsNullOrWhiteSpace(display) && !display.StartsWith('@'))
				{
					it = it with
					{
						Name = display
					};
				}
				res.Add(it with
				{
					Kind = "service",
					Removable = false
				});
				end_IL_0049:;
			}
			catch
			{
			}
		}
		return res;
	}

	private static bool SystemOwned(string file)
	{
		try
		{
			return new FileInfo(file).GetAccessControl().GetOwner(typeof(SecurityIdentifier))?.Value.StartsWith("S-1-5-80-956008885-", StringComparison.Ordinal) ?? false;
		}
		catch
		{
			return true;
		}
	}

	private static string? Signer(string file)
	{
		try
		{
			X509Certificate c = X509Certificate.CreateFromSignedFile(file);
			Match m = Regex.Match(c.Subject, "(?:^|,\\s*)CN=(\"[^\"]+\"|[^,]+)");
			return m.Success ? m.Groups[1].Value.Trim('"') : null;
		}
		catch
		{
			return null;
		}
	}

	private static List<Item> StoreApps()
	{
		List<Item> res = new List<Item>();
		using RegistryKey root = Registry.CurrentUser.OpenSubKey("Software\\Classes\\Local Settings\\Software\\Microsoft\\Windows\\CurrentVersion\\AppModel\\SystemAppData");
		if (root == null)
		{
			return res;
		}
		PackageManager pm = null;
		string[] subKeyNames = root.GetSubKeyNames();
		int state = default;
		foreach (string fam in subKeyNames)
		{
			using RegistryKey fk = root.OpenSubKey(fam);
			if (fk == null)
			{
				continue;
			}
			string[] subKeyNames2 = fk.GetSubKeyNames();
			foreach (string taskId in subKeyNames2)
			{
				using RegistryKey tk = fk.OpenSubKey(taskId);
				object obj = tk?.GetValue("State");
				int num;
				if (obj is int)
				{
					state = (int)obj;
					num = 1;
				}
				else
				{
					num = 0;
				}
				bool flag = num == 0;
				bool flag2 = flag;
				bool flag3;
				if (!flag2)
				{
					flag3 = ((state < 0 || state > 4) ? true : false);
					flag2 = flag3;
				}
				if (flag2)
				{
					continue;
				}
				string name = fam.Split('_')[0];
				string publisher = "";
				try
				{
					if ((object)pm == null)
					{
						pm = new PackageManager();
					}
					Package pkg = pm.FindPackagesForUser("", fam).FirstOrDefault();
					if (pkg != null)
					{
						name = (string.IsNullOrWhiteSpace(pkg.DisplayName) ? name : pkg.DisplayName);
						publisher = pkg.PublisherDisplayName;
					}
				}
				catch
				{
				}
				List<Item> list = res;
				string id = "store|" + fam + "\\" + taskId;
				string name2 = name;
				string command = fam;
				flag3 = ((state == 2 || state == 4) ? true : false);
				list.Add(new Item(id, name2, command, null, "Приложение Microsoft Store", "user", flag3, string.IsNullOrWhiteSpace(publisher) ? null : publisher, (state >= 3) ? "Задано политикой" : null, Exists: true, 0L, "", "", "store", Removable: false));
			}
		}
		return res;
	}

	private static bool Enabled(RegistryKey hive, string sub, string name)
	{
		try
		{
			using RegistryKey k = hive.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\StartupApproved\\" + sub);
			return !(k?.GetValue(name) is byte[] b) || b.Length == 0 || (b[0] & 1) == 0;
		}
		catch
		{
			return true;
		}
	}

	private static Item Make(string id, string name, string cmd, string location, string scope, bool enabled, string approvedKey, string approvedValue)
	{
		string path = ExePath(cmd);
		if (path != null && path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
		{
			path = Lnk.Target(path) ?? path;
		}
		string pub = null;
		string desc = null;
		long size = 0L;
		bool exists = path != null && File.Exists(path);
		if (exists)
		{
			try
			{
				FileVersionInfo vi = FileVersionInfo.GetVersionInfo(path);
				pub = (string.IsNullOrWhiteSpace(vi.CompanyName) ? null : vi.CompanyName.Trim());
				desc = (string.IsNullOrWhiteSpace(vi.FileDescription) ? null : vi.FileDescription.Trim());
				size = new FileInfo(path).Length;
			}
			catch
			{
			}
		}
		return new Item(id, name, cmd, path, location, scope, enabled, pub, desc, exists, size, approvedKey, approvedValue);
	}

	public static string? ExePath(string? cmd)
	{
		if (string.IsNullOrWhiteSpace(cmd))
		{
			return null;
		}
		string s = Environment.ExpandEnvironmentVariables(cmd.Trim());
		if (s.StartsWith('"'))
		{
			int end = s.IndexOf('"', 1);
			if (end <= 1)
			{
				return null;
			}
			return s.Substring(1, end - 1);
		}
		Match m = Regex.Match(s, "^(.+?\\.(exe|com|bat|cmd|lnk|vbs|js|ps1|dll))(\\s|,|$)", RegexOptions.IgnoreCase);
		if (m.Success)
		{
			return m.Groups[1].Value;
		}
		string first = s.Split(' ')[0];
		if (first.Length <= 0)
		{
			return null;
		}
		return first;
	}

	private static Item Find(string id)
	{
		return List().FirstOrDefault((Item x) => x.Id == id) ?? throw new ApiException("Запись автозагрузки не найдена", 404);
	}

	public static object SetEnabled(string id, bool on, Func<object, Task<JsonNode?>>? elevate = null)
	{
		if (!OperatingSystem.IsWindows())
		{
			return LinuxAutostart.SetEnabled(id, on);
		}
		Item it = Find(id);
		if (it.Kind == "task")
		{
			try
			{
				string text = id;
				SetTask(text.Substring(5, text.Length - 5), on);
			}
			catch (Exception ex) when (ex is UnauthorizedAccessException || (ex is COMException c && c.HResult == -2147024891))
			{
				throw new ElevationNeeded();
			}
			return new
			{
				ok = true
			};
		}
		if (it.Kind == "store")
		{
			if (it.Description == "Задано политикой")
			{
				throw new ApiException("Автозапуск этого приложения задан политикой — изменить нельзя");
			}
			RegistryKey currentUser = Registry.CurrentUser;
			string text = id;
			using RegistryKey k = currentUser.OpenSubKey("Software\\Classes\\Local Settings\\Software\\Microsoft\\Windows\\CurrentVersion\\AppModel\\SystemAppData\\" + text.Substring(6, text.Length - 6), writable: true) ?? throw new ApiException("Запись не найдена", 404);
			k.SetValue("State", (!on) ? 1 : 2, RegistryValueKind.DWord);
			return new
			{
				ok = true
			};
		}
		if (it.Scope == "machine")
		{
			throw new ElevationNeeded();
		}
		WriteApproved(Registry.CurrentUser, it.ApprovedKey, it.ApprovedValue, on);
		return new
		{
			ok = true
		};
	}

	public static void WriteApproved(RegistryKey hive, string key, string value, bool on)
	{
		using RegistryKey k = hive.CreateSubKey(key, writable: true);
		byte[] data = new byte[12]
		{
			(byte)(on ? 2 : 3),
			0,
			0,
			0,
			0,
			0,
			0,
			0,
			0,
			0,
			0,
			0
		};
		if (!on)
		{
			BitConverter.GetBytes(DateTime.UtcNow.ToFileTimeUtc()).CopyTo(data, 4);
		}
		k.SetValue(value, data, RegistryValueKind.Binary);
	}

	public static object Remove(string id)
	{
		if (!OperatingSystem.IsWindows())
		{
			return LinuxAutostart.Remove(id);
		}
		Item it = Find(id);
		if (!it.Removable)
		{
			throw new ApiException("Эту запись можно только выключить — удаляется она вместе с программой");
		}
		if (it.Scope == "machine")
		{
			throw new ElevationNeeded();
		}
		string[] parts = it.Id.Split('|', 3);
		if (parts[1] == "folder")
		{
			Trash.Send(new _003C_003Ez__ReadOnlySingleElementList<string>(parts[2]));
		}
		else
		{
			using RegistryKey k = Registry.CurrentUser.OpenSubKey(parts[1], writable: true);
			k?.DeleteValue(parts[2], throwOnMissingValue: false);
		}
		try
		{
			using RegistryKey a = Registry.CurrentUser.OpenSubKey(it.ApprovedKey, writable: true);
			a?.DeleteValue(it.ApprovedValue, throwOnMissingValue: false);
		}
		catch
		{
		}
		return new
		{
			ok = true
		};
	}

	public static object Add(string path, string? args)
	{
		path = FileSystemService.CheckPath(path);
		if (!File.Exists(path))
		{
			throw new ApiException("Файл не найден", 404);
		}
		if (!OperatingSystem.IsWindows())
		{
			return LinuxAutostart.Add(path, args);
		}
		string name = Path.GetFileNameWithoutExtension(path);
		using RegistryKey k = Registry.CurrentUser.CreateSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run", writable: true);
		k.SetValue(name, string.IsNullOrWhiteSpace(args) ? ("\"" + path + "\"") : ("\"" + path + "\" " + args.Trim()));
		return new
		{
			ok = true
		};
	}

	public static object MachineArgs(string id, string action)
	{
		Item it = Find(id);
		return new
		{
			id = id,
			action = action,
			approvedKey = it.ApprovedKey,
			approvedValue = it.ApprovedValue
		};
	}

	public static void ElevatedSetMachine(JsonObject a, ElevatedOut o)
	{
		string id = ((string?)a["id"]) ?? "";
		string action = ((string?)a["action"]) ?? "";
		bool flag = id.StartsWith("task|");
		bool flag2 = flag;
		if (flag2)
		{
			bool flag3 = ((action == "enable" || action == "disable") ? true : false);
			flag2 = flag3;
		}
		if (flag2)
		{
			string text = id;
			SetTask(text.Substring(5, text.Length - 5), action == "enable");
			o.Result(new
			{
				ok = true
			});
			return;
		}
		bool flag4 = id.StartsWith("svc|");
		bool flag5 = flag4;
		if (flag5)
		{
			bool flag3 = ((action == "enable" || action == "disable") ? true : false);
			flag5 = flag3;
		}
		if (flag5)
		{
			RegistryKey localMachine = Registry.LocalMachine;
			string text = id;
			using RegistryKey k = localMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Services\\" + text.Substring(4, text.Length - 4), writable: true) ?? throw new Exception("Служба не найдена");
			if (action == "enable")
			{
				k.SetValue("Start", 2, RegistryValueKind.DWord);
				k.DeleteValue("OmniDeskStartupOff", throwOnMissingValue: false);
			}
			else
			{
				k.SetValue("Start", 3, RegistryValueKind.DWord);
				k.SetValue("OmniDeskStartupOff", 1, RegistryValueKind.DWord);
			}
			o.Result(new
			{
				ok = true
			});
			return;
		}
		Item it = List().FirstOrDefault((Item x) => x.Id == id && x.Scope == "machine") ?? throw new Exception("Запись автозагрузки не найдена");
		switch (action)
		{
		case "enable":
			WriteApproved(Registry.LocalMachine, it.ApprovedKey, it.ApprovedValue, on: true);
			break;
		case "disable":
			WriteApproved(Registry.LocalMachine, it.ApprovedKey, it.ApprovedValue, on: false);
			break;
		case "remove":
		{
			string[] parts = it.Id.Split('|', 3);
			if (parts[1] == "folder")
			{
				File.Delete(parts[2]);
			}
			else
			{
				using RegistryKey k2 = Registry.LocalMachine.OpenSubKey(parts[1], writable: true);
				k2?.DeleteValue(parts[2], throwOnMissingValue: false);
			}
			try
			{
				using RegistryKey ak = Registry.LocalMachine.OpenSubKey(it.ApprovedKey, writable: true);
				ak?.DeleteValue(it.ApprovedValue, throwOnMissingValue: false);
			}
			catch
			{
			}
			break;
		}
		default:
			throw new Exception("Неизвестное действие");
		}
		o.Result(new
		{
			ok = true
		});
	}
}
