using System;

namespace OmniDesk.Services.Recorder;

internal static class MMDeviceEnumeratorClass
{
	private static readonly Type ComType = Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"));

	public static IMMDeviceEnumerator Create()
	{
		return (IMMDeviceEnumerator)Activator.CreateInstance(ComType);
	}
}
