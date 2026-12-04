using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using OmniDesk.Core;

namespace OmniDesk.Services.Maintenance;

public static class UsbWriter
{
	public sealed record UsbDisk(int Number, string Model, string Serial, long Size, string Bus, bool System, List<string> Letters);

	private const string DiskQuery = "$ErrorActionPreference='SilentlyContinue'; [Console]::OutputEncoding=[Text.Encoding]::UTF8; Get-Disk | % { $d=$_; $l=@(Get-Partition -DiskNumber $d.Number | ? DriveLetter | % { [string]$_.DriveLetter }); [pscustomobject]@{ n=$d.Number; model=$d.FriendlyName; serial=[string]$d.SerialNumber; size=$d.Size; bus=[string]$d.BusType; sys=($d.IsSystem -or $d.IsBoot); letters=$l } } | ConvertTo-Json -Compress";

	private static List<UsbDisk> Parse(string json)
	{
		List<UsbDisk> list = new List<UsbDisk>();
		try
		{
			JsonNode n = JsonNode.Parse(json.Trim());
			foreach (JsonNode x in (n is JsonArray a) ? a : new JsonArray((JsonNode)n))
			{
				if (!(x is JsonObject o))
				{
					continue;
				}
				JsonArray obj = o["letters"] as JsonArray;
				object obj2 = ((obj != null) ? obj.Select((JsonNode v) => (string?)v).OfType<string>().ToList() : null);
				if (obj2 == null)
				{
					string one = o.Str("letters");
					if (one == null)
					{
						obj2 = new List<string>();
					}
					else
					{
						int num = 1;
						obj2 = new List<string>(num);
						CollectionsMarshal.SetCount((List<string>)obj2, num);
						Span<string> span = CollectionsMarshal.AsSpan((List<string>?)obj2);
						int index = 0;
						span[index] = one;
					}
				}
				List<string> letters = (List<string>)obj2;
				list.Add(new UsbDisk((int)(o.Long("n") ?? (-1)), o.Str("model") ?? "", (o.Str("serial") ?? "").Trim(), o.Long("size").GetValueOrDefault(), o.Str("bus") ?? "", o.Bool("sys"), letters));
			}
		}
		catch
		{
		}
		return list;
	}

	public static List<UsbDisk> Disks()
	{
		return (from d in DiskList.All()
			where d.Bus == "USB" && !d.System && d.Size > 0
			select d).ToList();
	}

	private static bool SystemByWindows(int number)
	{
		string outp = Shell.Run("powershell.exe", "-NoProfile -NonInteractive -Command \"$ErrorActionPreference='SilentlyContinue'; [Console]::OutputEncoding=[Text.Encoding]::UTF8; Get-Disk | % { $d=$_; $l=@(Get-Partition -DiskNumber $d.Number | ? DriveLetter | % { [string]$_.DriveLetter }); [pscustomobject]@{ n=$d.Number; model=$d.FriendlyName; serial=[string]$d.SerialNumber; size=$d.Size; bus=[string]$d.BusType; sys=($d.IsSystem -or $d.IsBoot); letters=$l } } | ConvertTo-Json -Compress\"", 30000, Encoding.UTF8).Output;
		UsbDisk d = Parse(outp).FirstOrDefault((UsbDisk x) => x.Number == number);
		if (!(d == null) && !d.System)
		{
			return d.Bus != "USB";
		}
		return true;
	}

	private static UsbDisk Verify(JsonObject a)
	{
		int num = ((int?)a["disk"]) ?? (-1);
		string serial = (((string?)a["serial"]) ?? "").Trim();
		long size = ((long?)a["size"]) ?? (-1);
		UsbDisk d = Disks().FirstOrDefault((UsbDisk x) => x.Number == num) ?? throw new Exception("Флешка не найдена — переподключите её и выберите заново");
		if (d.Serial != serial || d.Size != size)
		{
			throw new Exception("Подключённые диски изменились — выберите флешку заново");
		}
		if (d.System || d.Bus != "USB")
		{
			throw new Exception("Это не USB-накопитель — запись запрещена");
		}
		string sysDrive = (Environment.GetEnvironmentVariable("SystemDrive") ?? "C:").Substring(0, 1);
		if (d.Letters.Any((string l) => l.Equals(sysDrive, StringComparison.OrdinalIgnoreCase)))
		{
			throw new Exception("На этом диске Windows — запись запрещена");
		}
		if (SystemByWindows(d.Number))
		{
			throw new Exception("Windows считает этот диск системным или не USB — запись запрещена");
		}
		return d;
	}

