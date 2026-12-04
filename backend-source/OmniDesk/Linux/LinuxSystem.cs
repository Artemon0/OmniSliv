using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using OmniDesk.Core;

namespace OmniDesk.Linux;

public sealed class LinuxSystem
{
	public sealed record Gpu(string Name, string Id, string Vendor, string Card);

	private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	private long[][] _prevCpu = Array.Empty<long[]>();

	private readonly Dictionary<string, (long rd, long wr, long io, long at)> _prevDisk = new Dictionary<string, (long, long, long, long)>();

	private static readonly HashSet<string> RealFs = new HashSet<string>
	{
		"ext2", "ext3", "ext4", "btrfs", "xfs", "f2fs", "zfs", "vfat", "exfat", "ntfs",
		"ntfs3", "fuseblk", "jfs", "reiserfs", "bcachefs"
	};

	private List<Gpu>? _gpus;

	private static string Read(string path)
	{
		try
		{
			return File.ReadAllText(path).Trim();
		}
		catch
		{
			return "";
		}
	}

	private static long ReadLong(string path)
	{
		if (!long.TryParse(Read(path), NumberStyles.Integer, Inv, out var v))
		{
			return 0L;
		}
		return v;
	}

	private static string? Opt(string path)
	{
		string s = Read(path);
		if (s == null || s.Length <= 0)
		{
			return null;
		}
		return s;
	}

