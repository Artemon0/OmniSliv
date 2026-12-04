using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.IO.Hashing;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class FileToolsService
{
	public sealed record RenameRequest(List<string> Paths, string? Find, string? Replace, bool Regex, string? Template, string? CaseMode, int Start = 1, int Pad = 0);

	public sealed record RenameItem(string Path, string NewName);

	public async Task<object> Hash(string path, CancellationToken ct)
	{
		path = FileSystemService.CheckPath(path);
		using (IncrementalHash md5 = IncrementalHash.CreateHash(HashAlgorithmName.MD5))
		{
			using IncrementalHash sha1 = IncrementalHash.CreateHash(HashAlgorithmName.SHA1);
			using IncrementalHash sha256 = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
			using IncrementalHash sha512 = IncrementalHash.CreateHash(HashAlgorithmName.SHA512);
			Crc32 crc = new Crc32();
			XxHash64 xx = new XxHash64();
			byte[] buf = new byte[1048576];
			object result;
			await using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1048576, useAsync: true))
			{
				int n;
				while ((n = await fs.ReadAsync(buf, ct)) > 0)
				{
					Span<byte> span = buf.AsSpan(0, n);
					md5.AppendData(span);
					sha1.AppendData(span);
					sha256.AppendData(span);
					sha512.AppendData(span);
					crc.Append(span);
					xx.Append(span);
				}
				result = new
				{
					path = path,
					size = fs.Length,
					md5 = Hex(md5.GetHashAndReset()),
					sha1 = Hex(sha1.GetHashAndReset()),
					sha256 = Hex(sha256.GetHashAndReset()),
					sha512 = Hex(sha512.GetHashAndReset()),
					crc32 = Hex(crc.GetHashAndReset().Reverse().ToArray()),
					xxh64 = Hex(xx.GetHashAndReset())
				};
			}
			return result;
		}
		static string Hex(byte[] b)
		{
			return Convert.ToHexString(b).ToLowerInvariant();
		}
	}

	public List<object> RenamePreview(RenameRequest r)
	{
		List<object> res = new List<object>();
		int i = r.Start;
		foreach (string p0 in r.Paths)
		{
			string p1 = FileSystemService.CheckPath(p0);
			bool isDir = Directory.Exists(p1);
			string name = (isDir ? Path.GetFileName(p1) : Path.GetFileNameWithoutExtension(p1));
			string ext = (isDir ? "" : Path.GetExtension(p1));
			if (!string.IsNullOrEmpty(r.Find))
			{
				name = (r.Regex ? Regex.Replace(name, r.Find, r.Replace ?? "") : name.Replace(r.Find, r.Replace ?? "", StringComparison.OrdinalIgnoreCase));
			}
			if (!string.IsNullOrWhiteSpace(r.Template))
			{
				string n = i.ToString().PadLeft(r.Pad, '0');
				DateTime mod = File.GetLastWriteTime(p1);
				name = r.Template.Replace("{name}", name).Replace("{n}", n).Replace("{date}", mod.ToString("yyyy-MM-dd"))
					.Replace("{parent}", Path.GetFileName(Path.GetDirectoryName(p1)) ?? "")
					.Replace("{ext}", ext.TrimStart('.'));
			}
			name = r.CaseMode switch
			{
				"lower" => name.ToLowerInvariant(), 
				"upper" => name.ToUpperInvariant(), 
				"title" => CultureInfo.CurrentCulture.TextInfo.ToTitleCase(name.ToLower()), 
				_ => name, 
			};
			if (r.CaseMode == "lowerext")
			{
				ext = ext.ToLowerInvariant();
			}
			res.Add(new
			{
				path = p1,
				oldName = Path.GetFileName(p1),
				newName = name + ext
			});
			i++;
		}
		return res;
	}

	public object RenameApply(List<RenameItem> items)
	{
		int done = 0;
		List<string> errors = new List<string>();
		foreach (RenameItem it in items)
		{
			try
			{
				string p = FileSystemService.CheckPath(it.Path);
				string target = Path.Combine(Path.GetDirectoryName(p), it.NewName);
				if (string.Equals(p, target, StringComparison.Ordinal))
				{
					continue;
				}
				if (string.Equals(p, target, StringComparison.OrdinalIgnoreCase))
				{
					string tmp = p + ".~ren";
					if (Directory.Exists(p))
					{
						Directory.Move(p, tmp);
						Directory.Move(tmp, target);
					}
					else
					{
						File.Move(p, tmp);
						File.Move(tmp, target);
					}
				}
				else if (Directory.Exists(p))
				{
					Directory.Move(p, FileSystemService.UniquePath(target));
				}
				else
				{
					File.Move(p, FileSystemService.UniquePath(target));
				}
				done++;
			}
			catch (Exception ex)
			{
				errors.Add(it.Path + ": " + ex.Message);
			}
		}
		return new { done, errors };
	}

	public string Zip(List<string> paths, string dest)
	{
		dest = FileSystemService.UniquePath(FileSystemService.CheckPath(dest));
		using ZipArchive zip = ZipFile.Open(dest, ZipArchiveMode.Create);
		foreach (string p0 in paths)
		{
			string p1 = FileSystemService.CheckPath(p0);
			if (File.Exists(p1))
			{
				zip.CreateEntryFromFile(p1, Path.GetFileName(p1), CompressionLevel.Optimal);
			}
			else
			{
				if (!Directory.Exists(p1))
				{
					continue;
				}
				string baseDir = Path.GetDirectoryName(p1.TrimEnd('\\'));
				foreach (string f in Directory.EnumerateFiles(p1, "*", new EnumerationOptions
				{
					RecurseSubdirectories = true,
					IgnoreInaccessible = true
				}))
				{
					zip.CreateEntryFromFile(f, Path.GetRelativePath(baseDir, f).Replace('\\', '/'), CompressionLevel.Optimal);
				}
			}
		}
		return dest;
	}

	public string Unzip(string path, string? dest)
	{
		path = FileSystemService.CheckPath(path);
		dest = (string.IsNullOrWhiteSpace(dest) ? FileSystemService.UniquePath(Path.Combine(Path.GetDirectoryName(path), Path.GetFileNameWithoutExtension(path))) : FileSystemService.CheckPath(dest));
		ZipFile.ExtractToDirectory(path, dest, overwriteFiles: false);
		return dest;
	}

	public object Split(string path, int partMb)
	{
		path = FileSystemService.CheckPath(path);
		if (partMb < 1)
		{
			throw new ApiException("Размер части должен быть ≥ 1 МБ");
		}
		long partSize = (long)partMb * 1024L * 1024;
		List<string> parts = new List<string>();
		using FileStream src = File.OpenRead(path);
		byte[] buf = new byte[1048576];
		int idx = 1;
		while (src.Position < src.Length)
		{
			string partPath = $"{path}.{idx:000}";
			using (FileStream dst = File.Create(partPath))
			{
				int n;
				for (long written = 0L; written < partSize; written += n)
				{
					n = src.Read(buf, 0, (int)Math.Min(buf.Length, partSize - written));
					if (n == 0)
					{
						break;
					}
					dst.Write(buf, 0, n);
				}
			}
			parts.Add(partPath);
			idx++;
		}
		return new { parts };
	}

	public string Join(string firstPart, string? dest)
	{
		firstPart = FileSystemService.CheckPath(firstPart);
		Match m = Regex.Match(firstPart, "^(.*)\\.(\\d{3})$");
		if (!m.Success)
		{
			throw new ApiException("Выберите первую часть файла (*.001)");
		}
		string baseName = m.Groups[1].Value;
		dest = FileSystemService.UniquePath(string.IsNullOrWhiteSpace(dest) ? baseName : FileSystemService.CheckPath(dest));
		using FileStream dst = File.Create(dest);
		int i = 1;
		while (true)
		{
			string part = $"{baseName}.{i:000}";
			if (!File.Exists(part))
			{
				break;
			}
			using (FileStream src = File.OpenRead(part))
			{
				src.CopyTo(dst);
			}
			i++;
		}
		return dest;
	}
}
