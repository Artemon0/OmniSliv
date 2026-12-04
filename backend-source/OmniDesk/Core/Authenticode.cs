using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;

namespace OmniDesk.Core;

public static class Authenticode
{
	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	private struct FileInfo
	{
		public uint cbStruct;

		[MarshalAs(UnmanagedType.LPWStr)]
		public string pcwszFilePath;

		public nint hFile;

		public nint pgKnownSubject;
	}

	private struct Data
	{
		public uint cbStruct;

		public nint pPolicyCallbackData;

		public nint pSIPClientData;

		public uint dwUIChoice;

		public uint fdwRevocationChecks;

		public uint dwUnionChoice;

		public nint pFile;

		public uint dwStateAction;

		public nint hWVTStateData;

		public nint pwszURLReference;

		public uint dwProvFlags;

		public uint dwUIContext;

		public nint pSignatureSettings;
	}

	private static readonly Guid GenericVerifyV2 = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");

	public static bool SignedBy(string file, params string[] subjects)
	{
		try
		{
			if (!Verify(file))
			{
				return false;
			}
			X509Certificate2 cert = new X509Certificate2(X509Certificate.CreateFromSignedFile(file));
			try
			{
				return subjects.Any((string s) => cert.Subject.Contains(s, StringComparison.OrdinalIgnoreCase));
			}
			finally
			{
				if (cert != null)
				{
					((IDisposable)cert).Dispose();
				}
			}
		}
		catch
		{
			return false;
		}
	}

	[DllImport("wintrust.dll", CharSet = CharSet.Unicode)]
	private static extern int WinVerifyTrust(nint hwnd, [MarshalAs(UnmanagedType.LPStruct)] Guid action, ref Data data);

	public static bool Verify(string path)
	{
		FileInfo fi = new FileInfo
		{
			cbStruct = (uint)Marshal.SizeOf<FileInfo>(),
			pcwszFilePath = path
		};
		nint pFile = Marshal.AllocHGlobal(Marshal.SizeOf<FileInfo>());
		try
		{
			Marshal.StructureToPtr(fi, pFile, fDeleteOld: false);
			Data d = new Data
			{
				cbStruct = (uint)Marshal.SizeOf<Data>(),
				dwUIChoice = 2u,
				fdwRevocationChecks = 0u,
				dwUnionChoice = 1u,
				pFile = pFile,
				dwProvFlags = 128u
			};
			return WinVerifyTrust(IntPtr.Zero, GenericVerifyV2, ref d) == 0;
		}
		finally
		{
			Marshal.DestroyStructure<FileInfo>(pFile);
			Marshal.FreeHGlobal(pFile);
		}
	}
}
