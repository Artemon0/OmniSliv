using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using OmniDesk.Linux;

namespace OmniDesk.Core;

public static class Native
{
	[Flags]
	public enum ExecutionState : uint
	{
		SystemRequired = 1u,
		DisplayRequired = 2u,
		AwayModeRequired = 0x40u,
		Continuous = 0x80000000u
	}

	public struct ProcessorPerformanceInfo
	{
		public long IdleTime;

		public long KernelTime;

		public long UserTime;

		public long DpcTime;

		public long InterruptTime;

		public uint InterruptCount;
	}

	public struct ProcessorPowerInformation
	{
		public uint Number;

		public uint MaxMhz;

		public uint CurrentMhz;

		public uint MhzLimit;

		public uint MaxIdleState;

		public uint CurrentIdleState;
	}

	public struct MemoryStatusEx
	{
		public uint Length;

		public uint MemoryLoad;

		public ulong TotalPhys;

		public ulong AvailPhys;

		public ulong TotalPageFile;

		public ulong AvailPageFile;

		public ulong TotalVirtual;

		public ulong AvailVirtual;

		public ulong AvailExtendedVirtual;
	}

	public struct SystemPowerStatus
	{
		public byte ACLineStatus;

		public byte BatteryFlag;

		public byte BatteryLifePercent;

		public byte SystemStatusFlag;

		public int BatteryLifeTime;

		public int BatteryFullLifeTime;
	}

	[StructLayout(LayoutKind.Sequential, Pack = 1)]
	public struct ShQueryRbInfo
	{
		public int Size;

		public long SizeBytes;

		public long NumItems;
	}

	public const int SystemProcessorPerformanceInformation = 8;

	public static readonly Guid FolderDownloads = new Guid("374DE290-123F-4565-9164-39C4925E467B");

	[DllImport("kernel32.dll", ExactSpelling = true)]
	public static extern uint SetThreadExecutionState(ExecutionState flags);

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	[return: MarshalAs(UnmanagedType.U1)]
	public static bool SetSuspendState([MarshalAs(UnmanagedType.U1)] bool hibernate, [MarshalAs(UnmanagedType.U1)] bool forceCritical, [MarshalAs(UnmanagedType.U1)] bool disableWakeEvent)
	{
		byte __disableWakeEvent_native = (disableWakeEvent ? ((byte)1) : ((byte)0));
		byte __forceCritical_native = (forceCritical ? ((byte)1) : ((byte)0));
		byte __hibernate_native = (hibernate ? ((byte)1) : ((byte)0));
		Marshal.SetLastSystemError(0);
		byte __retVal_native = __PInvoke(__hibernate_native, __forceCritical_native, __disableWakeEvent_native);
		int __lastError = Marshal.GetLastSystemError();
		bool __retVal = __retVal_native != 0;
		Marshal.SetLastPInvokeError(__lastError);
		return __retVal;
		[DllImport("powrprof.dll", EntryPoint = "SetSuspendState", ExactSpelling = true)]
		static extern byte __PInvoke(byte __hibernate_native, byte __forceCritical_native, byte __disableWakeEvent_native);
	}

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static bool LockWorkStation()
	{
		Marshal.SetLastSystemError(0);
		int __retVal_native = __PInvoke();
		int __lastError = Marshal.GetLastSystemError();
		bool __retVal = __retVal_native != 0;
		Marshal.SetLastPInvokeError(__lastError);
		return __retVal;
		[DllImport("user32.dll", EntryPoint = "LockWorkStation", ExactSpelling = true)]
		static extern int __PInvoke();
	}

	public static void Lock()
	{
		if (OperatingSystem.IsWindows())
		{
			LockWorkStation();
		}
		else
		{
			LinuxDesktop.Lock();
		}
	}

