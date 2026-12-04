using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using OmniDesk.Core;

namespace OmniDesk.Services.Audio;

public sealed class VbCableInstaller(AppPaths paths, EventHub hub)
{
	private const string Page = "https://vb-audio.com/Cable/";

	private const string Fallback = "https://download.vb-audio.com/Download_CABLE/VBCABLE_Driver_Pack46.zip";

	private const string Signer = "BUREL VINCENT";

	private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);

	private string _state = "idle";

	private string? _error;

	private int _progress;

	private string Dir => Path.Combine(paths.Sub("tools"), "vbcable");

	private string Setup => Path.Combine(Dir, "VBCABLE_Setup_x64.exe");

	public object State()
	{
		return new
		{
			state = ((_state == "idle" && Verified()) ? "ready" : _state),
			progress = _progress,
			error = _error
		};
	}

	private void Set(string state, string? error = null, int progress = 0)
	{
		_state = state;
		_error = error;
		_progress = progress;
		hub.Publish("vbcable.state", State());
	}

	private bool Verified()
	{
		try
		{
			return File.Exists(Setup) && SignedByVbAudio(Setup);
		}
		catch
		{
			return false;
		}
	}

	public object Download()
	{
		if (_state == "downloading")
		{
			return State();
		}
		if (Verified())
		{
			Set("ready");
			return State();
		}
		Set("downloading");
		Task.Run(async () =>
		{
			await _gate.WaitAsync();
			try
			{
				await DownloadCore();
				Set("ready");
			}
			catch (Exception ex)
			{
				Log.Error("VB-CABLE: скачивание", ex);
				Set("error", (ex is ApiException) ? ex.Message : ("Не удалось скачать VB-CABLE: " + ex.Message));
			}
			finally
			{
				_gate.Release();
			}
		});
		return State();
	}

	private async Task DownloadCore()
	{
		string url = "https://download.vb-audio.com/Download_CABLE/VBCABLE_Driver_Pack46.zip";
		try
		{
			(string, int) best = (from m in Regex.Matches(await Http.Client.GetStringAsync("https://vb-audio.com/Cable/"), "https://download\\.vb-audio\\.com/Download_CABLE/VBCABLE_Driver_Pack(\\d+)\\.zip")
				select (Url: m.Value, Ver: int.Parse(m.Groups[1].Value)) into x
				orderby x.Ver descending
				select x).FirstOrDefault();
			if (best.Item1 != null && best.Item2 >= 46)
			{
				(url, _) = best;
			}
		}
		catch (Exception ex)
		{
			Log.Info($"VB-CABLE: страница загрузки недоступна, беру {"https://download.vb-audio.com/Download_CABLE/VBCABLE_Driver_Pack46.zip"} ({ex.Message})");
		}
		string tmp = Path.Combine(Path.GetTempPath(), $"omni-vbcable-{Guid.NewGuid():N}");
		Directory.CreateDirectory(tmp);
		try
		{
			string zip = Path.Combine(tmp, "pack.zip");
			using (HttpResponseMessage res = await Http.Client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead))
			{
				res.EnsureSuccessStatusCode();
				long total = res.Content.Headers.ContentLength ?? 1400000;
				if (total > 50000000)
				{
					throw new ApiException("Архив VB-CABLE подозрительно большой — скачивание остановлено");
				}
				await using Stream src = await res.Content.ReadAsStreamAsync();
				await using FileStream dst = File.Create(zip);
				byte[] buf = new byte[81920];
				long got = 0L;
				while (true)
				{
					int num;
					int n = (num = await src.ReadAsync(buf));
					if (num <= 0)
					{
						break;
					}
					await dst.WriteAsync(buf.AsMemory(0, n));
					got += n;
					if (got > 50000000)
					{
						throw new ApiException("Архив VB-CABLE подозрительно большой — скачивание остановлено");
					}
					int p = (int)(got * 100 / Math.Max(total, got));
					if (p >= _progress + 5)
					{
						Set("downloading", null, p);
					}
				}
			}
			string unpacked = Path.Combine(tmp, "x");
			ZipFile.ExtractToDirectory(zip, unpacked);
			string setup = Path.Combine(unpacked, "VBCABLE_Setup_x64.exe");
			if (!File.Exists(setup))
			{
				throw new ApiException("В архиве VB-CABLE нет установщика");
			}
			if (!SignedByVbAudio(setup))
			{
				throw new ApiException("Установщик VB-CABLE не прошёл проверку подписи — не запускаю");
			}
			if (Directory.Exists(Dir))
			{
				Directory.Delete(Dir, recursive: true);
			}
			Directory.Move(unpacked, Dir);
			Log.Info("VB-CABLE: скачан и проверен (" + url + ")");
		}
		finally
		{
			try
			{
				Directory.Delete(tmp, recursive: true);
			}
			catch
			{
			}
		}
	}

	public object Install()
	{
		if (!File.Exists(Setup))
		{
			throw new ApiException("Сначала скачайте VB-CABLE");
		}
		if (!SignedByVbAudio(Setup))
		{
			throw new ApiException("Установщик VB-CABLE не прошёл проверку подписи — не запускаю");
		}
		try
		{
			Process.Start(new ProcessStartInfo(Setup)
			{
				UseShellExecute = true,
				Verb = "runas",
				WorkingDirectory = Dir
			});
			Set("launched");
			return State();
		}
		catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
		{
			throw new ApiException("Установка отменена в окне Windows");
		}
	}

	private static bool SignedByVbAudio(string file)
	{
		return Authenticode.SignedBy(file, "BUREL VINCENT");
	}
}
