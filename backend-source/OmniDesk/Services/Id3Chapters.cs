using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace OmniDesk.Services;

public static class Id3Chapters
{
	private static int Syncsafe(byte[] b, int o)
	{
		return ((b[o] & 0x7F) << 21) | ((b[o + 1] & 0x7F) << 14) | ((b[o + 2] & 0x7F) << 7) | (b[o + 3] & 0x7F);
	}

	private static int Be32(byte[] b, int o)
	{
		return (b[o] << 24) | (b[o + 1] << 16) | (b[o + 2] << 8) | b[o + 3];
	}

	public static List<(double Start, string Title)> Read(string path)
	{
		List<(double, string)> res = new List<(double, string)>();
		using FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
		byte[] head = new byte[10];
		if (fs.Read(head, 0, 10) < 10 || head[0] != 73 || head[1] != 68 || head[2] != 51)
		{
			return res;
		}
		byte ver = head[3];
		if (ver < 3)
		{
			return res;
		}
		int size = Syncsafe(head, 6);
		if (size <= 0 || size > 32000000)
		{
			return res;
		}
		byte[] tag = new byte[size];
		if (fs.Read(tag, 0, size) < size)
		{
			return res;
		}
		int pos = 0;
		if ((head[5] & 0x40) != 0)
		{
			pos += ((ver == 4) ? Syncsafe(tag, 0) : (Be32(tag, 0) + 4));
		}
		foreach (var (id, data, end) in Frames(tag, pos, tag.Length, ver))
		{
			if (id != "CHAP")
			{
				continue;
			}
			int p = Array.IndexOf(tag, (byte)0, data, end - data);
			if (p < 0 || p + 17 > end)
			{
				continue;
			}
			p++;
			uint startMs = (uint)Be32(tag, p);
			p += 16;
			string title = "";
			foreach (var (sid, sd, se) in Frames(tag, p, end, ver))
			{
				if (sid == "TIT2" && se > sd)
				{
					title = Text(tag, sd, se);
					break;
				}
			}
			res.Add(((double)startMs / 1000.0, title));
		}
		return res;
	}

	private static IEnumerable<(string Id, int Data, int End)> Frames(byte[] b, int pos, int end, byte ver)
	{
		while (pos + 10 <= end)
		{
			string id = Encoding.ASCII.GetString(b, pos, 4);
			if (id[0] == '\0')
			{
				break;
			}
			int len = ((ver == 4) ? Syncsafe(b, pos + 4) : Be32(b, pos + 4));
			if (len <= 0 || pos + 10 + len > end)
			{
				break;
			}
			yield return (Id: id, Data: pos + 10, End: pos + 10 + len);
			pos += 10 + len;
		}
	}

	private static string Text(byte[] b, int p, int end)
	{
		return (b[p++] switch
		{
			0 => Encoding.Latin1.GetString(b, p, end - p), 
			1 => (end - p < 2 || b[p] != 254 || b[p + 1] != byte.MaxValue) ? Encoding.Unicode.GetString(b, p, end - p).TrimStart('\ufeff') : Encoding.BigEndianUnicode.GetString(b, p + 2, end - p - 2), 
			2 => Encoding.BigEndianUnicode.GetString(b, p, end - p), 
			_ => Encoding.UTF8.GetString(b, p, end - p), 
		}).Replace("\0", "").Trim();
	}
}