	private static async Task Diskpart(string script, ElevatedOut o)
	{
		string file = Path.Combine(Path.GetTempPath(), $"omni-dp-{Guid.NewGuid():N}.txt");
		await File.WriteAllTextAsync(file, script, Encoding.ASCII);
		try
		{
			int code = await ElevatedTasks.RunTool(Path.Combine(Environment.SystemDirectory, "diskpart.exe"), "/s \"" + file + "\"", (string l) =>
			{
				if (l.Trim().Length > 0)
				{
					o.Text(l.Trim());
				}
			});
			if (code != 0)
			{
				throw new Exception($"diskpart завершился с ошибкой (код {code})");
			}
		}
		finally
		{
			try
			{
				File.Delete(file);
			}
			catch
			{
			}
		}
	}

	public static async Task ElevatedWrite(JsonObject a, ElevatedOut o)
	{
		UsbDisk d = Verify(a);
		string image = ((string?)a["image"]) ?? "";
		if (!File.Exists(image))
		{
			throw new Exception("Файл образа не найден");
		}
		long len = new FileInfo(image).Length;
		if (len > d.Size)
		{
			throw new Exception("Образ больше флешки");
		}
		o.Text("Очищаю флешку…");
		await Diskpart($"select disk {d.Number}\r\nclean\r\nrescan\r\n", o);
		o.Text("Записываю образ…");
		byte[] buf = new byte[4194304];
		await using (FileStream src = new FileStream(image, FileMode.Open, FileAccess.Read, FileShare.Read, 1048576, useAsync: true))
		{
			await using FileStream dst = new FileStream($"\\\\.\\PhysicalDrive{d.Number}", FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite, 0, useAsync: false);
			long done = 0L;
			long last = 0L;
			int n;
			while ((n = await src.ReadAsync(buf)) > 0)
			{
				int w = ((n % 512 == 0) ? n : (n + (512 - n % 512)));
				if (w != n)
				{
					Array.Clear(buf, n, w - n);
				}
				dst.Write(buf, 0, w);
				done += n;
				if (done - last > 67108864)
				{
					last = done;
					o.Progress((double)done * 100.0 / (double)len, "Записываю образ…");
				}
			}
			dst.Flush();
		}
		o.Text("Проверяю записанное…");
		await using (FileStream src = new FileStream(image, FileMode.Open, FileAccess.Read))
		{
			await using FileStream chk = new FileStream($"\\\\.\\PhysicalDrive{d.Number}", FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 0, useAsync: false);
			byte[] want = new byte[Math.Min(16777216L, len + (512 - len % 512) % 512)];
			byte[] got = new byte[want.Length];
			int a2 = src.Read(want, 0, want.Length);
			chk.ReadExactly(got, 0, got.Length);
			if (!((ReadOnlySpan<byte>)want.AsSpan(0, a2)).SequenceEqual((ReadOnlySpan<byte>)got.AsSpan(0, a2)))
			{
				throw new Exception("Проверка не прошла: записанное не совпадает с образом");
			}
		}
		await Diskpart("rescan\r\n", o);
		o.Result(new
		{
			ok = true,
			mode = "dd"
		});
	}