	public (double Total, double[] Cores) Cpu()
	{
		List<string> lines = (from l in Read("/proc/stat").Split('\n')
			where l.StartsWith("cpu") && l.Length > 3 && char.IsDigit(l[3])
			select l).ToList();
		long[][] cur = lines.Select((string l) => (from x in l.Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1)
			select long.Parse(x, Inv)).ToArray()).ToArray();
		double[] cores = new double[cur.Length];
		double busyAll = 0.0;
		double all = 0.0;
		if (_prevCpu.Length == cur.Length)
		{
			for (int i = 0; i < cur.Length; i++)
			{
				long total = Sum(cur[i]) - Sum(_prevCpu[i]);
				long idle = Idle(cur[i]) - Idle(_prevCpu[i]);
				cores[i] = ((total > 0) ? Math.Clamp(100.0 * (double)(total - idle) / (double)total, 0.0, 100.0) : 0.0);
				busyAll += (double)(total - idle);
				all += (double)total;
			}
		}
		_prevCpu = cur;
		return (Total: (all > 0.0) ? (100.0 * busyAll / all) : 0.0, Cores: cores);
		static long Idle(long[] a)
		{
			return a[3] + ((a.Length > 4) ? a[4] : 0);
		}
		static long Sum(long[] a)
		{
			return a.Take(8).Sum();
		}
	}

	public static (double Mhz, double MaxMhz) Freq()
	{
		List<double> mhz = (from v in (from l in Read("/proc/cpuinfo").Split('\n')
				where l.StartsWith("cpu MHz")
				select l).Select((string l) =>
			{
				int num = l.IndexOf(':') + 1;
				double result;
				return (!double.TryParse(l.Substring(num, l.Length - num).Trim(), NumberStyles.Float, Inv, out result)) ? 0.0 : result;
			})
			where v > 0.0
			select v).ToList();
		double max = (double)ReadLong("/sys/devices/system/cpu/cpu0/cpufreq/cpuinfo_max_freq") / 1000.0;
		if (mhz.Count == 0)
		{
			List<double> cur = (Directory.Exists("/sys/devices/system/cpu") ? (from d in Directory.GetDirectories("/sys/devices/system/cpu", "cpu*")
				select (double)ReadLong(Path.Combine(d, "cpufreq/scaling_cur_freq")) / 1000.0 into v
				where v > 0.0
				select v).ToList() : new List<double>());
			mhz = cur;
		}
		return (Mhz: (mhz.Count > 0) ? mhz.Average() : 0.0, MaxMhz: (max > 0.0) ? max : mhz.DefaultIfEmpty(0.0).Max());
	}

	public static Dictionary<string, long> MemInfo()
	{
		Dictionary<string, long> d = new Dictionary<string, long>();
		string[] array = Read("/proc/meminfo").Split('\n');
		foreach (string l in array)
		{
			int i2 = l.IndexOf(':');
			if (i2 > 0)
			{
				string text = l;
				int num = i2 + 1;
				string num2 = text.Substring(num, text.Length - num).Trim().Split(' ')[0];
				if (long.TryParse(num2, NumberStyles.Integer, Inv, out var kb))
				{
					d[l.Substring(0, i2)] = kb * 1024;
				}
			}
		}
		return d;
	}

	public object Memory()
	{
		Dictionary<string, long> m = MemInfo();
		long total = m.GetValueOrDefault("MemTotal");
		long avail = m.GetValueOrDefault("MemAvailable", m.GetValueOrDefault("MemFree"));
		long swapT = m.GetValueOrDefault("SwapTotal");
		long swapF = m.GetValueOrDefault("SwapFree");
		return new
		{
			total = total,
			avail = avail,
			used = total - avail,
			load = ((total > 0) ? ((int)Math.Round(100.0 * (double)(total - avail) / (double)total)) : 0),
			commitTotal = total - avail + swapT - swapF,
			commitLimit = total + swapT
		};
	}

	public static List<(string Mount, string Device, string Fs)> Mounts()
	{
		List<(string, string, string)> list = new List<(string, string, string)>();
		HashSet<string> seen = new HashSet<string>();
		string[] array = Read("/proc/self/mounts").Split('\n');
		foreach (string l in array)
		{
			string[] p = l.Split(' ');
			if (p.Length >= 3 && p[0].StartsWith("/dev/") && RealFs.Contains(p[2]))
			{
				string mount = p[1].Replace("\\040", " ");
				if (!mount.StartsWith("/snap/") && !mount.StartsWith("/var/snap/") && !mount.StartsWith("/boot") && seen.Add(p[0]))
				{
					list.Add((mount, p[0], p[2]));
				}
			}
		}
		return list;
	}

	public List<object> Disks()
	{
		Dictionary<string, (long, long, long)> stats = new Dictionary<string, (long, long, long)>();
		string[] array = Read("/proc/diskstats").Split('\n');
		foreach (string l in array)
		{
			string[] p = l.Split(' ', StringSplitOptions.RemoveEmptyEntries);
			if (p.Length >= 14)
			{
				stats[p[2]] = (long.Parse(p[5], Inv) * 512, long.Parse(p[9], Inv) * 512, long.Parse(p[12], Inv));
			}
		}
		long now = Environment.TickCount64;
		List<object> list = new List<object>();
		foreach (var (mount, dev, fs) in Mounts())
		{
			try
			{
				DriveInfo d = new DriveInfo(mount);
				string name = Path.GetFileName(ResolveDev(dev));
				double busy = 0.0;
				double rbps = 0.0;
				double wbps = 0.0;
				if (stats.TryGetValue(name, out var st))
				{
					if (_prevDisk.TryGetValue(name, out (long, long, long, long) pv) && now > pv.Item4)
					{
						double dt = (double)(now - pv.Item4) / 1000.0;
						rbps = Math.Max(0.0, (double)(st.Item1 - pv.Item1) / dt);
						wbps = Math.Max(0.0, (double)(st.Item2 - pv.Item2) / dt);
						busy = Math.Clamp((double)(st.Item3 - pv.Item3) / (dt * 10.0), 0.0, 100.0);
					}
					_prevDisk[name] = (st.Item1, st.Item2, st.Item3, now);
				}
				bool removable = Read("/sys/class/block/" + BaseDisk(name) + "/removable") == "1";
				list.Add(new
				{
					name = mount,
					label = ((mount == "/") ? "Система" : Path.GetFileName(mount)),
					type = (removable ? "Removable" : "Fixed"),
					fs = fs,
					total = d.TotalSize,
					free = d.AvailableFreeSpace,
					busy = busy,
					readBps = rbps,
					writeBps = wbps
				});
			}
			catch
			{
			}
		}
		return list;
	}

	private static string ResolveDev(string dev)
	{
		try
		{
			return new FileInfo(dev).ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? dev;
		}
		catch
		{
			return dev;
		}
	}

	private static string BaseDisk(string part)
	{
		if (Directory.Exists("/sys/class/block/" + part + "/partition") || File.Exists("/sys/class/block/" + part + "/partition"))
		{
			try
			{
				return Path.GetFileName(Path.GetDirectoryName(new DirectoryInfo("/sys/class/block/" + part).ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? "") ?? part);
			}
			catch
			{
			}
		}
		return part;
	}

	public static object? Battery()
	{
		if (!Directory.Exists("/sys/class/power_supply"))
		{
			return null;
		}
		string bat = Directory.GetDirectories("/sys/class/power_supply").FirstOrDefault((string d) => Read(Path.Combine(d, "type")) == "Battery");
		if (bat == null)
		{
			return null;
		}
		bool ac = Directory.GetDirectories("/sys/class/power_supply").Any((string d) => Read(Path.Combine(d, "type")) == "Mains" && Read(Path.Combine(d, "online")) == "1");
		string status = Read(Path.Combine(bat, "status"));
		return new
		{
			percent = (int)ReadLong(Path.Combine(bat, "capacity")),
			ac = ac,
			charging = (status == "Charging"),
			secondsLeft = -1
		};
	}

	public static long BootTimeUnix()
	{
		string b = Read("/proc/stat").Split('\n').FirstOrDefault((string l) => l.StartsWith("btime "));
		if (b != null)
		{
			string text = b;
			if (long.TryParse(text.Substring(6, text.Length - 6).Trim(), out var t))
			{
				return t;
			}
		}
		return 0L;
	}

	public List<Gpu> Gpus()
	{
		if (_gpus != null)
		{
			return _gpus;
		}
		Dictionary<string, string> names = new Dictionary<string, string>();
		if (Os.Has("lspci"))
		{
			string[] array = Os.Run("lspci", new _003C_003Ez__ReadOnlySingleElementList<string>("-mm")).Out.Split('\n');
			foreach (string l in array)
			{
				List<string> q = (from m in Regex.Matches(l, "\"([^\"]*)\"")
					select m.Groups[1].Value).ToList();
				if (q.Count >= 3 && (q[0].Contains("VGA") || q[0].Contains("3D") || q[0].Contains("Display")))
				{
					names[l.Split(' ')[0]] = (q[1] + " " + q[2]).Replace(" Corporation", "").Replace("Advanced Micro Devices, Inc. ", "");
				}
			}
		}
		List<Gpu> list = new List<Gpu>();
		if (Directory.Exists("/sys/class/drm"))
		{
			foreach (string card in from c in Directory.GetDirectories("/sys/class/drm", "card*")
				where !Path.GetFileName(c).Contains('-')
				orderby c
				select c)
			{
				string dev = Path.Combine(card, "device");
				string vendor = Read(Path.Combine(dev, "vendor"));
				string pci = "";
				try
				{
					pci = Path.GetFileName(new DirectoryInfo(dev).ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? "");
				}
				catch
				{
				}
				string text;
				if (pci.Length <= 5)
				{
					text = pci;
				}
				else
				{
					string text2 = pci;
					text = text2.Substring(5, text2.Length - 5);
				}
				string shortPci = text;
				string valueOrDefault = names.GetValueOrDefault(shortPci);
				string text3 = valueOrDefault;
				if (text3 == null)
				{
					text3 = vendor switch
					{
						"0x10de" => "NVIDIA", 
						"0x1002" => "AMD", 
						"0x8086" => "Intel", 
						_ => "Видеокарта", 
					};
				}
				string name = text3;
				list.Add(new Gpu(name, (pci.Length > 0) ? pci : Path.GetFileName(card), vendor, card));
			}
		}
		return _gpus = list;
	}

	public object GpuStats()
	{
		List<(string Name, double Util, long Used, long Total)> nv = new List<(string, double, long, long)>();
		if (Gpus().Any((Gpu g) => g.Vendor == "0x10de") && Os.Has("nvidia-smi"))
		{
			string[] array = Os.Run("nvidia-smi", new _003C_003Ez__ReadOnlyArray<string>(new string[2] { "--query-gpu=name,utilization.gpu,memory.used,memory.total", "--format=csv,noheader,nounits" }), 3000).Out.Split('\n');
			foreach (string l in array)
			{
				string[] p = (from x in l.Split(',')
					select x.Trim()).ToArray();
				if (p.Length == 4 && double.TryParse(p[1], NumberStyles.Float, Inv, out var u))
				{
					nv.Add((p[0], u, long.TryParse(p[2], out var a) ? (a * 1048576) : 0, long.TryParse(p[3], out var b) ? (b * 1048576) : 0));
				}
			}
		}
		int nvi = 0;
		return ((IEnumerable<Gpu>)Gpus()).Select((Func<Gpu, object>)((Gpu g) =>
		{
			double num2 = 0.0;
			long num3 = 0L;
			long num4 = 0L;
			if (g.Vendor == "0x10de" && nvi < nv.Count)
			{
				double item = nv[nvi].Util;
				long item2 = nv[nvi].Used;
				num4 = nv[nvi].Total;
				num3 = item2;
				num2 = item;
				nvi++;
			}
			else
			{
				string path = Path.Combine(g.Card, "device");
				num2 = ReadLong(Path.Combine(path, "gpu_busy_percent"));
				num3 = ReadLong(Path.Combine(path, "mem_info_vram_used"));
				num4 = ReadLong(Path.Combine(path, "mem_info_vram_total"));
			}
			return new
			{
				name = g.Name,
				luid = g.Id,
				util = num2,
				engines = new Dictionary<string, double> { ["3D"] = num2 },
				dedicatedUsed = num3,
				sharedUsed = 0L,
				dedicatedTotal = num4,
				sharedTotal = 0L
			};
		})).ToList();
	}

	private static Dictionary<string, string> OsRelease()
	{
		Dictionary<string, string> d = new Dictionary<string, string>();
		string[] array = Read("/etc/os-release").Split('\n');
		foreach (string l in array)
		{
			int i2 = l.IndexOf('=');
			if (i2 > 0)
			{
				string key = l.Substring(0, i2);
				string text = l;
				int num = i2 + 1;
				d[key] = text.Substring(num, text.Length - num).Trim('"');
			}
		}
		return d;
	}

	public object Static()
	{
		Dictionary<string, string> osr = OsRelease();
		string[] cpuinfo = Read("/proc/cpuinfo").Split('\n');
		string flags = Cpu("flags") ?? "";
		long boot = BootTimeUnix();
		Dictionary<string, long> mem = MemInfo();
		List<object> disks = new List<object>();
		if (Os.Has("lsblk"))
		{
			try
			{
				using JsonDocument doc = JsonDocument.Parse(Os.Run("lsblk", new _003C_003Ez__ReadOnlyArray<string>(new string[5] { "-J", "-d", "-b", "-o", "NAME,MODEL,SIZE,ROTA,TRAN,TYPE" })).Out);
				foreach (JsonElement item in doc.RootElement.GetProperty("blockdevices").EnumerateArray())
				{
					JsonElement b = item;
					if (!b.TryGetProperty("type", out var t) || !(t.GetString() != "disk"))
					{
						bool rota = b.TryGetProperty("rota", out var r) && (r.ValueKind == JsonValueKind.True || r.ToString() == "1");
						long size = ((b.TryGetProperty("size", out var sz) && sz.TryGetInt64(out var szv)) ? szv : 0);
						string name = S("name");
						if (!name.StartsWith("loop") && !name.StartsWith("zram") && !name.StartsWith("ram"))
						{
							string m = S("model");
							string name2 = ((m != null && m.Length > 0) ? m.Trim() : name);
							string media = (rota ? "HDD" : "SSD");
							string tr = S("tran");
							disks.Add(new
							{
								name = name2,
								media = media,
								bus = ((tr != null && tr.Length > 0) ? tr.ToUpperInvariant() : "—"),
								size = size,
								health = "—"
							});
						}
					}
					string S(string k)
					{
						if (!b.TryGetProperty(k, out var v) || v.ValueKind != JsonValueKind.String)
						{
							return "";
						}
						return v.GetString() ?? "";
					}
				}
			}
			catch (Exception ex)
			{
				Log.Error("lsblk", ex);
			}
		}
		List<object> nets = (Directory.Exists("/sys/class/net") ? (from n in Directory.GetDirectories("/sys/class/net").Select(Path.GetFileName)
			where n != "lo" && Directory.Exists("/sys/class/net/" + n + "/device")
			select n).Select((Func<string, object>)((string n) =>
		{
			string? mac = Opt("/sys/class/net/" + n + "/address");
			long num = ReadLong("/sys/class/net/" + n + "/speed");
			return new
			{
				name = n,
				mac = mac,
				speed = ((num > 0) ? new long?(num * 1000000) : ((long?)null)),
				enabled = (Read("/sys/class/net/" + n + "/operstate") == "up"),
				manufacturer = (string)null
			};
		})).ToList() : new List<object>());
		List<object> sound = (from l in Read("/proc/asound/cards").Split('\n')
			where l.Contains(" - ")
			select l).Select((Func<string, object>)((string l) =>
		{
			int num = l.IndexOf(" - ", StringComparison.Ordinal) + 3;
			return new
			{
				name = l.Substring(num, l.Length - num).Trim(),
				manufacturer = (string)null,
				status = "OK"
			};
		})).ToList();
		List<object> monitors = (Directory.Exists("/sys/class/drm") ? (from path in Directory.GetDirectories("/sys/class/drm", "card*-*")
			where Read(Path.Combine(path, "status")) == "connected"
			select path).Select((Func<string, object>)((string text2) =>
		{
			string text = EdidName(Path.Combine(text2, "edid"));
			if (text == null)
			{
				string fileName = Path.GetFileName(text2);
				int num = Path.GetFileName(text2).IndexOf('-') + 1;
				text = fileName.Substring(num, fileName.Length - num);
			}
			return new
			{
				name = text,
				manufacturer = (string)null,
				year = (int?)null
			};
		})).ToList() : new List<object>());
		List<object> batteries = (Directory.Exists("/sys/class/power_supply") ? (from d in Directory.GetDirectories("/sys/class/power_supply")
			where Read(Path.Combine(d, "type")) == "Battery"
			select d).Select((Func<string, object>)((string d) =>
		{
			string? name4 = Opt(Path.Combine(d, "model_name")) ?? Path.GetFileName(d);
			long num = ReadLong(Path.Combine(d, "energy_full_design"));
			long design = ((num > 0) ? num : ReadLong(Path.Combine(d, "charge_full_design"))) / 1000;
			long num2 = ReadLong(Path.Combine(d, "energy_full"));
			return new
			{
				name = name4,
				design = design,
				full = ((num2 > 0) ? num2 : ReadLong(Path.Combine(d, "charge_full"))) / 1000,
				charge = ReadLong(Path.Combine(d, "capacity"))
			};
		})).ToList() : new List<object>());
		string? name3 = osr.GetValueOrDefault("PRETTY_NAME") ?? "Linux";
		string? valueOrDefault = osr.GetValueOrDefault("VERSION_ID");
		string build = Read("/proc/sys/kernel/osrelease");
		string arch = RuntimeInformation.OSArchitecture.ToString();
		string bootTime = ((boot > 0) ? DateTimeOffset.FromUnixTimeSeconds(boot).ToLocalTime().ToString("yyyy-MM-dd HH:mm") : null);
		string machineName = Environment.MachineName;
		string userName = Environment.UserName;
		string de = Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP");
		int c;
		return new
		{
			os = new
			{
				name = name3,
				version = valueOrDefault,
				build = build,
				arch = arch,
				installDate = (string)null,
				bootTime = bootTime,
				computer = machineName,
				user = userName,
				displayVersion = ((de != null && de.Length > 0) ? (de + " · " + (Os.Wayland ? "Wayland" : "X11")) : null)
			},
			system = new
			{
				manufacturer = Opt("/sys/class/dmi/id/sys_vendor"),
				model = Opt("/sys/class/dmi/id/product_name"),
				type = RuntimeInformation.OSArchitecture.ToString(),
				domain = (string)null
			},
			cpu = new[]
			{
				new
				{
					name = Cpu("model name"),
					manufacturer = Cpu("vendor_id"),
					cores = (int.TryParse(Cpu("cpu cores"), out c) ? c : Environment.ProcessorCount),
					threads = Environment.ProcessorCount,
					maxMhz = (int)Freq().MaxMhz,
					l2 = CacheKb(2),
					l3 = CacheKb(3),
					socket = (string)null,
					virtualization = (flags.Contains(" vmx") || flags.Contains(" svm"))
				}
			},
			board = new
			{
				manufacturer = Opt("/sys/class/dmi/id/board_vendor"),
				product = Opt("/sys/class/dmi/id/board_name"),
				version = Opt("/sys/class/dmi/id/board_version")
			},
			bios = new
			{
				manufacturer = Opt("/sys/class/dmi/id/bios_vendor"),
				version = Opt("/sys/class/dmi/id/bios_version"),
				date = Opt("/sys/class/dmi/id/bios_date")
			},
			ram = new
			{
				total = mem.GetValueOrDefault("MemTotal"),
				modules = Array.Empty<object>()
			},
			gpu = Gpus().Select((Gpu g) =>
			{
				string name4 = g.Name;
				string value;
				if (g.Vendor.Length <= 2)
				{
					value = "0";
				}
				else
				{
					string vendor = g.Vendor;
					value = vendor.Substring(2, vendor.Length - 2);
				}
				return new
				{
					name = name4,
					vendorId = Convert.ToUInt32(value, 16),
					dedicated = ReadLong(Path.Combine(g.Card, "device/mem_info_vram_total")),
					shared = 0L,
					driver = Opt(Path.Combine(g.Card, "device/driver/module/version")),
					driverDate = (string)null,
					resolution = (string)null
				};
			}),
			disks = disks,
			network = nets,
			sound = sound,
			monitors = monitors,
			battery = batteries,
			dotnet = RuntimeInformation.FrameworkDescription
		};
		static int CacheKb(int level)
		{
			if (!Directory.Exists("/sys/devices/system/cpu/cpu0/cache"))
			{
				return 0;
			}
			return (from d in Directory.GetDirectories("/sys/devices/system/cpu/cpu0/cache", "index*")
				where Read(Path.Combine(d, "level")) == level.ToString() && Read(Path.Combine(d, "type")) != "Instruction"
				select int.TryParse(Read(Path.Combine(d, "size")).TrimEnd('K'), out var result) ? result : 0).Sum();
		}
		string? Cpu(string key)
		{
			return cpuinfo.FirstOrDefault((string l) => l.StartsWith(key))?.Split(':', 2).ElementAtOrDefault(1)?.Trim();
		}
	}

	private static string? EdidName(string path)
	{
		try
		{
			byte[] e = File.ReadAllBytes(path);
			for (int o = 54; o + 18 <= Math.Min(e.Length, 126); o += 18)
			{
				if (e[o] == 0 && e[o + 1] == 0 && e[o + 3] == 252)
				{
					return Encoding.ASCII.GetString(e, o + 5, 13).Split('\n')[0].Trim();
				}
			}
		}
		catch
		{
		}
		return null;
	}

	public static object Devices()
	{
		List<(string, string, string, string)> items = new List<(string, string, string, string)>();
		if (Os.Has("lspci"))
		{
			string[] array = Os.Run("lspci", new _003C_003Ez__ReadOnlySingleElementList<string>("-mm")).Out.Split('\n');
			foreach (string l in array)
			{
				List<string> q = (from match in Regex.Matches(l, "\"([^\"]*)\"")
					select match.Groups[1].Value).ToList();
				if (q.Count >= 3)
				{
					items.Add((q[0], q[2], q[1], l.Split(' ')[0]));
				}
			}
		}
		if (Os.Has("lsusb"))
		{
			string[] array2 = Os.Run("lsusb", Array.Empty<string>()).Out.Split('\n');
			foreach (string l2 in array2)
			{
				Match m = Regex.Match(l2, "ID ([0-9a-f]{4}:[0-9a-f]{4}) (.+)$");
				if (m.Success && !m.Groups[2].Value.Contains("root hub"))
				{
					items.Add(("USB", m.Groups[2].Value.Trim(), null, m.Groups[1].Value));
				}
			}
		}
		return items.GroupBy(((string Cls, string Name, string Maker, string Id) tuple) => tuple.Cls).OrderBy((IGrouping<string, (string Cls, string Name, string Maker, string Id)> g) => g.Key).Select((IGrouping<string, (string Cls, string Name, string Maker, string Id)> g) => new
		{
			cls = g.Key,
			items = from tuple in g
				select new
				{
					name = tuple.Name,
					manufacturer = tuple.Maker,
					status = "OK",
					id = tuple.Id
				} into anon
				orderby anon.name
				select anon
		})
			.ToList();
	}
}
