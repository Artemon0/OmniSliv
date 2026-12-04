using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class KeyboardProfile(KeyStatsService stats)
{
	public sealed record KeyInfo(string Id, string Status, string Why);

	public sealed record Profile(bool Laptop, List<string> Keyboards, List<KeyInfo> Keys);

	private struct SpDeviceInterfaceData
	{
		public int cbSize;

		public Guid InterfaceClassGuid;

		public int Flags;

		public nint Reserved;
	}

	private struct HiddAttributes
	{
		public int Size;

		public ushort VendorID;

		public ushort ProductID;

		public ushort VersionNumber;
	}

	private struct PowerStatus
	{
		public byte ACLineStatus;

		public byte BatteryFlag;

		public byte BatteryLifePercent;

		public byte SystemStatusFlag;

		public int BatteryLifeTime;

		public int BatteryFullLifeTime;
	}

	private static readonly Dictionary<string, (int Vk, ushort Usage)> Map = new Dictionary<string, (int, ushort)>
	{
		["calc"] = (183, 402),
		["explorer"] = (182, 404),
		["mail"] = (180, 394),
		["media"] = (181, 387),
		["browser"] = (172, 547),
		["search"] = (170, 545),
		["printscreen"] = (44, 0),
		["winexplorer"] = (69, 0),
		["winclipboard"] = (86, 0)
	};

	private Profile? _cached;

	private long _at;

	private static readonly Guid HidInterface = new Guid("4D1E55B2-F16F-11CF-88CB-001111000030");

	public Profile Get()
	{
		if (_cached != null && Environment.TickCount64 - _at < 30000)
		{
			return _cached;
		}
		HashSet<int> seen = stats.SeenKeys();
		(List<string>, HashSet<ushort>, bool) tuple = Hid();
		List<string> names = tuple.Item1;
		HashSet<ushort> usages = tuple.Item2;
		bool generic = tuple.Item3;
		bool laptop = IsLaptop();
		List<KeyInfo> keys = Map.Select((KeyValuePair<string, (int Vk, ushort Usage)> kv) =>
		{
			var (item, num) = kv.Value;
			if (num == 0)
			{
				return new KeyInfo(kv.Key, "has", "обычная клавиша");
			}
			if (seen.Contains(item))
			{
				return new KeyInfo(kv.Key, "has", "вы уже нажимали эту клавишу");
			}
			if (usages.Contains(num))
			{
				return new KeyInfo(kv.Key, "has", "клавиатура сообщает, что такая клавиша есть");
			}
			return (usages.Count > 0 && !generic && !laptop) ? new KeyInfo(kv.Key, "no", "на подключённой клавиатуре такой клавиши нет") : new KeyInfo(kv.Key, "maybe", laptop ? "на ноутбуке ищите Fn + клавишу со значком" : "если такая клавиша есть — нажмите её, OmniDesk запомнит");
		}).ToList();
		_cached = new Profile(laptop, names, keys);
		_at = Environment.TickCount64;
		return _cached;
	}

	public void Invalidate()
	{
		_cached = null;
	}

	private static bool IsLaptop()
	{
		try
		{
			if (GetSystemPowerStatus(out var ps) && ps.BatteryFlag != 128 && ps.BatteryFlag != byte.MaxValue)
			{
				return true;
			}
			using ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT ChassisTypes FROM Win32_SystemEnclosure");
			foreach (ManagementBaseObject o in s.Get())
			{
				if (o["ChassisTypes"] is ushort[] t && t.Any((ushort x) =>
				{
					switch (x)
					{
					case 8:
					case 9:
					case 10:
					case 11:
					case 12:
					case 14:
					case 18:
					case 21:
					case 30:
					case 31:
					case 32:
						return true;
					default:
						return false;
					}
				}))
				{
					return true;
				}
			}
		}
		catch
		{
		}
		return false;
	}

	private unsafe static (List<string> Names, HashSet<ushort> Usages, bool Generic) Hid()
	{
		List<string> names = new List<string>();
		HashSet<ushort> usages = new HashSet<ushort>();
		bool generic = false;
		HashSet<(ushort, ushort)> keyboards = new HashSet<(ushort, ushort)>();
		List<((ushort, ushort), List<(ushort, ushort)>)> consumer = new List<((ushort, ushort), List<(ushort, ushort)>)>();
		try
		{
			Guid guid = HidInterface;
			nint set = SetupDiGetClassDevsW(ref guid, null, 0, 18);
			if (set == -1)
			{
				return (Names: names, Usages: usages, Generic: false);
			}
			try
			{
				SpDeviceInterfaceData data = new SpDeviceInterfaceData
				{
					cbSize = Marshal.SizeOf<SpDeviceInterfaceData>()
				};
				for (uint i = 0u; i < 256 && SetupDiEnumDeviceInterfaces(set, 0, ref guid, i, ref data); i++)
				{
					SetupDiGetDeviceInterfaceDetailW(set, ref data, 0, 0, out var size, 0);
					if (size <= 0)
					{
						continue;
					}
					nint buf = Marshal.AllocHGlobal(size);
					try
					{
						*(int*)buf = ((IntPtr.Size == 8) ? 8 : 6);
						if (!SetupDiGetDeviceInterfaceDetailW(set, ref data, buf, size, out var _, 0))
						{
							continue;
						}
						string path = Marshal.PtrToStringUni(buf + 4);
						if (path == null)
						{
							continue;
						}
						using SafeFileHandle h = CreateFileW(path, 0u, 3u, 0, 3u, 0u, 0);
						if (h.IsInvalid)
						{
							continue;
						}
						HiddAttributes attr = new HiddAttributes
						{
							Size = Marshal.SizeOf<HiddAttributes>()
						};
						if (!HidD_GetAttributes(h, ref attr) || !HidD_GetPreparsedData(h, out var pp))
						{
							continue;
						}
						try
						{
							byte* caps = stackalloc byte[64];
							if (HidP_GetCaps(pp, caps) != 1114112)
							{
								continue;
							}
							ushort usage = *(ushort*)caps;
							ushort page = ((ushort*)caps)[1];
							ushort nButtons = ((ushort*)caps)[23];
							(ushort, ushort) id = (attr.VendorID, attr.ProductID);
							if (page == 1 && usage == 6)
							{
								keyboards.Add(id);
								string name = Product(h);
								if (!string.IsNullOrWhiteSpace(name) && !names.Contains(name))
								{
									names.Add(name);
								}
							}
							else
							{
								if (page != 12 || usage != 1 || nButtons <= 0)
								{
									continue;
								}
								byte[] bc = new byte[72 * nButtons];
								fixed (byte* b = bc)
								{
									ushort len = nButtons;
									if (HidP_GetButtonCaps(0, b, ref len, pp) != 1114112)
									{
										continue;
									}
									List<(ushort, ushort)> ranges = new List<(ushort, ushort)>();
									for (int k = 0; k < len; k++)
									{
										byte* e = b + k * 72;
										if (*(ushort*)e == 12)
										{
											bool isRange = e[12] != 0;
											ushort min = ((ushort*)e)[28];
											ushort max = (isRange ? ((ushort*)e)[29] : min);
											ranges.Add((min, max));
										}
									}
									consumer.Add((id, ranges));
								}
								continue;
							}
						}
						finally
						{
							HidD_FreePreparsedData(pp);
						}
					}
					finally
					{
						Marshal.FreeHGlobal(buf);
					}
				}
			}
			finally
			{
				SetupDiDestroyDeviceInfoList(set);
			}
		}
		catch (Exception ex)
		{
			Log.Info("Клавиатура: HID: " + ex.Message);
		}
		foreach (var (id2, ranges2) in consumer.Where((((ushort, ushort) Id, List<(ushort Min, ushort Max)> Ranges) c) => keyboards.Contains(c.Id)))
		{
			foreach (var (min2, max2) in ranges2)
			{
				if (max2 - min2 > 64)
				{
					generic = true;
					continue;
				}
				for (ushort u = min2; u <= max2; u++)
				{
					usages.Add(u);
				}
			}
		}
		return (Names: names, Usages: usages, Generic: generic);
	}

	private static string? Product(SafeFileHandle h)
	{
		char[] buf = new char[128];
		if (!HidD_GetProductString(h, buf, buf.Length * 2))
		{
			return null;
		}
		return new string(buf).TrimEnd('\0').Trim();
	}

	[DllImport("setupapi.dll", CharSet = CharSet.Unicode)]
	private static extern nint SetupDiGetClassDevsW(ref Guid guid, string? enumerator, nint parent, int flags);

	[DllImport("setupapi.dll")]
	private static extern bool SetupDiEnumDeviceInterfaces(nint set, nint devInfo, ref Guid guid, uint index, ref SpDeviceInterfaceData data);

	[DllImport("setupapi.dll", CharSet = CharSet.Unicode)]
	private static extern bool SetupDiGetDeviceInterfaceDetailW(nint set, ref SpDeviceInterfaceData data, nint detail, int size, out int required, nint devInfo);

	[DllImport("setupapi.dll")]
	private static extern bool SetupDiDestroyDeviceInfoList(nint set);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, nint sa, uint disposition, uint flags, nint template);

	[DllImport("kernel32.dll")]
	private static extern bool GetSystemPowerStatus(out PowerStatus s);

	[DllImport("hid.dll")]
	private static extern bool HidD_GetAttributes(SafeFileHandle h, ref HiddAttributes a);

	[DllImport("hid.dll")]
	private static extern bool HidD_GetPreparsedData(SafeFileHandle h, out nint pp);

	[DllImport("hid.dll")]
	private static extern bool HidD_FreePreparsedData(nint pp);

	[DllImport("hid.dll", CharSet = CharSet.Unicode)]
	private static extern bool HidD_GetProductString(SafeFileHandle h, [Out] char[] buf, int bytes);

	[DllImport("hid.dll")]
	private unsafe static extern int HidP_GetCaps(nint pp, byte* caps);

	[DllImport("hid.dll")]
	private unsafe static extern int HidP_GetButtonCaps(int reportType, byte* caps, ref ushort length, nint pp);
}
