using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using OmniDesk.Core;
using OmniDesk.Services.Messenger;

namespace OmniDesk.Services.Media;

public sealed class FileCrypt(EventHub hub)
{
	public sealed record Result(string Output, long Size);

	private static readonly byte[] Magic = "OMNIENC1"u8.ToArray();

	private const int Chunk = 1048576;

	private const int MemKb = 65536;

	private const int Iters = 3;

	private static byte[] Nonce(byte[] baseNonce, long index, bool last)
	{
		byte[] n = (byte[])baseNonce.Clone();
		ulong ctr = BinaryPrimitives.ReadUInt64BigEndian(n.AsSpan(4)) ^ (ulong)index;
		BinaryPrimitives.WriteUInt64BigEndian(n.AsSpan(4), ctr);
		if (last)
		{
			n[0] ^= 128;
		}
		return n;
	}

	private static byte[] Aad(long index, bool last)
	{
		byte[] a = new byte[9];
		BinaryPrimitives.WriteInt64BigEndian(a, index);
		a[8] = (last ? ((byte)1) : ((byte)0));
		return a;
	}

	private static string Unique(string path)
	{
		if (!File.Exists(path) && !Directory.Exists(path))
		{
			return path;
		}
		string dir = Path.GetDirectoryName(path);
		string stem = Path.GetFileNameWithoutExtension(path);
		string ext = Path.GetExtension(path);
		int i = 2;
		string p;
		while (true)
		{
			p = Path.Combine(dir, $"{stem} ({i}){ext}");
			if (!File.Exists(p) && !Directory.Exists(p))
			{
				break;
			}
			i++;
		}
		return p;
	}

	private void Progress(string id, long done, long total, string stage)
	{
		hub.Publish("crypt.progress", new
		{
			id = id,
			done = done,
			total = total,
			stage = stage,
			percent = ((total > 0) ? Math.Round((double)done * 100.0 / (double)total, 1) : 0.0)
		});
	}

