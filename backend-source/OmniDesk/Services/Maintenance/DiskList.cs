using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace OmniDesk.Services.Maintenance;

public static class DiskList
{
	private const uint IoctlStorageQueryProperty = 2954240u;

	private const uint IoctlDiskGetDriveGeometryEx = 458912u;

	private const uint IoctlVolumeGetDiskExtents = 5636096u;

	private const int BusTypeUsb = 7;

	public static List<UsbWriter.UsbDisk> All()
	{
		Dictionary<int, List<string>> letters = LettersByDisk();
		string sysLetter = (Environment.GetEnvironmentVariable("SystemDrive") ?? "C:").Substring(0, 1).ToUpperInvariant();
		string w = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
		string winLetter = ((w != null && w.Length > 0) ? w.Substring(0, 1).ToUpperInvariant() : sysLetter);
		List<UsbWriter.UsbDisk> res = new List<UsbWriter.UsbDisk>();
		for (int n = 0; n < 64; n++)
		{
			using SafeFileHandle h = Open($"\\\\.\\PhysicalDrive{n}");
			if (!h.IsInvalid)
			{
				(string Model, string Serial, int Bus) tuple = Describe(h);
				string model = tuple.Model;
				string serial = tuple.Serial;
				int bus = tuple.Bus;
				long size = Size(h);
				List<string> l = (letters.TryGetValue(n, out var ls) ? ls : new List<string>());
				bool system = l.Contains(sysLetter) || l.Contains(winLetter);
				res.Add(new UsbWriter.UsbDisk(n, model, serial, size, (bus == 7) ? "USB" : BusName(bus), system, l));
			}
		}
		return res;
	}

	private static string BusName(int bus)
	{
		return bus switch
		{
			1 => "SCSI", 
			3 => "ATA", 
			8 => "RAID", 
			10 => "SAS", 
			11 => "SATA", 
			12 => "SD", 
			13 => "MMC", 
			17 => "NVMe", 
			_ => $"bus{bus}", 
		};
	}

	private static SafeFileHandle Open(string path)
	{
		return CreateFileW(path, 0u, 3u, 0, 3u, 0u, 0);
	}

	private unsafe static (string Model, string Serial, int Bus) Describe(SafeFileHandle h)
	{
		byte[] query = new byte[12];
		byte[] buf = new byte[1024];
		fixed (byte* q = query)
		{
			fixed (byte* b = buf)
			{
				if (!DeviceIoControl(h, 2954240u, q, query.Length, b, buf.Length, out var got, 0) || got < 32)
				{
					return (Model: "", Serial: "", Bus: 0);
				}
				string vendor = Str(12);
				string product = Str(16);
				string model = string.Join(' ', new string[2] { vendor, product }.Where((string s) => s.Length > 0));
				return (Model: model, Serial: Str(24), Bus: BitConverter.ToInt32(buf, 28));
				string Str(int offsetAt)
				{
					int off = BitConverter.ToInt32(buf, offsetAt);
					if (off <= 0 || off >= got)
					{
						return "";
					}
					int end;
					for (end = off; end < got && buf[end] != 0; end++)
					{
					}
					return Encoding.ASCII.GetString(buf, off, end - off).Trim();
				}
			}
		}
	}

	private unsafe static long Size(SafeFileHandle h)
	{
		byte[] buf = new byte[256];
		fixed (byte* b = buf)
		{
			if (!DeviceIoControl(h, 458912u, null, 0, b, buf.Length, out var got, 0) || got < 32)
			{
				return 0L;
			}
			return BitConverter.ToInt64(buf, 24);
		}
	}

	private unsafe static Dictionary<int, List<string>> LettersByDisk()
	{
		Dictionary<int, List<string>> map = new Dictionary<int, List<string>>();
		uint mask = GetLogicalDrives();
		for (int i = 0; i < 26; i++)
		{
			if ((mask & (uint)(1 << i)) == 0)
			{
				continue;
			}
			string letter = ((char)(65 + i)).ToString();
			uint type = GetDriveTypeW(letter + ":\\");
			if (type - 2 > 1)
			{
				continue;
			}
			using SafeFileHandle h = Open("\\\\.\\" + letter + ":");
			if (h.IsInvalid)
			{
				continue;
			}
			byte[] buf = new byte[776];
			fixed (byte* b = buf)
			{
				if (!DeviceIoControl(h, 5636096u, null, 0, b, buf.Length, out var _, 0))
				{
					continue;
				}
				int count = Math.Min(BitConverter.ToInt32(buf, 0), 32);
				for (int e = 0; e < count; e++)
				{
					int disk = BitConverter.ToInt32(buf, 8 + e * 24);
					if (!map.TryGetValue(disk, out var l))
					{
						l = (map[disk] = new List<string>());
					}
					if (!l.Contains(letter))
					{
						l.Add(letter);
					}
				}
			}
		}
		return map;
	}

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, nint sa, uint disposition, uint flags, nint template);

	[DllImport("kernel32.dll", SetLastError = true)]
	private unsafe static extern bool DeviceIoControl(SafeFileHandle dev, uint code, void* inBuf, int inSize, void* outBuf, int outSize, out int returned, nint overlapped);

	[DllImport("kernel32.dll")]
	private static extern uint GetLogicalDrives();

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
	private static extern uint GetDriveTypeW(string root);
}
