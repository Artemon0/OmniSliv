using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using OmniDesk.Core;
using OmniDesk.Services;
using OmniDesk.Services.Maintenance;

namespace OmniDesk.Linux;

public static class LinuxUsb
{
	private sealed record Part(string Dev, string Disk, string Mount, string? Label, string? Model, string? Fs, bool Usb, bool Removable);

	public sealed record Disk(int Number, string Path, string Model, string Serial, long Size);

	private static List<Part> Parts()
	{
		List<Part> res = new List<Part>();
		if (!Os.Has("lsblk"))
		{
			return res;
		}
		var (code, text) = Os.Run("lsblk", new _003C_003Ez__ReadOnlyArray<string>(new string[4] { "-J", "-b", "-o", "NAME,PATH,TYPE,TRAN,RM,HOTPLUG,MOUNTPOINT,LABEL,MODEL,FSTYPE" }), 4000);
		if (code != 0)
		{
			return res;
		}
		try
		{
			using JsonDocument doc = JsonDocument.Parse(text);
			foreach (JsonElement b in doc.RootElement.GetProperty("blockdevices").EnumerateArray())
			{
				Walk(b, "", usb: false, rm: false, null);
			}
		}
		catch (Exception ex)
		{
			Log.Error("lsblk: USB", ex);
		}
		return res;
		void Walk(JsonElement e, string disk, bool usb, bool rm, string? model)
		{
			if (S("type") == "disk")
			{
				disk = S("path");
				usb = S("tran") == "usb";
				rm = B("rm") || B("hotplug");
				model = S("model").Trim();
			}
			string mount = S("mountpoint");
			bool flag = mount.Length > 0 && mount != "[SWAP]";
			bool flag2 = flag;
			if (flag2)
			{
				string text2 = S("type");
				bool flag3 = ((text2 == "part" || text2 == "disk") ? true : false);
				flag2 = flag3;
			}
			if (flag2)
			{
				List<Part> list = res;
				string dev = S("path");
				string disk2 = disk;
				string l = S("label");
				list.Add(new Part(dev, disk2, mount, (l != null && l.Length > 0) ? l : null, string.IsNullOrEmpty(model) ? null : model, S("fstype"), usb, rm));
			}
			if (e.TryGetProperty("children", out var ch))
			{
				foreach (JsonElement c in ch.EnumerateArray())
				{
					Walk(c, disk, usb, rm, model);
				}
			}
			bool B(string k)
			{
				if (e.TryGetProperty(k, out var v))
				{
					if (v.ValueKind != JsonValueKind.True)
					{
						return v.ToString() == "1";
					}
					return true;
				}
				return false;
			}
			string S(string k)
			{
				if (!e.TryGetProperty(k, out var v) || v.ValueKind != JsonValueKind.String)
				{
					return "";
				}
				return v.GetString() ?? "";
			}
		}
	}

	private static int Uid()
	{
		try
		{
			string line = File.ReadLines("/proc/self/status").FirstOrDefault((string l) => l.StartsWith("Uid:"));
			int u;
			return (line != null && int.TryParse(line.Split('\t', 32, StringSplitOptions.RemoveEmptyEntries)[1], out u)) ? u : (-1);
		}
		catch
		{
			return -1;
		}
	}

	private static string Root(string mount)
	{
		if (!mount.EndsWith('/'))
		{
			return mount + "/";
		}
		return mount;
	}

