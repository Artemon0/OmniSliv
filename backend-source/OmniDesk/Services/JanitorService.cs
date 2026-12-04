using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Enumeration;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class JanitorService(DocStore store, EventHub hub) : BackgroundService
{
	public static string FolderOf(JanitorRule r)
	{
		if (!string.IsNullOrWhiteSpace(r.Folder))
		{
			return Shell.Expand(r.Folder);
		}
		return Native.Downloads();
	}

	protected override async Task ExecuteAsync(CancellationToken ct)
	{
		if (store.List("janitor").Count == 0)
		{
			SeedDefaults();
		}
		await Task.Delay(TimeSpan.FromSeconds(20L), ct);
		while (!ct.IsCancellationRequested)
		{
			long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
			foreach (JanitorRule r in from janitorRule in store.ListAs<JanitorRule>("janitor")
				where janitorRule.Enabled && janitorRule.IntervalHours > 0.0
				select janitorRule)
			{
				if (r.LastRun.HasValue && (double?)(now - r.LastRun) < r.IntervalHours * 3600000.0)
				{
					continue;
				}
				try
				{
					List<object> res = Run(r, dryRun: false);
					if (res.Count > 0)
					{
						hub.Notify("Санитар загрузок", $"«{r.Name}»: обработано файлов — {res.Count}", "janitor", "success");
					}
				}
				catch (Exception ex)
				{
					Log.Error("Санитар: " + r.Name, ex);
				}
			}
			await Task.Delay(TimeSpan.FromMinutes(1L), ct);
		}
	}

	private void SeedDefaults()
	{
		store.PutAs("janitor", "old-files", new JanitorRule
		{
			Id = "old-files",
			Name = "Файлы старше 30 дней — в корзину",
			Enabled = false,
			OlderThanDays = 30,
			Action = "recycle",
			IntervalHours = 24.0
		});
		DocStore docStore = store;
		JanitorRule janitorRule = new JanitorRule
		{
			Id = "installers",
			Name = "Установщики — в архив раз в неделю",
			Enabled = false
		};
		int num = 3;
		List<string> list = new List<string>(num);
		CollectionsMarshal.SetCount(list, num);
		Span<string> span = CollectionsMarshal.AsSpan(list);
		int num2 = 0;
		span[num2] = ".exe";
		num2++;
		span[num2] = ".msi";
		num2++;
		span[num2] = ".msix";
		janitorRule.Extensions = list;
		janitorRule.OlderThanDays = 3;
		janitorRule.Action = "move";
		janitorRule.Target = Path.Combine(Native.Downloads(), "Архив", "Установщики");
		janitorRule.IntervalHours = 168.0;
		docStore.PutAs("janitor", "installers", janitorRule);
		DocStore docStore2 = store;
		JanitorRule janitorRule2 = new JanitorRule
		{
			Id = "sort",
			Name = "Сортировка по типам: {ext}",
			Enabled = false
		};
		num2 = 8;
		List<string> list2 = new List<string>(num2);
		CollectionsMarshal.SetCount(list2, num2);
		Span<string> span2 = CollectionsMarshal.AsSpan(list2);
		num = 0;
		span2[num] = ".zip";
		num++;
		span2[num] = ".rar";
		num++;
		span2[num] = ".7z";
		num++;
		span2[num] = ".pdf";
		num++;
		span2[num] = ".docx";
		num++;
		span2[num] = ".png";
		num++;
		span2[num] = ".jpg";
		num++;
		span2[num] = ".mp4";
		janitorRule2.Extensions = list2;
		janitorRule2.OlderThanDays = 1;
		janitorRule2.Action = "move";
		janitorRule2.Target = Path.Combine(Native.Downloads(), "{ext}");
		janitorRule2.IntervalHours = 24.0;
		docStore2.PutAs("janitor", "sort", janitorRule2);
	}

	public List<FileInfo> Match(JanitorRule r)
	{
		string folder = FolderOf(r);
		if (!Directory.Exists(folder))
		{
			throw new ApiException("Папка не найдена: " + folder);
		}
		HashSet<string> exts = r.Extensions.Select((string e) => (e.StartsWith('.') ? e : ("." + e)).ToLowerInvariant()).ToHashSet();
		int? olderThanDays = r.OlderThanDays;
		DateTime cutoff = ((olderThanDays.HasValue && olderThanDays.GetValueOrDefault() > 0) ? DateTime.Now.AddDays(-r.OlderThanDays.Value) : DateTime.MaxValue);
		olderThanDays = r.LargerThanMb;
		long minSize = ((olderThanDays.HasValue && olderThanDays.GetValueOrDefault() > 0) ? ((long)r.LargerThanMb.Value * 1024L * 1024) : 0);
		string target = (string.IsNullOrWhiteSpace(r.Target) ? null : Path.GetFullPath(Shell.Expand(r.Target.Split('{')[0])));
		EnumerationOptions opts = new EnumerationOptions
		{
			IgnoreInaccessible = true,
			RecurseSubdirectories = r.Recursive,
			AttributesToSkip = (FileAttributes.System | FileAttributes.ReparsePoint)
		};
		return (from f in new DirectoryInfo(folder).EnumerateFiles("*", opts)
			where exts.Count == 0 || exts.Contains(f.Extension.ToLowerInvariant())
			where string.IsNullOrWhiteSpace(r.NamePattern) || FileSystemName.MatchesSimpleExpression(r.NamePattern, f.Name)
			where (f.LastWriteTime < cutoff && f.CreationTime < cutoff) || cutoff == DateTime.MaxValue
			where f.Length >= minSize
			where !f.Name.EndsWith(".crdownload") && !f.Name.EndsWith(".part") && !f.Name.EndsWith(".tmp")
			where target == null || !f.FullName.StartsWith(target, StringComparison.OrdinalIgnoreCase)
			select f).ToList();
	}

	public List<object> Run(JanitorRule r, bool dryRun)
	{
		List<FileInfo> files = Match(r);
		List<object> result = ((IEnumerable<FileInfo>)files).Select((Func<FileInfo, object>)((FileInfo fileInfo) => new
		{
			path = fileInfo.FullName,
			name = fileInfo.Name,
			size = fileInfo.Length,
			modified = fileInfo.LastWriteTime
		})).ToList();
		if (dryRun)
		{
			return result;
		}
		int errors = 0;
		switch (r.Action)
		{
		case "recycle":
			try
			{
				Trash.Send(files.Select((FileInfo fileInfo) => fileInfo.FullName));
			}
			catch
			{
				errors++;
			}
			break;
		case "delete":
			foreach (FileInfo f2 in files)
			{
				try
				{
					f2.Delete();
				}
				catch
				{
					errors++;
				}
			}
			break;
		case "move":
			if (string.IsNullOrWhiteSpace(r.Target))
			{
				throw new ApiException("Не указана папка назначения");
			}
			foreach (FileInfo f in files)
			{
				try
				{
					string text = Shell.Expand(r.Target);
					string e = f.Extension.TrimStart('.').ToLowerInvariant();
					string dir = text.Replace("{ext}", (e != null && e.Length > 0) ? e : "other").Replace("{yyyy}", f.LastWriteTime.ToString("yyyy")).Replace("{yyyy-MM}", f.LastWriteTime.ToString("yyyy-MM"));
					Directory.CreateDirectory(dir);
					f.MoveTo(FileSystemService.UniquePath(Path.Combine(dir, f.Name)));
				}
				catch
				{
					errors++;
				}
			}
			break;
		default:
			throw new ApiException("Неизвестное действие правила");
		}
		r.LastRun = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
		store.PutAs("janitor", r.Id, r);
		string logId = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString();
		store.Put("janitorlog", new JsonObject
		{
			["rule"] = r.Name,
			["action"] = r.Action,
			["count"] = files.Count,
			["errors"] = errors,
			["bytes"] = files.Sum((FileInfo fileInfo) => fileInfo.Length),
			["files"] = new JsonArray(files.Take(50).Select((Func<FileInfo, JsonNode>)((FileInfo fileInfo) => fileInfo.Name)).ToArray())
		}, logId);
		foreach (JsonObject old in (from x in store.List("janitorlog")
			orderby x.Str("id") descending
			select x).Skip(100))
		{
			store.Delete("janitorlog", old.Str("id"));
		}
		hub.Publish("janitor.changed");
		return result;
	}
}
