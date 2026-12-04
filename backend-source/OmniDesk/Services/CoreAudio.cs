using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using OmniDesk.Core;
using OmniDesk.Linux;

namespace OmniDesk.Services;

public static class CoreAudio
{
	public sealed record Session(uint Pid, string Exe, string Ident, float Volume, bool Muted, bool Active);

	[ComImport]
	[Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	private interface IMMDeviceEnumerator
	{
		[PreserveSig]
		int EnumAudioEndpoints(int dataFlow, int stateMask, out IMMDeviceCollection devices);

		[PreserveSig]
		int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
	}

	[ComImport]
	[Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E")]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	private interface IMMDeviceCollection
	{
		[PreserveSig]
		int GetCount(out uint count);

		[PreserveSig]
		int Item(uint index, out IMMDevice device);
	}

	[ComImport]
	[Guid("D666063F-1587-4E43-81F1-B948E807363F")]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	private interface IMMDevice
	{
		[PreserveSig]
		int Activate(ref Guid iid, int clsCtx, nint activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
	}

	[ComImport]
	[Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F")]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	private interface IAudioSessionManager2
	{
		[PreserveSig]
		int GetAudioSessionControl(nint sessionGuid, int flags, out nint control);

		[PreserveSig]
		int GetSimpleAudioVolume(nint sessionGuid, int flags, out nint volume);

		[PreserveSig]
		int GetSessionEnumerator(out IAudioSessionEnumerator sessions);
	}

	[ComImport]
	[Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8")]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	private interface IAudioSessionEnumerator
	{
		[PreserveSig]
		int GetCount(out int count);

		[PreserveSig]
		int GetSession(int index, [MarshalAs(UnmanagedType.IUnknown)] out object session);
	}

	[ComImport]
	[Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d")]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	private interface IAudioSessionControl2
	{
		[PreserveSig]
		int GetState(out int state);

		[PreserveSig]
		int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string name);

		[PreserveSig]
		int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string name, ref Guid ctx);

		[PreserveSig]
		int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string path);

		[PreserveSig]
		int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string path, ref Guid ctx);

		[PreserveSig]
		int GetGroupingParam(out Guid param);

		[PreserveSig]
		int SetGroupingParam(ref Guid param, ref Guid ctx);

		[PreserveSig]
		int RegisterAudioSessionNotification(nint client);

		[PreserveSig]
		int UnregisterAudioSessionNotification(nint client);

		[PreserveSig]
		int GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);

		[PreserveSig]
		int GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);

		[PreserveSig]
		int GetProcessId(out uint pid);

		[PreserveSig]
		int IsSystemSoundsSession();
	}

	[ComImport]
	[Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8")]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	private interface ISimpleAudioVolume
	{
		[PreserveSig]
		int SetMasterVolume(float level, ref Guid ctx);

		[PreserveSig]
		int GetMasterVolume(out float level);

		[PreserveSig]
		int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid ctx);

		[PreserveSig]
		int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
	}

	[ComImport]
	[Guid("5CDF2C82-841E-4546-9722-0CF74078229A")]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	private interface IAudioEndpointVolume
	{
		[PreserveSig]
		int RegisterControlChangeNotify(nint notify);

		[PreserveSig]
		int UnregisterControlChangeNotify(nint notify);

		[PreserveSig]
		int GetChannelCount(out uint count);

		[PreserveSig]
		int SetMasterVolumeLevel(float db, ref Guid ctx);

		[PreserveSig]
		int SetMasterVolumeLevelScalar(float level, ref Guid ctx);

		[PreserveSig]
		int GetMasterVolumeLevel(out float db);

		[PreserveSig]
		int GetMasterVolumeLevelScalar(out float level);

		[PreserveSig]
		int SetChannelVolumeLevel(uint channel, float db, ref Guid ctx);

		[PreserveSig]
		int SetChannelVolumeLevelScalar(uint channel, float level, ref Guid ctx);

		[PreserveSig]
		int GetChannelVolumeLevel(uint channel, out float db);

		[PreserveSig]
		int GetChannelVolumeLevelScalar(uint channel, out float level);

		[PreserveSig]
		int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid ctx);

