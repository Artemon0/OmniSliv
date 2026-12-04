using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.IO.Enumeration;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class SpaceMapper : JobRunner
{
	private const long SmallFile = 1048576L;

	private SpaceNode? _root;

	public SpaceMapper(EventHub hub)
		: base(hub)
	{
	}

	public object Start(string path)
	{
		path = FileSystemService.CheckPath(path);
		if (!Directory.Exists(path))
		{
			throw new ApiException("Папка не найдена", 404);
		}
		_root = null;
		return Run("space", (ScanJob job, CancellationToken ct) =>
		{
			job.Phase = "Сканирование";
			SpaceMapper spaceMapper = this;
			SpaceMapper spaceMapper2 = this;
			string path2 = path;
			string fileName = Path.GetFileName(path.TrimEnd('\\'));
			spaceMapper._root = spaceMapper2.ScanDir(path2, (fileName != null && fileName.Length > 0) ? fileName : path, 0, job, ct);
		});
	}

	private SpaceNode ScanDir(string path, string name, int depth, ScanJob job, CancellationToken ct)
	{
		ct.ThrowIfCancellationRequested();
		SpaceNode node = new SpaceNode
		{
			Name = name,
			Path = path,
			IsDir = true,
			Children = new List<SpaceNode>()
		};
		List<(string, string)> subdirs = new List<(string, string)>();
		long smallSize = 0L;
		long smallCount = 0L;
		EnumerationOptions opts = new EnumerationOptions
		{
			IgnoreInaccessible = true,
			AttributesToSkip = FileAttributes.ReparsePoint
		};
		try
		{
			FileSystemEnumerable<(string, string, bool, long)> e = new FileSystemEnumerable<(string, string, bool, long)>(path, delegate(ref FileSystemEntry x)
			{
				return (path: x.ToFullPath(), name: x.FileName.ToString(), dir: x.IsDirectory, len: x.Length);
			}, opts);
			foreach (var (p, n, dir, len) in e)
			{
				if (dir)
				{
					if (!Os.IsPseudoMount(p))
					{
						subdirs.Add((p, n));
					}
					continue;
				}
				Interlocked.Increment(ref job.Files);
				Interlocked.Add(ref job.Bytes, len);
				node.Size += len;
				node.Files++;
				if (len >= 1048576)
				{
					node.Children.Add(new SpaceNode
					{
						Name = n,
						Path = p,
						Size = len,
						Files = 1L
					});
				}
				else
				{
					smallSize += len;
					smallCount++;
				}
			}
		}
		catch
		{
		}
		if (smallCount > 0)
		{
			node.Children.Add(new SpaceNode
			{
				Name = $"[{smallCount:N0} мелких файлов]",
				Path = Path.Combine(path, "*"),
				Size = smallSize,
				Files = smallCount,
				Synthetic = true
			});
		}
		job.Current = path;
		ConcurrentBag<SpaceNode> children = new ConcurrentBag<SpaceNode>();
		if (depth < 2 && subdirs.Count > 1)
		{
			Parallel.ForEach(subdirs, new ParallelOptions
			{
				MaxDegreeOfParallelism = 6,
				CancellationToken = ct
			}, ((string path, string name) tuple2) =>
			{
				children.Add(ScanDir(tuple2.path, tuple2.name, depth + 1, job, ct));
			});
		}
		else
		{
			foreach (var d in subdirs)
			{
				children.Add(ScanDir(d.Item1, d.Item2, depth + 1, job, ct));
			}
		}
		foreach (SpaceNode c in children)
		{
			node.Size += c.Size;
			node.Files += c.Files;
			node.Children.Add(c);
		}
		node.Children.Sort((SpaceNode a, SpaceNode b) => b.Size.CompareTo(a.Size));
		return node;
	}

	public object? Node(string? path, int depth)
	{
		if (_root == null)
		{
			return null;
		}
		SpaceNode node = _root;
		if (!string.IsNullOrEmpty(path) && !string.Equals(path, _root.Path, StringComparison.OrdinalIgnoreCase))
		{
			string rel = Path.GetRelativePath(_root.Path, path);
			string[] array = rel.Split('\\', '/');
			foreach (string part in array)
			{
				node = node.Children?.FirstOrDefault((SpaceNode c) => c.IsDir && string.Equals(c.Name, part, StringComparison.OrdinalIgnoreCase));
				if (node == null)
				{
					throw new ApiException("Папка не найдена в результатах", 404);
				}
			}
		}
		return Trim(node, Math.Clamp(depth, 1, 4));
	}

	private static object Trim(SpaceNode n, int depth)
	{
		List<object> kids = null;
		if (n.Children != null && depth > 0)
		{
			kids = (from c in n.Children.Take(120)
				select Trim(c, depth - 1)).ToList();
			List<SpaceNode> rest = n.Children.Skip(120).ToList();
			if (rest.Count > 0)
			{
				kids.Add(new
				{
					name = $"[ещё {rest.Count} элементов]",
					path = n.Path,
					size = rest.Sum((SpaceNode r) => r.Size),
					files = rest.Sum((SpaceNode r) => r.Files),
					isDir = false,
					synthetic = true,
					hasChildren = false,
					children = (object)null
				});
			}
		}
		string name = n.Name;
		string path = n.Path;
		long size = n.Size;
		long files = n.Files;
		bool isDir = n.IsDir;
		bool synthetic = n.Synthetic;
		List<SpaceNode> children = n.Children;
		return new
		{
			name = name,
			path = path,
			size = size,
			files = files,
			isDir = isDir,
			synthetic = synthetic,
			hasChildren = (children != null && children.Count > 0),
			children = kids
		};
	}

	protected override string Summary(ScanJob job)
	{
		return $"Просканировано {job.Files:N0} файлов, {(double)job.Bytes / 1024.0 / 1024.0 / 1024.0:N2} ГБ";
	}
}
