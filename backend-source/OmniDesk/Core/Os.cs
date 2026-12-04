using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace OmniDesk.Core;

public static class Os
{
	private const bool Fake = false;

	private static readonly Dictionary<string, bool> Tools = new Dictionary<string, bool>();

	private static readonly HashSet<string> RealFs = new HashSet<string>(StringComparer.Ordinal)
	{
		"ext2", "ext3", "ext4", "btrfs", "xfs", "f2fs", "vfat", "exfat", "ntfs", "ntfs3",
		"fuseblk", "zfs", "jfs", "reiserfs", "hfsplus", "bcachefs", "iso9660", "udf", "nilfs2"
	};

	private static (DateTime At, Dictionary<string, string> Real, HashSet<string> Pseudo) _mounts;

	public static bool IsWindows => OperatingSystem.IsWindows();

	public static bool IsLinux => OperatingSystem.IsLinux();

	public static string Name
	{
		get
		{
			if (!IsWindows)
			{
				if (!IsLinux)
				{
					return "other";
				}
				return "linux";
			}
			return "windows";
		}
	}

	public static bool Wayland
	{
		get
		{
			if (IsLinux)
			{
				if (!(Environment.GetEnvironmentVariable("XDG_SESSION_TYPE") == "wayland"))
				{
					return !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY"));
				}
				return true;
			}
			return false;
		}
	}

	public static void RequireWindows(string what)
	{
		if (!IsWindows)
		{
			throw new ApiException("«" + what + "» работает только в Windows", 501);
		}
	}

	public static bool Has(string tool)
	{
		lock (Tools)
		{
			if (Tools.TryGetValue(tool, out var v))
			{
				return v;
			}
			string[] exts = ((!IsWindows) ? new string[1] { "" } : new string[4] { ".exe", ".cmd", ".bat", "" });
			bool found = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries).Any((string dir) => exts.Any((string e) => File.Exists(Path.Combine(dir, tool + e))));
			Tools[tool] = found;
			return found;
		}
	}

	private static (Dictionary<string, string> Real, HashSet<string> Pseudo) Mounts()
	{
		(DateTime, Dictionary<string, string>, HashSet<string>) m = _mounts;
		if (m.Item2 != null && DateTime.UtcNow - m.Item1 < TimeSpan.FromSeconds(10L))
		{
			return (Real: m.Item2, Pseudo: m.Item3);
		}
		Dictionary<string, string> real = new Dictionary<string, string>(StringComparer.Ordinal);
		HashSet<string> pseudo = new HashSet<string>(StringComparer.Ordinal);
		try
		{
			foreach (string line in File.ReadLines("/proc/self/mounts"))
			{
				string[] p = line.Split(' ');
				if (p.Length >= 3)
				{
					string dev = p[0];
					string mnt = p[1].Replace("\\040", " ").Replace("\\011", "\t").Replace("\\134", "\\");
					string fs = p[2];
					if (RealFs.Contains(fs) && (fs == "zfs" || (dev.StartsWith("/dev/") && !dev.StartsWith("/dev/loop"))) && !mnt.StartsWith("/boot") && !mnt.StartsWith("/snap/") && !mnt.StartsWith("/var/lib/") && !mnt.StartsWith("/tmp/") && !(mnt == "/efi"))
					{
						real.TryAdd(mnt, dev);
					}
					else
					{
						pseudo.Add(mnt);
					}
				}
			}
		}
		catch
		{
		}
		foreach (string r in real.Keys)
		{
			pseudo.Remove(r);
		}
		_mounts = (At: DateTime.UtcNow, Real: real, Pseudo: pseudo);
		return (Real: real, Pseudo: pseudo);
	}

	private static string MountKey(string name)
	{
		if (name.Length <= 1)
		{
			return name;
		}
		return name.TrimEnd('/');
	}

	public static IEnumerable<DriveInfo> Drives()
	{
		DriveInfo[] all = DriveInfo.GetDrives();
		if (!OperatingSystem.IsLinux())
		{
			return all;
		}
		Dictionary<string, string> real;
		(real, _) = Mounts();
		if (real.Count == 0)
		{
			return all.Where((DriveInfo d) => d.Name == "/");
		}
		HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
		return (from d in all
			where real.ContainsKey(MountKey(d.Name))
			orderby d.Name.Length
			where seen.Add(real[MountKey(d.Name)])
			select d).ToList();
	}

	public static bool IsPseudoMount(string dir)
	{
		if (!OperatingSystem.IsLinux())
		{
			return false;
		}
		string key = MountKey(dir);
		bool flag;
		switch (key)
		{
		case "/proc":
		case "/sys":
		case "/dev":
		case "/run":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (flag)
		{
			return true;
		}
		return Mounts().Pseudo.Contains(key);
	}

	public static (int Exit, string Out) Run(string file, IEnumerable<string> args, int timeoutMs = 5000, string? stdin = null)
	{
		try
		{
			ProcessStartInfo psi = new ProcessStartInfo(file)
			{
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				RedirectStandardInput = (stdin != null),
				UseShellExecute = false,
				CreateNoWindow = true,
				StandardOutputEncoding = Encoding.UTF8
			};
			foreach (string a in args)
			{
				psi.ArgumentList.Add(a);
			}
			psi.Environment["LC_ALL"] = "C.UTF-8";
			using Process p = Process.Start(psi);
			if (stdin != null)
			{
				p.StandardInput.Write(stdin);
				p.StandardInput.Close();
			}
			Task<string> outTask = p.StandardOutput.ReadToEndAsync();
			p.StandardError.ReadToEndAsync();
			if (!p.WaitForExit(timeoutMs))
			{
				try
				{
					p.Kill(entireProcessTree: true);
				}
				catch
				{
				}
				return (Exit: -1, Out: "");
			}
			return (Exit: p.ExitCode, Out: outTask.GetAwaiter().GetResult());
		}
		catch
		{
			return (Exit: -1, Out: "");
		}
	}

	public static (int Exit, byte[] Out) RunBytes(string file, IEnumerable<string> args, int timeoutMs = 8000)
	{
		try
		{
			ProcessStartInfo psi = new ProcessStartInfo(file)
			{
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				UseShellExecute = false,
				CreateNoWindow = true
			};
			foreach (string a in args)
			{
				psi.ArgumentList.Add(a);
			}
			using Process p = Process.Start(psi);
			using MemoryStream ms = new MemoryStream();
			Task copy = p.StandardOutput.BaseStream.CopyToAsync(ms);
			p.StandardError.ReadToEndAsync();
			if (!p.WaitForExit(timeoutMs))
			{
				try
				{
					p.Kill(entireProcessTree: true);
				}
				catch
				{
				}
				return (Exit: -1, Out: Array.Empty<byte>());
			}
			copy.Wait(2000);
			return (Exit: p.ExitCode, Out: ms.ToArray());
		}
		catch
		{
			return (Exit: -1, Out: Array.Empty<byte>());
		}
	}
}
