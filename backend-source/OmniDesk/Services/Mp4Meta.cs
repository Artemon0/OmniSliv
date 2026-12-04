using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace OmniDesk.Services;

public static class Mp4Meta
{
	public sealed class Info
	{
		public double Duration;

		public string? Title;

		public string? Artist;

		public string? AlbumArtist;

		public string? Album;

		public string? Composer;

		public byte[]? Cover;

		public string? CoverMime;

		public List<(double Start, string Title)> Chapters = new List<(double, string)>();
	}

	private static uint U32(byte[] b, int o)
	{
		return (uint)((b[o] << 24) | (b[o + 1] << 16) | (b[o + 2] << 8) | b[o + 3]);
	}

	private static ulong U64(byte[] b, int o)
	{
		return ((ulong)U32(b, o) << 32) | U32(b, o + 4);
	}

	private static IEnumerable<(string Type, int Data, int End)> Atoms(byte[] b, int start, int end)
	{
		long size;
		for (int pos = start; pos + 8 <= end; pos += (int)size)
		{
			size = U32(b, pos);
			string type = Encoding.Latin1.GetString(b, pos + 4, 4);
			int hdr = 8;
			switch (size)
			{
			case 1L:
				if (pos + 16 > end)
				{
					yield break;
				}
				size = (long)U64(b, pos + 8);
				hdr = 16;
				break;
			case 0L:
				size = end - pos;
				break;
			}
			if (size < hdr || pos + size > end)
			{
				break;
			}
			yield return (Type: type, Data: pos + hdr, End: (int)(pos + size));
		}
	}

	private static (int Data, int End)? Find(byte[] b, int start, int end, string type)
	{
		foreach (var a in Atoms(b, start, end))
		{
			if (a.Type == type)
			{
				return (a.Data, a.End);
			}
		}
		return null;
	}

	public static Info? Read(string path, bool wantCover)
	{
		using FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
		byte[] hdr = new byte[16];
		long pos = 0L;
		byte[] moov = null;
		long size;
		for (; pos + 8 <= fs.Length; pos += size)
		{
			fs.Position = pos;
			if (fs.Read(hdr, 0, 16) < 8)
			{
				break;
			}
			size = U32(hdr, 0);
			string type = Encoding.Latin1.GetString(hdr, 4, 4);
			int h = 8;
			switch (size)
			{
			case 1L:
				size = (long)U64(hdr, 8);
				h = 16;
				break;
			case 0L:
				size = fs.Length - pos;
				break;
			}
			if (size < h)
			{
				break;
			}
			if (type == "moov")
			{
				if (size > 100663296)
				{
					return null;
				}
				moov = new byte[size - h];
				fs.Position = pos + h;
				fs.ReadExactly(moov);
				break;
			}
		}
		if (moov == null)
		{
			return null;
		}
		Info info = new Info();
		int end = moov.Length;
		(int, int)? tuple = Find(moov, 0, end, "mvhd");
		if (tuple.HasValue)
		{
			(int, int) mv = tuple.GetValueOrDefault();
			byte v = moov[mv.Item1];
			double scale = ((v == 1) ? U32(moov, mv.Item1 + 20) : U32(moov, mv.Item1 + 12));
			double dur = ((v == 1) ? U64(moov, mv.Item1 + 24) : U32(moov, mv.Item1 + 16));
			if (scale > 0.0)
			{
				info.Duration = dur / scale;
			}
		}
		tuple = Find(moov, 0, end, "udta");
		if (tuple.HasValue)
		{
			(int, int) udta = tuple.GetValueOrDefault();
			tuple = Find(moov, udta.Item1, udta.Item2, "chpl");
			if (tuple.HasValue)
			{
				(int, int) chpl = tuple.GetValueOrDefault();
				info.Chapters = Chpl(moov, chpl.Item1, chpl.Item2);
			}
			tuple = Find(moov, udta.Item1, udta.Item2, "meta");
			if (tuple.HasValue)
			{
				(int, int) meta = tuple.GetValueOrDefault();
				tuple = Find(moov, meta.Item1 + 4, meta.Item2, "ilst");
				if (tuple.HasValue)
				{
					(int, int) ilst = tuple.GetValueOrDefault();
					Ilst(moov, ilst.Item1, ilst.Item2, info, wantCover);
				}
			}
		}
		try
		{
			List<(double, string)> qt = QtChapters(fs, moov);
			if (qt.Count > 0)
			{
				info.Chapters = qt;
			}
		}
		catch
		{
		}
		return info;
	}

