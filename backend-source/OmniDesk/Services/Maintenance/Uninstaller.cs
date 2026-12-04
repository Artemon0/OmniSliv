using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using OmniDesk.Core;

namespace OmniDesk.Services.Maintenance;

public sealed class Uninstaller(AppPaths paths)
{
	public sealed record App(string Id, string Name, string? Publisher, string? Version, string? InstallDate, long Size, string? Location, string? Icon, string Uninstall, string? Quiet, bool Msi, string Scope, bool Is32, bool Orphan = false);

	public sealed record Leftover(string Id, string Kind, string Path, long Size, string Reason, bool Recommended);

	private static readonly (RegistryHive Hive, RegistryView View, string Scope, bool Is32)[] Roots = new (RegistryHive, RegistryView, string, bool)[3]
	{
		(RegistryHive.LocalMachine, RegistryView.Registry64, "machine", false),
		(RegistryHive.LocalMachine, RegistryView.Registry32, "machine", true),
		(RegistryHive.CurrentUser, RegistryView.Registry64, "user", false)
	};

	private const string UninstallKey = "Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall";

	private readonly Dictionary<string, List<Leftover>> _scans = new Dictionary<string, List<Leftover>>();

	private static readonly string[] Protected = new string[19]
	{
		"microsoft", "windows", "common files", "windowsapps", "packages", "temp", "programs", "nvidia corporation", "intel", "amd",
		"microsoft shared", "dotnet", "windows defender", "windows nt", "internet explorer", "system32", "syswow64", "installer", "package cache"
	};