	public static IEnumerable<UsbService.UsbDevice> Devices()
	{
		foreach (Part p in Parts())
		{
			if (!p.Usb && !p.Removable)
			{
				continue;
			}
			bool flag;
			switch (p.Mount)
			{
			case "/":
			case "/boot":
			case "/boot/efi":
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (!flag && !p.Mount.StartsWith("/snap"))
			{
				string root = Root(p.Mount);
				long total = 0L;
				long free = 0L;
				try
				{
					DriveInfo d = new DriveInfo(p.Mount);
					total = d.TotalSize;
					free = d.AvailableFreeSpace;
				}
				catch
				{
				}
				string label = p.Label ?? (p.Removable ? "USB-накопитель" : "Внешний диск");
				string low = (p.Model + " " + label).ToLowerInvariant();
				string kind;
				if (low.Contains("kindle") || low.Contains("pocketbook") || low.Contains("kobo"))
				{
					kind = "ebook";
				}
				else if (low.Contains("card") || low.Contains("reader") || p.Dev.Contains("mmcblk"))
				{
					kind = "card";
				}
				else
				{
					kind = (p.Removable ? "flash" : "disk");
				}
				string id = "drive:" + root;
				string name = label + " (" + p.Mount + ")";
				string? model = p.Model;
				int num = 1;
				List<UsbService.Storage> list = new List<UsbService.Storage>(num);
				CollectionsMarshal.SetCount(list, num);
				Span<UsbService.Storage> span = CollectionsMarshal.AsSpan(list);
				int index = 0;
				span[index] = new UsbService.Storage(root, label + " · " + p.Fs, root, total, free);
				yield return new UsbService.UsbDevice(id, kind, "USB", name, null, model, null, list, null);
			}
		}
		string gvfs = $"/run/user/{Uid()}/gvfs";
		if (!Directory.Exists(gvfs))
		{
			yield break;
		}
		string[] mtp;
		try
		{
			mtp = (from path in Directory.GetDirectories(gvfs)
				where Path.GetFileName(path).StartsWith("mtp:", StringComparison.Ordinal) || Path.GetFileName(path).StartsWith("gphoto2:", StringComparison.Ordinal)
				select path).ToArray();
		}
		catch
		{
			yield break;
		}
		string[] array = mtp;
		foreach (string dev in array)
		{
			string host = Path.GetFileName(dev);
			string text = host;
			int i = host.IndexOf("host=", StringComparison.Ordinal);
			int index = ((i >= 0) ? (i + 5) : 0);
			string name2 = Uri.UnescapeDataString(text.Substring(index, text.Length - index)).Replace('_', ' ');
			List<UsbService.Storage> storages;
			try
			{
				storages = (from s in Directory.GetDirectories(dev)
					select new UsbService.Storage(Root(s), Path.GetFileName(s), Root(s), 0L, 0L)).ToList();
			}
			catch
			{
				storages = new List<UsbService.Storage>();
			}
			string low2 = name2.ToLowerInvariant();
			string kind2;
			if (host.StartsWith("gphoto2"))
			{
				kind2 = "camera";
			}
			else if (low2.Contains("quest") || low2.Contains("oculus") || low2.Contains("pico"))
			{
				kind2 = "vr";
			}
			else
			{
				kind2 = (low2.Contains("tab") ? "tablet" : "phone");
			}
			yield return new UsbService.UsbDevice("drive:" + Root(dev), kind2, "USB", name2, null, null, null, storages, (storages.Count == 0) ? "Разблокируйте телефон и выберите на нём «Передача файлов»" : null);
		}
	}

	public static bool Eject(string root)
	{
		string mount = root.TrimEnd('/');
		if (mount.Contains("/gvfs/"))
		{
			if (Os.Has("gio"))
			{
				string[] array = new string[3] { "mount", "-u", null };
				string text = mount;
				int e = mount.IndexOf('/', mount.IndexOf("/gvfs/", StringComparison.Ordinal) + 6);
				array[2] = text.Substring(0, (e > 0) ? e : mount.Length);
				return Os.Run("gio", new _003C_003Ez__ReadOnlyArray<string>(array), 15000).Exit == 0;
			}
			return false;
		}
		Part p = Parts().FirstOrDefault((Part x) => x.Mount == mount) ?? throw new ApiException("Накопитель не найден", 404);
		if (!Os.Has("udisksctl"))
		{
			throw new ApiException("Нужен udisks2 (udisksctl) — извлеките накопитель средствами рабочего стола", 501);
		}
		foreach (Part sib in from x in Parts()
			where x.Disk == p.Disk
			select x)
		{
			if (Os.Run("udisksctl", new _003C_003Ez__ReadOnlyArray<string>(new string[3] { "unmount", "-b", sib.Dev }), 20000).Exit != 0)
			{
				throw new ApiException("Не удалось отключить " + sib.Mount + ": файлы ещё открыты в какой-то программе");
			}
		}
		if (p.Disk.Length > 0)
		{
			Os.Run("udisksctl", new _003C_003Ez__ReadOnlyArray<string>(new string[3] { "power-off", "-b", p.Disk }), 15000);
		}
		return true;
	}

	public static List<Disk> WritableDisks()
	{
		List<Disk> res = new List<Disk>();
		if (!Os.Has("lsblk"))
		{
			return res;
		}
		try
		{
			using JsonDocument doc = JsonDocument.Parse(Os.Run("lsblk", new _003C_003Ez__ReadOnlyArray<string>(new string[4] { "-J", "-b", "-o", "NAME,PATH,TYPE,TRAN,MODEL,SERIAL,SIZE,MOUNTPOINT" }), 4000).Out);
			foreach (JsonElement d in doc.RootElement.GetProperty("blockdevices").EnumerateArray())
			{
				if (S(d, "type") != "disk" || S(d, "tran") != "usb")
				{
					continue;
				}
				List<string> mounts = new List<string>();
				Walk(d);
				if (!mounts.Any((string m) =>
				{
					switch (m)
					{
					case "/":
					case "/boot":
					case "/boot/efi":
					case "/usr":
					case "/home":
					case "[SWAP]":
						return true;
					default:
						return false;
					}
				}))
				{
					long size = ((d.TryGetProperty("size", out var sz) && sz.TryGetInt64(out var v2)) ? v2 : 0);
					if (size > 0)
					{
						res.Add(new Disk(res.Count, S(d, "path"), S(d, "model").Trim(), S(d, "serial").Trim(), size));
					}
				}
				void Walk(JsonElement e)
				{
					string m = S(e, "mountpoint");
					if (m != null && m.Length > 0)
					{
						mounts.Add(m);
					}
					if (e.TryGetProperty("children", out var c))
					{
						foreach (JsonElement x in c.EnumerateArray())
						{
							Walk(x);
						}
					}
				}
			}
		}
		catch (Exception ex)
		{
			Log.Error("lsblk: диски для записи", ex);
		}
		return res;
		static string S(JsonElement e, string k)
		{
			if (!e.TryGetProperty(k, out var v3) || v3.ValueKind != JsonValueKind.String)
			{
				return "";
			}
			return v3.GetString() ?? "";
		}
	}

	public static async Task<JsonNode?> WriteImage(Disk d, string image, Action<Elevated.Line>? line)
	{
		if (!Os.Has("pkexec"))
		{
			throw new ApiException("Для записи на флешку нужен polkit (pkexec)", 501);
		}
		long len = new FileInfo(image).Length;
		if (len > d.Size)
		{
			throw new ApiException("Образ больше флешки");
		}
		line?.Invoke(new Elevated.Line("text", "Отключаю разделы флешки…", null, null));
		foreach (Part p in from x in Parts()
			where x.Disk == d.Path
			select x)
		{
			Os.Run("udisksctl", new _003C_003Ez__ReadOnlyArray<string>(new string[3] { "unmount", "-b", p.Dev }), 20000);
		}
		line?.Invoke(new Elevated.Line("progress", "Записываю образ… (система спросит пароль)", 0.0, null));
		ProcessStartInfo psi = new ProcessStartInfo("pkexec")
		{
			UseShellExecute = false,
			RedirectStandardError = true,
			RedirectStandardOutput = true,
			CreateNoWindow = true
		};
		string[] array = new string[7]
		{
			"dd",
			"if=" + image,
			"of=" + d.Path,
			"bs=4M",
			"conv=fsync",
			"oflag=direct",
			"status=progress"
		};
		foreach (string a in array)
		{
			psi.ArgumentList.Add(a);
		}
		using Process proc = Process.Start(psi);
		proc.StandardOutput.ReadToEndAsync();
		StringBuilder err = new StringBuilder();
		char[] buf = new char[512];
		StringBuilder cur = new StringBuilder();
		int n;
		while ((n = await proc.StandardError.ReadAsync(buf)) > 0)
		{
			for (int i = 0; i < n; i++)
			{
				char c = buf[i];
				if ((c == '\n' || c == '\r') ? true : false)
				{
					string s = cur.ToString();
					cur.Clear();
					Match m = Regex.Match(s, "^(\\d+) bytes");
					if (m != null && m.Success && long.TryParse(m.Groups[1].Value, out var done))
					{
						line?.Invoke(new Elevated.Line("progress", "Записываю образ…", Math.Round((double)done * 100.0 / (double)len, 1), null));
					}
					else if (s.Trim().Length > 0)
					{
						err.AppendLine(s.Trim());
					}
				}
				else
				{
					cur.Append(buf[i]);
				}
			}
		}
		await proc.WaitForExitAsync();
		if (proc.ExitCode == 126 || proc.ExitCode == 127)
		{
			throw new ApiException("Отменено: нужны права администратора");
		}
		if (proc.ExitCode != 0)
		{
			throw new ApiException("dd завершился с ошибкой: " + err.ToString().Trim().Split('\n')
				.LastOrDefault());
		}
		Os.Run("sync", Array.Empty<string>(), 120000);
		return JsonNode.Parse("{\"ok\":true,\"mode\":\"dd\"}");
	}

	public static string Signature()
	{
		try
		{
			string mounts = File.ReadAllText("/proc/self/mounts");
			string blocks = (Directory.Exists("/sys/block") ? string.Join(',', Directory.GetDirectories("/sys/block").Select(Path.GetFileName)) : "");
			return $"{mounts.GetHashCode()}|{blocks}";
		}
		catch
		{
			return "";
		}
	}
}
