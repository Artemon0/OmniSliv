using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace OmniDesk.Services.Maintenance;

public static class Lnk
{
	[ComImport]
	[Guid("00021401-0000-0000-C000-000000000046")]
	private class ShellLink
	{
	}

	[ComImport]
	[Guid("000214F9-0000-0000-C000-000000000046")]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	private interface IShellLinkW
	{
		void GetPath([Out][MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int cch, nint fd, uint flags);
	}

	public static string? Target(string lnk)
	{
		try
		{
			IShellLinkW link = (IShellLinkW)new ShellLink();
			((IPersistFile)link).Load(lnk, 0);
			StringBuilder sb = new StringBuilder(1024);
			link.GetPath(sb, sb.Capacity, IntPtr.Zero, 0u);
			return (sb.Length > 0) ? sb.ToString() : null;
		}
		catch
		{
			return null;
		}
	}
}