	[DllImport("kernel32.dll", ExactSpelling = true)]
	public static extern uint GetOEMCP();

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	public unsafe static int NtQuerySystemInformation(int infoClass, nint info, int length, out int returnLength)
	{
		returnLength = 0;
		int __retVal;
		fixed (int* __returnLength_native = &returnLength)
		{
			__retVal = __PInvoke(infoClass, info, length, __returnLength_native);
		}
		return __retVal;
		[DllImport("ntdll.dll", EntryPoint = "NtQuerySystemInformation", ExactSpelling = true)]
		unsafe static extern int __PInvoke(int __infoClass_native, nint __info_native, int __length_native, int* __returnLength_native);
	}

	[DllImport("powrprof.dll", ExactSpelling = true)]
	public static extern uint CallNtPowerInformation(int level, nint input, uint inputLen, nint output, uint outputLen);

	public static ProcessorPerformanceInfo[] ReadCoreTimes(int cores)
	{
		int size = Marshal.SizeOf<ProcessorPerformanceInfo>();
		nint buf = Marshal.AllocHGlobal(size * cores);
		try
		{
			if (NtQuerySystemInformation(8, buf, size * cores, out var ret) != 0)
			{
				return Array.Empty<ProcessorPerformanceInfo>();
			}
			int n = ret / size;
			ProcessorPerformanceInfo[] res = new ProcessorPerformanceInfo[n];
			for (int i = 0; i < n; i++)
			{
				res[i] = Marshal.PtrToStructure<ProcessorPerformanceInfo>(buf + i * size);
			}
			return res;
		}
		finally
		{
			Marshal.FreeHGlobal(buf);
		}
	}

