using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;

namespace OmniDesk.Services.Audio;

public static class DefaultDevices
{
	public sealed record Problem(bool OutputIsCable, bool InputIsCable, string? OutputName, string? InputName, string? RealOutput, string? RealInput);

	[ComImport]
	[Guid("f8679f50-850a-41cf-9c72-430f290290c8")]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	private interface IPolicyConfig
	{
		[PreserveSig]
		int GetMixFormat();

		[PreserveSig]
		int GetDeviceFormat();

		[PreserveSig]
		int ResetDeviceFormat();

		[PreserveSig]
		int SetDeviceFormat();

		[PreserveSig]
		int GetProcessingPeriod();

		[PreserveSig]
		int SetProcessingPeriod();

		[PreserveSig]
		int GetShareMode();

		[PreserveSig]
		int SetShareMode();

		[PreserveSig]
		int GetPropertyValue();

		[PreserveSig]
		int SetPropertyValue();

		[PreserveSig]
		int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string deviceId, int role);

		[PreserveSig]
		int SetEndpointVisibility();
	}

	[ComImport]
	[Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")]
	private class CPolicyConfigClient
	{
	}

	public static Problem Check(MMDeviceEnumerator en)
	{
		MMDevice outM = Def(DataFlow.Render, Role.Multimedia);
		MMDevice outC = Def(DataFlow.Render, Role.Communications);
		MMDevice inM = Def(DataFlow.Capture, Role.Multimedia);
		MMDevice inC = Def(DataFlow.Capture, Role.Communications);
		bool outCable = (outM != null && AudioEngine.IsCable(outM)) || (outC != null && AudioEngine.IsCable(outC));
		bool inCable = (inM != null && AudioEngine.IsCable(inM)) || (inC != null && AudioEngine.IsCable(inC));
		bool outputIsCable = outCable;
		bool inputIsCable = inCable;
		string outputName = (outCable ? AudioEngine.NameOf((outM != null && AudioEngine.IsCable(outM)) ? outM : outC) : null);
		string inputName = (inCable ? AudioEngine.NameOf((inM != null && AudioEngine.IsCable(inM)) ? inM : inC) : null);
		object realOutput;
		if (!outCable)
		{
			realOutput = null;
		}
		else
		{
			MMDevice ro = RealDevice(en, DataFlow.Render);
			realOutput = ((ro != null) ? AudioEngine.NameOf(ro) : null);
		}
		object realInput;
		if (!inCable)
		{
			realInput = null;
		}
		else
		{
			MMDevice ri = RealDevice(en, DataFlow.Capture);
			realInput = ((ri != null) ? AudioEngine.NameOf(ri) : null);
		}
		return new Problem(outputIsCable, inputIsCable, outputName, inputName, (string?)realOutput, (string?)realInput);
		MMDevice? Def(DataFlow f, Role r)
		{
			try
			{
				return en.GetDefaultAudioEndpoint(f, r);
			}
			catch
			{
				return null;
			}
		}
	}

	public static MMDevice? RealDevice(MMDeviceEnumerator en, DataFlow flow)
	{
		Role[] array = new Role[2]
		{
			Role.Communications,
			Role.Multimedia
		};
		foreach (Role role in array)
		{
			try
			{
				MMDevice d = en.GetDefaultAudioEndpoint(flow, role);
				if (!AudioEngine.IsCable(d))
				{
					return d;
				}
			}
			catch
			{
			}
		}
		List<MMDevice> all = (from d2 in en.EnumerateAudioEndPoints(flow, DeviceState.Active)
			where !AudioEngine.IsCable(d2) && !IsVirtual(d2)
			select d2).ToList();
		return all.OrderByDescending((MMDevice d2) => Score(AudioEngine.NameOf(d2))).FirstOrDefault();
	}

	private static bool IsVirtual(MMDevice d)
	{
		string n = AudioEngine.NameOf(d).ToLowerInvariant();
		if (!n.Contains("voicemeeter") && !n.Contains("virtual") && !n.Contains("steam streaming"))
		{
			return n.Contains("nvidia broadcast");
		}
		return true;
	}

	private static int Score(string name)
	{
		string n = name.ToLowerInvariant();
		if (!n.Contains("headset") && !n.Contains("headphone") && !n.Contains("наушник") && !n.Contains("гарнитур"))
		{
			if (!n.Contains("speaker") && !n.Contains("динамик") && !n.Contains("realtek"))
			{
				if (!n.Contains("hdmi") && !n.Contains("display") && !n.Contains("nvidia"))
				{
					return 1;
				}
				return 0;
			}
			return 2;
		}
		return 3;
	}

	public static List<string> Fix(MMDeviceEnumerator en)
	{
		List<string> done = new List<string>();
		Problem p = Check(en);
		IPolicyConfig policy = (IPolicyConfig)new CPolicyConfigClient();
		try
		{
			if (p.OutputIsCable)
			{
				MMDevice o = RealDevice(en, DataFlow.Render);
				if (o != null)
				{
					int[] array = new int[3] { 0, 1, 2 };
					foreach (int role in array)
					{
						policy.SetDefaultEndpoint(o.ID, role);
					}
					done.Add("звук — " + AudioEngine.NameOf(o));
				}
			}
			if (p.InputIsCable)
			{
				MMDevice i2 = RealDevice(en, DataFlow.Capture);
				if (i2 != null)
				{
					int[] array2 = new int[3] { 0, 1, 2 };
					foreach (int role2 in array2)
					{
						policy.SetDefaultEndpoint(i2.ID, role2);
					}
					done.Add("микрофон — " + AudioEngine.NameOf(i2));
				}
			}
		}
		finally
		{
			Marshal.ReleaseComObject(policy);
		}
		return done;
	}
}