	private static List<(double, string)> Chpl(byte[] b, int p, int end)
	{
		List<(double, string)> res = new List<(double, string)>();
		byte version = b[p];
		p += 4;
		if (version == 1)
		{
			p += 4;
		}
		if (p >= end)
		{
			return res;
		}
		int count = b[p++];
		for (int i = 0; i < count; i++)
		{
			if (p + 9 > end)
			{
				break;
			}
			double start = (double)U64(b, p) / 10000000.0;
			int len = b[p + 8];
			p += 9;
			if (p + len > end)
			{
				break;
			}
			res.Add((start, Encoding.UTF8.GetString(b, p, len)));
			p += len;
		}
		return res;
	}

	private static void Ilst(byte[] b, int start, int end, Info info, bool wantCover)
	{
		foreach (var item in Atoms(b, start, end))
		{
			(int, int)? tuple = Find(b, item.Data, item.End, "data");
			if (!tuple.HasValue)
			{
				continue;
			}
			(int, int) d = tuple.GetValueOrDefault();
			if (d.Item2 - d.Item1 < 8)
			{
				continue;
			}
			uint kind = U32(b, d.Item1) & 0xFFFFFF;
			int val = d.Item1 + 8;
			int len = d.Item2 - val;
			switch (item.Type)
			{
			case "©nam":
				info.Title = Encoding.UTF8.GetString(b, val, len);
				break;
			case "©ART":
				info.Artist = Encoding.UTF8.GetString(b, val, len);
				break;
			case "aART":
				info.AlbumArtist = Encoding.UTF8.GetString(b, val, len);
				break;
			case "©alb":
				info.Album = Encoding.UTF8.GetString(b, val, len);
				break;
			case "©wrt":
				info.Composer = Encoding.UTF8.GetString(b, val, len);
				break;
			case "covr":
				if (wantCover && info.Cover == null && len > 0)
				{
					info.Cover = b[val..d.Item2];
					info.CoverMime = ((kind == 14) ? "image/png" : "image/jpeg");
				}
				break;
			}
		}
	}

