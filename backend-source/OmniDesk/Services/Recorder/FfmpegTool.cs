using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using OmniDesk.Core;

namespace OmniDesk.Services.Recorder;

public sealed class FfmpegTool(AppPaths paths, EventHub hub)
{
	public sealed record RunResult(int Code, string Out, string Err);

	public sealed record Caps(string Version, List<string> Encoders, bool Ddagrab, bool Gfx, HashSet<string> GfxOptions);

	private const string ZipUrl = "https://www.gyan.dev/ffmpeg/builds/ffmpeg-release-essentials.zip";

	private const string ShaUrl = "https://www.gyan.dev/ffmpeg/builds/ffmpeg-release-essentials.zip.sha256";

	private static readonly HttpClient Http = CreateHttp();

	private readonly SemaphoreSlim _installGate = new SemaphoreSlim(1, 1);

	private volatile bool _installing;

	private long _received;

	private long _total;

	private string? _installError;

	private Caps? _caps;

	private Task<Caps>? _capsTask;

	public static readonly string[] HwFamilies = new string[3] { "nvenc", "amf", "qsv" };

	public string Dir => Path.Combine(paths.Sub("tools"), "ffmpeg");

	public string? Exe => Find(OperatingSystem.IsWindows() ? "ffmpeg.exe" : "ffmpeg");

	public string? ProbeExe => Find(OperatingSystem.IsWindows() ? "ffprobe.exe" : "ffprobe");

	public Caps? CachedCaps => _caps;

	private string? Find(string file)
	{
		string local = Path.Combine(Dir, file);
		if (File.Exists(local))
		{
			return local;
		}
		string shared = Path.Combine(paths.Data, "tools", "ffmpeg", file);
		if (File.Exists(shared))
		{
			return shared;
		}
		string[] array = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		foreach (string dir in array)
		{
			try
			{
				string p = Path.Combine(dir, file);
				if (File.Exists(p))
				{
					return p;
				}
			}
			catch
			{
			}
		}
		return null;
	}

	public string Require()
	{
		return Exe ?? throw new ApiException("Нужен ffmpeg: скачайте его в модуле «Запись экрана»", 409);
	}

	public object Status()
	{
		return new
		{
			installed = (Exe != null),
			path = Exe,
			local = (Exe?.StartsWith(Dir, StringComparison.OrdinalIgnoreCase) ?? false),
			installing = _installing,
			received = _received,
			total = _total,
			error = _installError,
			source = "gyan.dev (официальная сборка с ffmpeg.org)",
			sizeMb = 110
		};
	}