		[PreserveSig]
		int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
	}

	private static readonly object Gate = new object();

	private static readonly Dictionary<uint, (string Name, long At)> PidNames = new Dictionary<uint, (string, long)>();

	public static List<Session> Sessions()
	{
		if (!OperatingSystem.IsWindows())
		{
			return (from s in LinuxAudio.Streams()
				select new Session(s.Pid, Path.GetFileNameWithoutExtension(s.Exe), $"pa:{s.Index}|{s.App}", s.Volume, s.Muted, s.Active)).ToList();
		}
		List<Session> list = new List<Session>();
		lock (Gate)
		{
			Walk((IAudioSessionControl2 ctl, ISimpleAudioVolume vol, Session info) =>
			{
				list.Add(info);
			});
		}
		return list;
	}

	public static int Apply(Func<Session, bool> match, float? volume, bool? mute)
	{
		if (!OperatingSystem.IsWindows())
		{
			return (from s in LinuxAudio.Streams()
				where match(new Session(s.Pid, Path.GetFileNameWithoutExtension(s.Exe), $"pa:{s.Index}|{s.App}", s.Volume, s.Muted, s.Active))
				select s).Count((LinuxAudio.Stream s) => LinuxAudio.SetStream(s.Index, volume, mute));
		}
		int n = 0;
		Guid ctx = Guid.Empty;
		lock (Gate)
		{
			Walk((IAudioSessionControl2 ctl, ISimpleAudioVolume vol, Session info) =>
			{
				if (match(info))
				{
					if (volume.HasValue)
					{
						float valueOrDefault = volume.GetValueOrDefault();
						vol.SetMasterVolume(Math.Clamp(valueOrDefault, 0f, 1f), ref ctx);
					}
					if (mute.HasValue)
					{
						bool valueOrDefault2 = mute == true;
						vol.SetMute(valueOrDefault2, ref ctx);
					}
					n++;
				}
			});
		}
		return n;
	}

	public static (float Volume, bool Muted)? Master()
	{
		if (!OperatingSystem.IsWindows())
		{
			return LinuxAudio.Master();
		}
		lock (Gate)
		{
			IMMDeviceEnumerator en = null;
			IMMDevice dev = null;
			IAudioEndpointVolume ep = null;
			try
			{
				en = NewEnumerator();
				if (en.GetDefaultAudioEndpoint(0, 1, out dev) != 0 || dev == null)
				{
					return null;
				}
				ep = Activate<IAudioEndpointVolume>(dev);
				ep.GetMasterVolumeLevelScalar(out var v);
				ep.GetMute(out var m);
				return (v, m);
			}
			catch
			{
				return null;
			}
			finally
			{
				Release(ep);
				Release(dev);
				Release(en);
			}
		}
	}

	public static bool SetMaster(float? volume, bool? mute)
	{
		if (!OperatingSystem.IsWindows())
		{
			return LinuxAudio.SetMaster(volume, mute);
		}
		lock (Gate)
		{
			IMMDeviceEnumerator en = null;
			IMMDevice dev = null;
			IAudioEndpointVolume ep = null;
			Guid ctx = Guid.Empty;
			try
			{
				en = NewEnumerator();
				if (en.GetDefaultAudioEndpoint(0, 1, out dev) != 0 || dev == null)
				{
					return false;
				}
				ep = Activate<IAudioEndpointVolume>(dev);
				if (volume.HasValue)
				{
					float v = volume.GetValueOrDefault();
					ep.SetMasterVolumeLevelScalar(Math.Clamp(v, 0f, 1f), ref ctx);
				}
				if (mute.HasValue)
				{
					bool m = mute == true;
					ep.SetMute(m, ref ctx);
				}
				return true;
			}
			catch
			{
				return false;
			}
			finally
			{
				Release(ep);
				Release(dev);
				Release(en);
			}
		}
	}

	private static void Walk(Action<IAudioSessionControl2, ISimpleAudioVolume, Session> visit)
	{
		IMMDeviceEnumerator en = null;
		IMMDeviceCollection devs = null;
		try
		{
			en = NewEnumerator();
			if (en.EnumAudioEndpoints(0, 1, out devs) != 0 || devs == null)
			{
				return;
			}
			devs.GetCount(out var count);
			for (uint d = 0u; d < count; d++)
			{
				IMMDevice dev = null;
				IAudioSessionManager2 mgr = null;
				IAudioSessionEnumerator sessions = null;
				try
				{
					if (devs.Item(d, out dev) != 0 || dev == null)
					{
						continue;
					}
					mgr = Activate<IAudioSessionManager2>(dev);
					if (mgr.GetSessionEnumerator(out sessions) != 0 || sessions == null)
					{
						continue;
					}
					sessions.GetCount(out var n);
					for (int i = 0; i < n; i++)
					{
						object raw = null;
						try
						{
							if (sessions.GetSession(i, out raw) != 0 || raw == null)
							{
								continue;
							}
							IAudioSessionControl2 ctl = (IAudioSessionControl2)raw;
							if (ctl.IsSystemSoundsSession() == 0)
							{
								continue;
							}
							ctl.GetState(out var state);
							if (state != 2)
							{
								ctl.GetProcessId(out var pid);
								string ident = "";
								try
								{
									ctl.GetSessionIdentifier(out ident);
								}
								catch
								{
								}
								ISimpleAudioVolume vol = (ISimpleAudioVolume)raw;
								vol.GetMasterVolume(out var v);
								vol.GetMute(out var m);
								visit(ctl, vol, new Session(pid, ExeOf(pid, ident), ident ?? "", v, m, state == 1));
							}
						}
						catch
						{
						}
						finally
						{
							Release(raw);
						}
					}
				}
				catch
				{
				}
				finally
				{
					Release(sessions);
					Release(mgr);
					Release(dev);
				}
			}
		}
		catch (Exception ex)
		{
			Log.Error("Core Audio: сеансы", ex);
		}
		finally
		{
			Release(devs);
			Release(en);
		}
	}

	private static string ExeOf(uint pid, string? ident)
	{
		if (!string.IsNullOrEmpty(ident))
		{
			int bar = ident.IndexOf('|');
			int end = ident.IndexOf("%b", StringComparison.Ordinal);
			if (bar >= 0 && end > bar + 1)
			{
				int num = bar + 1;
				string path = ident.Substring(num, end - num);
				int slash = path.LastIndexOf('\\');
				string text;
				if (slash < 0)
				{
					text = path;
				}
				else
				{
					string text2 = path;
					num = slash + 1;
					text = text2.Substring(num, text2.Length - num);
				}
				string file = text;
				if (file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
				{
					string text2 = file;
					return text2.Substring(0, text2.Length - 4);
				}
			}
		}
		long now = Environment.TickCount64;
		if (PidNames.TryGetValue(pid, out (string, long) c) && now - c.Item2 < 30000)
		{
			return c.Item1;
		}
		string name = "";
		try
		{
			using Process p = Process.GetProcessById((int)pid);
			name = p.ProcessName;
		}
		catch
		{
		}
		if (PidNames.Count > 500)
		{
			PidNames.Clear();
		}
		PidNames[pid] = (name, now);
		return name;
	}

	private static T Activate<T>(IMMDevice dev)
	{
		Guid iid = typeof(T).GUID;
		Marshal.ThrowExceptionForHR(dev.Activate(ref iid, 23, IntPtr.Zero, out object o));
		return (T)o;
	}

	private static void Release(object? o)
	{
		if (o != null && Marshal.IsComObject(o))
		{
			try
			{
				Marshal.ReleaseComObject(o);
			}
			catch
			{
			}
		}
	}

	private static IMMDeviceEnumerator NewEnumerator()
	{
		Guid clsid = new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E");
		Guid iid = typeof(IMMDeviceEnumerator).GUID;
		Marshal.ThrowExceptionForHR(CoCreateInstance(ref clsid, IntPtr.Zero, 23, ref iid, out object o));
		return (IMMDeviceEnumerator)o;
	}

	[DllImport("ole32.dll")]
	private static extern int CoCreateInstance(ref Guid clsid, nint outer, int ctx, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object obj);
}