	private static List<(double, string)> QtChapters(FileStream fs, byte[] m)
	{
		List<(double, string)> res = new List<(double, string)>();
		List<(string, int, int)> traks = (from a in Atoms(m, 0, m.Length)
			where a.Type == "trak"
			select a).ToList();
		HashSet<uint> chapIds = new HashSet<uint>();
		foreach (var t in traks)
		{
			(int, int)? tuple = Find(m, t.Item2, t.Item3, "tref");
			if (!tuple.HasValue)
			{
				continue;
			}
			(int, int) tref = tuple.GetValueOrDefault();
			tuple = Find(m, tref.Item1, tref.Item2, "chap");
			if (tuple.HasValue)
			{
				(int, int) chap = tuple.GetValueOrDefault();
				var (p, _) = chap;
				for (; p + 4 <= chap.Item2; p += 4)
				{
					chapIds.Add(U32(m, p));
				}
			}
		}
		if (chapIds.Count == 0)
		{
			return res;
		}
		foreach (var t2 in traks)
		{
			(int, int)? tuple = Find(m, t2.Item2, t2.Item3, "tkhd");
			if (!tuple.HasValue)
			{
				continue;
			}
			(int, int) tkhd = tuple.GetValueOrDefault();
			uint id = ((m[tkhd.Item1] == 1) ? U32(m, tkhd.Item1 + 20) : U32(m, tkhd.Item1 + 12));
			if (!chapIds.Contains(id))
			{
				continue;
			}
			tuple = Find(m, t2.Item2, t2.Item3, "mdia");
			if (!tuple.HasValue)
			{
				continue;
			}
			(int, int) mdia = tuple.GetValueOrDefault();
			tuple = Find(m, mdia.Item1, mdia.Item2, "mdhd");
			if (!tuple.HasValue)
			{
				continue;
			}
			(int, int) mdhd = tuple.GetValueOrDefault();
			double scale = ((m[mdhd.Item1] == 1) ? U32(m, mdhd.Item1 + 20) : U32(m, mdhd.Item1 + 12));
			if (scale <= 0.0)
			{
				continue;
			}
			tuple = Find(m, mdia.Item1, mdia.Item2, "minf");
			if (!tuple.HasValue)
			{
				continue;
			}
			(int, int) minf = tuple.GetValueOrDefault();
			tuple = Find(m, minf.Item1, minf.Item2, "stbl");
			if (!tuple.HasValue)
			{
				continue;
			}
			(int, int) stbl = tuple.GetValueOrDefault();
			List<long> durs = new List<long>();
			tuple = Find(m, stbl.Item1, stbl.Item2, "stts");
			if (tuple.HasValue)
			{
				(int, int) stts = tuple.GetValueOrDefault();
				uint n = U32(m, stts.Item1 + 4);
				for (int i = 0; i < n && stts.Item1 + 8 + i * 8 + 8 <= stts.Item2; i++)
				{
					uint cnt = U32(m, stts.Item1 + 8 + i * 8);
					uint delta = U32(m, stts.Item1 + 12 + i * 8);
					for (int k = 0; k < cnt; k++)
					{
						if (durs.Count >= 10000)
						{
							break;
						}
						durs.Add(delta);
					}
				}
			}
			List<uint> sizes = new List<uint>();
			tuple = Find(m, stbl.Item1, stbl.Item2, "stsz");
			if (tuple.HasValue)
			{
				(int, int) stsz = tuple.GetValueOrDefault();
				uint fixedSize = U32(m, stsz.Item1 + 4);
				uint n2 = U32(m, stsz.Item1 + 8);
				for (int i2 = 0; i2 < n2 && i2 < 10000; i2++)
				{
					sizes.Add((fixedSize != 0) ? fixedSize : ((stsz.Item1 + 12 + i2 * 4 + 4 <= stsz.Item2) ? U32(m, stsz.Item1 + 12 + i2 * 4) : 0u));
				}
			}
			List<long> chunks = new List<long>();
			tuple = Find(m, stbl.Item1, stbl.Item2, "stco");
			if (tuple.HasValue)
			{
				(int, int) stco = tuple.GetValueOrDefault();
				uint n3 = U32(m, stco.Item1 + 4);
				for (int i3 = 0; i3 < n3 && stco.Item1 + 8 + i3 * 4 + 4 <= stco.Item2; i3++)
				{
					chunks.Add(U32(m, stco.Item1 + 8 + i3 * 4));
				}
			}
			else
			{
				tuple = Find(m, stbl.Item1, stbl.Item2, "co64");
				if (tuple.HasValue)
				{
					(int, int) co64 = tuple.GetValueOrDefault();
					uint n4 = U32(m, co64.Item1 + 4);
					for (int i4 = 0; i4 < n4 && co64.Item1 + 8 + i4 * 8 + 8 <= co64.Item2; i4++)
					{
						chunks.Add((long)U64(m, co64.Item1 + 8 + i4 * 8));
					}
				}
			}
			List<(uint, uint)> stscRuns = new List<(uint, uint)>();
			tuple = Find(m, stbl.Item1, stbl.Item2, "stsc");
			if (tuple.HasValue)
			{
				(int, int) stsc = tuple.GetValueOrDefault();
				uint n5 = U32(m, stsc.Item1 + 4);
				for (int i5 = 0; i5 < n5 && stsc.Item1 + 8 + i5 * 12 + 12 <= stsc.Item2; i5++)
				{
					stscRuns.Add((U32(m, stsc.Item1 + 8 + i5 * 12), U32(m, stsc.Item1 + 12 + i5 * 12)));
				}
			}
			if (stscRuns.Count == 0)
			{
				stscRuns.Add((1u, 1u));
			}
			List<long> offsets = new List<long>();
			int c;
			for (c = 0; c < chunks.Count; c++)
			{
				if (offsets.Count >= sizes.Count)
				{
					break;
				}
				uint per = stscRuns.Last(((uint First, uint Per) r) => r.First <= c + 1).Item2;
				long off = chunks[c];
				for (int k2 = 0; k2 < per; k2++)
				{
					if (offsets.Count >= sizes.Count)
					{
						break;
					}
					offsets.Add(off);
					off += sizes[offsets.Count - 1];
				}
			}
			double at = 0.0;
			byte[] buf = new byte[1024];
			for (int i6 = 0; i6 < offsets.Count; i6++)
			{
				string title = "";
				int size = (int)Math.Min(sizes[i6], buf.Length);
				if (size >= 2)
				{
					fs.Position = offsets[i6];
					int got = fs.Read(buf, 0, size);
					int len = Math.Min((buf[0] << 8) | buf[1], got - 2);
					if (len > 0)
					{
						title = ((len >= 2 && buf[2] == 254 && buf[3] == byte.MaxValue) ? Encoding.BigEndianUnicode.GetString(buf, 4, len - 2) : Encoding.UTF8.GetString(buf, 2, len));
					}
				}
				res.Add((at, title));
				at += (double)((i6 < durs.Count) ? durs[i6] : 0) / scale;
			}
			if (res.Count > 0)
			{
				return res;
			}
		}
		return res;
	}
}
