using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using OmniDesk.Core;

namespace OmniDesk.Services.Recorder;

public static class WasapiDevices
{
	internal struct PropertyKey
	{
		public Guid Fmtid;

		public int Pid;
	}

	internal struct PropVariant
	{
		public ushort Vt;

		public ushort R1;

		public ushort R2;

		public ushort R3;

		public nint Ptr;

		public nint Ptr2;
	}

	[ComImport]
	[Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99")]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	internal interface IPropertyStore
	{
		[PreserveSig]
		int GetCount(out uint count);

		[PreserveSig]
		int GetAt(uint index, out PropertyKey key);

		[PreserveSig]
		int GetValue(ref PropertyKey key, ref PropVariant value);
	}

	public static List<AudioDevice> List(bool output)
	{
		List<AudioDevice> list = new List<AudioDevice>();
		IMMDeviceEnumerator en = null;
		IMMDeviceCollection col = null;
		try
		{
			en = MMDeviceEnumeratorClass.Create();
			int flow = ((!output) ? 1 : 0);
			string defId = null;
			if (en.GetDefaultAudioEndpoint(flow, (flow != 0) ? 1 : 0, out IMMDevice def) == 0 && def != null)
			{
				defId = IdOf(def);
				Marshal.ReleaseComObject(def);
			}
			if (en.EnumAudioEndpoints(flow, 1, out col) != 0 || col == null)
			{
				return list;
			}
			col.GetCount(out var n);
			for (uint i = 0u; i < n; i++)
			{
				if (col.Item(i, out IMMDevice dev) == 0 && dev != null)
				{
					try
					{
						string id = IdOf(dev) ?? "";
						list.Add(new AudioDevice(id, FriendlyName(dev), id == defId));
					}
					finally
					{
						Marshal.ReleaseComObject(dev);
					}
				}
			}
		}
		catch (Exception ex)
		{
			Log.Error("WASAPI: устройства", ex);
		}
		finally
		{
			if (col != null)
			{
				Marshal.ReleaseComObject(col);
			}
			if (en != null)
			{
				Marshal.ReleaseComObject(en);
			}
		}
		return list;
	}

	private static string? IdOf(IMMDevice dev)
	{
		if (dev.GetId(out var p) != 0 || p == 0)
		{
			return null;
		}
		try
		{
			return Marshal.PtrToStringUni(p);
		}
		finally
		{
			Marshal.FreeCoTaskMem(p);
		}
	}

	internal static string FriendlyName(IMMDevice dev)
	{
		if (dev.OpenPropertyStore(0, out IPropertyStore store) != 0 || store == null)
		{
			return "";
		}
		try
		{
			PropertyKey key = new PropertyKey
			{
				Fmtid = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"),
				Pid = 14
			};
			PropVariant pv = default;
			if (store.GetValue(ref key, ref pv) != 0)
			{
				return "";
			}
			string s = ((pv.Vt == 31) ? (Marshal.PtrToStringUni(pv.Ptr) ?? "") : "");
			PropVariantClear(ref pv);
			return s;
		}
		finally
		{
			Marshal.ReleaseComObject(store);
		}
	}

	[DllImport("ole32.dll")]
	private static extern int PropVariantClear(ref PropVariant pv);
}