	public static async Task ElevatedWindows(JsonObject a, ElevatedOut o)
	{
		UsbDisk d = Verify(a);
		string iso = ((string?)a["image"]) ?? "";
		if (!File.Exists(iso) || !iso.EndsWith(".iso", StringComparison.OrdinalIgnoreCase))
		{
			throw new Exception("Нужен ISO-образ Windows");
		}
		string label = Regex.Replace(((string?)a["label"]) ?? "WINDOWS", "[^A-Za-z0-9_]", "").ToUpperInvariant();
		if (label.Length == 0)
		{
			label = "WINDOWS";
		}
		if (label.Length > 11)
		{
			label = label.Substring(0, 11);
		}
		HashSet<char> used = (from x in DriveInfo.GetDrives()
			select char.ToUpperInvariant(x.Name[0])).ToHashSet();
		char letter = "RSTUVWXYZKLMNOPQ".First((char c) => !used.Contains(c));
		o.Progress(1.0, "Подготавливаю флешку (MBR, FAT32)…");
		await Diskpart($"select disk {d.Number}\r\nclean\r\nconvert mbr\r\ncreate partition primary\r\nselect partition 1\r\nactive\r\nformat fs=fat32 quick label={label}\r\nassign letter={letter}\r\n", o);
		string usb = $"{letter}:\\";
		o.Progress(5.0, "Подключаю ISO…");
		string ps = "$ErrorActionPreference='Stop'; $i=Mount-DiskImage -ImagePath '" + iso.Replace("'", "''") + "' -PassThru; ($i | Get-Volume).DriveLetter";
		(int Exit, string Output) tuple = Shell.Run("powershell.exe", "-NoProfile -NonInteractive -Command \"" + ps + "\"", 60000, Encoding.UTF8);
		int code = tuple.Exit;
		string mountOut = tuple.Output;
		string src = mountOut.Trim().Split('\n').LastOrDefault()?.Trim();
		if (code != 0 || src == null || src.Length != 1)
		{
			throw new Exception("Не удалось подключить ISO");
		}
		string root = src + ":\\";
		try
		{
			if (!File.Exists(Path.Combine(root, "sources", "install.wim")) && !File.Exists(Path.Combine(root, "sources", "install.esd")) && !File.Exists(Path.Combine(root, "sources", "boot.wim")))
			{
				throw new Exception("Это не образ Windows — для других ISO выберите режим «Образ как есть»");
			}
			List<string> files = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).ToList();
			string bigWim = Path.Combine(root, "sources", "install.wim");
			bool split = File.Exists(bigWim) && new FileInfo(bigWim).Length > 4194304000u;
			long total = files.Sum((string fileName) => new FileInfo(fileName).Length);
			long done = 0L;
			byte[] buf = new byte[4194304];
			foreach (string f in files)
			{
				if (split && f.Equals(bigWim, StringComparison.OrdinalIgnoreCase))
				{
					continue;
				}
				string rel = Path.GetRelativePath(root, f);
				string dest = Path.Combine(usb, rel);
				Directory.CreateDirectory(Path.GetDirectoryName(dest));
				await using FileStream s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.Read, 1048576, useAsync: true);
				await using FileStream t = new FileStream(dest, FileMode.Create, FileAccess.Write, FileShare.None, 1048576, useAsync: true);
				while (true)
				{
					int num;
					int n = (num = await s.ReadAsync(buf));
					if (num <= 0)
					{
						break;
					}
					await t.WriteAsync(buf.AsMemory(0, n));
					done += n;
					o.Progress(5.0 + (double)done * 80.0 / (double)Math.Max(1L, total), "Копирую файлы: " + rel);
				}
			}
			if (split)
			{
				o.Progress(86.0, "install.wim больше 4 ГБ — разбиваю на части (DISM, несколько минут)…");
				if (await ElevatedTasks.RunTool(Path.Combine(Environment.SystemDirectory, "dism.exe"), $"/Split-Image /ImageFile:\"{bigWim}\" /SWMFile:\"{Path.Combine(usb, "sources", "install.swm")}\" /FileSize:3800 /English", (string l) =>
				{
					if (l.Trim().Length > 0)
					{
						o.Text(l.Trim());
					}
				}) != 0)
				{
					throw new Exception("DISM не смог разбить install.wim");
				}
			}
			o.Progress(96.0, "Загрузочный код (BIOS)…");
			string bootsect = Path.Combine(root, "boot", "bootsect.exe");
			if (File.Exists(bootsect))
			{
				await ElevatedTasks.RunTool(bootsect, $"/nt60 {letter}: /mbr", (string l) =>
				{
					o.Text(l.Trim());
				});
			}
		}
		finally
		{
			Shell.Run("powershell.exe", "-NoProfile -NonInteractive -Command \"Dismount-DiskImage -ImagePath '" + iso.Replace("'", "''") + "' | Out-Null\"", 60000);
		}
		o.Result(new
		{
			ok = true,
			mode = "windows",
			letter = letter
		});
	}
}
