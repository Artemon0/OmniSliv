using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace OmniDesk.Services;

internal static class Dxgi
{
	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	private struct AdapterDesc1
	{
		public unsafe fixed char Description[128];

		public uint VendorId;

		public uint DeviceId;

		public uint SubSysId;

		public uint Revision;

		public nuint DedicatedVideoMemory;

		public nuint DedicatedSystemMemory;

		public nuint SharedSystemMemory;

		public uint LuidLow;

		public int LuidHigh;

		public uint Flags;
	}

	[DllImport("dxgi.dll")]
	private static extern int CreateDXGIFactory1(ref Guid riid, out nint factory);

	public unsafe static List<GpuAdapter> Enumerate()
	{
		List<GpuAdapter> res = new List<GpuAdapter>();
		Guid iid = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");
		if (CreateDXGIFactory1(ref iid, out var factory) != 0)
		{
			return res;
		}
		nint* fvt = *(nint**)factory;
		delegate* unmanaged[Stdcall]<nint, uint, nint*, int> enumAdapters1 = (delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)fvt[12];
		delegate* unmanaged[Stdcall]<nint, uint> releaseF = (delegate* unmanaged[Stdcall]<nint, uint>)fvt[2];
		try
		{
			nint adapter = default;
			AdapterDesc1 d = default;
			for (uint i = 0u; i < 16 && enumAdapters1(factory, i, &adapter) == 0; i++)
			{
				nint* avt = *(nint**)adapter;
				delegate* unmanaged[Stdcall]<nint, AdapterDesc1*, int> getDesc1 = (delegate* unmanaged[Stdcall]<nint, AdapterDesc1*, int>)avt[10];
				delegate* unmanaged[Stdcall]<nint, uint> release = (delegate* unmanaged[Stdcall]<nint, uint>)avt[2];
				if (getDesc1(adapter, &d) == 0 && (d.Flags & 2) == 0)
				{
					string name = new string(d.Description).TrimEnd('\0');
					string luid = $"luid_0x{(uint)d.LuidHigh:x8}_0x{d.LuidLow:x8}";
					if (res.All((GpuAdapter r) => r.Luid != luid))
					{
						res.Add(new GpuAdapter(name, luid, d.VendorId, d.DeviceId, d.DedicatedVideoMemory, d.SharedSystemMemory));
					}
				}
				release(adapter);
			}
		}
		finally
		{
			releaseF(factory);
		}
		return res;
	}
}
