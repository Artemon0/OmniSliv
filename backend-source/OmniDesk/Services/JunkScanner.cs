using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class JunkScanner
{
	private static string LinuxTrash
	{
		get
		{
			string x = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
			return Path.Combine((x != null && x.Length > 0) ? x : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share"), "Trash");
		}
	}

	private static List<JunkCategory> Categories()
	{
		string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
		string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
		string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
		string progData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
		string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
		string[] browsers = new string[7] { "Google\\Chrome\\User Data\\Default\\Cache", "Google\\Chrome\\User Data\\Default\\Code Cache", "Microsoft\\Edge\\User Data\\Default\\Cache", "Microsoft\\Edge\\User Data\\Default\\Code Cache", "Yandex\\YandexBrowser\\User Data\\Default\\Cache", "BraveSoftware\\Brave-Browser\\User Data\\Default\\Cache", "Opera Software\\Opera Stable\\Cache" };
		string ff = Path.Combine(local, "Mozilla\\Firefox\\Profiles");
		List<string> ffCaches = (Directory.Exists(ff) ? (from d in Directory.GetDirectories(ff)
			select Path.Combine(d, "cache2")).ToList() : new List<string>());
		int num = 8;
		List<JunkCategory> list = new List<JunkCategory>(num);
		CollectionsMarshal.SetCount(list, num);
		Span<JunkCategory> span = CollectionsMarshal.AsSpan(list);
		int num2 = 0;
		ref JunkCategory reference = ref span[num2];
		int num3 = 2;
		List<string> list2 = new List<string>(num3);
		CollectionsMarshal.SetCount(list2, num3);
		Span<string> span2 = CollectionsMarshal.AsSpan(list2);
		int num4 = 0;
		span2[num4] = Path.GetTempPath();
		num4++;
		span2[num4] = Path.Combine(win, "Temp");
		reference = new JunkCategory("temp", "Временные файлы", "%TEMP% и Windows\\Temp (старше 1 дня)", list2, null, 1);
		num2++;
		span[num2] = new JunkCategory("browsers", "Кэш браузеров", "Chrome, Edge, Яндекс, Brave, Opera, Firefox", browsers.Select((string b) => Path.Combine(local, b)).Concat(ffCaches).ToList());
		num2++;
		ref JunkCategory reference2 = ref span[num2];
		num4 = 1;
		List<string> list3 = new List<string>(num4);
		CollectionsMarshal.SetCount(list3, num4);
		Span<string> span3 = CollectionsMarshal.AsSpan(list3);
		num3 = 0;
		span3[num3] = Path.Combine(local, "Microsoft\\Windows\\Explorer");
		reference2 = new JunkCategory("thumbs", "Кэш эскизов", "Миниатюры проводника Windows", list3, "thumbcache_*.db");
		num2++;
		ref JunkCategory reference3 = ref span[num2];
		num3 = 3;
		List<string> list4 = new List<string>(num3);
		CollectionsMarshal.SetCount(list4, num3);
		Span<string> span4 = CollectionsMarshal.AsSpan(list4);
		num4 = 0;
		span4[num4] = Path.Combine(local, "CrashDumps");
		num4++;
		span4[num4] = Path.Combine(progData, "Microsoft\\Windows\\WER\\ReportArchive");
		num4++;
		span4[num4] = Path.Combine(progData, "Microsoft\\Windows\\WER\\ReportQueue");
		reference3 = new JunkCategory("dumps", "Дампы сбоев", "CrashDumps, отчёты WER", list4);
		num2++;
		ref JunkCategory reference4 = ref span[num2];
		num4 = 6;
		List<string> list5 = new List<string>(num4);
		CollectionsMarshal.SetCount(list5, num4);
		Span<string> span5 = CollectionsMarshal.AsSpan(list5);
		num3 = 0;
		span5[num3] = Path.Combine(local, "npm-cache");
		num3++;
		span5[num3] = Path.Combine(roaming, "npm-cache");
		num3++;
		span5[num3] = Path.Combine(local, "Yarn\\Cache");
		num3++;
		span5[num3] = Path.Combine(local, "pip\\Cache");
		num3++;
		span5[num3] = Path.Combine(local, "NuGet\\v3-cache");
		num3++;
		span5[num3] = Path.Combine(home, ".gradle\\caches");
		reference4 = new JunkCategory("devcache", "Кэш инструментов разработки", "npm, yarn, pip, NuGet http-cache, Gradle", list5);
		num2++;
		ref JunkCategory reference5 = ref span[num2];
		num3 = 5;
		List<string> list6 = new List<string>(num3);
		CollectionsMarshal.SetCount(list6, num3);
		Span<string> span6 = CollectionsMarshal.AsSpan(list6);
		num4 = 0;
		span6[num4] = Path.Combine(roaming, "Code\\Cache");
		num4++;
		span6[num4] = Path.Combine(roaming, "Code\\CachedData");
		num4++;
		span6[num4] = Path.Combine(local, "JetBrains\\Transient");
		num4++;
		span6[num4] = Path.Combine(roaming, "discord\\Cache");
		num4++;
		span6[num4] = Path.Combine(local, "Steam\\htmlcache");
		reference5 = new JunkCategory("editorcache", "Кэш редакторов", "VS Code, JetBrains, Discord, Steam (html cache)", list6);
		num2++;
		ref JunkCategory reference6 = ref span[num2];
		num4 = 1;
		List<string> list7 = new List<string>(num4);
		CollectionsMarshal.SetCount(list7, num4);
		Span<string> span7 = CollectionsMarshal.AsSpan(list7);
		num3 = 0;
		span7[num3] = Native.Downloads();
		reference6 = new JunkCategory("installers", "Старые установщики", "*.exe, *.msi в «Загрузках» старше 30 дней", list7, "*.exe|*.msi|*.msix", 30);
		num2++;
		ref JunkCategory reference7 = ref span[num2];
		num3 = 1;
		List<string> list8 = new List<string>(num3);
		CollectionsMarshal.SetCount(list8, num3);
		Span<string> span8 = CollectionsMarshal.AsSpan(list8);
		num4 = 0;
		span8[num4] = Path.Combine(win, "SoftwareDistribution\\Download");
		reference7 = new JunkCategory("winupdate", "Кэш обновлений Windows", "SoftwareDistribution\\Download (нужны права администратора)", list8);
		return list;
	}

	private static IEnumerable<FileInfo> Files(JunkCategory c)
	{
		EnumerationOptions opts = new EnumerationOptions
		{
			IgnoreInaccessible = true,
			RecurseSubdirectories = (c.Pattern == null),
			AttributesToSkip = FileAttributes.ReparsePoint
		};
		string[] patterns = (c.Pattern ?? "*").Split('|');
		int? olderThanDays = c.OlderThanDays;
		DateTime dateTime;
		if (olderThanDays.HasValue)
		{
			int d = olderThanDays.GetValueOrDefault();
			dateTime = DateTime.Now.AddDays(-d);
		}
		else
		{
			dateTime = DateTime.MaxValue;
		}
		DateTime cutoff = dateTime;
		foreach (string root in c.Paths.Where(Directory.Exists))
		{
			string[] array = patterns;
			foreach (string pat in array)
			{
				IEnumerable<FileInfo> files;
				try
				{
					files = new DirectoryInfo(root).EnumerateFiles(pat, opts);
				}
				catch
				{
					continue;
				}
				foreach (FileInfo f in files)
				{
					if (f.LastWriteTime < cutoff)
					{
						yield return f;
					}
				}
			}
		}
	}

	public object Scan(CancellationToken ct)
	{
		List<object> res = new List<object>();
		foreach (JunkCategory c in Categories())
		{
			ct.ThrowIfCancellationRequested();
			long size = 0L;
			long count = 0L;
			foreach (FileInfo f in Files(c))
			{
				try
				{
					size += f.Length;
					count++;
				}
				catch
				{
				}
			}
			res.Add(new
			{
				id = c.Id,
				name = c.Name,
				description = c.Description,
				size = size,
				count = count,
				paths = c.Paths.Where(Directory.Exists)
			});
		}
		var (rbSize, rbCount) = RecycleBin();
		res.Add(new
		{
			id = "recycle",
			name = "Корзина",
			description = "Файлы в корзине на всех дисках",
			size = rbSize,
			count = rbCount,
			paths = Array.Empty<string>()
		});
		return res;
	}

	private static (long Size, long Count) RecycleBin()
	{
		if (OperatingSystem.IsWindows())
		{
			Native.ShQueryRbInfo rb = new Native.ShQueryRbInfo
			{
				Size = Marshal.SizeOf<Native.ShQueryRbInfo>()
			};
			Native.SHQueryRecycleBin(null, ref rb);
			return (Size: rb.SizeBytes, Count: rb.NumItems);
		}
		string files = Path.Combine(LinuxTrash, "files");
		if (!Directory.Exists(files))
		{
			return (Size: 0L, Count: 0L);
		}
		long size = 0L;
		long count = 0L;
		EnumerationOptions opts = new EnumerationOptions
		{
			IgnoreInaccessible = true,
			RecurseSubdirectories = true,
			AttributesToSkip = FileAttributes.ReparsePoint
		};
		try
		{
			count = Directory.EnumerateFileSystemEntries(files).LongCount();
			foreach (FileInfo f in new DirectoryInfo(files).EnumerateFiles("*", opts))
			{
				size += f.Length;
			}
		}
		catch
		{
		}
		return (Size: size, Count: count);
	}

	private static bool EmptyRecycleBin()
	{
		if (OperatingSystem.IsWindows())
		{
			return Native.SHEmptyRecycleBin(IntPtr.Zero, null, 7u) == 0;
		}
		bool ok = true;
		string[] array = new string[2] { "files", "info" };
		foreach (string sub in array)
		{
			string dir = Path.Combine(LinuxTrash, sub);
			if (!Directory.Exists(dir))
			{
				continue;
			}
			foreach (string e in Directory.EnumerateFileSystemEntries(dir))
			{
				try
				{
					if (Directory.Exists(e) && (File.GetAttributes(e) & FileAttributes.ReparsePoint) == 0)
					{
						Directory.Delete(e, recursive: true);
					}
					else
					{
						File.Delete(e);
					}
				}
				catch
				{
					ok = false;
				}
			}
		}
		return ok;
	}

	public object Clean(List<string> ids)
	{
		long freed = 0L;
		long deleted = 0L;
		long failed = 0L;
		foreach (JunkCategory c in from junkCategory in Categories()
			where ids.Contains(junkCategory.Id)
			select junkCategory)
		{
			foreach (FileInfo f in Files(c).ToList())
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
					failed++;
				}
			}
			if (c.Pattern != null)
			{
				continue;
			}
			foreach (string root in c.Paths.Where(Directory.Exists))
			{
				DeleteEmptyDirs(root, isRoot: true);
			}
		}
		if (ids.Contains("recycle"))
		{
			var (rbSize, rbCount) = RecycleBin();
			if (EmptyRecycleBin())
			{
				freed += rbSize;
				deleted += rbCount;
			}
		}
		return new { freed, deleted, failed };
	}

	private static void DeleteEmptyDirs(string dir, bool isRoot)
	{
		try
		{
			foreach (string d in Directory.EnumerateDirectories(dir))
			{
				DeleteEmptyDirs(d, isRoot: false);
			}
			if (!isRoot && !Directory.EnumerateFileSystemEntries(dir).Any())
			{
				Directory.Delete(dir);
			}
		}
		catch
		{
		}
	}

	public List<string> EmptyFolders(string root, CancellationToken ct)
	{
		root = FileSystemService.CheckPath(root);
		List<string> res = new List<string>();
		Walk(root);
		return res.Where((string d) => !res.Any((string p) => p != d && d.StartsWith(p + "\\", StringComparison.OrdinalIgnoreCase))).Take(5000).ToList();
		bool Walk(string dir)
		{
			ct.ThrowIfCancellationRequested();
			bool empty = true;
			try
			{
				foreach (string d in Directory.EnumerateDirectories(dir))
				{
					if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) != 0)
					{
						empty = false;
					}
					else if (!Walk(d))
					{
						empty = false;
					}
				}
				if (Directory.EnumerateFiles(dir).Any())
				{
					empty = false;
				}
			}
			catch
			{
				return false;
			}
			if (empty && dir != root)
			{
				res.Add(dir);
			}
			return empty;
		}
	}
}
