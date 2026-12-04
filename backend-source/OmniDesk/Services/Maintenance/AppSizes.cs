using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Win32;
using OmniDesk.Core;

namespace OmniDesk.Services.Maintenance;

public sealed class AppSizes(AppPaths paths, Uninstaller uninstaller, EventHub hub)
{
	private sealed record Cached(long Size, long At);

	private readonly object _lock = new object();

	private readonly Dictionary<string, long> _sizes = new Dictionary<string, long>();

	private bool _running;

	private DateTime _computed = DateTime.MinValue;

	private static readonly HashSet<string> GenericDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "apps", "app", "bin", "uninstall", "uninst", "uninstaller", "_uninstaller", "setup", "installer" };

	private string CacheFile => Path.Combine(paths.Sub("maintenance"), "app-sizes.json");

	public object Get()
	{
		lock (_lock)
		{
			if (!_running && DateTime.UtcNow - _computed > TimeSpan.FromMinutes(10L))
			{
				_running = true;
				Task.Run((Func<Task?>)Compute);
			}
			return new
			{
				sizes = new Dictionary<string, long>(_sizes),
				done = !_running
			};
		}
	}

	private async Task Compute()
	{
		try
		{
			List<Uninstaller.App> apps = (from app in uninstaller.List()
				where app.Size <= 0
				select app).ToList();
			Dictionary<string, long> steam = SteamSizes();
			Dictionary<string, Cached> cache;
			try
			{
				cache = (File.Exists(CacheFile) ? (JsonSerializer.Deserialize<Dictionary<string, Cached>>(File.ReadAllText(CacheFile)) ?? new Dictionary<string, Cached>()) : new Dictionary<string, Cached>());
			}
			catch
			{
				cache = new Dictionary<string, Cached>();
			}
			long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
			Dictionary<string, string> folders = (from app in apps
				group app by app.Id).ToDictionary((IGrouping<string, Uninstaller.App> g) => g.Key, (IGrouping<string, Uninstaller.App> g) => Folder(g.First()));
			HashSet<string> shared = (from g in (from app in apps
					where string.IsNullOrWhiteSpace(app.Location)
					select folders.GetValueOrDefault(app.Id)).OfType<string>().GroupBy((string f) => f, StringComparer.OrdinalIgnoreCase)
				where g.Count() > 1
				select g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
			Dictionary<string, long> batch = new Dictionary<string, long>();
			foreach (Uninstaller.App a in apps)
			{
				long size = 0L;
				Match m = Regex.Match(a.Id, "Steam App (\\d+)$", RegexOptions.IgnoreCase);
				if (m.Success && steam.TryGetValue(m.Groups[1].Value, out var s))
				{
					size = s;
				}
				else
				{
					string dir = folders.GetValueOrDefault(a.Id);
					if (dir != null && !shared.Contains(dir))
					{
						string key = dir.TrimEnd('\\').ToLowerInvariant();
						if (cache.TryGetValue(key, out Cached c) && now - c.At < 86400000)
						{
							size = c.Size;
						}
						else
						{
							size = await Task.Run(() => DirSize(dir));
							cache[key] = new Cached(size, now);
						}
					}
				}
				if (size > 0)
				{
					lock (_lock)
					{
						_sizes[a.Id] = size;
					}
					batch[a.Id] = size;
					Flush(force: false);
				}
			}
			Flush(force: true);
			try
			{
				File.WriteAllText(CacheFile, JsonSerializer.Serialize(cache));
			}
			catch
			{
			}
			void Flush(bool force)
			{
				if (batch.Count != 0 && (force || batch.Count >= 8))
				{
					hub.Publish("maint.sizes", new
					{
						sizes = new Dictionary<string, long>(batch),
						done = false
					});
					batch.Clear();
				}
			}
		}
		catch (Exception ex)
		{
			Log.Info("Размеры программ: " + ex.Message);
		}
		finally
		{
			lock (_lock)
			{
				_running = false;
				_computed = DateTime.UtcNow;
			}
			hub.Publish("maint.sizes", new
			{
				sizes = new Dictionary<string, long>(),
				done = true
			});
		}
	}

	private static string? Folder(Uninstaller.App a)
	{
		string dir = null;
		if (!string.IsNullOrWhiteSpace(a.Location))
		{
			dir = a.Location.Trim().Trim('"').TrimEnd('\\');
			string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
			if (dir.Length <= 0 || !Directory.Exists(dir) || IsTooBroad(dir) || dir.StartsWith(win, StringComparison.OrdinalIgnoreCase))
			{
				return null;
			}
			return dir;
		}
		if (Regex.IsMatch(a.Id, "Steam App \\d+$", RegexOptions.IgnoreCase))
		{
			return null;
		}
		string[] array = new string[2]
		{
			ExePath(a.Uninstall),
			a.Icon
		};
		foreach (string cand in array)
		{
			if (string.IsNullOrWhiteSpace(cand) || !cand.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			string d = Path.GetDirectoryName(cand)?.TrimEnd('\\');
			if (string.IsNullOrEmpty(d))
			{
				continue;
			}
			if (GenericDirs.Contains(Path.GetFileName(d)))
			{
				string up = Path.GetDirectoryName(d);
				if (up != null && !IsTooBroad(up))
				{
					d = up;
				}
			}
			dir = d;
			break;
		}
		if (dir == null)
		{
			return null;
		}
		dir = dir.Trim().Trim('"').TrimEnd('\\');
		if (dir.Length == 0 || !Directory.Exists(dir) || IsTooBroad(dir) || IsSystemPlace(dir))
		{
			return null;
		}
		return dir;
	}

	private static string? ExePath(string? cmd)
	{
		if (string.IsNullOrWhiteSpace(cmd))
		{
			return null;
		}
		cmd = cmd.Trim();
		if (cmd.StartsWith('"'))
		{
			int end = cmd.IndexOf('"', 1);
			if (end <= 1)
			{
				return null;
			}
			return cmd.Substring(1, end - 1);
		}
		int i = cmd.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
		if (i <= 0)
		{
			return null;
		}
		return cmd.Substring(0, i + 4);
	}

	private static bool IsSystemPlace(string dir)
	{
		string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
		string pd = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
		if (!dir.StartsWith(win, StringComparison.OrdinalIgnoreCase) && !dir.StartsWith(Path.Combine(pd, "Package Cache"), StringComparison.OrdinalIgnoreCase) && !dir.Contains("\\Installer", StringComparison.OrdinalIgnoreCase) && !dir.Contains("InstallShield Installation Information", StringComparison.OrdinalIgnoreCase))
		{
			return dir.Contains("\\Common Files", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	private static bool IsTooBroad(string dir)
	{
		string d = dir.TrimEnd('\\');
		if (d.Length <= 3)
		{
			return true;
		}
		IEnumerable<string> broad = new Environment.SpecialFolder[6]
		{
			Environment.SpecialFolder.ProgramFiles,
			Environment.SpecialFolder.ProgramFilesX86,
			Environment.SpecialFolder.Windows,
			Environment.SpecialFolder.UserProfile,
			Environment.SpecialFolder.LocalApplicationData,
			Environment.SpecialFolder.ApplicationData
		}.Select((Environment.SpecialFolder f) => Environment.GetFolderPath(f).TrimEnd('\\'));
		return broad.Any((string b) => string.Equals(b, d, StringComparison.OrdinalIgnoreCase));
	}

	private static long DirSize(string dir)
	{
		try
		{
			string steamapps = Path.Combine(dir, "steamapps") + "\\";
			bool skipGames = File.Exists(Path.Combine(dir, "steam.exe")) && Directory.Exists(steamapps);
			return (from f in new DirectoryInfo(dir).EnumerateFiles("*", new EnumerationOptions
				{
					RecurseSubdirectories = true,
					IgnoreInaccessible = true,
					AttributesToSkip = FileAttributes.ReparsePoint
				})
				where !skipGames || !f.FullName.StartsWith(steamapps, StringComparison.OrdinalIgnoreCase)
				select f).Sum((FileInfo f) => f.Length);
		}
		catch
		{
			return 0L;
		}
	}

	private static Dictionary<string, long> SteamSizes()
	{
		Dictionary<string, long> res = new Dictionary<string, long>();
		try
		{
			string steam = (Registry.CurrentUser.OpenSubKey("Software\\Valve\\Steam")?.GetValue("SteamPath") as string)?.Replace('/', '\\');
			if (steam == null || !Directory.Exists(steam))
			{
				return res;
			}
			List<string> libs = new List<string> { steam };
			string vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
			if (File.Exists(vdf))
			{
				foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
				{
					libs.Add(m.Groups[1].Value.Replace("\\\\", "\\"));
				}
			}
			foreach (string lib in libs.Distinct(StringComparer.OrdinalIgnoreCase))
			{
				string dir = Path.Combine(lib, "steamapps");
				if (!Directory.Exists(dir))
				{
					continue;
				}
				foreach (string acf in Directory.EnumerateFiles(dir, "appmanifest_*.acf"))
				{
					string t = File.ReadAllText(acf);
					string id = Regex.Match(t, "\"appid\"\\s+\"(\\d+)\"").Groups[1].Value;
					string size = Regex.Match(t, "\"SizeOnDisk\"\\s+\"(\\d+)\"").Groups[1].Value;
					if (id.Length > 0 && long.TryParse(size, out var s) && s > 0)
					{
						res[id] = s;
					}
				}
			}
		}
		catch
		{
		}
		return res;
	}
}
