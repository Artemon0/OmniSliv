using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using OmniDesk.Core;

namespace OmniDesk.Services.PhoneTablet;

public sealed class VirtualDisplays(AppPaths paths) : IDisposable
{
	public sealed record Display(int Index, string Device, int X, int Y, int W, int H);

	private struct SpDeviceInterfaceData
	{
		public int cbSize;

		public Guid InterfaceClassGuid;

		public int Flags;

		public nint Reserved;
	}

	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	private struct DisplayDevice
	{
		public int cb;

		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
		public string DeviceName;

		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
		public string DeviceString;

		public int StateFlags;

		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
		public string DeviceID;

		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
		public string DeviceKey;
	}

	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	private struct DevMode
	{
		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
		public string dmDeviceName;

		public short dmSpecVersion;

		public short dmDriverVersion;

		public short dmSize;

		public short dmDriverExtra;

		public int dmFields;

		public int dmPositionX;

		public int dmPositionY;

		public int dmDisplayOrientation;

		public int dmDisplayFixedOutput;

		public short dmColor;

		public short dmDuplex;

		public short dmYResolution;

		public short dmTTOption;

		public short dmCollate;

		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
		public string dmFormName;

		public short dmLogPixels;

		public int dmBitsPerPel;

		public int dmPelsWidth;

		public int dmPelsHeight;

		public int dmDisplayFlags;

		public int dmDisplayFrequency;

		public int dmICMMethod;

		public int dmICMIntent;

		public int dmMediaType;

		public int dmDitherType;

		public int dmReserved1;

		public int dmReserved2;

		public int dmPanningWidth;

		public int dmPanningHeight;
	}

	private const string InstallerUrl = "https://builds.parsec.app/vdd/parsec-vdd-0.41.0.0.exe";

	private const string InstallerSha256 = "317977c5abd58f1c3f7b27ef7f96947efd07e6d35b27e415cea5daa6007629b1";

	private const string Signer = "Parsec Cloud, Inc.";

	private const string HardwareId = "Root\\Parsec\\VDA";

	private const string MonitorId = "PSCCDD0";

	private static readonly Guid AdapterInterface = new Guid("00b41627-04c4-429e-a26e-0265cf50c8fa");

	private const uint IoctlAdd = 2285572u;

	private const uint IoctlRemove = 2269192u;

	private const uint IoctlUpdate = 2269196u;

	private static readonly (int W, int H)[] CustomModes = new (int, int)[5]
	{
		(2400, 1080),
		(2340, 1080),
		(2560, 1600),
		(2000, 1200),
		(1600, 720)
	};

	private readonly object _gate = new object();

	private SafeFileHandle? _dev;

	private readonly HashSet<int> _added = new HashSet<int>();

	private Thread? _pinger;

	private volatile bool _stop;

	private string? _status;

	private long _statusAt;

