using System;
using System.Diagnostics;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using OmniDesk.Core;

namespace OmniDesk.Services.PhoneCam;

public sealed class VirtualCamera : IDisposable
{
	public readonly record struct Consumer(bool Active, int Width, int Height, int Fps, int Streams, long FramesOut, string? Status);

	public const string Clsid = "{84DF9767-4119-4194-9916-AE365DD15C62}";

	private const string DllName = "OmniDeskVCam.dll";

	private const string Dll32Name = "OmniDeskVCam32.dll";

	private const uint Magic = 1129727055u;

	private const int HeaderBytes = 4096;

	private const int SlotBytes = 3112960;

	private const int Slots = 3;

	private const long TotalBytes = 9342976L;

	public const int MaxWidth = 1920;

	public const int MaxHeight = 1080;

	private const int OffWantW = 16;

	private const int OffWantH = 20;

	private const int OffWantFps = 24;

	private const int OffConsumerTick = 32;

	private const int OffProducerTick = 40;

	private const int OffLatest = 48;

	private const int OffStreams = 52;

	private const int OffFramesOut = 56;

	private const int OffSlot = 64;

	private const int SlotHdr = 32;

	private const int OffStatus = 160;

	private readonly object _gate = new object();

	private nint _lib;

	private unsafe delegate* unmanaged[Stdcall]<char*, uint, nint*, int> _create;

	private unsafe delegate* unmanaged[Stdcall]<nint, int> _remove;

	private nint _camera;

	private MemoryMappedFile? _mmf;

	private MemoryMappedViewAccessor? _view;

	private unsafe byte* _base;

	private long _lastOpenTry;

	private bool _ds;

	private const string DsClsid = "{77A870DE-8F4E-43C8-AE87-5E90197ECCF7}";

	private static string ShmName
	{
		get
		{
			if (!UseMf)
			{
				return "Local\\OmniDeskVirtualCamera";
			}
			return "Global\\OmniDeskVirtualCamera";
		}
	}

	public string? Error { get; private set; }

	public bool Active
	{
		get
		{
			if (_camera == 0)
			{
				return _ds;
			}
			return true;
		}
	}

	public static bool UseMf
	{
		get
		{
			if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
			{
				return Environment.GetEnvironmentVariable("OMNI_VCAM_MODE") != "ds";
			}
			return false;
		}
	}

	public static bool Supported => OperatingSystem.IsWindowsVersionAtLeast(10);

	public static string Mode
	{
		get
		{
			if (!UseMf)
			{
				return "ds";
			}
			return "mf";
		}
	}

	public static string BundledDll => Path.Combine(AppContext.BaseDirectory, "OmniDeskVCam.dll");

