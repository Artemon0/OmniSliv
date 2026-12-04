using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using OmniDesk.Core;

namespace OmniDesk.Services;

public static class Trash
{
	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	private struct ShFileOp
	{
		public nint Hwnd;

		public uint Func;

		public string From;

		public string? To;

		public ushort Flags;

		[MarshalAs(UnmanagedType.Bool)]
		public bool AnyAborted;

		public nint NameMappings;

		public string? ProgressTitle;
	}

	[DllImport("shell32.dll", CharSet = CharSet.Unicode)]
	private static extern int SHFileOperation(ref ShFileOp op);

	public static void Send(IEnumerable<string> paths)
	{
		List<string> list = paths.Where((string p) => File.Exists(p) || Directory.Exists(p)).ToList();
		if (list.Count != 0)
		{
			ShFileOp op = new ShFileOp
			{
				Func = 3u,
				From = string.Join('\0', list) + "\0\0",
				Flags = 1108
			};
			int rc = SHFileOperation(ref op);
			if (rc != 0)
			{
				throw new ApiException($"Не удалось переместить в корзину (код 0x{rc:X})");
			}
		}
	}
}
