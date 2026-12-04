using System;
using System.Buffers.Binary;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using OmniDesk.Core;

namespace OmniDesk.Services.BrowserBackup;

public static class BackupCrypto
{
	private sealed class EncryptingStream(Stream output, byte[] key, byte[] baseNonce, byte[] header, int chunk) : Stream
	{
		private readonly AesGcm _aes = new AesGcm(key, 16);

		private readonly byte[] _buf = new byte[chunk];

		private readonly byte[] _enc = new byte[chunk + 16];

		private int _filled;

		private long _index;

		private long _position;

		private bool _closed;

		public override bool CanRead => false;

		public override bool CanSeek => false;

		public override bool CanWrite => !_closed;

		public override long Length
		{
			get
			{
				throw new NotSupportedException();
			}
		}

		public override long Position
		{
			get
			{
				return _position;
			}
			set
			{
				throw new NotSupportedException();
			}
		}

		private void Emit(bool final)
		{
			Span<byte> nonce = stackalloc byte[12];
			ChunkParams(baseNonce, header, _index, final, nonce, out byte[] aad);
			_aes.Encrypt(nonce, _buf.AsSpan(0, _filled), _enc.AsSpan(0, _filled), _enc.AsSpan(_filled, 16), aad);
			output.Write(_enc, 0, _filled + 16);
			_index++;
			_filled = 0;
		}

		public override void Write(byte[] buffer, int offset, int count)
		{
			Write(buffer.AsSpan(offset, count));
		}

		public override void Write(ReadOnlySpan<byte> data)
		{
			if (_closed)
			{
				throw new ObjectDisposedException("EncryptingStream");
			}
			while (data.Length > 0)
			{
				if (_filled == chunk)
				{
					Emit(final: false);
				}
				int n = Math.Min(chunk - _filled, data.Length);
				data.Slice(0, n).CopyTo(_buf.AsSpan(_filled));
				_filled += n;
				_position += n;
				int num = n;
				data = data.Slice(num, data.Length - num);
			}
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing && !_closed)
			{
				_closed = true;
				Emit(final: true);
				output.Flush();
				_aes.Dispose();
				CryptographicOperations.ZeroMemory(_buf);
			}
			base.Dispose(disposing);
		}

		public override void Flush()
		{
		}

		public override int Read(byte[] buffer, int offset, int count)
		{
			throw new NotSupportedException();
		}

		public override long Seek(long offset, SeekOrigin origin)
		{
			throw new NotSupportedException();
		}