	public static string InstallDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "OmniDesk", "VirtualCamera");

	private static string DsDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OmniDesk", "VirtualCamera");

	public static string? RegisteredPath()
	{
		try
		{
			using RegistryKey k = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64).OpenSubKey("SOFTWARE\\Classes\\CLSID\\{84DF9767-4119-4194-9916-AE365DD15C62}\\InprocServer32");
			return k?.GetValue(null) as string;
		}
		catch
		{
			return null;
		}
	}

	private static string? Hash(string path)
	{
		try
		{
			using FileStream f = File.OpenRead(path);
			return Convert.ToHexString(SHA256.HashData(f));
		}
		catch
		{
			return null;
		}
	}

	public static string InstallState()
	{
		if (!Supported)
		{
			return "unsupported";
		}
		if (!File.Exists(BundledDll))
		{
			return "nodll";
		}
		if (!UseMf)
		{
			return "ready";
		}
		string reg = RegisteredPath();
		if (string.IsNullOrEmpty(reg) || !File.Exists(reg))
		{
			return "missing";
		}
		if (!(Hash(reg) == Hash(BundledDll)))
		{
			return "outdated";
		}
		return "ready";
	}

	public static async Task Install()
	{
		if (!UseMf)
		{
			return;
		}
		if (!File.Exists(BundledDll))
		{
			throw new ApiException("Не найден компонент камеры: " + BundledDll);
		}
		string dir = InstallDir;
		string target = Path.Combine(dir, "OmniDeskVCam.dll");
		string stamp = DateTime.Now.ToString("yyyyMMddHHmmss");
		_003C_003Ey__InlineArray9<string> buffer = default;
		buffer[0] = "@echo off";
		buffer[1] = "chcp 65001 >nul";
		buffer[2] = $"if not exist \"{dir}\" mkdir \"{dir}\"";
		buffer[3] = "icacls \"" + dir + "\" /inheritance:r /grant:r *S-1-5-18:(OI)(CI)F *S-1-5-32-544:(OI)(CI)F *S-1-5-32-545:(OI)(CI)RX *S-1-5-19:(OI)(CI)RX >nul";
		buffer[4] = "del /f /q \"" + dir + "\\OmniDeskVCam.old-*.dll\" >nul 2>&1";
		buffer[5] = $"if exist \"{target}\" move /y \"{target}\" \"{dir}\\OmniDeskVCam.old-{stamp}.dll\" >nul";
		buffer[6] = $"copy /y \"{BundledDll}\" \"{target}\" >nul || exit /b 2";
		buffer[7] = "regsvr32 /s \"" + target + "\" || exit /b 3";
		buffer[8] = "exit /b 0";
		string script = string.Join("\r\n", (ReadOnlySpan<string?>)buffer);
		string file = Path.Combine(Path.GetTempPath(), "omnidesk-vcam-" + stamp + ".cmd");
		await File.WriteAllTextAsync(file, script, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
		try
		{
			int code = await Shell.RunElevated("cmd.exe", "/d /c \"" + file + "\"");
			if (code != 0)
			{
				throw new ApiException($"Не удалось установить компонент камеры (код {code})");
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
		if (InstallState() != "ready")
		{
			throw new ApiException("Компонент камеры не зарегистрировался — попробуйте ещё раз");
		}
		Log.Info("Виртуальная камера: компонент установлен в " + target);
	}

	public static async Task Uninstall()
	{
		if (!UseMf)
		{
			await Task.Run(() => DsRegister(null));
			return;
		}
		string reg = RegisteredPath();
		string target = Path.Combine(InstallDir, "OmniDeskVCam.dll");
		_003C_003Ey__InlineArray5<string> buffer = default;
		buffer[0] = "@echo off";
		buffer[1] = $"if exist \"{target}\" regsvr32 /u /s \"{target}\"";
		buffer[2] = "reg delete \"HKLM\\SOFTWARE\\Classes\\CLSID\\{84DF9767-4119-4194-9916-AE365DD15C62}\" /f >nul 2>&1";
		buffer[3] = "del /f /q \"" + InstallDir + "\\*.dll\" >nul 2>&1";
		buffer[4] = "exit /b 0";
		string script = string.Join("\r\n", (ReadOnlySpan<string?>)buffer);
		string file = Path.Combine(Path.GetTempPath(), $"omnidesk-vcam-un-{DateTime.Now:yyyyMMddHHmmss}.cmd");
		await File.WriteAllTextAsync(file, script, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
		try
		{
			await Shell.RunElevated("cmd.exe", "/d /c \"" + file + "\"");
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
		Log.Info("Виртуальная камера: компонент удалён (" + reg + ")");
	}

	private unsafe void LoadLib()
	{
		if (_lib == 0)
		{
			_lib = NativeLibrary.Load(BundledDll);
			_create = (delegate* unmanaged[Stdcall]<char*, uint, nint*, int>)NativeLibrary.GetExport(_lib, "OmniVCam_Create");
			_remove = (delegate* unmanaged[Stdcall]<nint, int>)NativeLibrary.GetExport(_lib, "OmniVCam_Remove");
		}
	}

	public unsafe void Start(string name)
	{
		lock (_gate)
		{
			if (Active)
			{
				return;
			}
			Error = null;
			if (!UseMf)
			{
				Error = DsRegister(name);
				_ds = Error == null;
				if (_ds)
				{
					Log.Info("Виртуальная камера DirectShow «" + name + "» зарегистрирована");
				}
				return;
			}
			try
			{
				LoadLib();
				nint cam = 0;
				int hr;
				fixed (char* n = name)
				{
					hr = _create(n, 1u, &cam);
				}
				if (hr < 0)
				{
					Error = Describe(hr);
					Log.Info($"Виртуальная камера: MFCreateVirtualCamera 0x{hr:X8}");
				}
				else
				{
					_camera = cam;
					Log.Info("Виртуальная камера «" + name + "» создана");
				}
			}
			catch (Exception ex)
			{
				Error = ex.Message;
				Log.Error("Виртуальная камера: запуск", ex);
			}
		}
	}

	public unsafe void Stop()
	{
		lock (_gate)
		{
			if (_ds)
			{
				DsRegister(null);
				_ds = false;
				Log.Info("Виртуальная камера DirectShow снята с регистрации");
			}
			else if (_camera != 0)
			{
				try
				{
					_remove(_camera);
				}
				catch (Exception ex)
				{
					Log.Error("Виртуальная камера: удаление", ex);
				}
				_camera = 0;
				Log.Info("Виртуальная камера удалена");
			}
		}
	}

	private static (string X64, string? X86) DsCopies()
	{
		string hash = Hash(BundledDll)?.Substring(0, 12) ?? throw new ApiException("Не найден компонент камеры: " + BundledDll);
		string dir = Path.Combine(DsDir, hash);
		Directory.CreateDirectory(dir);
		string x64 = Copy("OmniDeskVCam.dll");
		string x86 = Copy("OmniDeskVCam32.dll");
		foreach (string old in from d in Directory.EnumerateDirectories(DsDir)
			where !string.Equals(d, dir, StringComparison.OrdinalIgnoreCase)
			select d)
		{
			try
			{
				Directory.Delete(old, recursive: true);
			}
			catch
			{
			}
		}
		return (X64: x64, X86: x86);
		string? Copy(string name)
		{
			string src = Path.Combine(AppContext.BaseDirectory, name);
			if (!File.Exists(src))
			{
				return null;
			}
			string dst = Path.Combine(dir, name);
			if (!File.Exists(dst) || new FileInfo(dst).Length != new FileInfo(src).Length)
			{
				File.Copy(src, dst, overwrite: true);
			}
			return dst;
		}
	}

	private static string? DsRegister(string? name)
	{
		try
		{
			string x64;
			string x86;
			if (name != null)
			{
				(x64, x86) = DsCopies();
			}
			else
			{
				string bundled32 = Path.Combine(AppContext.BaseDirectory, "OmniDeskVCam32.dll");
				x64 = BundledDll;
				x86 = (File.Exists(bundled32) ? bundled32 : null);
			}
			string arg = ((name == null) ? "unregister" : ("register " + name.Replace('"', '\'')));
			string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
			int code = Rundll(Path.Combine(win, "System32", "rundll32.exe"), x64, arg);
			if (x86 != null && Environment.Is64BitOperatingSystem)
			{
				Rundll(Path.Combine(win, "SysWOW64", "rundll32.exe"), x86, arg);
			}
			if (name != null && DsRegisteredName() == null)
			{
				return "Windows не зарегистрировала камеру" + ((code != 0) ? $" (код {code})" : "");
			}
			return null;
		}
		catch (Exception ex)
		{
			Log.Error("Виртуальная камера DirectShow", ex);
			return ex.Message;
		}
	}

	private static int Rundll(string exe, string dll, string arg)
	{
		ProcessStartInfo psi = new ProcessStartInfo(exe, "\"" + dll + "\",OmniDsCam_Rundll " + arg)
		{
			UseShellExecute = false,
			CreateNoWindow = true
		};
		using Process p = Process.Start(psi);
		if (!p.WaitForExit(20000))
		{
			try
			{
				p.Kill();
			}
			catch
			{
			}
			return -1;
		}
		return p.ExitCode;
	}

	public static void CleanupStale()
	{
		if (!UseMf && DsRegisteredName() != null)
		{
			DsRegister(null);
		}
	}

	public static string? DsRegisteredName()
	{
		try
		{
			using RegistryKey k = Registry.CurrentUser.OpenSubKey("Software\\Classes\\CLSID\\{860BB310-5D01-11d0-BD3B-00A0C911CE86}\\Instance\\{77A870DE-8F4E-43C8-AE87-5E90197ECCF7}");
			return k?.GetValue("FriendlyName") as string;
		}
		catch
		{
			return null;
		}
	}

	private static string Describe(int hr)
	{
		switch ((uint)hr)
		{
		case 2147746132u:
		case 2147942403u:
			return "Компонент камеры не зарегистрирован — нажмите «Установить»";
		case 2147942405u:
			return "Нет доступа к компоненту камеры — переустановите его";
		case 2147942526u:
			return "Служба камер Windows не смогла загрузить компонент — переустановите его";
		default:
			return $"Windows не создала камеру (0x{hr:X8})";
		}
	}

	private unsafe bool Open()
	{
		if (_base != null)
		{
			return true;
		}
		long now = Environment.TickCount64;
		if (now - _lastOpenTry < 1000)
		{
			return false;
		}
		_lastOpenTry = now;
		try
		{
			_mmf = MemoryMappedFile.OpenExisting(ShmName, MemoryMappedFileRights.ReadWrite);
			_view = _mmf.CreateViewAccessor(0L, 9342976L, MemoryMappedFileAccess.ReadWrite);
			byte* p = null;
			_view.SafeMemoryMappedViewHandle.AcquirePointer(ref p);
			_base = p + _view.PointerOffset;
			if (*(uint*)_base != 1129727055)
			{
				CloseShm();
				return false;
			}
			return true;
		}
		catch (FileNotFoundException)
		{
			CloseShm();
			return false;
		}
		catch (Exception ex2)
		{
			Log.Info("Виртуальная камера: общая память недоступна: " + ex2.Message);
			CloseShm();
			return false;
		}
	}

	private unsafe void CloseShm()
	{
		if (_view != null && _base != null)
		{
			_view.SafeMemoryMappedViewHandle.ReleasePointer();
		}
		_base = null;
		_view?.Dispose();
		_mmf?.Dispose();
		_view = null;
		_mmf = null;
	}

	public unsafe Consumer Poll()
	{
		lock (_gate)
		{
			if (!Open())
			{
				return default;
			}
			long tick = Volatile.Read(in *(long*)(_base + 32));
			bool active = tick > 0 && Environment.TickCount64 - tick < 2500;
			int w = Math.Clamp(((int*)_base)[4], 0, 1920) & -2;
			int h = Math.Clamp(((int*)_base)[5], 0, 1080) & -2;
			string status = new string((char*)_base + 80, 0, 128);
			int nul = status.IndexOf('\0');
			if (nul >= 0)
			{
				status = status.Substring(0, nul);
			}
			Consumer c = new Consumer(active, w, h, ((int*)_base)[6], ((int*)_base)[13], ((long*)_base)[7], string.IsNullOrEmpty(status) ? null : status);
			if (!active && !Active)
			{
				CloseShm();
			}
			return c;
		}
	}

	public unsafe bool Write(ReadOnlySpan<byte> nv12, int width, int height)
	{
		lock (_gate)
		{
			if (!Open())
			{
				return false;
			}
			int size = width * height * 3 / 2;
			if (nv12.Length < size || size > 3112960)
			{
				return false;
			}
			int latest = Volatile.Read(in *(int*)(_base + 48));
			int slot = ((latest >= 0 && latest < 3) ? ((latest + 1) % 3) : 0);
			byte* hdr = _base + 64 + slot * 32;
			Interlocked.Increment(ref *(long*)hdr);
			nv12.Slice(0, size).CopyTo(new Span<byte>(_base + 4096 + (long)slot * 3112960L, size));
			((int*)hdr)[2] = width;
			((int*)hdr)[3] = height;
			((int*)hdr)[4] = 1;
			((int*)hdr)[5] = size;
			((long*)hdr)[3] = Environment.TickCount64;
			Interlocked.Increment(ref *(long*)hdr);
			Interlocked.Exchange(ref *(int*)(_base + 48), slot);
			Interlocked.Exchange(ref *(long*)(_base + 40), Environment.TickCount64);
			return true;
		}
	}

	public unsafe void NoSignal()
	{
		lock (_gate)
		{
			if (_base != null)
			{
				Interlocked.Exchange(ref *(long*)(_base + 40), 0L);
			}
		}
	}

	public void Dispose()
	{
		Stop();
		lock (_gate)
		{
			CloseShm();
		}
	}
}
