using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Win32;
using OmniDesk.Core;
using OmniDesk.Linux;

namespace OmniDesk.Services;

public sealed class SystemInfoService(EventHub hub) : BackgroundService
{
	private readonly int _cores = Environment.ProcessorCount;

	private Native.ProcessorPerformanceInfo[] _prevCores = Array.Empty<Native.ProcessorPerformanceInfo>();

	private readonly Dictionary<string, (long rx, long tx)> _prevNet = new Dictionary<string, (long, long)>();

	private long _prevNetTick;

	private readonly Dictionary<int, (TimeSpan cpu, long tick)> _prevProc = new Dictionary<int, (TimeSpan, long)>();

	private readonly object _procLock = new object();

	private volatile object? _gpuStats;

	private volatile Dictionary<string, (double busy, double read, double write)> _diskStats = new Dictionary<string, (double, double, double)>();

	private List<GpuAdapter>? _adapters;

	private object? _staticCache;

	private readonly LinuxSystem _lx = new LinuxSystem();

	public object? Latest { get; private set; }

	protected override async Task ExecuteAsync(CancellationToken ct)
	{
		Task.Run(() => SlowLoop(ct), ct);
		while (!ct.IsCancellationRequested)
		{
			try
			{
				if (hub.ClientCount > 0)
				{
					Latest = Sample();
					hub.Publish("sys.stats", Latest);
				}
			}
			catch (Exception ex)
			{
				Log.Error("Ошибка сбора телеметрии", ex);
			}
			await Task.Delay(1000, ct);
		}
	}

	private async Task SlowLoop(CancellationToken ct)
	{
		while (!ct.IsCancellationRequested)
		{
			if (hub.ClientCount > 0)
			{
				try
				{
					_gpuStats = SampleGpu();
				}
				catch
				{
				}
				try
				{
					_diskStats = SampleDisks();
				}
				catch
				{
				}
			}
			await Task.Delay(2000, ct);
		}
	}

	private object SampleLinux()
	{
		var (total, cores) = _lx.Cpu();
		var (mhz, maxMhz) = LinuxSystem.Freq();
		return new
		{
			cpu = new { total, cores, mhz, maxMhz },
			mem = _lx.Memory(),
			gpu = _gpuStats,
			disks = _lx.Disks(),
			net = SampleNet(),
			battery = LinuxSystem.Battery(),
			uptime = Environment.TickCount64 / 1000
		};
	}