	public static ProcessorPowerInformation[] ReadCoreFrequencies(int cores)
	{
		int size = Marshal.SizeOf<ProcessorPowerInformation>();
		nint buf = Marshal.AllocHGlobal(size * cores);
		try
		{
			if (CallNtPowerInformation(11, IntPtr.Zero, 0u, buf, (uint)(size * cores)) != 0)
			{
				return Array.Empty<ProcessorPowerInformation>();
			}
			ProcessorPowerInformation[] res = new ProcessorPowerInformation[cores];
			for (int i = 0; i < cores; i++)
			{
				res[i] = Marshal.PtrToStructure<ProcessorPowerInformation>(buf + i * size);
			}
			return res;
		}
		finally
		{
			Marshal.FreeHGlobal(buf);
		}
	}

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	[return: MarshalAs(UnmanagedType.Bool)]
	private unsafe static bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer)
	{
		int __retVal_native;
		int __lastError;
		fixed (MemoryStatusEx* __buffer_native = &buffer)
		{
			Marshal.SetLastSystemError(0);
			__retVal_native = __PInvoke(__buffer_native);
			__lastError = Marshal.GetLastSystemError();
		}
		bool __retVal = __retVal_native != 0;
		Marshal.SetLastPInvokeError(__lastError);
		return __retVal;
		[DllImport("kernel32.dll", EntryPoint = "GlobalMemoryStatusEx", ExactSpelling = true)]
		unsafe static extern int __PInvoke(MemoryStatusEx* __buffer_native);
	}

	public static MemoryStatusEx Memory()
	{
		MemoryStatusEx m = new MemoryStatusEx
		{
			Length = (uint)Marshal.SizeOf<MemoryStatusEx>()
		};
		if (!OperatingSystem.IsWindows())
		{
			return LinuxMemory(m);
		}
		GlobalMemoryStatusEx(ref m);
		return m;
	}

	private static MemoryStatusEx LinuxMemory(MemoryStatusEx m)
	{
		try
		{
			Dictionary<string, ulong> kv = new Dictionary<string, ulong>();
			foreach (string line in File.ReadLines("/proc/meminfo"))
			{
				int i = line.IndexOf(':');
				if (i > 0)
				{
					string text = line;
					int num = i + 1;
					if (ulong.TryParse(text.Substring(num, text.Length - num).Trim().Split(' ')[0], out var v))
					{
						kv[line.Substring(0, i)] = v * 1024;
					}
				}
			}
			m.TotalPhys = Get("MemTotal");
			m.AvailPhys = (kv.ContainsKey("MemAvailable") ? Get("MemAvailable") : (Get("MemFree") + Get("Cached") + Get("Buffers")));
			m.TotalPageFile = m.TotalPhys + Get("SwapTotal");
			m.AvailPageFile = m.AvailPhys + Get("SwapFree");
			m.TotalVirtual = m.TotalPageFile;
			m.AvailVirtual = m.AvailPageFile;
			m.MemoryLoad = ((m.TotalPhys != 0) ? ((uint)Math.Round(100.0 * (double)(m.TotalPhys - m.AvailPhys) / (double)m.TotalPhys)) : 0u);
			ulong Get(string k)
			{
				if (!kv.TryGetValue(k, out var v2))
				{
					return 0uL;
				}
				return v2;
			}
		}
		catch
		{
		}
		return m;
	}

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static bool EmptyWorkingSet(nint process)
	{
		int __retVal_native = __PInvoke(process);
		return __retVal_native != 0;
		[DllImport("psapi.dll", EntryPoint = "EmptyWorkingSet", ExactSpelling = true)]
		static extern int __PInvoke(nint __process_native);
	}

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	[return: MarshalAs(UnmanagedType.Bool)]
	public unsafe static bool GetSystemPowerStatus(out SystemPowerStatus status)
	{
		status = default;
		int __retVal_native;
		fixed (SystemPowerStatus* __status_native = &status)
		{
			__retVal_native = __PInvoke(__status_native);
		}
		return __retVal_native != 0;
		[DllImport("kernel32.dll", EntryPoint = "GetSystemPowerStatus", ExactSpelling = true)]
		unsafe static extern int __PInvoke(SystemPowerStatus* __status_native);
	}

	[DllImport("shell32.dll", CharSet = CharSet.Unicode)]
	public static extern int SHQueryRecycleBin(string? rootPath, ref ShQueryRbInfo info);

	[DllImport("shell32.dll", CharSet = CharSet.Unicode)]
	public static extern int SHEmptyRecycleBin(nint hwnd, string? rootPath, uint flags);

	[DllImport("shell32.dll", CharSet = CharSet.Unicode)]
	private static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, nint token, out nint path);

	public static string KnownFolder(Guid id)
	{
		if (SHGetKnownFolderPath(id, 0u, IntPtr.Zero, out var p) != 0)
		{
			return "";
		}
		try
		{
			return Marshal.PtrToStringUni(p) ?? "";
		}
		finally
		{
			Marshal.FreeCoTaskMem(p);
		}
	}

	public static string Downloads()
	{
		if (!OperatingSystem.IsWindows())
		{
			return XdgDir("DOWNLOAD", "Downloads");
		}
		string p = KnownFolder(FolderDownloads);
		if (!string.IsNullOrEmpty(p))
		{
			return p;
		}
		return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
	}

	public static string XdgDir(string kind, string fallback)
	{
		string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
		try
		{
			string c = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
			string cfg = ((c != null && c.Length > 0) ? c : Path.Combine(home, ".config"));
			foreach (string line in File.ReadLines(Path.Combine(cfg, "user-dirs.dirs")))
			{
				string t = line.Trim();
				if (t.StartsWith("XDG_" + kind + "_DIR="))
				{
					string text = t;
					int num = t.IndexOf('=') + 1;
					string v = text.Substring(num, text.Length - num).Trim().Trim('"')
						.Replace("$HOME", home);
					if (v.Length > 0 && v != home)
					{
						return v;
					}
				}
			}
		}
		catch
		{
		}
		return Path.Combine(home, fallback);
	}

	[DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	public static extern bool SystemParametersInfo(uint action, uint param, string vparam, uint winIni);

	public static void SetWallpaper(string path)
	{
		SystemParametersInfo(20u, 0u, path, 3u);
	}
}