		public override void SetLength(long value)
		{
			throw new NotSupportedException();
		}
	}

	private sealed class DecryptingStream : Stream
	{
		private readonly FileStream _fs;

		private readonly AesGcm _aes;

		private readonly byte[] _nonce;

		private readonly byte[] _header;

		private readonly byte[] _plain;

		private readonly byte[] _enc;

		private readonly int _chunk;

		private readonly long _count;

		private readonly long _length;

		private readonly long _dataStart;

		private long _position;

		private long _loaded = -1L;

		private int _loadedLen;

		public override long Position
		{
			get
			{
				return _position;
			}
			set
			{
				if (value < 0)
				{
					throw new IOException("Seek before begin");
				}
				_position = value;
			}
		}

		public override bool CanRead => true;

		public override bool CanSeek => true;

		public override bool CanWrite => false;

		public override long Length => _length;

		public DecryptingStream(FileStream fs, byte[] key, byte[] nonce, byte[] header, int chunk)
		{
			_fs = fs;
			_aes = new AesGcm(key, 16);
			_nonce = nonce;
			_header = header;
			_chunk = chunk;
			_plain = new byte[chunk];
			_enc = new byte[chunk + 16];
			_dataStart = header.Length;
			long data = fs.Length - _dataStart;
			long enc = (long)chunk + 16L;
			_count = (data + enc - 1) / enc;
			long last = data - (_count - 1) * enc;
			if (_count == 0L || last < 16)
			{
				throw new ApiException("Архив повреждён или обрезан");
			}
			_length = (_count - 1) * chunk + (last - 16);
		}

		public void Verify()
		{
			try
			{
				Load(0L);
			}
			catch (ApiException)
			{
				throw new ApiException("Неверный пароль или архив повреждён");
			}
		}

		private void Load(long index)
		{
			if (_loaded != index)
			{
				bool final = index == _count - 1;
				int encLen = (int)(final ? (_fs.Length - _dataStart - index * ((long)_chunk + 16L)) : (_chunk + 16));
				_fs.Position = _dataStart + index * ((long)_chunk + 16L);
				_fs.ReadExactly(_enc, 0, encLen);
				Span<byte> nonce = stackalloc byte[12];
				ChunkParams(_nonce, _header, index, final, nonce, out byte[] aad);
				int len = encLen - 16;
				try
				{
					_aes.Decrypt(nonce, _enc.AsSpan(0, len), _enc.AsSpan(len, 16), _plain.AsSpan(0, len), aad);
				}
				catch (CryptographicException)
				{
					_loaded = -1L;
					throw new ApiException((index == 0L) ? "Неверный пароль или архив повреждён" : "Архив повреждён (не сходится контрольная сумма блока)");
				}
				_loaded = index;
				_loadedLen = len;
			}
		}

		public override int Read(byte[] buffer, int offset, int count)
		{
			return Read(buffer.AsSpan(offset, count));
		}

		public override int Read(Span<byte> dest)
		{
			if (_position >= _length || dest.Length == 0)
			{
				return 0;
			}
			long idx = _position / _chunk;
			Load(idx);
			int off = (int)(_position - idx * _chunk);
			int n = Math.Min(dest.Length, _loadedLen - off);
			_plain.AsSpan(off, n).CopyTo(dest);
			_position += n;
			return n;
		}

		public override long Seek(long offset, SeekOrigin origin)
		{
			return Position = origin switch
			{
				SeekOrigin.Begin => offset, 
				SeekOrigin.Current => _position + offset, 
				_ => _length + offset, 
			};
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				_aes.Dispose();
				_fs.Dispose();
				CryptographicOperations.ZeroMemory(_plain);
			}
			base.Dispose(disposing);
		}

		public override void Flush()
		{
		}

		public override void SetLength(long value)
		{
			throw new NotSupportedException();
		}

		public override void Write(byte[] buffer, int offset, int count)
		{
			throw new NotSupportedException();
		}
	}

	private static readonly byte[] Magic = "OMNIBAK1"u8.ToArray();

	private const int Tag = 16;

	public static byte[] DeriveKey(string password, byte[] salt, int iter)
	{
		return Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, iter, HashAlgorithmName.SHA256, 32);
	}

	public static Stream CreateWriter(Stream output, string password, BackupHeader h)
	{
		byte[] salt = RandomNumberGenerator.GetBytes(16);
		byte[] nonce = RandomNumberGenerator.GetBytes(12);
		h.Salt = Convert.ToBase64String(salt);
		h.Nonce = Convert.ToBase64String(nonce);
		byte[] json = JsonSerializer.SerializeToUtf8Bytes(h, Json.Options);
		byte[] header = new byte[Magic.Length + 4 + json.Length];
		Magic.CopyTo(header, 0);
		BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(Magic.Length), (uint)json.Length);
		json.CopyTo(header, Magic.Length + 4);
		output.Write(header);
		return new EncryptingStream(output, DeriveKey(password, salt, h.Iter), nonce, header, h.Chunk);
	}

	public static BackupHeader ReadHeader(string path)
	{
		byte[] headerBytes;
		return ReadHeader(path, out headerBytes);
	}

	private static BackupHeader ReadHeader(string path, out byte[] headerBytes)
	{
		using FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
		return ReadHeader(fs, out headerBytes);
	}

	private static BackupHeader ReadHeader(Stream fs, out byte[] headerBytes)
	{
		Span<byte> pre = stackalloc byte[12];
		if (fs.ReadAtLeast(pre, 12, throwOnEndOfStream: false) < 12 || !((ReadOnlySpan<byte>)pre.Slice(0, 8)).SequenceEqual((ReadOnlySpan<byte>)Magic))
		{
			throw new ApiException("Это не архив бэкапа OmniDesk (.omnibak)");
		}
		int len = (int)BinaryPrimitives.ReadUInt32LittleEndian(pre.Slice(8, pre.Length - 8));
		if (len <= 0 || len > 65536)
		{
			throw new ApiException("Повреждённый заголовок архива");
		}
		headerBytes = new byte[12 + len];
		pre.CopyTo(headerBytes);
		fs.ReadExactly(headerBytes, 12, len);
		BackupHeader h = JsonSerializer.Deserialize<BackupHeader>(headerBytes.AsSpan(12), Json.Options) ?? throw new ApiException("Повреждённый заголовок архива");
		if (h.V != 1 || h.Kdf != "pbkdf2-sha256")
		{
			throw new ApiException("Архив создан более новой версией OmniDesk");
		}
		return h;
	}

	public static Stream OpenReader(string path, string password)
	{
		FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.RandomAccess);
		try
		{
			BackupHeader h = ReadHeader(fs, out byte[] header);
			byte[] key = DeriveKey(password, Convert.FromBase64String(h.Salt), h.Iter);
			DecryptingStream s = new DecryptingStream(fs, key, Convert.FromBase64String(h.Nonce), header, h.Chunk);
			s.Verify();
			return s;
		}
		catch
		{
			fs.Dispose();
			throw;
		}
	}

	private static void ChunkParams(byte[] baseNonce, byte[] header, long index, bool final, Span<byte> nonce, out byte[] aad)
	{
		baseNonce.CopyTo(nonce);
		ulong ctr = BinaryPrimitives.ReadUInt64BigEndian(nonce.Slice(4, nonce.Length - 4)) ^ (ulong)index;
		BinaryPrimitives.WriteUInt64BigEndian(nonce.Slice(4, nonce.Length - 4), ctr);
		aad = new byte[header.Length + 9];
		header.CopyTo(aad, 0);
		BinaryPrimitives.WriteInt64BigEndian(aad.AsSpan(header.Length), index);
		aad[^1] = (final ? ((byte)1) : ((byte)0));
	}
}