	public async Task<object> Install()
	{
		if (!OperatingSystem.IsWindows())
		{
			throw new ApiException("В Linux установите ffmpeg пакетом: sudo apt install ffmpeg (Fedora: sudo dnf install ffmpeg) — или скачайте его в «Загрузчике медиа»", 409);
		}
		if (!(await _installGate.WaitAsync(0)))
		{
			return Status();
		}
		_installing = true;
		_installError = null;
		_received = (_total = 0L);
		string tmp = Path.Combine(Dir, "_download.zip");
		try
		{
			Directory.CreateDirectory(Dir);
			Publish("download");
			string expected = Regex.Match(await Http.GetStringAsync("https://www.gyan.dev/ffmpeg/builds/ffmpeg-release-essentials.zip.sha256"), "[0-9a-fA-F]{64}").Value.ToLowerInvariant();
			if (expected.Length != 64)
			{
				throw new ApiException("Не удалось получить контрольную сумму ffmpeg");
			}
			using (HttpResponseMessage res = await Http.GetAsync("https://www.gyan.dev/ffmpeg/builds/ffmpeg-release-essentials.zip", HttpCompletionOption.ResponseHeadersRead))
			{
				res.EnsureSuccessStatusCode();
				_total = res.Content.Headers.ContentLength.GetValueOrDefault();
				await using Stream src = await res.Content.ReadAsStreamAsync();
				await using FileStream dst = File.Create(tmp);
				byte[] buf = new byte[65536];
				long last = 0L;
				while (true)
				{
					int num;
					int n = (num = await src.ReadAsync(buf));
					if (num <= 0)
					{
						break;
					}
					await dst.WriteAsync(buf.AsMemory(0, n));
					_received += n;
					if (Environment.TickCount64 - last > 250)
					{
						last = Environment.TickCount64;
						Publish("download");
					}
				}
			}
			Publish("verify");
			string actual;
			await using (FileStream dst = File.OpenRead(tmp))
			{
				actual = Convert.ToHexStringLower(await SHA256.HashDataAsync(dst));
			}
			if (actual != expected)
			{
				throw new ApiException("Контрольная сумма ffmpeg не совпала — файл повреждён или подменён");
			}
			Publish("extract");
			using (ZipArchive zip = ZipFile.OpenRead(tmp))
			{
				string[] array = new string[2] { "ffmpeg.exe", "ffprobe.exe" };
				foreach (string name in array)
				{
					ZipArchiveEntry entry = zip.Entries.FirstOrDefault((ZipArchiveEntry e) => e.FullName.EndsWith("/bin/" + name, StringComparison.OrdinalIgnoreCase)) ?? throw new ApiException("В архиве нет " + name);
					string target = Path.Combine(Dir, name);
					entry.ExtractToFile(target + ".tmp", overwrite: true);
					File.Move(target + ".tmp", target, overwrite: true);
				}
			}
			_caps = null;
			_capsTask = null;
			Log.Info("ffmpeg установлен в " + Dir);
			Publish("done");
		}
		catch (Exception ex)
		{
			_installError = ((ex is ApiException) ? ex.Message : ("Не удалось скачать ffmpeg: " + ex.Message));
			Log.Error("ffmpeg: установка", ex);
			Publish("error");
		}
		finally
		{
			try
			{
				File.Delete(tmp);
			}
			catch
			{
			}
			_installing = false;
			_installGate.Release();
		}
		return Status();
	}

	private void Publish(string stage)
	{
		hub.Publish("tools.ffmpeg", new
		{
			stage = stage,
			received = _received,
			total = _total,
			error = _installError,
			installed = (Exe != null)
		});
	}

	private static HttpClient CreateHttp()
	{
		HttpClient h = new HttpClient
		{
			Timeout = TimeSpan.FromMinutes(20L)
		};
		h.DefaultRequestHeaders.UserAgent.ParseAdd("OmniDesk/0.1");
		return h;
	}

	public async Task<RunResult> Run(IEnumerable<string> args, TimeSpan timeout, CancellationToken ct = default(CancellationToken), string? exe = null)
	{
		ProcessStartInfo psi = new ProcessStartInfo(exe ?? Require())
		{
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			RedirectStandardInput = true,
			UseShellExecute = false,
			CreateNoWindow = true,
			StandardOutputEncoding = Encoding.UTF8,
			StandardErrorEncoding = Encoding.UTF8
		};
		foreach (string a in args)
		{
			psi.ArgumentList.Add(a);
		}
		using Process p = Process.Start(psi) ?? throw new ApiException("Не удалось запустить ffmpeg");
		Task<string> outTask = p.StandardOutput.ReadToEndAsync(ct);
		Task<string> errTask = p.StandardError.ReadToEndAsync(ct);
		using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
		cts.CancelAfter(timeout);
		try
		{
			await p.WaitForExitAsync(cts.Token);
		}
		catch (OperationCanceledException)
		{
			try
			{
				p.Kill(entireProcessTree: true);
			}
			catch
			{
			}
			if (ct.IsCancellationRequested)
			{
				throw;
			}
			throw new ApiException("ffmpeg не уложился во время");
		}
		int exitCode = p.ExitCode;
		return new RunResult(exitCode, await outTask, await errTask);
	}

