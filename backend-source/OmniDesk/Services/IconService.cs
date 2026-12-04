using System;
using System.Buffers.Binary;
using System.CodeDom.Compiler;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.IO.Hashing;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class IconService : IDisposable
{
	private struct Size
	{
		public int Cx;

		public int Cy;
	}

	private struct Bitmap
	{
		public int Type;

		public int Width;

		public int Height;

		public int WidthBytes;

		public ushort Planes;

		public ushort BitsPixel;

		public nint Bits;
	}

	private struct BitmapInfoHeader
	{
		public int Size;

		public int Width;

		public int Height;

		public short Planes;

		public short BitCount;

		public int Compression;

		public int SizeImage;

		public int XPelsPerMeter;

		public int YPelsPerMeter;

		public int ClrUsed;

		public int ClrImportant;
	}

	[ComImport]
	[Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b")]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	private interface IShellItemImageFactory
	{
		[PreserveSig]
		int GetImage(Size size, int flags, out nint hbitmap);
	}

	private static readonly HashSet<string> PerFile = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		".exe", ".lnk", ".url", ".ico", ".cur", ".ani", ".scr", ".cpl", ".msc", ".appref-ms",
		".website"
	};

	private const int MaxCache = 4000;

	private readonly BlockingCollection<(string Path, int Size, bool Thumb, TaskCompletionSource<byte[]?> Done)> _queue = new BlockingCollection<(string, int, bool, TaskCompletionSource<byte[]>)>();

	private readonly ConcurrentDictionary<string, byte[]?> _cache = new ConcurrentDictionary<string, byte[]>();

	private readonly Thread _thread;

	private readonly ConcurrentDictionary<string, byte[]?> _thumbs = new ConcurrentDictionary<string, byte[]>();

	private const int SiigbfBiggerSizeOk = 1;

	private const int SiigbfIconOnly = 4;

	private const int SiigbfThumbnailOnly = 8;

	public IconService()
	{
		_thread = new Thread(Loop)
		{
			IsBackground = true,
			Name = "icons"
		};
		if (OperatingSystem.IsWindows())
		{
			_thread.SetApartmentState(ApartmentState.STA);
		}
		_thread.Start();
	}

	public async Task<byte[]?> Get(string path, int size)
	{
		int num;
		if (size <= 32)
		{
			if (size <= 16)
			{
				num = 16;
			}
			else
			{
				num = ((size > 24) ? 32 : 24);
			}
		}
		else if (size <= 64)
		{
			num = ((size > 48) ? 64 : 48);
		}
		else
		{
			num = ((size > 96) ? 256 : 96);
		}
		size = num;
		bool dir = Directory.Exists(path);
		if (!dir && !File.Exists(path))
		{
			throw new ApiException("Файл не найден", 404);
		}
		string ext = (dir ? "<dir>" : Path.GetExtension(path));
		string key = ((dir || PerFile.Contains(ext) || ext.Length == 0) ? $"{path}|{size}|{(dir ? Directory.GetLastWriteTimeUtc(path) : File.GetLastWriteTimeUtc(path)).Ticks}" : $"{ext.ToLowerInvariant()}|{size}");
		if (_cache.TryGetValue(key, out byte[] hit))
		{
			return hit;
		}
		TaskCompletionSource<byte[]> tcs = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
		_queue.Add((path, size, false, tcs));
		byte[] png = await tcs.Task;
		if (_cache.Count > 4000)
		{
			_cache.Clear();
		}
		_cache[key] = png;
		return png;
	}

	public async Task<byte[]?> Thumbnail(string path, int size = 256)
	{
		if (!File.Exists(path))
		{
			return null;
		}
		string key = $"{path}|{size}|{File.GetLastWriteTimeUtc(path).Ticks}";
		if (_thumbs.TryGetValue(key, out byte[] hit))
		{
			return hit;
		}
		TaskCompletionSource<byte[]> tcs = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
		_queue.Add((path, size, true, tcs));
		byte[] png = await tcs.Task;
		if (_thumbs.Count > 300)
		{
			_thumbs.Clear();
		}
		_thumbs[key] = png;
		return png;
	}

	private void Loop()
	{
		foreach (var (path, size, thumb, done) in _queue.GetConsumingEnumerable())
		{
			try
			{
				done.SetResult(Extract(path, size, thumb));
			}
			catch (Exception ex)
			{
				Log.Info("Значок не получен (" + path + "): " + ex.Message);
				done.SetResult(null);
			}
		}
	}

	private static byte[]? Extract(string path, int size, bool thumb = false)
	{
		Guid iid = typeof(IShellItemImageFactory).GUID;
		if (SHCreateItemFromParsingName(path, 0, ref iid, out IShellItemImageFactory factory) != 0 || factory == null)
		{
			return null;
		}
		try
		{
			if (factory.GetImage(new Size
			{
				Cx = size,
				Cy = size
			}, (thumb ? 8 : 4) | 1, out var hbm) != 0 || hbm == 0)
			{
				return null;
			}
			try
			{
				return ToPng(hbm, size);
			}
			finally
			{
				DeleteObject(hbm);
			}
		}
		finally
		{
			Marshal.FinalReleaseComObject(factory);
		}
	}

	private static byte[]? ToPng(nint hbm, int want)
	{
		Bitmap bm = default;
		if (GetObjectW(hbm, Marshal.SizeOf<Bitmap>(), ref bm) == 0 || bm.Width <= 0 || bm.Height <= 0)
		{
			return null;
		}
		int w = bm.Width;
		int h = Math.Abs(bm.Height);
		BitmapInfoHeader info = new BitmapInfoHeader
		{
			Size = Marshal.SizeOf<BitmapInfoHeader>(),
			Width = w,
			Height = -h,
			Planes = 1,
			BitCount = 32
		};
		byte[] px = new byte[w * h * 4];
		nint dc = GetDC(0);
		try
		{
			if (GetDIBits(dc, hbm, 0u, (uint)h, px, ref info, 0u) == 0)
			{
				return null;
			}
		}
		finally
		{
			ReleaseDC(0, dc);
		}
		bool anyAlpha = false;
		bool premul = true;
		for (int i = 0; i < px.Length; i += 4)
		{
			byte a = px[i + 3];
			if (a != 0)
			{
				anyAlpha = true;
			}
			if (px[i] > a || px[i + 1] > a || px[i + 2] > a)
			{
				premul = false;
			}
		}
		byte[] rgba = new byte[px.Length];
		for (int j = 0; j < px.Length; j += 4)
		{
			int b = px[j];
			int g = px[j + 1];
			int r = px[j + 2];
			int a2 = (anyAlpha ? px[j + 3] : byte.MaxValue);
			if ((anyAlpha & premul) && a2 > 0 && a2 < 255)
			{
				r = r * 255 / a2;
				g = g * 255 / a2;
				b = b * 255 / a2;
			}
			rgba[j] = (byte)r;
			rgba[j + 1] = (byte)g;
			rgba[j + 2] = (byte)b;
			rgba[j + 3] = (byte)a2;
		}
		if (w > want || h > want)
		{
			byte[] array = Downscale(rgba, w, h, want);
			h = want;
			w = want;
			rgba = array;
		}
		return EncodePng(rgba, w, h);
	}

	private static byte[] Downscale(byte[] src, int w, int h, int n)
	{
		byte[] dst = new byte[n * n * 4];
		for (int y = 0; y < n; y++)
		{
			for (int x = 0; x < n; x++)
			{
				int x2 = x * w / n;
				int x3 = Math.Max(x2 + 1, (x + 1) * w / n);
				int y2 = y * h / n;
				int y3 = Math.Max(y2 + 1, (y + 1) * h / n);
				long r = 0L;
				long g = 0L;
				long b = 0L;
				long a = 0L;
				long cnt = 0L;
				for (int yy = y2; yy < y3; yy++)
				{
					for (int xx = x2; xx < x3; xx++)
					{
						int i = (yy * w + xx) * 4;
						long al = src[i + 3];
						r += src[i] * al;
						g += src[i + 1] * al;
						b += src[i + 2] * al;
						a += al;
						cnt++;
					}
				}
				int o = (y * n + x) * 4;
				if (a > 0)
				{
					dst[o] = (byte)(r / a);
					dst[o + 1] = (byte)(g / a);
					dst[o + 2] = (byte)(b / a);
				}
				dst[o + 3] = (byte)(a / cnt);
			}
		}
		return dst;
	}

	private static byte[] EncodePng(byte[] rgba, int w, int h)
	{
		using MemoryStream ms = new MemoryStream();
		ms.Write(new byte[8] { 137, 80, 78, 71, 13, 10, 26, 10 });
		byte[] ihdr = new byte[13];
		BinaryPrimitives.WriteInt32BigEndian(ihdr, w);
		BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(4), h);
		ihdr[8] = 8;
		ihdr[9] = 6;
		Chunk(ms, "IHDR", ihdr);
		using (MemoryStream raw = new MemoryStream())
		{
			using (ZLibStream z = new ZLibStream(raw, CompressionLevel.Fastest, leaveOpen: true))
			{
				for (int y = 0; y < h; y++)
				{
					z.WriteByte(0);
					z.Write(rgba, y * w * 4, w * 4);
				}
			}
			Chunk(ms, "IDAT", raw.ToArray());
		}
		Chunk(ms, "IEND", Array.Empty<byte>());
		return ms.ToArray();
	}

	private static void Chunk(Stream s, string type, byte[] data)
	{
		Span<byte> len = stackalloc byte[4];
		BinaryPrimitives.WriteInt32BigEndian(len, data.Length);
		s.Write(len);
		byte[] td = new byte[4 + data.Length];
		Encoding.ASCII.GetBytes(type, td);
		data.CopyTo(td, 4);
		s.Write(td);
		Span<byte> crc = stackalloc byte[4];
		BinaryPrimitives.WriteUInt32BigEndian(crc, Crc32.HashToUInt32(td));
		s.Write(crc);
	}

	public void Dispose()
	{
		_queue.CompleteAdding();
	}

	[DllImport("shell32.dll", CharSet = CharSet.Unicode)]
	private static extern int SHCreateItemFromParsingName(string path, nint bindCtx, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory item);

	[DllImport("gdi32.dll")]
	private static extern int GetObjectW(nint obj, int size, ref Bitmap bm);

	[DllImport("gdi32.dll")]
	private static extern int GetDIBits(nint dc, nint bmp, uint start, uint lines, [Out] byte[] bits, ref BitmapInfoHeader info, uint usage);

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static bool DeleteObject(nint obj)
	{
		int __retVal_native = __PInvoke(obj);
		return __retVal_native != 0;
		[DllImport("gdi32.dll", EntryPoint = "DeleteObject", ExactSpelling = true)]
		static extern int __PInvoke(nint __obj_native);
	}

	[DllImport("user32.dll", ExactSpelling = true)]
	private static extern nint GetDC(nint hwnd);

	[DllImport("user32.dll", ExactSpelling = true)]
	private static extern int ReleaseDC(nint hwnd, nint dc);
}