	public List<App> List()
	{
		Os.RequireWindows("Удаление программ");
		List<App> list = new List<App>();
		(RegistryHive, RegistryView, string, bool)[] roots = Roots;
		for (int i = 0; i < roots.Length; i++)
		{
			var (hive, view, scope, is32) = roots[i];
			using RegistryKey b = RegistryKey.OpenBaseKey(hive, view);
			using RegistryKey root = b.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall");
			if (root == null)
			{
				continue;
			}
			string[] subKeyNames = root.GetSubKeyNames();
			foreach (string sub in subKeyNames)
			{
				try
				{
					RegistryKey k = root.OpenSubKey(sub);
					try
					{
						if (k == null)
						{
							continue;
						}
						string name = (k.GetValue("DisplayName") as string)?.Trim();
						string un = (k.GetValue("UninstallString") as string)?.Trim();
						if (!string.IsNullOrEmpty(name) && !string.IsNullOrEmpty(un) && (!(k.GetValue("SystemComponent") is int sc) || sc != 1) && k.GetValue("ParentKeyName") == null && !Regex.IsMatch(name, "^(Security Update|Update for|Hotfix for)\\b", RegexOptions.IgnoreCase))
						{
							long size = ((k.GetValue("EstimatedSize") is int kb) ? ((long)kb * 1024L) : 0);
							string date = k.GetValue("InstallDate") as string;
							if (date != null && date.Length == 8 && date.All(char.IsDigit))
							{
								DefaultInterpolatedStringHandler defaultInterpolatedStringHandler = new DefaultInterpolatedStringHandler(2, 3);
								defaultInterpolatedStringHandler.AppendFormatted(date.Substring(0, 4));
								defaultInterpolatedStringHandler.AppendLiteral("-");
								defaultInterpolatedStringHandler.AppendFormatted(date.Substring(4, 2));
								defaultInterpolatedStringHandler.AppendLiteral("-");
								string text = date;
								defaultInterpolatedStringHandler.AppendFormatted(text.Substring(6, text.Length - 6));
								date = defaultInterpolatedStringHandler.ToStringAndClear();
							}
							string obj = k.GetValue("DisplayIcon") as string;
							string icon = ((obj != null) ? obj.Split(',')[0].Trim('"') : null);
							string id = scope + (is32 ? "32" : "") + "|" + sub;
							if (!list.Any((App a) => a.Name == name && a.Version == k.GetValue("DisplayVersion") as string))
							{
								list.Add(new App(id, name, (k.GetValue("Publisher") as string)?.Trim(), (k.GetValue("DisplayVersion") as string)?.Trim(), date, size, (k.GetValue("InstallLocation") as string)?.Trim().Trim('"'), icon, un, (k.GetValue("QuietUninstallString") as string)?.Trim(), k.GetValue("WindowsInstaller") is int wi && wi == 1, scope, is32, IsOrphan(un, (k.GetValue("InstallLocation") as string)?.Trim().Trim('"'))));
							}
						}
					}
					finally
					{
						if (k != null)
						{
							((IDisposable)k).Dispose();
						}
					}
				}
				catch
				{
				}
			}
		}
		return list.OrderBy((App a) => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
	}

	private static bool IsOrphan(string un, string? location)
	{
		if (un.Contains("msiexec", StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}
		string exe = StartupManager.ExePath(un);
		if (exe == null || !Path.IsPathFullyQualified(exe) || exe.StartsWith("\\\\"))
		{
			return false;
		}
		try
		{
			return !File.Exists(exe) && (string.IsNullOrEmpty(location) || !Directory.Exists(location));
		}
		catch
		{
			return false;
		}
	}

	public async Task<object> Forget(string id)
	{
		App app = Get(id);
		if (!app.Orphan)
		{
			throw new ApiException("Программа на месте — удалите её обычным способом");
		}
		int num = id.IndexOf('|') + 1;
		string sub = id.Substring(num, id.Length - num);
		string key;
		if (app.Scope == "user")
		{
			key = "HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\" + sub;
		}
		else
		{
			key = (app.Is32 ? ("HKLM\\Software\\WOW6432Node\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\" + sub) : ("HKLM\\Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\" + sub));
		}
		string backup = Path.Combine(paths.Sub("uninstall-backups"), $"{DateTime.Now:yyyyMMdd-HHmmss}-{Regex.Replace(app.Name, "[^\\w.-]+", "_")}.reg");
		if (!(app.Scope == "user"))
		{
			await Elevated.Run("reg", new
			{
				items = new[]
				{
					new
					{
						kind = "reg",
						path = key,
						backup = backup
					}
				}
			});
		}
		else
		{
			if (Shell.Run("reg.exe", $"export \"{key}\" \"{backup}\" /y", 30000).Exit != 0)
			{
				throw new ApiException("Не удалось сделать резервную копию записи");
			}
			using RegistryKey root = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall", writable: true);
			root?.DeleteSubKeyTree(sub, throwOnMissingSubKey: false);
		}
		return new
		{
			ok = true
		};
	}

	private App Get(string id)
	{
		return List().FirstOrDefault((App a) => a.Id == id) ?? throw new ApiException("Программа не найдена — возможно, уже удалена", 404);
	}

	public async Task<object> Uninstall(string id, CancellationToken ct)
	{
		App app = Get(id);
		string cmd = Environment.ExpandEnvironmentVariables(app.Uninstall);
		Match msi = Regex.Match(cmd, "msiexec(\\.exe)?\\s+/[IX]\\s*(\\{[0-9A-F-]+\\})", RegexOptions.IgnoreCase);
		string file;
		string args;
		if (msi.Success)
		{
			file = "msiexec.exe";
			args = "/x " + msi.Groups[2].Value;
		}
		else if (cmd.StartsWith('"'))
		{
			int e = cmd.IndexOf('"', 1);
			file = cmd.Substring(1, e - 1);
			string text = cmd;
			int num = e + 1;
			args = text.Substring(num, text.Length - num).Trim();
		}
		else
		{
			Match m = Regex.Match(cmd, "^(.+?\\.exe)(\\s+.*)?$", RegexOptions.IgnoreCase);
			file = (m.Success ? m.Groups[1].Value : cmd);
			args = (m.Success ? m.Groups[2].Value.Trim() : "");
		}
		if ((file.Contains('\\') || file.Contains('/')) && !File.Exists(file))
		{
			throw new ApiException("Деинсталлятор программы не найден — можно сразу поискать и удалить остатки");
		}
		Log.Info($"Удаление программы: {app.Name} — {file} {args}");
		ProcessStartInfo processStartInfo = new ProcessStartInfo(file, args)
		{
			UseShellExecute = true
		};
		string d = Path.GetDirectoryName(file);
		processStartInfo.WorkingDirectory = ((d != null && d.Length > 0 && Directory.Exists(d)) ? d : Environment.SystemDirectory);
		Process p = Process.Start(processStartInfo) ?? throw new ApiException("Не удалось запустить деинсталлятор");
		try
		{
			await p.WaitForExitAsync(ct);
		}
		catch (OperationCanceledException)
		{
		}
		for (int i = 0; i < 120; i++)
		{
			if (!List().Any((App a) => a.Id == id))
			{
				break;
			}
			await Task.Delay(1000, ct);
		}
		bool gone = !List().Any((App a) => a.Id == id);
		return new
		{
			ok = true,
			removed = gone,
			app = app.Name
		};
	}

	private static IEnumerable<string> Words(string s)
	{
		return from w in Regex.Split(s.ToLowerInvariant(), "[^\\p{L}\\p{N}]+")
			where w.Length >= 3
			select w;
	}

	private static bool Matches(string folder, string name, string? publisher)
	{
		string f = folder.ToLowerInvariant();
		if (Protected.Contains(f))
		{
			return false;
		}
		string clean = Regex.Replace(name, "\\s*(\\(.*?\\)|v?\\d+(\\.\\d+)+|x64|x86|64-bit|32-bit)\\s*", " ", RegexOptions.IgnoreCase).Trim().ToLowerInvariant();
		if (clean.Length >= 3 && (f == clean || f.Replace(" ", "") == clean.Replace(" ", "")))
		{
			return true;
		}
		string first = Words(clean).FirstOrDefault();
		if (first != null && first.Length >= 4 && (f == first || f.StartsWith(first + " ") || f.StartsWith(first + "-")))
		{
			return !Protected.Contains(first);
		}
		return false;
	}

	private static long DirSize(string dir)
	{
		try
		{
			return new DirectoryInfo(dir).EnumerateFiles("*", new EnumerationOptions
			{
				RecurseSubdirectories = true,
				IgnoreInaccessible = true
			}).Sum((FileInfo f) => f.Length);
		}
		catch
		{
			return 0L;
		}
	}

	public object ScanLeftovers(string name, string? publisher, string? location)
	{
		List<Leftover> found = new List<Leftover>();
		List<App> installed = List();
		bool otherSamePublisher = publisher != null && installed.Any((App a) => a.Publisher == publisher && a.Name != name);
		bool stillInstalled = installed.Any((App a) => a.Name == name && !a.Orphan);
		if (!string.IsNullOrEmpty(location) && location.Length > 3 && !Protected.Contains(Path.GetFileName(location.TrimEnd('\\')).ToLowerInvariant()))
		{
			AddDir(location.TrimEnd('\\'), "папка установки", rec: true);
		}
		string[] array = new string[9]
		{
			Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
			Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
			Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
			Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
			Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
			Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs"),
			Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "AppData", "LocalLow"),
			null,
			null
		};
		string csm = Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu);
		array[7] = ((csm != null && csm.Length > 0) ? Path.Combine(csm, "Programs") : "");
		string sm = Environment.GetFolderPath(Environment.SpecialFolder.StartMenu);
		array[8] = ((sm != null && sm.Length > 0) ? Path.Combine(sm, "Programs") : "");
		IEnumerable<string> roots = array.Where((string r) => r.Length > 0 && Directory.Exists(r)).Distinct(StringComparer.OrdinalIgnoreCase);
		foreach (string root in roots)
		{
			IEnumerable<string> dirs;
			try
			{
				dirs = Directory.EnumerateDirectories(root).ToList();
			}
			catch
			{
				continue;
			}
			foreach (string d in dirs)
			{
				string n = Path.GetFileName(d);
				if (Matches(n, name, publisher))
				{
					AddDir(d, "папка в " + Path.GetFileName(root), rec: true);
				}
				else
				{
					if (publisher == null || !Matches(n, publisher, null))
					{
						continue;
					}
					try
					{
						foreach (string d2 in Directory.EnumerateDirectories(d))
						{
							if (Matches(Path.GetFileName(d2), name, null))
							{
								AddDir(d2, "папка издателя " + n, rec: true);
							}
						}
					}
					catch
					{
					}
					if (!otherSamePublisher && Directory.Exists(d))
					{
						AddDir(d, "папка издателя (других его программ нет)", rec: false);
					}
				}
			}
		}
		(RegistryKey, string)[] array2 = new (RegistryKey, string)[2]
		{
			(Registry.CurrentUser, "HKCU"),
			(Registry.LocalMachine, "HKLM")
		};
		for (int num = 0; num < array2.Length; num++)
		{
			var (hive, scope) = array2[num];
			using RegistryKey sw = hive.OpenSubKey("Software");
			if (sw == null)
			{
				continue;
			}
			string[] subKeyNames = sw.GetSubKeyNames();
			foreach (string k in subKeyNames)
			{
				if (Matches(k, name, publisher))
				{
					found.Add(new Leftover(Guid.NewGuid().ToString("N").Substring(0, 12), "reg", scope + "\\Software\\" + k, 0L, "ветка реестра", Recommended: true));
				}
				else
				{
					if (publisher == null || !Matches(k, publisher, null))
					{
						continue;
					}
					try
					{
						using RegistryKey pk = sw.OpenSubKey(k);
						string[] array3 = pk?.GetSubKeyNames() ?? Array.Empty<string>();
						foreach (string k2 in array3)
						{
							if (Matches(k2, name, null))
							{
								found.Add(new Leftover(Guid.NewGuid().ToString("N").Substring(0, 12), "reg", $"{scope}\\Software\\{k}\\{k2}", 0L, "ветка издателя " + k, Recommended: true));
							}
						}
					}
					catch
					{
					}
				}
			}
		}
		if (stillInstalled)
		{
			found = found.Select((Leftover x) => x with
			{
				Recommended = false
			}).ToList();
		}
		string token = Guid.NewGuid().ToString("N");
		lock (_scans)
		{
			_scans[token] = found;
		}
		return new
		{
			token = token,
			items = found,
			stillInstalled = stillInstalled
		};
		void AddDir(string path, string reason, bool rec)
		{
			if (Directory.Exists(path) && !found.Any((Leftover x) => x.Path.Equals(path, StringComparison.OrdinalIgnoreCase)) && !installed.Any((App a) =>
			{
				if (a.Name != name)
				{
					string location2 = a.Location;
					if (location2 != null && location2.Length > 3)
					{
						if (!location2.StartsWith(path, StringComparison.OrdinalIgnoreCase))
						{
							return path.StartsWith(location2.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
						}
						return true;
					}
				}
				return false;
			}))
			{
				found.Add(new Leftover(Guid.NewGuid().ToString("N").Substring(0, 12), "dir", path, DirSize(path), reason, rec));
			}
		}
	}

	public async Task<object> RemoveLeftovers(string token, List<string> ids)
	{
		List<Leftover> scan;
		lock (_scans)
		{
			scan = _scans.GetValueOrDefault(token) ?? throw new ApiException("Список устарел — найдите остатки ещё раз");
		}
		List<Leftover> chosen = scan.Where((Leftover leftover) => ids.Contains(leftover.Id)).ToList();
		string backupDir = paths.Sub("uninstall-backups");
		int files = 0;
		int keys = 0;
		List<object> elevated = new List<object>();
		foreach (Leftover x in chosen.Where((Leftover leftover) => leftover.Kind == "dir"))
		{
			try
			{
				Trash.Send(new _003C_003Ez__ReadOnlySingleElementList<string>(x.Path));
				if (!Directory.Exists(x.Path))
				{
					files++;
				}
				else
				{
					elevated.Add(new
					{
						kind = "dir",
						path = x.Path
					});
				}
			}
			catch
			{
				elevated.Add(new
				{
					kind = "dir",
					path = x.Path
				});
			}
		}
		foreach (Leftover x2 in chosen.Where((Leftover leftover) => leftover.Kind == "reg"))
		{
			string file = Path.Combine(backupDir, $"{DateTime.Now:yyyyMMdd-HHmmss}-{Regex.Replace(x2.Path, "[^\\w.-]+", "_")}.reg");
			if (x2.Path.StartsWith("HKCU\\"))
			{
				if (Shell.Run("reg.exe", $"export \"{x2.Path}\" \"{file}\" /y", 30000).Exit == 0)
				{
					RegistryKey currentUser = Registry.CurrentUser;
					string path = x2.Path;
					using RegistryKey k = currentUser.OpenSubKey(Path.GetDirectoryName(path.Substring(5, path.Length - 5)), writable: true);
					k?.DeleteSubKeyTree(Path.GetFileName(x2.Path), throwOnMissingSubKey: false);
					keys++;
				}
			}
			else
			{
				elevated.Add(new
				{
					kind = "reg",
					path = x2.Path,
					backup = file
				});
			}
		}
		if (elevated.Count > 0)
		{
			JsonNode r = await Elevated.Run("reg", new
			{
				items = elevated
			});
			files += ((int?)r?["dirs"]).GetValueOrDefault();
			keys += ((int?)r?["keys"]).GetValueOrDefault();
		}
		return new
		{
			ok = true,
			files = files,
			keys = keys,
			backups = backupDir
		};
	}
}