	private List<object> SampleNet()
	{
		long nowTick = Environment.TickCount64;
		double dt = ((_prevNetTick == 0L) ? 1.0 : Math.Max(0.001, (double)(nowTick - _prevNetTick) / 1000.0));
		List<object> nets = new List<object>();
		NetworkInterface[] allNetworkInterfaces = NetworkInterface.GetAllNetworkInterfaces();
		foreach (NetworkInterface ni in allNetworkInterfaces)
		{
			if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback)
			{
				continue;
			}
			try
			{
				IPInterfaceStatistics s = ni.GetIPStatistics();
				long rx = s.BytesReceived;
				long tx = s.BytesSent;
				double rxBps = 0.0;
				double txBps = 0.0;
				if (_prevNet.TryGetValue(ni.Id, out (long, long) prev))
				{
					rxBps = Math.Max(0.0, (double)(rx - prev.Item1) / dt);
					txBps = Math.Max(0.0, (double)(tx - prev.Item2) / dt);
				}
				_prevNet[ni.Id] = (rx, tx);
				nets.Add(new
				{
					id = ni.Id,
					name = ni.Name,
					desc = ni.Description,
					type = ni.NetworkInterfaceType.ToString(),
					speed = ni.Speed,
					rx = rx,
					tx = tx,
					rxBps = rxBps,
					txBps = txBps
				});
			}
			catch
			{
			}
		}
		_prevNetTick = nowTick;
		return nets;
	}

	public object Sample()
	{
		if (!OperatingSystem.IsWindows())
		{
			return SampleLinux();
		}
		Native.ProcessorPerformanceInfo[] cur = Native.ReadCoreTimes(_cores);
		double[] cores = new double[cur.Length];
		double totalBusy = 0.0;
		double totalAll = 0.0;
		if (_prevCores.Length == cur.Length)
		{
			for (int i = 0; i < cur.Length; i++)
			{
				long idle = cur[i].IdleTime - _prevCores[i].IdleTime;
				long all = cur[i].KernelTime - _prevCores[i].KernelTime + (cur[i].UserTime - _prevCores[i].UserTime);
				cores[i] = ((all > 0) ? Math.Clamp(100.0 * (double)(all - idle) / (double)all, 0.0, 100.0) : 0.0);
				totalBusy += (double)(all - idle);
				totalAll += (double)all;
			}
		}
		_prevCores = cur;
		Native.ProcessorPowerInformation[] freq = Native.ReadCoreFrequencies(_cores);
		double mhz = ((freq.Length != 0) ? ((IEnumerable<Native.ProcessorPowerInformation>)freq).Average((Func<Native.ProcessorPowerInformation, double>)((Native.ProcessorPowerInformation f) => f.CurrentMhz)) : 0.0);
		double maxMhz = ((freq.Length != 0) ? ((IEnumerable<Native.ProcessorPowerInformation>)freq).Max((Func<Native.ProcessorPowerInformation, double>)((Native.ProcessorPowerInformation f) => f.MaxMhz)) : 0.0);
		Native.MemoryStatusEx m = Native.Memory();
		List<object> nets = SampleNet();
		Dictionary<string, (double, double, double)> ds = _diskStats;
		List<object> disks = new List<object>();
		foreach (DriveInfo d in Os.Drives())
		{
			try
			{
				if (d.IsReady)
				{
					string key = d.Name.TrimEnd('\\');
					ds.TryGetValue(key, out var perf);
					disks.Add(new
					{
						name = key,
						label = d.VolumeLabel,
						type = d.DriveType.ToString(),
						fs = d.DriveFormat,
						total = d.TotalSize,
						free = d.AvailableFreeSpace,
						busy = perf.Item1,
						readBps = perf.Item2,
						writeBps = perf.Item3
					});
				}
			}
			catch
			{
			}
		}
		object battery = null;
		if (Native.GetSystemPowerStatus(out var ps) && ps.BatteryFlag != 128 && ps.BatteryFlag != byte.MaxValue)
		{
			battery = new
			{
				percent = ps.BatteryLifePercent,
				ac = (ps.ACLineStatus == 1),
				charging = ((ps.BatteryFlag & 8) != 0),
				secondsLeft = ps.BatteryLifeTime
			};
		}
		return new
		{
			cpu = new
			{
				total = ((totalAll > 0.0) ? (100.0 * totalBusy / totalAll) : 0.0),
				cores = cores,
				mhz = mhz,
				maxMhz = maxMhz
			},
			mem = new
			{
				total = m.TotalPhys,
				avail = m.AvailPhys,
				used = m.TotalPhys - m.AvailPhys,
				load = m.MemoryLoad,
				commitTotal = m.TotalPageFile - m.AvailPageFile,
				commitLimit = m.TotalPageFile
			},
			gpu = _gpuStats,
			disks = disks,
			net = nets,
			battery = battery,
			uptime = Environment.TickCount64 / 1000
		};
	}

	public List<GpuAdapter> Adapters()
	{
		if (_adapters != null)
		{
			return _adapters;
		}
		if (!OperatingSystem.IsWindows())
		{
			return _adapters = (from g in _lx.Gpus()
				select new GpuAdapter(g.Name, g.Id, 0u, 0u, 0uL, 0uL)).ToList();
		}
		try
		{
			_adapters = Dxgi.Enumerate();
		}
		catch (Exception ex)
		{
			Log.Error("DXGI", ex);
			_adapters = new List<GpuAdapter>();
		}
		return _adapters;
	}

	private object SampleGpu()
	{
		if (!OperatingSystem.IsWindows())
		{
			return _lx.GpuStats();
		}
		List<GpuAdapter> adapters = Adapters();
		Dictionary<string, Dictionary<string, double>> engines = new Dictionary<string, Dictionary<string, double>>();
		using (ManagementObjectSearcher s = new ManagementObjectSearcher("root\\cimv2", "SELECT Name, UtilizationPercentage FROM Win32_PerfFormattedData_GPUPerformanceCounters_GPUEngine"))
		{
			foreach (ManagementBaseObject o in s.Get())
			{
				string name = o["Name"]?.ToString() ?? "";
				double util = Convert.ToDouble(o["UtilizationPercentage"] ?? ((object)0));
				int li = name.IndexOf("luid_", StringComparison.Ordinal);
				int ei = name.IndexOf("engtype_", StringComparison.Ordinal);
				if (li >= 0 && ei >= 0)
				{
					string luid = name.Substring(li, 26).ToLowerInvariant();
					string text = name;
					int num = ei + 8;
					string eng = text.Substring(num, text.Length - num);
					if (!engines.TryGetValue(luid, out Dictionary<string, double> map))
					{
						map = (engines[luid] = new Dictionary<string, double>());
					}
					map[eng] = map.GetValueOrDefault(eng) + util;
				}
			}
		}
		Dictionary<string, (ulong ded, ulong shared)> mem = new Dictionary<string, (ulong, ulong)>();
		using (ManagementObjectSearcher s2 = new ManagementObjectSearcher("root\\cimv2", "SELECT Name, DedicatedUsage, SharedUsage FROM Win32_PerfFormattedData_GPUPerformanceCounters_GPUAdapterMemory"))
		{
			foreach (ManagementBaseObject o2 in s2.Get())
			{
				string name2 = o2["Name"]?.ToString() ?? "";
				int li2 = name2.IndexOf("luid_", StringComparison.Ordinal);
				if (li2 >= 0)
				{
					string luid2 = name2.Substring(li2, 26).ToLowerInvariant();
					(ulong, ulong) prev = mem.GetValueOrDefault(luid2);
					mem[luid2] = (prev.Item1 + Convert.ToUInt64(o2["DedicatedUsage"] ?? ((object)0uL)), prev.Item2 + Convert.ToUInt64(o2["SharedUsage"] ?? ((object)0uL)));
				}
			}
		}
		return adapters.Select((GpuAdapter a) =>
		{
			Dictionary<string, double> source = engines.GetValueOrDefault(a.Luid) ?? new Dictionary<string, double>();
			Dictionary<string, double> dictionary2 = source.ToDictionary((KeyValuePair<string, double> kv) => kv.Key, (KeyValuePair<string, double> kv) => Math.Min(100.0, kv.Value));
			(ulong, ulong) valueOrDefault = mem.GetValueOrDefault(a.Luid);
			return new
			{
				name = a.Name,
				luid = a.Luid,
				util = ((dictionary2.Count > 0) ? dictionary2.Values.Max() : 0.0),
				engines = dictionary2,
				dedicatedUsed = valueOrDefault.Item1,
				sharedUsed = valueOrDefault.Item2,
				dedicatedTotal = a.DedicatedMemory,
				sharedTotal = a.SharedMemory
			};
		}).ToList();
	}

	private Dictionary<string, (double, double, double)> SampleDisks()
	{
		Dictionary<string, (double, double, double)> res = new Dictionary<string, (double, double, double)>();
		if (!OperatingSystem.IsWindows())
		{
			return res;
		}
		using ManagementObjectSearcher s = new ManagementObjectSearcher("root\\cimv2", "SELECT Name, PercentDiskTime, DiskReadBytesPersec, DiskWriteBytesPersec FROM Win32_PerfFormattedData_PerfDisk_LogicalDisk");
		foreach (ManagementBaseObject o in s.Get())
		{
			string name = o["Name"]?.ToString() ?? "";
			if (name.Length == 2 && name[1] == ':')
			{
				res[name] = (Math.Min(100.0, Convert.ToDouble(o["PercentDiskTime"] ?? ((object)0))), Convert.ToDouble(o["DiskReadBytesPersec"] ?? ((object)0)), Convert.ToDouble(o["DiskWriteBytesPersec"] ?? ((object)0)));
			}
		}
		return res;
	}

	private static List<Dictionary<string, object?>> Wmi(string query, string scope = "root\\cimv2")
	{
		List<Dictionary<string, object>> list = new List<Dictionary<string, object>>();
		try
		{
			using ManagementObjectSearcher s = new ManagementObjectSearcher(scope, query);
			foreach (ManagementBaseObject o in s.Get())
			{
				Dictionary<string, object> d = new Dictionary<string, object>();
				foreach (PropertyData p in o.Properties)
				{
					object v = p.Value;
					if (v is ushort[] arr)
					{
						v = new string((from c in arr
							where c != 0
							select (char)c).ToArray());
					}
					d[p.Name] = ((v is Array a && !(v is string)) ? string.Join(", ", a.Cast<object>()) : v);
				}
				list.Add(d);
			}
		}
		catch (Exception ex)
		{
			Log.Error("WMI: " + query, ex);
		}
		return list;
	}

	private static object? F(Dictionary<string, object?> d, string k)
	{
		if (!d.TryGetValue(k, out object v))
		{
			return null;
		}
		return v;
	}

	public object Static(bool refresh = false)
	{
		if (_staticCache != null && !refresh)
		{
			return _staticCache;
		}
		if (!OperatingSystem.IsWindows())
		{
			return _staticCache = _lx.Static();
		}
		Dictionary<string, object> os = Wmi("SELECT Caption, Version, BuildNumber, OSArchitecture, InstallDate, LastBootUpTime, RegisteredUser, CSName FROM Win32_OperatingSystem").FirstOrDefault() ?? new Dictionary<string, object>();
		Dictionary<string, object> cs = Wmi("SELECT Manufacturer, Model, SystemType, TotalPhysicalMemory, Domain, UserName FROM Win32_ComputerSystem").FirstOrDefault() ?? new Dictionary<string, object>();
		List<Dictionary<string, object>> cpus = Wmi("SELECT Name, Manufacturer, NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed, L2CacheSize, L3CacheSize, SocketDesignation, VirtualizationFirmwareEnabled FROM Win32_Processor");
		Dictionary<string, object> board = Wmi("SELECT Manufacturer, Product, Version, SerialNumber FROM Win32_BaseBoard").FirstOrDefault() ?? new Dictionary<string, object>();
		Dictionary<string, object> bios = Wmi("SELECT Manufacturer, SMBIOSBIOSVersion, ReleaseDate FROM Win32_BIOS").FirstOrDefault() ?? new Dictionary<string, object>();
		List<Dictionary<string, object>> ram = Wmi("SELECT Capacity, Speed, ConfiguredClockSpeed, Manufacturer, PartNumber, DeviceLocator, FormFactor, SMBIOSMemoryType FROM Win32_PhysicalMemory");
		List<Dictionary<string, object?>> video = Wmi("SELECT Name, DriverVersion, DriverDate, CurrentHorizontalResolution, CurrentVerticalResolution, CurrentRefreshRate, VideoProcessor FROM Win32_VideoController");
		List<Dictionary<string, object>> physDisks = Wmi("SELECT FriendlyName, MediaType, BusType, Size, HealthStatus, SpindleSpeed FROM MSFT_PhysicalDisk", "root\\Microsoft\\Windows\\Storage");
		List<Dictionary<string, object>> nets = Wmi("SELECT Name, MACAddress, Speed, NetEnabled, AdapterType, Manufacturer FROM Win32_NetworkAdapter WHERE PhysicalAdapter = TRUE");
		List<Dictionary<string, object>> sound = Wmi("SELECT Name, Manufacturer, Status FROM Win32_SoundDevice");
		List<Dictionary<string, object>> monitors = Wmi("SELECT ManufacturerName, UserFriendlyName, YearOfManufacture FROM WmiMonitorID", "root\\wmi");
		List<Dictionary<string, object>> battery = Wmi("SELECT Name, DesignCapacity, FullChargeCapacity, EstimatedChargeRemaining, Chemistry FROM Win32_Battery");
		_staticCache = new
		{
			os = new
			{
				name = F(os, "Caption"),
				version = F(os, "Version"),
				build = F(os, "BuildNumber"),
				arch = F(os, "OSArchitecture"),
				installDate = WmiDate(F(os, "InstallDate")),
				bootTime = WmiDate(F(os, "LastBootUpTime")),
				computer = Environment.MachineName,
				user = Environment.UserName,
				displayVersion = Registry.GetValue("HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion", "DisplayVersion", null)?.ToString()
			},
			system = new
			{
				manufacturer = F(cs, "Manufacturer"),
				model = F(cs, "Model"),
				type = F(cs, "SystemType"),
				domain = F(cs, "Domain")
			},
			cpu = cpus.Select((Dictionary<string, object> c) => new
			{
				name = F(c, "Name")?.ToString()?.Trim(),
				manufacturer = F(c, "Manufacturer"),
				cores = F(c, "NumberOfCores"),
				threads = F(c, "NumberOfLogicalProcessors"),
				maxMhz = F(c, "MaxClockSpeed"),
				l2 = F(c, "L2CacheSize"),
				l3 = F(c, "L3CacheSize"),
				socket = F(c, "SocketDesignation"),
				virtualization = F(c, "VirtualizationFirmwareEnabled")
			}),
			board = new
			{
				manufacturer = F(board, "Manufacturer"),
				product = F(board, "Product"),
				version = F(board, "Version")
			},
			bios = new
			{
				manufacturer = F(bios, "Manufacturer"),
				version = F(bios, "SMBIOSBIOSVersion"),
				date = WmiDate(F(bios, "ReleaseDate"))
			},
			ram = new
			{
				total = Native.Memory().TotalPhys,
				modules = ram.Select((Dictionary<string, object> r) => new
				{
					capacity = Convert.ToUInt64(F(r, "Capacity") ?? ((object)0uL)),
					speed = (F(r, "ConfiguredClockSpeed") ?? F(r, "Speed")),
					manufacturer = F(r, "Manufacturer")?.ToString()?.Trim(),
					part = F(r, "PartNumber")?.ToString()?.Trim(),
					slot = F(r, "DeviceLocator"),
					type = MemType(F(r, "SMBIOSMemoryType"))
				})
			},
			gpu = Adapters().Select((GpuAdapter a) =>
			{
				Dictionary<string, object> dictionary = video.FirstOrDefault((Dictionary<string, object> x) => string.Equals(F(x, "Name")?.ToString(), a.Name, StringComparison.OrdinalIgnoreCase));
				return new
				{
					name = a.Name,
					vendorId = a.VendorId,
					dedicated = a.DedicatedMemory,
					shared = a.SharedMemory,
					driver = ((dictionary == null) ? null : F(dictionary, "DriverVersion")),
					driverDate = ((dictionary == null) ? null : WmiDate(F(dictionary, "DriverDate"))),
					resolution = ((dictionary == null || F(dictionary, "CurrentHorizontalResolution") == null) ? null : $"{F(dictionary, "CurrentHorizontalResolution")}×{F(dictionary, "CurrentVerticalResolution")} @ {F(dictionary, "CurrentRefreshRate")} Гц")
				};
			}),
			disks = physDisks.Select((Dictionary<string, object> d) =>
			{
				object name = F(d, "FriendlyName");
				string media = MediaType(F(d, "MediaType"));
				string bus = BusType(F(d, "BusType"));
				ulong size = Convert.ToUInt64(F(d, "Size") ?? ((object)0uL));
				return new
				{
					name = name,
					media = media,
					bus = bus,
					size = size,
					health = Convert.ToInt32(F(d, "HealthStatus") ?? ((object)0)) switch
					{
						0 => "Исправен", 
						1 => "Предупреждение", 
						2 => "Неисправен", 
						_ => "—", 
					}
				};
			}),
			network = nets.Select((Dictionary<string, object> n) => new
			{
				name = F(n, "Name"),
				mac = F(n, "MACAddress"),
				speed = F(n, "Speed"),
				enabled = F(n, "NetEnabled"),
				manufacturer = F(n, "Manufacturer")
			}),
			sound = sound.Select((Dictionary<string, object> s) => new
			{
				name = F(s, "Name"),
				manufacturer = F(s, "Manufacturer"),
				status = F(s, "Status")
			}),
			monitors = monitors.Select((Dictionary<string, object> mo) => new
			{
				name = F(mo, "UserFriendlyName"),
				manufacturer = F(mo, "ManufacturerName"),
				year = F(mo, "YearOfManufacture")
			}),
			battery = battery.Select((Dictionary<string, object> b) => new
			{
				name = F(b, "Name"),
				design = F(b, "DesignCapacity"),
				full = F(b, "FullChargeCapacity"),
				charge = F(b, "EstimatedChargeRemaining")
			}),
			dotnet = RuntimeInformation.FrameworkDescription
		};
		return _staticCache;
		static string BusType(object? v)
		{
			return Convert.ToInt32(v ?? ((object)0)) switch
			{
				1 => "SCSI", 
				3 => "ATA", 
				7 => "USB", 
				8 => "RAID", 
				10 => "SAS", 
				11 => "SATA", 
				12 => "SD", 
				17 => "NVMe", 
				_ => "—", 
			};
		}
		static string MediaType(object? v)
		{
			return Convert.ToInt32(v ?? ((object)0)) switch
			{
				3 => "HDD", 
				4 => "SSD", 
				5 => "SCM", 
				_ => "—", 
			};
		}
		static string MemType(object? v)
		{
			return Convert.ToInt32(v ?? ((object)0)) switch
			{
				20 => "DDR", 
				21 => "DDR2", 
				24 => "DDR3", 
				26 => "DDR4", 
				34 => "DDR5", 
				35 => "LPDDR5", 
				_ => "", 
			};
		}
	}

	private static string? WmiDate(object? v)
	{
		if (!(v is string { Length: >=14 } s))
		{
			return v?.ToString();
		}
		try
		{
			return ManagementDateTimeConverter.ToDateTime(s).ToString("yyyy-MM-dd HH:mm");
		}
		catch
		{
			return s;
		}
	}

	public object Devices()
	{
		if (!OperatingSystem.IsWindows())
		{
			return LinuxSystem.Devices();
		}
		List<Dictionary<string, object>> all = Wmi("SELECT Name, PNPClass, Manufacturer, Status, Present, DeviceID FROM Win32_PnPEntity");
		return from d in all
			where F(d, "Name") != null
			group d by F(d, "PNPClass")?.ToString() ?? "Other" into g
			orderby g.Key
			select new
			{
				cls = g.Key,
				items = from d in g
					select new
					{
						name = F(d, "Name"),
						manufacturer = F(d, "Manufacturer"),
						status = F(d, "Status"),
						id = F(d, "DeviceID")
					} into d
					orderby d.name?.ToString()
					select d
			};
	}

	public List<ProcInfo> Processes()
	{
		List<ProcInfo> list = new List<ProcInfo>();
		long tick = Stopwatch.GetTimestamp();
		lock (_procLock)
		{
			HashSet<int> seen = new HashSet<int>();
			Process[] processes = Process.GetProcesses();
			foreach (Process p in processes)
			{
				using (p)
				{
					try
					{
						seen.Add(p.Id);
						double cpu = 0.0;
						try
						{
							TimeSpan t = p.TotalProcessorTime;
							if (_prevProc.TryGetValue(p.Id, out (TimeSpan, long) prev))
							{
								double dtSec = (double)(tick - prev.Item2) / (double)Stopwatch.Frequency;
								if (dtSec > 0.0)
								{
									cpu = Math.Clamp((t - prev.Item1).TotalSeconds / dtSec / (double)_cores * 100.0, 0.0, 100.0);
								}
							}
							_prevProc[p.Id] = (t, tick);
						}
						catch
						{
						}
						string path = null;
						try
						{
							path = p.MainModule?.FileName;
						}
						catch
						{
						}
						list.Add(new ProcInfo(p.Id, p.ProcessName, SafeTitle(p), p.WorkingSet64, Math.Round(cpu, 1), p.Threads.Count, path));
					}
					catch
					{
					}
				}
			}
			foreach (int dead in _prevProc.Keys.Where((int k) => !seen.Contains(k)).ToList())
			{
				_prevProc.Remove(dead);
			}
			return list;
		}
	}

	private static string SafeTitle(Process p)
	{
		try
		{
			return p.MainWindowTitle;
		}
		catch
		{
			return "";
		}
	}
}