	public async Task<Result> Encrypt(string path, string password, bool deleteOriginal, string? id, CancellationToken ct)
	{
		path = FileSystemService.CheckPath(path);
		if (password.Length < 6)
		{
			throw new ApiException("Пароль — минимум 6 символов");
		}
		bool isDir = Directory.Exists(path);
		if (!isDir && !File.Exists(path))
		{
			throw new ApiException("Файл не найден", 404);
		}
		if (!isDir && path.EndsWith(".omnienc", StringComparison.OrdinalIgnoreCase))
		{
			throw new ApiException("Файл уже зашифрован");
		}
		if (id == null)
		{
			id = Guid.NewGuid().ToString("N").Substring(0, 8);
		}
		string name = Path.GetFileName(path.TrimEnd('\\'));
		string source = path;
		string tempZip = null;
		if (isDir)
		{
			Progress(id, 0L, 0L, "Упаковка папки…");
			tempZip = Path.Combine(Path.GetTempPath(), $"omnienc-{Guid.NewGuid():N}.zip");
			await Task.Run(() =>
			{
				ZipFile.CreateFromDirectory(path, tempZip, CompressionLevel.Fastest, includeBaseDirectory: true);
			}, ct);
			source = tempZip;
		}
		string output = Unique(Path.Combine(Path.GetDirectoryName(path.TrimEnd('\\')), name + ".omnienc"));
		byte[] salt = RandomNumberGenerator.GetBytes(16);
		byte[] baseNonce = RandomNumberGenerator.GetBytes(12);
		Progress(id, 0L, 0L, "Готовлю ключ…");
		byte[] key = await Task.Run(() => MsgCrypto.Argon2(password, salt), ct);
		try
		{
			FileStream dst;
			AesGcm gcm;
			long index;
			await using (FileStream src = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 1048576, useAsync: true))
			{
				dst = new FileStream(output + ".part", FileMode.Create, FileAccess.Write, FileShare.None, 1048576, useAsync: true);
				try
				{
					gcm = new AesGcm(key, 16);
					try
					{
						await dst.WriteAsync(Magic, ct);
						byte[] hdr = new byte[8];
						BinaryPrimitives.WriteInt32BigEndian(hdr, 65536);
						BinaryPrimitives.WriteInt32BigEndian(hdr.AsSpan(4), 3);
						await dst.WriteAsync(hdr, ct);
						await dst.WriteAsync(salt, ct);
						await dst.WriteAsync(baseNonce, ct);
						index = 0L;
						byte[] meta = JsonSerializer.SerializeToUtf8Bytes(new
						{
							name = name,
							dir = isDir,
							size = src.Length,
							created = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
						});
						long total = src.Length;
						await WriteBlock(meta, meta.Length, total == 0);
						byte[] buf = new byte[1048576];
						byte[] next = new byte[1048576];
						int n = await ReadFull(src, buf, ct);
						long done = 0L;
						while (n > 0)
						{
							int m = await ReadFull(src, next, ct);
							await WriteBlock(buf, n, m == 0);
							done += n;
							if (index % 16 == 0L)
							{
								Progress(id, done, total, "Шифрование…");
							}
							byte[] array = next;
							next = buf;
							buf = array;
							n = m;
						}
						await dst.FlushAsync(ct);
					}
					finally
					{
						if (gcm != null)
						{
							((IDisposable)gcm).Dispose();
						}
					}
				}
				finally
				{
					if (dst != null)
					{
						await dst.DisposeAsync();
					}
				}
			}
			async Task WriteBlock(byte[] plain, int len, bool last)
			{
				byte[] cipher = new byte[len];
				byte[] tag = new byte[16];
				gcm.Encrypt(Nonce(baseNonce, index, last), plain.AsSpan(0, len), cipher, tag, Aad(index, last));
				byte[] lenBuf = new byte[4];
				BinaryPrimitives.WriteInt32BigEndian(lenBuf, len);
				await dst.WriteAsync(lenBuf, ct);
				await dst.WriteAsync(cipher, ct);
				await dst.WriteAsync(tag, ct);
				index++;
			}
		}
		catch
		{
			try
			{
				File.Delete(output + ".part");
			}
			catch
			{
			}
			throw;
		}
		finally
		{
			CryptographicOperations.ZeroMemory(key);
			if (tempZip != null)
			{
				try
				{
					File.Delete(tempZip);
				}
				catch
				{
				}
			}
		}
		File.Move(output + ".part", output);
		if (deleteOriginal)
		{
			await Task.Run(() =>
			{
				Wipe(path);
			}, ct);
		}
		Progress(id, 1L, 1L, "Готово");
		return new Result(output, new FileInfo(output).Length);
	}

	private static async Task<int> ReadFull(Stream s, byte[] buf, CancellationToken ct)
	{
		int n;
		int r;
		for (n = 0; n < buf.Length; n += r)
		{
			r = await s.ReadAsync(buf.AsMemory(n), ct);
			if (r == 0)
			{
				break;
			}
		}
		return n;
	}

	public async Task<Result> Decrypt(string path, string password, string? id, CancellationToken ct)
	{
		path = FileSystemService.CheckPath(path);
		if (!File.Exists(path))
		{
			throw new ApiException("Файл не найден", 404);
		}
		if (id == null)
		{
			id = Guid.NewGuid().ToString("N").Substring(0, 8);
		}
		FileStream src = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1048576, useAsync: true);
		byte[] baseNonce;
		AesGcm gcm;
		long index;
		Result result;
		try
		{
			byte[] head = new byte[44];
			if (await ReadFull(src, head, ct) != head.Length || !((ReadOnlySpan<byte>)head.AsSpan(0, 8)).SequenceEqual((ReadOnlySpan<byte>)Magic))
			{
				throw new ApiException("Это не файл, зашифрованный OmniDesk");
			}
			int mem = BinaryPrimitives.ReadInt32BigEndian(head.AsSpan(8));
			int iters = BinaryPrimitives.ReadInt32BigEndian(head.AsSpan(12));
			bool flag = ((mem < 8192 || mem > 2097152) ? true : false);
			bool flag2 = flag;
			bool flag3 = flag2;
			if (!flag3)
			{
				bool flag4 = ((iters < 1 || iters > 20) ? true : false);
				flag3 = flag4;
			}
			if (flag3)
			{
				throw new ApiException("Повреждённый заголовок файла");
			}
			byte[] salt = head.AsSpan(16, 16).ToArray();
			baseNonce = head.AsSpan(32, 12).ToArray();
			Progress(id, 0L, 0L, "Проверяю пароль…");
			byte[] key = await Task.Run(() => MsgCrypto.Argon2(password, salt, mem, iters), ct);
			gcm = new AesGcm(key, 16);
			try
			{
				index = 0L;
				bool isDir;
				long total;
				string output;
				string tmp;
				try
				{
					(byte[], bool) metaBlock = (await ReadBlock()) ?? throw new ApiException("Файл пуст");
					JsonElement meta = JsonDocument.Parse(metaBlock.Item1).RootElement;
					string name = string.Concat((meta.GetProperty("name").GetString() ?? "file").Select((char c) => (!Path.GetInvalidFileNameChars().Contains(c)) ? c : '_'));
					isDir = meta.TryGetProperty("dir", out var d) && d.GetBoolean();
					total = (meta.TryGetProperty("size", out var sz) ? sz.GetInt64() : 0);
					output = Unique(Path.Combine(Path.GetDirectoryName(path), name));
					tmp = (isDir ? Path.Combine(Path.GetTempPath(), $"omnienc-{Guid.NewGuid():N}.zip") : (output + ".part"));
					bool lastSeen = metaBlock.Item2;
					await using (FileStream dst = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 1048576, useAsync: true))
					{
						long done = 0L;
						while (!lastSeen)
						{
							(byte[] Data, bool Last) b = (await ReadBlock()) ?? throw new ApiException("Файл обрезан — расшифровать нельзя");
							await dst.WriteAsync(b.Data, ct);
							done += b.Data.Length;
							lastSeen = b.Last;
							if (index % 16 == 0L)
							{
								Progress(id, done, total, "Расшифровка…");
							}
						}
					}
					if (await src.ReadAsync(new byte[1], ct) != 0)
					{
						throw new ApiException("После конца файла лишние данные — файл изменён");
					}
				}
				finally
				{
					CryptographicOperations.ZeroMemory(key);
				}
				try
				{
					if (isDir)
					{
						Progress(id, total, total, "Распаковка…");
						string target = Unique(output);
						string stage = target + ".unpacking";
						await Task.Run(() =>
						{
							ZipFile.ExtractToDirectory(tmp, stage);
						}, ct);
						string[] inner = Directory.GetDirectories(stage);
						if (inner.Length == 1 && Directory.GetFiles(stage).Length == 0)
						{
							Directory.Move(inner[0], target);
							Directory.Delete(stage, recursive: true);
						}
						else
						{
							Directory.Move(stage, target);
						}
						output = target;
					}
					else
					{
						File.Move(tmp, output);
					}
				}
				finally
				{
					if (isDir)
					{
						try
						{
							File.Delete(tmp);
						}
						catch
						{
						}
					}
				}
				Progress(id, 1L, 1L, "Готово");
				result = new Result(output, isDir ? 0 : new FileInfo(output).Length);
			}
			finally
			{
				if (gcm != null)
				{
					((IDisposable)gcm).Dispose();
				}
			}
		}
		finally
		{
			if (src != null)
			{
				await src.DisposeAsync();
			}
		}
		return result;
		async Task<(byte[] Data, bool Last)?> ReadBlock()
		{
			byte[] lenBuf = new byte[4];
			if (await ReadFull(src, lenBuf, ct) != 4)
			{
				return null;
			}
			int len = BinaryPrimitives.ReadInt32BigEndian(lenBuf);
			if ((len < 0 || len > 1048576) ? true : false)
			{
				throw new ApiException("Файл повреждён");
			}
			byte[] cipher = new byte[len];
			byte[] tag = new byte[16];
			bool flag5 = await ReadFull(src, cipher, ct) != len;
			bool flag6 = flag5;
			if (!flag6)
			{
				flag6 = await ReadFull(src, tag, ct) != 16;
			}
			if (flag6)
			{
				throw new ApiException("Файл обрезан — расшифровать нельзя");
			}
			byte[] plain = new byte[len];
			bool[] array = new bool[2] { false, true };
			foreach (bool last in array)
			{
				try
				{
					gcm.Decrypt(Nonce(baseNonce, index, last), cipher, tag, plain, Aad(index, last));
					index++;
					return (plain, last);
				}
				catch (AuthenticationTagMismatchException)
				{
				}
			}
			throw new ApiException((index == 0L) ? "Неверный пароль" : "Файл повреждён или изменён");
		}
	}

	private static void Wipe(string path)
	{
		if (Directory.Exists(path))
		{
			foreach (string f in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
			{
				One(f);
			}
			try
			{
				Directory.Delete(path, recursive: true);
				return;
			}
			catch
			{
				return;
			}
		}
		One(path);
		static void One(string text)
		{
			try
			{
				long len = new FileInfo(text).Length;
				using (FileStream fs = new FileStream(text, FileMode.Open, FileAccess.Write, FileShare.None))
				{
					byte[] zero = new byte[Math.Min(1048576L, Math.Max(1L, len))];
					for (long w = 0L; w < len; w += zero.Length)
					{
						fs.Write(zero, 0, (int)Math.Min(zero.Length, len - w));
					}
					fs.Flush(flushToDisk: true);
				}
				File.Delete(text);
			}
			catch (Exception ex)
			{
				Log.Info("Шифрование: не удалось удалить " + text + ": " + ex.Message);
			}
		}
	}
}
