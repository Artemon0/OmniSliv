using System;
using System.IO;
using System.Text;

namespace OmniDesk.Services;

public static class CoverArt
{
	public static (byte[] Data, string Mime)? Read(string path)
	{
		try
		{
			using FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
			byte[] head = new byte[10];
			if (fs.Read(head, 0, 10) < 10)
			{
				return null;
			}
			if (head[0] == 73 && head[1] == 68 && head[2] == 51)
			{
				return Id3(fs, head);
			}
			fs.Position = 0L;
			byte[] magic = new byte[4];
			if (fs.Read(magic, 0, 4) == 4 && Encoding.ASCII.GetString(magic) == "fLaC")
			{
				return Flac(fs);
			}
		}
		catch
		{
		}
		return null;
	}

	private static int Syncsafe(byte[] b, int o)
	{
		return ((b[o] & 0x7F) << 21) | ((b[o + 1] & 0x7F) << 14) | ((b[o + 2] & 0x7F) << 7) | (b[o + 3] & 0x7F);
	}

	private static int Be32(byte[] b, int o)
	{
		return (b[o] << 24) | (b[o + 1] << 16) | (b[o + 2] << 8) | b[o + 3];
	}

	private static (byte[], string)? Id3(Stream fs, byte[] head)
	{
		byte ver = head[3];
		int size = Syncsafe(head, 6);
		if (size <= 0 || size > 16000000)
		{
			return null;
		}
		byte[] tag = new byte[size];
		if (fs.Read(tag, 0, size) < size)
		{
			return null;
		}
		int pos = 0;
		if ((head[5] & 0x40) != 0 && ver >= 3)
		{
			pos += ((ver == 4) ? Syncsafe(tag, 0) : (Be32(tag, 0) + 4));
		}
		(byte[], string)? any = null;
		int len;
		for (; pos + 10 <= tag.Length; pos += 10 + len)
		{
			string id = Encoding.ASCII.GetString(tag, pos, 4);
			if (id[0] == '\0')
			{
				break;
			}
			len = ((ver == 4) ? Syncsafe(tag, pos + 4) : Be32(tag, pos + 4));
			if (len <= 0 || pos + 10 + len > tag.Length)
			{
				break;
			}
			if (!(id == "APIC"))
			{
				continue;
			}
			int f = pos + 10;
			int end = f + len;
			byte enc = tag[f++];
			int mimeEnd = Array.IndexOf(tag, (byte)0, f, end - f);
			if (mimeEnd < 0)
			{
				break;
			}
			string mime = Encoding.ASCII.GetString(tag, f, mimeEnd - f);
			f = mimeEnd + 1;
			byte type = tag[f++];
			if ((uint)(enc - 1) <= 1u)
			{
				for (; f + 1 < end && (tag[f] != 0 || tag[f + 1] != 0); f += 2)
				{
				}
				f += 2;
			}
			else
			{
				for (; f < end && tag[f] != 0; f++)
				{
				}
				f++;
			}
			if (f < end)
			{
				byte[] data = tag[f..end];
				string m = Sniff(data) ?? (mime.Contains('/') ? mime : "image/jpeg");
				if (type == 3)
				{
					return (data, m);
				}
				(byte[], string) valueOrDefault = any.GetValueOrDefault();
				if (!any.HasValue)
				{
					valueOrDefault = (data, m);
					any = valueOrDefault;
				}
			}
		}
		return any;
	}

	private static (byte[], string)? Flac(Stream fs)
	{
		byte[] hdr = new byte[4];
		while (fs.Read(hdr, 0, 4) == 4)
		{
			bool last = (hdr[0] & 0x80) != 0;
			int type = hdr[0] & 0x7F;
			int len = (hdr[1] << 16) | (hdr[2] << 8) | hdr[3];
			if (type == 6 && len < 16000000)
			{
				byte[] b = new byte[len];
				if (fs.Read(b, 0, len) < len)
				{
					return null;
				}
				int p = 4;
				int mimeLen = Be32(b, p);
				p += 4;
				string mime = Encoding.ASCII.GetString(b, p, mimeLen);
				p += mimeLen;
				int descLen = Be32(b, p);
				p += 4 + descLen;
				p += 16;
				int dataLen = Be32(b, p);
				p += 4;
				if (dataLen > 0 && p + dataLen <= b.Length)
				{
					byte[] data = b[p..(p + dataLen)];
					return (data, Sniff(data) ?? mime);
				}
				return null;
			}
			fs.Seek(len, SeekOrigin.Current);
			if (last)
			{
				break;
			}
		}
		return null;
	}

	private static string? Sniff(byte[] d)
	{
		if (d.Length <= 4 || d[0] != byte.MaxValue || d[1] != 216)
		{
			if (d.Length <= 8 || d[0] != 137 || d[1] != 80 || d[2] != 78 || d[3] != 71)
			{
				if (d.Length <= 12 || d[0] != 82 || d[1] != 73 || d[2] != 70 || d[3] != 70 || d[8] != 87)
				{
					return null;
				}
				return "image/webp";
			}
			return "image/png";
		}
		return "image/jpeg";
	}
}
