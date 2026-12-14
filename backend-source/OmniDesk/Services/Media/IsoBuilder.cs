using System;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Threading;
using System.Threading.Tasks;
using OmniDesk.Core;

namespace OmniDesk.Services.Media;

public sealed class IsoBuilder(EventHub hub)
{
	private const int FsiIso9660 = 1;

	private const int FsiJoliet = 2;

	private const int FsiUdf = 4;

	public Task<object> Build(string folder, string output, string? label, string? id)
	{
		folder = FileSystemService.CheckPath(folder);
		output = FileSystemService.CheckPath(output);
		if (!Directory.Exists(folder))
		{
			throw new ApiException("Папка не найдена", 404);
		}
		if (!output.EndsWith(".iso", StringComparison.OrdinalIgnoreCase))
		{
			output += ".iso";
		}
		if (FileSystemService.IsInside(folder, Path.GetDirectoryName(output)))
		{
			throw new ApiException("Сохраните образ вне этой папки");
		}
		if (id == null)
		{
			id = Guid.NewGuid().ToString("N").Substring(0, 8);
		}
		string vol = string.Concat(from c in (string.IsNullOrWhiteSpace(label) ? Path.GetFileName(Path.TrimEndingDirectorySeparator(folder)) : label).ToUpperInvariant()
			select (!char.IsLetterOrDigit(c) || c >= '\u0080') ? '_' : c).Trim('_');
		if (vol.Length == 0)
		{
			vol = "OMNIDESK";
		}
		if (vol.Length > 32)
		{
			vol = vol.Substring(0, 32);
		}
		if (Os.IsLinux) return BuildLinux(folder, output, vol, id);
		TaskCompletionSource<object> tcs = new TaskCompletionSource<object>();
		Thread t = new Thread(() =>
		{
			try
			{
				tcs.SetResult(BuildSta(folder, output, vol, id));
			}
			catch (COMException ex)
			{
				tcs.SetException(new ApiException((ex.HResult == -1062555320) ? "Слишком много данных для образа" : ("IMAPI: " + ex.Message)));
			}
			catch (Exception exception)
			{
				tcs.SetException(exception);
			}
		})
		{
			IsBackground = true
		};
		t.SetApartmentState(ApartmentState.STA);
		t.Start();
		return tcs.Task;
	}

	private async Task<object> BuildLinux(string folder, string output, string vol, string id)
	{
		if (!Os.Has("xorriso")) throw new ApiException("Для создания ISO установите xorriso.", 501);
		string tmp = output + "." + Guid.NewGuid().ToString("N") + ".part";
		try
		{
			hub.Publish("iso.progress", new { id, stage = "Создаю образ…", percent = 1 });
			using var process = Process.Start(new ProcessStartInfo("xorriso")
			{
				ArgumentList = { "-as", "mkisofs", "-iso-level", "3", "-R", "-J", "-V", vol, "-o", tmp, folder },
				RedirectStandardError = true,
				UseShellExecute = false
			});
			var errors = process.StandardError.ReadToEndAsync();
			await process.WaitForExitAsync();
			string log = (await errors).Trim();
			if (process.ExitCode != 0 || !File.Exists(tmp))
				throw new ApiException("xorriso: " + log[Math.Max(0, log.Length - 400)..]);
			File.Move(tmp, output, overwrite: true);
			hub.Publish("iso.progress", new { id, stage = "Готово", percent = 100 });
			return new { output, size = new FileInfo(output).Length, label = vol };
		}
		finally { if (File.Exists(tmp)) File.Delete(tmp); }
	}

	private object BuildSta(string folder, string output, string vol, string id)
	{
		Type type = Type.GetTypeFromProgID("IMAPI2FS.MsftFileSystemImage") ?? throw new ApiException("В Windows нет компонента IMAPI2");
		dynamic fsi = Activator.CreateInstance(type);
		try
		{
			hub.Publish("iso.progress", new
			{
				id = id,
				stage = "Собираю список файлов…",
				percent = 0
			});
			fsi.FileSystemsToCreate = 7;
			fsi.VolumeName = vol;
			fsi.FreeMediaBlocks = 0;
			fsi.Root.AddTree(folder, false);
			dynamic result = fsi.CreateResultImage();
			IStream stream = (IStream)result.ImageStream;
			long total = (long)result.TotalBlocks * (int)result.BlockSize;
			string tmp = output + ".part";
			byte[] buf = new byte[1048576];
			nint readPtr = Marshal.AllocHGlobal(4);
			try
			{
				using FileStream fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 1048576);
				long done = 0L;
				long lastReport = 0L;
				while (true)
				{
					stream.Read(buf, buf.Length, readPtr);
					int n = Marshal.ReadInt32(readPtr);
					if (n <= 0)
					{
						break;
					}
					fs.Write(buf, 0, n);
					done += n;
					if (done - lastReport > 33554432)
					{
						lastReport = done;
						hub.Publish("iso.progress", new
						{
							id = id,
							stage = "Записываю образ…",
							percent = ((total > 0) ? Math.Round((double)done * 100.0 / (double)total, 1) : 0.0)
						});
					}
				}
			}
			finally
			{
				Marshal.FreeHGlobal(readPtr);
				Marshal.FinalReleaseComObject(stream);
			}
			if (File.Exists(output))
			{
				File.Delete(output);
			}
			File.Move(tmp, output);
			hub.Publish("iso.progress", new
			{
				id = id,
				stage = "Готово",
				percent = 100
			});
			return new
			{
				output = output,
				size = new FileInfo(output).Length,
				label = vol
			};
		}
		finally
		{
			Marshal.FinalReleaseComObject(fsi);
		}
	}
}