	public static string LastError(string stderr)
	{
		List<string> lines = (from l in stderr.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
			where !l.StartsWith("frame=") && !l.StartsWith("size=") && !l.StartsWith("Press [q]")
			select l).ToList();
		if (lines.Count != 0)
		{
			return string.Join(" · ", lines.TakeLast(2));
		}
		return "ffmpeg завершился с ошибкой";
	}

	public Task<Caps> GetCaps(bool refresh = false)
	{
		if (refresh)
		{
			_caps = null;
			_capsTask = null;
		}
		if (_caps != null)
		{
			return Task.FromResult(_caps);
		}
		return _capsTask ?? (_capsTask = Task.Run(async () =>
		{
			try
			{
				return _caps = await Detect();
			}
			finally
			{
				_capsTask = null;
			}
		}));
	}

	private async Task<Caps> Detect()
	{
		string version = Regex.Match((await Run(new _003C_003Ez__ReadOnlyArray<string>(new string[2] { "-hide_banner", "-version" }), TimeSpan.FromSeconds(15L))).Out, "ffmpeg version (\\S+)").Groups[1].Value;
		string filters = (await Run(new _003C_003Ez__ReadOnlyArray<string>(new string[2] { "-hide_banner", "-filters" }), TimeSpan.FromSeconds(15L))).Out;
		bool hasDda = Regex.IsMatch(filters, "\\sddagrab\\s");
		bool hasGfx = Regex.IsMatch(filters, "\\sgfxcapture\\s");
		HashSet<string> gfxOpts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		if (hasGfx)
		{
			string help = (await Run(new _003C_003Ez__ReadOnlyArray<string>(new string[3] { "-hide_banner", "-h", "filter=gfxcapture" }), TimeSpan.FromSeconds(15L))).Out;
			foreach (Match m in Regex.Matches(help, "^\\s+(\\w+)\\s+<", RegexOptions.Multiline))
			{
				gfxOpts.Add(m.Groups[1].Value);
			}
		}
		List<string> list = new List<string>();
		string all = (await Run(new _003C_003Ez__ReadOnlyArray<string>(new string[2] { "-hide_banner", "-encoders" }), TimeSpan.FromSeconds(15L))).Out;
		List<string> candidates = new string[7] { "h264_nvenc", "hevc_nvenc", "av1_nvenc", "h264_amf", "hevc_amf", "h264_qsv", "hevc_qsv" }.Where((string text) => Regex.IsMatch(all, "\\s" + text + "\\s")).ToList();
		IEnumerable<Task<(string, bool)>> probes = candidates.Select(async (string text) =>
		{
			string pix = (text.EndsWith("_qsv") ? "nv12" : "yuv420p");
			return (e: text, ok: (await Run(new _003C_003Ez__ReadOnlyArray<string>(new string[16]
			{
				"-hide_banner", "-loglevel", "error", "-f", "lavfi", "-i", "color=c=black:s=640x360:r=30", "-frames:v", "3", "-pix_fmt",
				pix, "-c:v", text, "-f", "null", "-"
			}), TimeSpan.FromSeconds(20L))).Code == 0);
		});
		(string, bool)[] array = await Task.WhenAll(probes);
		for (int num = 0; num < array.Length; num++)
		{
			(string, bool) tuple = array[num];
			var (e, _) = tuple;
			if (tuple.Item2)
			{
				list.Add(e);
			}
		}
		if (Regex.IsMatch(all, "\\slibx264\\s"))
		{
			list.Add("libx264");
		}
		if (Regex.IsMatch(all, "\\slibx265\\s"))
		{
			list.Add("libx265");
		}
		Log.Info($"ffmpeg {version}: кодировщики {string.Join(", ", list)}; ddagrab={hasDda}, gfxcapture={hasGfx} [{string.Join(",", gfxOpts)}]");
		return new Caps(version, list, hasDda, hasGfx, gfxOpts);
	}
}
