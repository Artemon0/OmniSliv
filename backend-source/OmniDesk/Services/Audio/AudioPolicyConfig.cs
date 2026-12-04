using System;
using System.Runtime.InteropServices;
using OmniDesk.Core;

namespace OmniDesk.Services.Audio;

public static class AudioPolicyConfig
{
	private const string RenderSuffix = "#{e6327cad-dcec-4949-ae8a-991e976a79d2}";

	private const string CaptureSuffix = "#{2eef81be-33fa-4800-9670-1cd474972c3f}";

	private const string Prefix = "\\\\?\\SWD#MMDEVAPI#";

	private const int SlotSet = 25;

	private const int SlotGet = 26;

	private static nint _factory;

	private static bool _tried;

	private static readonly object Gate = new object();

	public static bool Available => Factory() != 0;

	private static nint Factory()
	{
		lock (Gate)
		{
			if (_tried)
			{
				return _factory;
			}
			_tried = true;
			try
			{
				RoInitialize(1);
				if (WindowsCreateString("Windows.Media.Internal.AudioPolicyConfig", "Windows.Media.Internal.AudioPolicyConfig".Length, out var h) != 0)
				{
					return 0;
				}
				try
				{
					Guid[] array = new Guid[2]
					{
						new Guid("ab3d4648-e242-459f-b02f-541c70306324"),
						new Guid("2a59116d-6c4f-45e0-a74f-707e3fef9258")
					};
					foreach (Guid g in array)
					{
						Guid iid = g;
						if (RoGetActivationFactory(h, ref iid, out var f) == 0 && f != 0)
						{
							_factory = f;
							break;
						}
					}
				}
				finally
				{
					WindowsDeleteString(h);
				}
				if (_factory == 0)
				{
					Log.Error("AudioPolicyConfig недоступен — выбор устройства для приложений не работает");
				}
			}
			catch (Exception ex)
			{
				Log.Error("AudioPolicyConfig", ex);
			}
			return _factory;
		}
	}

	public unsafe static bool Set(uint pid, int flow, string? deviceId)
	{
		nint f = Factory();
		if (f == 0)
		{
			return false;
		}
		nint h = 0;
		if (!string.IsNullOrEmpty(deviceId))
		{
			string full = "\\\\?\\SWD#MMDEVAPI#" + deviceId + ((flow == 0) ? "#{e6327cad-dcec-4949-ae8a-991e976a79d2}" : "#{2eef81be-33fa-4800-9670-1cd474972c3f}");
			if (WindowsCreateString(full, full.Length, out h) != 0)
			{
				return false;
			}
		}
		try
		{
			nint* vt = *(nint**)f;
			delegate* unmanaged[Stdcall]<nint, uint, int, int, nint, int> fn = (delegate* unmanaged[Stdcall]<nint, uint, int, int, nint, int>)vt[25];
			int a = fn(f, pid, flow, 0, h);
			int b = fn(f, pid, flow, 1, h);
			return a >= 0 && b >= 0;
		}
		finally
		{
			if (h != 0)
			{
				WindowsDeleteString(h);
			}
		}
	}

	public unsafe static string Get(uint pid, int flow)
	{
		nint f = Factory();
		if (f == 0)
		{
			return "";
		}
		nint* vt = *(nint**)f;
		delegate* unmanaged[Stdcall]<nint, uint, int, int, nint*, int> fn = (delegate* unmanaged[Stdcall]<nint, uint, int, int, nint*, int>)vt[26];
		nint h = 0;
		if (fn(f, pid, flow, 1, &h) < 0 || h == 0)
		{
			return "";
		}
		try
		{
			nint p = WindowsGetStringRawBuffer(h, out var len);
			string s = ((p == 0) ? "" : new string((char*)p, 0, (int)len));
			return Short(s);
		}
		finally
		{
			WindowsDeleteString(h);
		}
	}

	private static string Short(string full)
	{
		int i = full.IndexOf("MMDEVAPI#", StringComparison.OrdinalIgnoreCase);
		if (i < 0)
		{
			return full;
		}
		int num = i + 9;
		string rest = full.Substring(num, full.Length - num);
		int j = rest.IndexOf('#');
		if (j >= 0)
		{
			return rest.Substring(0, j);
		}
		return rest;
	}

	[DllImport("combase.dll")]
	private static extern int RoInitialize(int type);

	[DllImport("combase.dll")]
	private static extern int RoGetActivationFactory(nint classId, ref Guid iid, out nint factory);

	[DllImport("combase.dll", CharSet = CharSet.Unicode)]
	private static extern int WindowsCreateString(string src, int length, out nint hstring);

	[DllImport("combase.dll")]
	private static extern int WindowsDeleteString(nint hstring);

	[DllImport("combase.dll")]
	private static extern nint WindowsGetStringRawBuffer(nint hstring, out uint length);
}
