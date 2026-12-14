using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.IO.Enumeration;
using System.Linq;
using System.Text;
using System.Threading;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class FileSystemService
{
	public static string CheckPath(string? path)
	{
		if (string.IsNullOrWhiteSpace(path))
		{
			throw new ApiException("Путь не указан");
		}
		if (Os.IsLinux && (path == "~" || path.StartsWith("~/", StringComparison.Ordinal)))
			path = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + path[1..];
		return Path.GetFullPath(Os.IsLinux ? path : Shell.Expand(path));
	}

	public object Drives()
	{
		return Os.Drives().Select((Func<DriveInfo, object>)((DriveInfo d) =>
		{
			try
			{
				return new
				{
					name = d.Name,
					ready = d.IsReady,
					label = (d.IsReady ? d.VolumeLabel : ""),
					type = d.DriveType.ToString(),
					fs = (d.IsReady ? d.DriveFormat : ""),
					total = (d.IsReady ? d.TotalSize : 0),
					free = (d.IsReady ? d.AvailableFreeSpace : 0)
				};
			}
			catch
			{
				return new
				{
					name = d.Name,
					ready = false,
					label = "",
					type = d.DriveType.ToString(),
					fs = "",
					total = 0L,
					free = 0L
				};
			}
		})).ToList();
	}

	public object Places()
	{
		string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
		return new List<object>
		{
			new
			{
				name = "Домашняя",
				path = home,
				icon = "home"
			},
			new
			{
				name = "Рабочий стол",
				path = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
				icon = "monitor"
			},
			new
			{
				name = "Документы",
				path = Environment.GetFolderPath(Environment.SpecialFolder.Personal),
				icon = "file-text"
			},
			new
			{
				name = "Загрузки",
				path = Native.Downloads(),
				icon = "download"
			},
			new
			{
				name = "Изображения",
				path = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
				icon = "image"
			},
			new
			{
				name = "Музыка",
				path = Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),
				icon = "music"
			},
			new
			{
				name = "Видео",
				path = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
				icon = "video"
			}
		};
	}

	private static FsItem ToItem(FileSystemInfo i)
	{
		bool isDir = (i.Attributes & FileAttributes.Directory) != 0;
		return new FsItem(i.Name, i.FullName, isDir, isDir ? 0 : ((FileInfo)i).Length, i.LastWriteTime, i.CreationTime, isDir ? "" : i.Extension.ToLowerInvariant(), (i.Attributes & FileAttributes.Hidden) != 0, (i.Attributes & FileAttributes.ReadOnly) != 0);
	}

	public object List(string path, bool hidden)
	{
		path = CheckPath(path);
		DirectoryInfo dir = new DirectoryInfo(path);
		if (!dir.Exists)
		{
			throw new ApiException("Папка не найдена", 404);
		}
		EnumerationOptions opts = new EnumerationOptions
		{
			IgnoreInaccessible = true,
			AttributesToSkip = ((!hidden) ? (FileAttributes.Hidden | FileAttributes.System) : FileAttributes.None)
		};
		List<FsItem> items = new List<FsItem>();
		foreach (FileSystemInfo i in dir.EnumerateFileSystemInfos("*", opts))
		{
			try
			{
				items.Add(ToItem(i));
			}
			catch
			{
			}
		}
		return new
		{
			path = dir.FullName,
			parent = dir.Parent?.FullName,
			items = items
		};
	}

	public object Info(string path)
	{
		path = CheckPath(path);
		FileSystemInfo fi = (Directory.Exists(path) ? ((FileSystemInfo)new DirectoryInfo(path)) : ((FileSystemInfo)new FileInfo(path)));
		if (!fi.Exists)
		{
			throw new ApiException("Не найдено", 404);
		}
		return new
		{
			item = ToItem(fi),
			attributes = fi.Attributes.ToString(),
			accessed = fi.LastAccessTime
		};
	}

	public object FolderSize(string path, CancellationToken ct)
	{
		path = CheckPath(path);
		long size = 0L;
		long files = 0L;
		long dirs = 0L;
		EnumerationOptions opts = new EnumerationOptions
		{
			IgnoreInaccessible = true,
			RecurseSubdirectories = true,
			AttributesToSkip = FileAttributes.ReparsePoint
		};
		FileSystemEnumerable<(long, bool)> e = new FileSystemEnumerable<(long, bool)>(path, delegate(ref FileSystemEntry x)
		{
			return (len: x.Length, dir: x.IsDirectory);
		}, opts);
		foreach (var (len, dir) in e)
		{
			ct.ThrowIfCancellationRequested();
			if (dir)
			{
				dirs++;
				continue;
			}
			files++;
			size += len;
		}
		return new { size, files, dirs };
	}

	public void Mkdir(string path)
	{
		Directory.CreateDirectory(CheckPath(path));
	}

	public string NewFile(string path)
	{
		path = UniquePath(CheckPath(path));
		File.WriteAllBytes(path, default(ReadOnlySpan<byte>));
		return path;
	}

	public string Rename(string path, string newName)
	{
		path = CheckPath(path);
		if (string.IsNullOrWhiteSpace(newName) || newName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
		{
			throw new ApiException("Недопустимое имя");
		}
		string target = Path.Combine(Path.GetDirectoryName(path), newName);
		if (string.Equals(target, path, StringComparison.Ordinal))
		{
			return path;
		}
		if (Directory.Exists(path))
		{
			Directory.Move(path, target);
		}
		else
		{
			File.Move(path, target);
		}
		return target;
	}

	public void Delete(IEnumerable<string> paths, bool permanent)
	{
		List<string> list = paths.Select(CheckPath).ToList();
		if (!permanent)
		{
			Trash.Send(list);
			return;
		}
		foreach (string p in list)
		{
			if (Directory.Exists(p))
			{
				Directory.Delete(p, recursive: true);
			}
			else if (File.Exists(p))
			{
				File.Delete(p);
			}
		}
	}

	public static string UniquePath(string path)
	{
		if (!File.Exists(path) && !Directory.Exists(path))
		{
			return path;
		}
		string dir = Path.GetDirectoryName(path);
		string name = Path.GetFileNameWithoutExtension(path);
		string ext = Path.GetExtension(path);
		int i = 2;
		string p;
		while (true)
		{
			p = Path.Combine(dir, $"{name} ({i}){ext}");
			if (!File.Exists(p) && !Directory.Exists(p))
			{
				break;
			}
			i++;
		}
		return p;
	}

	public List<string> CopyMove(IEnumerable<string> paths, string dest, bool move)
	{
		dest = Path.TrimEndingDirectorySeparator(CheckPath(dest));
		var comparison = Os.IsWindows ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
		Directory.CreateDirectory(dest);
		List<string> result = new List<string>();
		foreach (string src0 in paths)
		{
			string src1 = Path.TrimEndingDirectorySeparator(CheckPath(src0));
			string target = Path.Combine(dest, Path.GetFileName(src1));
			if (string.Equals(Path.GetDirectoryName(src1), dest, comparison) && move)
			{
				continue;
			}
			if (Directory.Exists(src1) && IsInside(src1, dest))
			{
				throw new ApiException("Нельзя скопировать папку внутрь самой себя");
			}
			target = UniquePath(target);
			if (Directory.Exists(src1))
			{
				if (move && string.Equals(Path.GetPathRoot(src1), Path.GetPathRoot(dest), StringComparison.OrdinalIgnoreCase))
				{
					Directory.Move(src1, target);
				}
				else
				{
					CopyDir(src1, target);
					if (move)
					{
						Directory.Delete(src1, recursive: true);
					}
				}
			}
			else if (File.Exists(src1))
			{
				if (move)
				{
					File.Move(src1, target);
				}
				else
				{
					File.Copy(src1, target);
				}
			}
			result.Add(target);
		}
		return result;
	}

	internal static bool IsInside(string source, string destination)
	{
		if (Os.IsLinux)
		{
			// Resolve aliases before walking the directory tree.
			var resolved = Os.Run("realpath", ["-z", "--", source, destination]);
			if (resolved.Exit != 0) throw new ApiException("Не удалось проверить пути папок");
			var paths = resolved.Out.Split('\0');
			if (paths.Length < 2) throw new ApiException("Не удалось проверить пути папок");
			source = paths[0];
			destination = paths[1];
		}
		string relative = Path.GetRelativePath(source, destination);
		return !Path.IsPathRooted(relative) && relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
	}

	private static void CopyDir(string src, string dst)
	{
		Directory.CreateDirectory(dst);
		foreach (string f in Directory.EnumerateFiles(src))
		{
			File.Copy(f, Path.Combine(dst, Path.GetFileName(f)));
		}
		foreach (string d in Directory.EnumerateDirectories(src))
		{
			if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) == 0)
			{
				CopyDir(d, Path.Combine(dst, Path.GetFileName(d)));
			}
		}
	}

	public object Search(string root, string query, string? content, int limit, CancellationToken ct)
	{
		root = CheckPath(root);
		if (string.IsNullOrWhiteSpace(query) && string.IsNullOrWhiteSpace(content))
		{
			throw new ApiException("Пустой запрос");
		}
		using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
		timeout.CancelAfter(TimeSpan.FromSeconds(30L));
		bool hasMask = query.Contains('*') || query.Contains('?');
		EnumerationOptions opts = new EnumerationOptions
		{
			IgnoreInaccessible = true,
			RecurseSubdirectories = true,
			AttributesToSkip = (FileAttributes.System | FileAttributes.ReparsePoint)
		};
		List<FsItem> results = new List<FsItem>();
		int scanned = 0;
		bool truncated = false;
		try
		{
			foreach (FileSystemInfo i in new DirectoryInfo(root).EnumerateFileSystemInfos("*", opts))
			{
				timeout.Token.ThrowIfCancellationRequested();
				scanned++;
				if ((string.IsNullOrWhiteSpace(query) || (hasMask ? FileSystemName.MatchesSimpleExpression(query, i.Name) : i.Name.Contains(query, StringComparison.OrdinalIgnoreCase))) && (string.IsNullOrWhiteSpace(content) || (i is FileInfo f && f.Length <= 20971520 && FileContains(f.FullName, content))))
				{
					results.Add(ToItem(i));
					if (results.Count >= limit)
					{
						truncated = true;
						break;
					}
				}
			}
		}
		catch (OperationCanceledException) when (!ct.IsCancellationRequested)
		{
			truncated = true;
		}
		return new
		{
			items = results,
			scanned = scanned,
			truncated = truncated
		};
	}

	private static bool FileContains(string path, string needle)
	{
		try
		{
			string text = ReadTextInternal(path, 20971520L, out string _, out bool binary, out bool _);
			return !binary && text.Contains(needle, StringComparison.OrdinalIgnoreCase);
		}
		catch
		{
			return false;
		}
	}

	private static string ReadTextInternal(string path, long maxBytes, out string encodingName, out bool binary, out bool truncated)
	{
		using FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
		int len = (int)Math.Min(fs.Length, maxBytes);
		truncated = fs.Length > maxBytes;
		byte[] buf = new byte[len];
		fs.ReadExactly(buf, 0, len);
		(Encoding enc, int bom) tuple = DetectEncoding(buf);
		Encoding enc = tuple.enc;
		int bom = tuple.bom;
		encodingName = enc.WebName;
		binary = false;
		if (bom == 0 && IsBinary(buf))
		{
			binary = true;
			return "";
		}
		return enc.GetString(buf, bom, len - bom);
	}

	private static bool IsBinary(byte[] buf)
	{
		int n = Math.Min(buf.Length, 8000);
		for (int i = 0; i < n; i++)
		{
			if (buf[i] == 0)
			{
				return true;
			}
		}
		return false;
	}

	private static (Encoding enc, int bom) DetectEncoding(byte[] b)
	{
		if (b.Length >= 3 && b[0] == 239 && b[1] == 187 && b[2] == 191)
		{
			return (enc: new UTF8Encoding(encoderShouldEmitUTF8Identifier: true), bom: 3);
		}
		if (b.Length >= 2 && b[0] == byte.MaxValue && b[1] == 254)
		{
			return (enc: Encoding.Unicode, bom: 2);
		}
		if (b.Length >= 2 && b[0] == 254 && b[1] == byte.MaxValue)
		{
			return (enc: Encoding.BigEndianUnicode, bom: 2);
		}
		try
		{
			new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetCharCount(b);
			return (enc: new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), bom: 0);
		}
		catch
		{
			Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
			return (enc: Encoding.GetEncoding(1251), bom: 0);
		}
	}

	public object ReadText(string path, long maxBytes)
	{
		path = CheckPath(path);
		FileInfo fi = new FileInfo(path);
		if (!fi.Exists)
		{
			throw new ApiException("Файл не найден", 404);
		}
		string text = ReadTextInternal(path, maxBytes, out string enc, out bool binary, out bool truncated);
		return new
		{
			path = path,
			text = text,
			encoding = enc,
			binary = binary,
			truncated = truncated,
			size = fi.Length,
			modified = fi.LastWriteTime
		};
	}

	public object WriteText(string path, string text, string? encoding)
	{
		path = CheckPath(path);
		Encoding encoding2;
		if (encoding != null && (encoding == null || encoding.Length != 0) && !(encoding == "utf-8"))
		{
			encoding2 = ((!(encoding == "utf-8-bom")) ? GetEnc(encoding) : new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
		}
		else
		{
			encoding2 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
		}
		Encoding enc = encoding2;
		string dir = Path.GetDirectoryName(path);
		if (dir != null)
		{
			Directory.CreateDirectory(dir);
		}
		File.WriteAllText(path, text, enc);
		return new
		{
			path = path,
			size = new FileInfo(path).Length
		};
	}

	private static Encoding GetEnc(string name)
	{
		Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
		return Encoding.GetEncoding(name);
	}

	public object ReadBytes(string path, long offset, int length)
	{
		path = CheckPath(path);
		length = Math.Clamp(length, 1, 1048576);
		using FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
		offset = Math.Clamp(offset, 0L, Math.Max(0L, fs.Length - 1));
		fs.Position = offset;
		byte[] buf = new byte[(int)Math.Min(length, fs.Length - offset)];
		fs.ReadExactly(buf);
		return new
		{
			offset = offset,
			size = fs.Length,
			base64 = Convert.ToBase64String(buf)
		};
	}

	public object ZipEntries(string path)
	{
		using ZipArchive zip = ZipFile.OpenRead(CheckPath(path));
		return zip.Entries.Select((ZipArchiveEntry e) => new
		{
			name = e.FullName,
			size = e.Length,
			compressed = e.CompressedLength,
			modified = e.LastWriteTime
		}).ToList();
	}

	public void Reveal(string path)
	{
		path = CheckPath(path);
		if (Os.IsLinux)
		{
			OmniDesk.Linux.LinuxDesktop.Reveal(path);
			return;
		}
		Process.Start("explorer.exe", File.Exists(path) ? ("/select,\"" + path + "\"") : ("\"" + path + "\""));
	}
}
