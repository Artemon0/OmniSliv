using System;
using System.Runtime.InteropServices;

namespace OmniDesk.Services.Recorder;

[ComImport]
[Guid("D666063F-1587-4E43-81F1-B948E807363F")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMMDevice
{
	[PreserveSig]
	int Activate(ref Guid iid, int clsCtx, nint activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);

	[PreserveSig]
	int OpenPropertyStore(int access, out WasapiDevices.IPropertyStore store);

	[PreserveSig]
	int GetId(out nint id);

	[PreserveSig]
	int GetState(out int state);
}
