using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.IO.Enumeration;
using System.IO.Hashing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class DuplicateScanner(EventHub hub) : JobRunner(hub)
{
	public sealed record Options(List<string> Roots, long MinSize = 1024L, bool Hidden = false, List<string>? Extensions = null, List<string>? ExcludeDirs = null);

	private List<DupGroup> _groups = new List<DupGroup>();

	private const int PartialChunk = 65536;

	public object Start(Options o)
	{
		if (o.Roots.Count == 0)
		{
			throw new ApiException("Выберите хотя бы одну папку");
		}
		List<string> roots = o.Roots.Select(FileSystemService.CheckPath).ToList();
		HashSet<string> exts = o.Extensions?.Select((string e) => (!e.StartsWith('.')) ? ("." + e.ToLowerInvariant()) : e.ToLowerInvariant()).ToHashSet();
		HashSet<string> exclude = (o.ExcludeDirs ?? new List<string>()).Select((string x) => x.ToLowerInvariant()).ToHashSet();
		_groups = new List<DupGroup>();
		return Run("duplicates", (ScanJob job, CancellationToken ct) =>
		{
			job.Phase = "Сбор файлов";
			Dictionary<long, List<string>> dictionary = new Dictionary<long, List<string>>();
			EnumerationOptions options = new EnumerationOptions
			{
				IgnoreInaccessible = true,
				RecurseSubdirectories = false,
				AttributesToSkip = (FileAttributes)(0x400 | ((!o.Hidden) ? 6 : 0))
			};
			Stack<string> stack = new Stack<string>(roots);
			while (stack.Count > 0)
			{
				ct.ThrowIfCancellationRequested();
				string text = stack.Pop();
				job.Current = text;
				try
				{
					FileSystemEnumerable<(string, string, bool, long)> fileSystemEnumerable = new FileSystemEnumerable<(string, string, bool, long)>(text, delegate(ref FileSystemEntry x)
					{
						return (path: x.ToFullPath(), name: x.FileName.ToString(), dir: x.IsDirectory, len: x.Length);
					}, options);
					foreach (var (item, text2, flag, num) in fileSystemEnumerable)
					{
						if (flag)
						{
							if (!exclude.Contains(text2.ToLowerInvariant()))
							{
								stack.Push(item);
							}
						}
						else
						{
							job.Files++;
							if (num >= o.MinSize && (exts == null || exts.Count <= 0 || exts.Contains(Path.GetExtension(text2).ToLowerInvariant())))
							{
								if (!dictionary.TryGetValue(num, out var value))
								{
									value = (dictionary[num] = new List<string>());
								}
								value.Add(item);
							}
						}
					}
				}
				catch (UnauthorizedAccessException)
				{
				}
				catch (IOException)
				{
				}
			}
			List<KeyValuePair<long, List<string>>> source = dictionary.Where((KeyValuePair<long, List<string>> kv) => kv.Value.Count > 1).ToList();
			job.Phase = "Быстрая проверка";
			job.Total = source.Sum((KeyValuePair<long, List<string>> c) => c.Value.Count);
			job.Done = 0L;
			ConcurrentBag<(long size, List<string> files)> partialGroups = new ConcurrentBag<(long, List<string>)>();
			Parallel.ForEach(source, new ParallelOptions
			{
				MaxDegreeOfParallelism = 4,
				CancellationToken = ct
			}, (KeyValuePair<long, List<string>> kv) =>
			{
				Dictionary<UInt128, List<string>> dictionary2 = new Dictionary<UInt128, List<string>>();
				foreach (string current in kv.Value)
				{
					UInt128? uInt = PartialHash(current, kv.Key);
					Interlocked.Increment(ref job.Done);
					if (uInt.HasValue)
					{
						if (!dictionary2.TryGetValue(uInt.Value, out var value2))
						{
							value2 = (dictionary2[uInt.Value] = new List<string>());
						}
						value2.Add(current);
					}
				}
				foreach (List<string> current2 in dictionary2.Values.Where((List<string> g) => g.Count > 1))
				{
					partialGroups.Add((kv.Key, current2));
				}
			});
			job.Phase = "Полная проверка";
			job.Total = partialGroups.Sum(((long size, List<string> files) g) => (g.size > 131072) ? (g.size * g.files.Count) : 0);
			job.Done = 0L;
			ConcurrentBag<DupGroup> result = new ConcurrentBag<DupGroup>();
			Parallel.ForEach(partialGroups, new ParallelOptions
			{
				MaxDegreeOfParallelism = 3,
				CancellationToken = ct
			}, ((long size, List<string> files) g) =>
			{
				if (g.size <= 131072)
				{
					result.Add(new DupGroup((PartialHash(g.files[0], g.size) ?? UInt128.Zero).ToString("x32"), g.size, g.files.Select(ToDup).ToList()));
					return;
				}
				Dictionary<UInt128, List<string>> dictionary2 = new Dictionary<UInt128, List<string>>();
				foreach (string current in g.files)
				{
					job.Current = current;
					UInt128? uInt = FullHash(current, job, ct);
					if (uInt.HasValue)
					{
						if (!dictionary2.TryGetValue(uInt.Value, out var value2))
						{
							value2 = (dictionary2[uInt.Value] = new List<string>());
						}
						value2.Add(current);
					}
				}
				foreach (var (uInt3, source2) in dictionary2.Where((KeyValuePair<UInt128, List<string>> m) => m.Value.Count > 1))
				{
					result.Add(new DupGroup(uInt3.ToString("x32"), g.size, source2.Select(ToDup).ToList()));
				}
			});
			_groups = result.OrderByDescending((DupGroup r) => r.Wasted).ToList();
			job.Current = null;
		});
	}

	private static DupFile ToDup(string p)
	{
		return new DupFile(p, File.GetLastWriteTime(p));
	}

	private static UInt128? PartialHash(string path, long size)
	{
		try
		{
			using FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1, FileOptions.SequentialScan);
			XxHash128 h = new XxHash128();
			byte[] buf = new byte[65536];
			int n = fs.Read(buf, 0, buf.Length);
			h.Append(buf.AsSpan(0, n));
			if (size > 131072)
			{
				fs.Seek(-65536L, SeekOrigin.End);
				n = fs.Read(buf, 0, buf.Length);
				h.Append(buf.AsSpan(0, n));
			}
			else if (size > 65536)
			{
				n = fs.Read(buf, 0, buf.Length);
				h.Append(buf.AsSpan(0, n));
			}
			return h.GetCurrentHashAsUInt128();
		}
		catch
		{
			return null;
		}
	}

	private static UInt128? FullHash(string path, ScanJob job, CancellationToken ct)
	{
		try
		{
			using FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1, FileOptions.SequentialScan);
			XxHash128 h = new XxHash128();
			byte[] buf = new byte[1048576];
			int n;
			while ((n = fs.Read(buf, 0, buf.Length)) > 0)
			{
				ct.ThrowIfCancellationRequested();
				h.Append(buf.AsSpan(0, n));
				Interlocked.Add(ref job.Done, n);
				Interlocked.Add(ref job.Bytes, n);
			}
			return h.GetCurrentHashAsUInt128();
		}
		catch (OperationCanceledException)
		{
			throw;
		}
		catch
		{
			return null;
		}
	}

	public object Results(int offset, int limit)
	{
		return new
		{
			total = _groups.Count,
			wasted = _groups.Sum((DupGroup g) => g.Wasted),
			groups = from g in _groups.Skip(offset).Take(limit)
				select new
				{
					hash = g.Hash,
					size = g.Size,
					wasted = g.Wasted,
					files = g.Files
				}
		};
	}

	public void Forget(IEnumerable<string> deleted)
	{
		HashSet<string> set = deleted.ToHashSet(StringComparer.OrdinalIgnoreCase);
		_groups = (from g in _groups
			select g with
			{
				Files = g.Files.Where((DupFile f) => !set.Contains(f.Path)).ToList()
			} into g
			where g.Files.Count > 1
			select g).ToList();
	}

	protected override string Summary(ScanJob job)
	{
		return $"Найдено групп дубликатов: {_groups.Count}, можно освободить {(double)_groups.Sum((DupGroup g) => g.Wasted) / 1024.0 / 1024.0:N1} МБ";
	}
}