	public string Status()
	{
		if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 18363))
		{
			return "unsupported";
		}
		lock (_gate)
		{
			SafeFileHandle dev = _dev;
			if (dev != null && !dev.IsInvalid && !dev.IsClosed)
			{
				return "ready";
			}
			if (_status != null && Environment.TickCount64 - _statusAt < 5000)
			{
				return _status;
			}
			SafeFileHandle h = Open();
			h?.Dispose();
			ref string? status = ref _status;
			string text;
			if (h != null)
			{
				text = "ready";
			}
			else
			{
				text = (Installed() ? "broken" : "missing");
			}
			status = text;
			_statusAt = Environment.TickCount64;
			return _status;
		}
	}

	private static bool Installed()
	{
		try
		{
			using RegistryKey root = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Enum\\ROOT\\DISPLAY");
			if (root == null)
			{
				return false;
			}
			string[] subKeyNames = root.GetSubKeyNames();
			foreach (string n in subKeyNames)
			{
				using RegistryKey k = root.OpenSubKey(n);
				if (k?.GetValue("HardwareID") is string[] ids && ids.Any((string text) => text.Equals("Root\\Parsec\\VDA", StringComparison.OrdinalIgnoreCase)))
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

	public async Task Install(Action<string>? progress = null)
	{
		string dir = Path.Combine(paths.Sub("tools"), "parsec-vdd");
		Directory.CreateDirectory(dir);
		string file = Path.Combine(dir, Path.GetFileName(new Uri("https://builds.parsec.app/vdd/parsec-vdd-0.41.0.0.exe").LocalPath));
		if (!File.Exists(file) || !Sha(file).Equals("317977c5abd58f1c3f7b27ef7f96947efd07e6d35b27e415cea5daa6007629b1", StringComparison.OrdinalIgnoreCase))
		{
			progress?.Invoke("Скачиваю драйвер с сайта Parsec…");
			string part = file + ".part";
			await using (Stream src = await Http.Streaming.GetStreamAsync("https://builds.parsec.app/vdd/parsec-vdd-0.41.0.0.exe"))
			{
				await using FileStream dst = File.Create(part);
				await src.CopyToAsync(dst);
			}
			if (!Sha(part).Equals("317977c5abd58f1c3f7b27ef7f96947efd07e6d35b27e415cea5daa6007629b1", StringComparison.OrdinalIgnoreCase))
			{
				File.Delete(part);
				throw new ApiException("Файл драйвера не совпал с ожидаемым (SHA-256) — установка отменена");
			}
			File.Move(part, file, overwrite: true);
		}
		if (!Authenticode.SignedBy(file, "CN=\"Parsec Cloud, Inc.\"", "CN=Parsec Cloud, Inc."))
		{
			throw new ApiException("У установщика драйвера нет действительной подписи Parsec — установка отменена");
		}
		progress?.Invoke("Устанавливаю драйвер (подтвердите запрос Windows)…");
		List<string> lines = new List<string>
		{
			"@echo off",
			"\"" + file + "\" /S",
			"set rc=%errorlevel%"
		};
		for (int i = 0; i < CustomModes.Length; i++)
		{
			(int W, int H) tuple = CustomModes[i];
			int w = tuple.W;
			int h = tuple.H;
			string key = $"HKLM\\SOFTWARE\\Parsec\\vdd\\{i}";
			lines.Add($"reg add \"{key}\" /v width /t REG_DWORD /d {w} /f >nul");
			lines.Add($"reg add \"{key}\" /v height /t REG_DWORD /d {h} /f >nul");
			lines.Add("reg add \"" + key + "\" /v hz /t REG_DWORD /d 60 /f >nul");
		}
		lines.Add("exit /b %rc%");
		string script = Path.Combine(Path.GetTempPath(), $"omnidesk-vdd-{DateTime.Now:yyyyMMddHHmmss}.cmd");
		await File.WriteAllTextAsync(script, string.Join("\r\n", lines), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
		int code;
		try
		{
			code = await Shell.RunElevated("cmd.exe", "/d /c \"" + script + "\"", 180000);
		}
		finally
		{
			try
			{
				File.Delete(script);
			}
			catch
			{
			}
		}
		Log.Info($"Виртуальные мониторы: установщик Parsec VDD завершился с кодом {code}");
		for (int j = 0; j < 20; j++)
		{
			lock (_gate)
			{
				_status = null;
			}
			if (Status() == "ready")
			{
				break;
			}
			await Task.Delay(500);
		}
		string st = Status();
		if (st == "missing")
		{
			throw new ApiException((code == 0) ? "Драйвер не установился" : $"Установка не удалась (код {code})");
		}
		if (st == "broken")
		{
			throw new ApiException("Драйвер установлен, но Windows его ещё не запустила — перезагрузите компьютер");
		}
	}

	private static string Sha(string file)
	{
		using FileStream f = File.OpenRead(file);
		return Convert.ToHexString(SHA256.HashData(f)).ToLowerInvariant();
	}

	public async Task<Display> Add(int wantW, int wantH)
	{
		HashSet<string> before;
		int index;
		lock (_gate)
		{
			if (_dev == null)
			{
				_dev = Open() ?? throw new ApiException((Status() == "missing") ? "Драйвер виртуального монитора не установлен" : "Драйвер виртуального монитора не отвечает — перезагрузите компьютер");
			}
			before = ParsecDevices().ToHashSet(StringComparer.OrdinalIgnoreCase);
			index = Ioctl(2285572u, null);
			if (index < 0)
			{
				throw new ApiException("Драйвер не добавил монитор");
			}
			Ioctl(2269196u, null);
			_added.Add(index);
			StartPinger();
		}
		Log.Info($"Виртуальные мониторы: добавлен №{index}");
		string dev = null;
		for (int i = 0; i < 40; i++)
		{
			if (dev != null)
			{
				break;
			}
			await Task.Delay(150);
			dev = ParsecDevices().FirstOrDefault((string d) => !before.Contains(d) && Rect(d).HasValue);
		}
		if (dev == null)
		{
			Remove(index);
			throw new ApiException("Windows не подключила новый монитор. Проверьте, что в «Параметры → Дисплей» выбран режим «Расширить эти экраны».");
		}
		SetMode(dev, wantW, wantH);
		await Task.Delay(300);
		(int, int, int, int) r = Rect(dev) ?? (0, 0, 1920, 1080);
		return new Display(index, dev, r.Item1, r.Item2, r.Item3, r.Item4);
	}

	public void Remove(int index)
	{
		lock (_gate)
		{
			if (_added.Remove(index) && _dev != null)
			{
				byte[] be = new byte[2]
				{
					(byte)((index >> 8) & 0xFF),
					(byte)(index & 0xFF)
				};
				Ioctl(2269192u, be);
				Ioctl(2269196u, null);
				Log.Info($"Виртуальные мониторы: убран №{index}");
				if (_added.Count == 0)
				{
					StopDevice();
				}
			}
		}
	}

	public static (int X, int Y, int W, int H)? Rect(string device)
	{
		DevMode dm = new DevMode
		{
			dmSize = (short)Marshal.SizeOf<DevMode>()
		};
		if (!EnumDisplaySettingsW(device, -1, ref dm) || dm.dmPelsWidth <= 0)
		{
			return null;
		}
		return (dm.dmPositionX, dm.dmPositionY, dm.dmPelsWidth, dm.dmPelsHeight);
	}

	private static List<string> ParsecDevices()
	{
		List<string> res = new List<string>();
		DisplayDevice dd = new DisplayDevice
		{
			cb = Marshal.SizeOf<DisplayDevice>()
		};
		for (int i = 0; EnumDisplayDevicesW(null, i, ref dd, 0); i++)
		{
			string adapter = dd.DeviceName;
			bool attached = (dd.StateFlags & 1) != 0;
			DisplayDevice mon = new DisplayDevice
			{
				cb = Marshal.SizeOf<DisplayDevice>()
			};
			for (int j = 0; EnumDisplayDevicesW(adapter, j, ref mon, 1); j++)
			{
				if (attached && mon.DeviceID.Contains("PSCCDD0", StringComparison.OrdinalIgnoreCase))
				{
					res.Add(adapter);
					break;
				}
			}
			dd = new DisplayDevice
			{
				cb = Marshal.SizeOf<DisplayDevice>()
			};
		}
		return res;
	}

	private static void SetMode(string device, int wantW, int wantH)
	{
		if (wantW <= 0 || wantH <= 0)
		{
			return;
		}
		bool portrait = wantH > wantW;
		double ww = Math.Max(wantW, wantH);
		double wh = Math.Min(wantW, wantH);
		List<(int, int)> modes = new List<(int, int)>();
		DevMode dm = new DevMode
		{
			dmSize = (short)Marshal.SizeOf<DevMode>()
		};
		for (int i = 0; EnumDisplaySettingsW(device, i, ref dm); i++)
		{
			if (dm.dmPelsWidth >= dm.dmPelsHeight)
			{
				modes.Add((dm.dmPelsWidth, dm.dmPelsHeight));
			}
		}
		if (modes.Count == 0)
		{
			return;
		}
		double aspect = ww / wh;
		(int, int) best = modes.Distinct().OrderBy(((int W, int H) m) => (Math.Abs(Math.Log((double)m.W / (double)m.H / aspect)) > 0.04) ? 1 : 0).ThenBy(((int W, int H) m) => ((double)m.W > ww * 1.05) ? 1 : 0)
			.ThenBy(((int W, int H) m) => Math.Abs(Math.Log((double)m.W / (double)m.H / aspect)))
			.ThenByDescending(((int W, int H) m) => m.W * m.H)
			.First();
		DevMode cur = new DevMode
		{
			dmSize = (short)Marshal.SizeOf<DevMode>()
		};
		if (EnumDisplaySettingsW(device, -1, ref cur))
		{
			int dmPelsWidth;
			if (!portrait)
			{
				(dmPelsWidth, _) = best;
			}
			else
			{
				dmPelsWidth = best.Item2;
			}
			cur.dmPelsWidth = dmPelsWidth;
			int dmPelsHeight;
			if (portrait)
			{
				(dmPelsHeight, _) = best;
			}
			else
			{
				dmPelsHeight = best.Item2;
			}
			cur.dmPelsHeight = dmPelsHeight;
			cur.dmDisplayOrientation = (portrait ? 1 : 0);
			cur.dmFields = 1572992;
			int rc = ChangeDisplaySettingsExW(device, ref cur, 0, 1, 0);
			if (rc != 0)
			{
				cur.dmDisplayOrientation = 0;
				cur.dmPelsWidth = best.Item1;
				cur.dmPelsHeight = best.Item2;
				rc = ChangeDisplaySettingsExW(device, ref cur, 0, 1, 0);
			}
			Log.Info($"Виртуальные мониторы: {device} → {best.Item1}×{best.Item2}{(portrait ? " книжная" : "")} (код {rc}), телефон {wantW}×{wantH}");
		}
	}

	private void StartPinger()
	{
		if (_pinger != null)
		{
			return;
		}
		_stop = false;
		_pinger = new Thread(() =>
		{
			while (!_stop)
			{
				lock (_gate)
				{
					if (_dev != null && _added.Count > 0)
					{
						Ioctl(2269196u, null);
					}
				}
				Thread.Sleep(50);
			}
		})
		{
			IsBackground = true,
			Name = "vdd-ping",
			Priority = ThreadPriority.AboveNormal
		};
		_pinger.Start();
	}

	private void StopDevice()
	{
		_stop = true;
		_pinger = null;
		_dev?.Dispose();
		_dev = null;
	}

	private unsafe static SafeFileHandle? Open()
	{
		Guid guid = AdapterInterface;
		nint set = SetupDiGetClassDevsW(ref guid, null, 0, 18);
		if (set == -1)
		{
			return null;
		}
		try
		{
			SpDeviceInterfaceData data = new SpDeviceInterfaceData
			{
				cbSize = Marshal.SizeOf<SpDeviceInterfaceData>()
			};
			for (uint i = 0u; SetupDiEnumDeviceInterfaces(set, 0, ref guid, i, ref data); i++)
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
					if (path != null)
					{
						SafeFileHandle h = CreateFileW(path, 3221225472u, 3u, 0, 3u, 3758096384u, 0);
						if (!h.IsInvalid)
						{
							return h;
						}
						h.Dispose();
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
		return null;
	}

	private unsafe int Ioctl(uint code, byte[]? data)
	{
		if (_dev == null || _dev.IsInvalid)
		{
			return -1;
		}
		byte[] input = new byte[32];
		if (data != null)
		{
			Array.Copy(data, input, Math.Min(data.Length, 32));
		}
		uint output = 0u;
		using ManualResetEvent ev = new ManualResetEvent(initialState: false);
		NativeOverlapped ov = new NativeOverlapped
		{
			EventHandle = ev.SafeWaitHandle.DangerousGetHandle()
		};
		fixed (byte* inp = input)
		{
			DeviceIoControl(_dev, code, inp, 32, &output, 4, 0, &ov);
			if (!GetOverlappedResultEx(_dev, &ov, out var transferred, 5000u, alertable: false))
			{
				CancelIoEx(_dev, &ov);
				GetOverlappedResultEx(_dev, &ov, out transferred, uint.MaxValue, alertable: false);
				return -1;
			}
		}
		return (int)output;
	}

	public void Dispose()
	{
		lock (_gate)
		{
			foreach (int i in _added.ToList())
			{
				Remove(i);
			}
			StopDevice();
		}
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

	[DllImport("kernel32.dll", SetLastError = true)]
	private unsafe static extern bool DeviceIoControl(SafeFileHandle dev, uint code, void* inBuf, int inSize, void* outBuf, int outSize, nint returned, NativeOverlapped* ov);

	[DllImport("kernel32.dll", SetLastError = true)]
	private unsafe static extern bool GetOverlappedResultEx(SafeFileHandle dev, NativeOverlapped* ov, out uint transferred, uint timeoutMs, bool alertable);

	[DllImport("kernel32.dll")]
	private unsafe static extern bool CancelIoEx(SafeFileHandle dev, NativeOverlapped* ov);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern bool EnumDisplayDevicesW(string? device, int index, ref DisplayDevice dd, int flags);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern bool EnumDisplaySettingsW(string device, int mode, ref DevMode dm);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern int ChangeDisplaySettingsExW(string device, ref DevMode dm, nint hwnd, int flags, nint param);
}
