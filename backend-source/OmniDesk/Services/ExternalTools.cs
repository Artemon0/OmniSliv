using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class ExternalTools(EventHub hub, AppPaths paths)
{
	public sealed record ToolDef(string Id, string Name, string Exe, string Purpose, long ApproxSize, bool Required, string Home);

	private sealed class Install
	{
		public long Received;

		public long Total;

		public string Stage = "resolve";

		public readonly CancellationTokenSource Cts = new CancellationTokenSource();
	}

	private sealed record Asset(string Url, string Name, long Size, string? Sha256, string Version);

	public static readonly ToolDef[] Defs = new ToolDef[4]
	{
		new ToolDef("yt-dlp", "yt-dlp", "yt-dlp.exe", "Скачивание видео и звука с YouTube, TikTok, VK и ещё 1800 сайтов", 24000000L, Required: true, "https://github.com/yt-dlp/yt-dlp"),
		new ToolDef("ffmpeg", "FFmpeg", "ffmpeg.exe", "Склейка видео со звуком, mp3/m4a, обложки и метаданные", 86000000L, Required: true, "https://github.com/BtbN/FFmpeg-Builds"),
		new ToolDef("deno", "Deno", "deno.exe", "JavaScript-движок для YouTube: без него yt-dlp видит не все форматы", 43000000L, Required: false, "https://github.com/denoland/deno"),
		new ToolDef("gallery-dl", "gallery-dl", "gallery-dl.exe", "Фото: слайдшоу TikTok, карусели Instagram, Pinterest, X, Reddit, VK", 23000000L, Required: false, "https://codeberg.org/mikf/gallery-dl")
	};

	private readonly ConcurrentDictionary<string, Install> _installs = new ConcurrentDictionary<string, Install>();

	private readonly ConcurrentDictionary<string, (DateTime Stamp, string? Version)> _versions = new ConcurrentDictionary<string, (DateTime, string)>();

	private static ToolDef Def(string id)
	{
		return Defs.FirstOrDefault((ToolDef d) => d.Id == id) ?? throw new ApiException("Неизвестная программа: " + id, 404);
	}

	public string Dir(string id)
	{
		return paths.Sub(Path.Combine("tools", id));
	}

	private static string ExeName(ToolDef d)
	{
		if (!OperatingSystem.IsWindows())
		{
			return Path.GetFileNameWithoutExtension(d.Exe);
		}
		return d.Exe;
	}

	private string LocalPath(ToolDef d)
	{
		return Path.Combine(paths.Data, "tools", d.Id, ExeName(d));
	}

	public string? Find(string id)
	{
		ToolDef d = Def(id);
		string local = LocalPath(d);
		if (File.Exists(local))
		{
			return local;
		}
		string[] array = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
		foreach (string dir in array)
		{
			try
			{
				string p = Path.Combine(dir.Trim().Trim('"'), ExeName(d));
				if (File.Exists(p))
				{
					return p;
				}
			}
			catch (ArgumentException)
			{
			}
		}
		return null;
	}

	public bool Has(string id)
	{
		return Find(id) != null;
	}

	public async Task<List<object>> Status()
	{
		return (await Task.WhenAll(((IEnumerable<ToolDef>)Defs).Select((Func<ToolDef, Task<object>>)(async (ToolDef d) =>
		{
			string path = Find(d.Id);
			_installs.TryGetValue(d.Id, out Install inst);
			bool local = path != null && string.Equals(path, LocalPath(d), StringComparison.OrdinalIgnoreCase);
			string id = d.Id;
			string name = d.Name;
			string purpose = d.Purpose;
			long approxSize = d.ApproxSize;
			bool required = d.Required;
			string home = d.Home;
			bool installed = path != null;
			string path2 = path;
			string source = ((path == null) ? null : (local ? "app" : "system"));
			string version = ((path != null) ? (await Version(d, path)) : null);
			return new
			{
				id = id,
				name = name,
				purpose = purpose,
				size = approxSize,
				required = required,
				home = home,
				installed = installed,
				path = path2,
				source = source,
				version = version,
				installing = (inst != null),
				stage = inst?.Stage,
				received = (inst?.Received ?? 0),
				total = (inst?.Total ?? 0)
			};
		})))).ToList();
	}

	private async Task<string?> Version(ToolDef d, string path)
	{
		DateTime stamp;
		try
		{
			stamp = File.GetLastWriteTimeUtc(path);
		}
		catch
		{
			return null;
		}
		if (_versions.TryGetValue(path, out (DateTime, string) c) && c.Item1 == stamp)
		{
			return c.Item2;
		}
		string v = null;
		try
		{
			string args = ((d.Id == "ffmpeg") ? "-hide_banner -version" : "--version");
			(int, string) tuple = await Task.Run(() => Shell.Run(path, args, 30000, Encoding.UTF8));
			int code = tuple.Item1;
			string output = tuple.Item2;
			string line = (from l in output.Split('\n')
				select l.Trim()).FirstOrDefault((string l) => l.Length > 0);
			if (code == 0 && line != null)
			{
				string id = d.Id;
				string text;
				if (id == "ffmpeg")
				{
					text = Regex.Match(line, "version\\s+(\\S+)").Groups[1].Value;
				}
				else
				{
					text = ((!(id == "deno")) ? line : Regex.Match(line, "deno\\s+(\\S+)").Groups[1].Value);
				}
				v = text;
				if (string.IsNullOrEmpty(v))
				{
					v = line;
				}
			}
		}
		catch (Exception ex)
		{
			Log.Error("Версия " + d.Exe, ex);
		}
		_versions[path] = (stamp, v);
		return v;
	}

	public async Task<List<object>> StartInstall(IEnumerable<string> ids)
	{
		foreach (string id in ids.Distinct())
		{
			ToolDef d = Def(id);
			Install inst = new Install();
			if (_installs.TryAdd(d.Id, inst))
			{
				Task.Run(() => DoInstall(d, inst));
			}
		}
		return await Status();
	}

	public async Task<List<object>> Cancel(string id)
	{
		if (_installs.TryGetValue(id, out Install i))
		{
			i.Cts.Cancel();
		}
		return await Status();
	}

	public bool Installing(string id)
	{
		return _installs.ContainsKey(id);
	}

	private void Report(ToolDef d, Install i, object? extra = null)
	{
		hub.Publish("tools.progress", new
		{
			id = d.Id,
			stage = i.Stage,
			received = i.Received,
			total = i.Total,
			extra = extra
		});
	}

	private async Task DoInstall(ToolDef d, Install inst)
	{
		CancellationToken ct = inst.Cts.Token;
		string dir = Dir(d.Id);
		string work = Path.Combine(dir, ".download");
		try
		{
			Report(d, inst);
			Asset asset = await Resolve(d, ct);
			inst.Total = asset.Size;
			inst.Stage = "download";
			Directory.CreateDirectory(work);
			string file = Path.Combine(work, asset.Name);
			string sha = await DownloadFile(d, inst, asset, file + ".part", ct);
			if (asset.Sha256 == null)
			{
				Log.Info(asset.Name + ": контрольная сумма не опубликована, SHA256 = " + sha);
			}
			else if (!string.Equals(sha, asset.Sha256, StringComparison.OrdinalIgnoreCase))
			{
				File.Delete(file + ".part");
				throw new IOException("Контрольная сумма " + asset.Name + " не совпала с опубликованной — файл повреждён или подменён");
			}
			File.Move(file + ".part", file, overwrite: true);
			inst.Stage = "install";
			Report(d, inst);
			if (asset.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
			{
				InstallZip(d, file, dir);
			}
			else if (asset.Name.EndsWith(".tar.xz", StringComparison.OrdinalIgnoreCase))
			{
				InstallTarXz(d, file, dir);
			}
			else
			{
				ReplaceFile(file, Path.Combine(dir, ExeName(d)));
			}
			if (!OperatingSystem.IsWindows())
			{
				foreach (string f in Directory.GetFiles(dir).Where((string path) =>
				{
					switch (Path.GetFileName(path))
					{
					case "yt-dlp":
					case "ffmpeg":
					case "ffprobe":
					case "deno":
					case "gallery-dl":
						return true;
					default:
						return false;
					}
				}))
				{
					File.SetUnixFileMode(f, UnixFileMode.OtherExecute | UnixFileMode.OtherRead | UnixFileMode.GroupExecute | UnixFileMode.GroupRead | UnixFileMode.UserExecute | UnixFileMode.UserWrite | UnixFileMode.UserRead);
				}
			}
			JsonObject info = new JsonObject
			{
				["version"] = asset.Version,
				["url"] = asset.Url,
				["sha256"] = sha,
				["installedAt"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
			};
			File.WriteAllText(Path.Combine(dir, "source.json"), info.ToJsonString(Json.Pretty));
			inst.Stage = "done";
			hub.Publish("tools.progress", new
			{
				id = d.Id,
				stage = "done",
				received = inst.Total,
				total = inst.Total,
				done = true,
				version = asset.Version
			});
			Log.Info($"Установлен {d.Name} {asset.Version} из {asset.Url}");
		}
		catch (OperationCanceledException)
		{
			hub.Publish("tools.progress", new
			{
				id = d.Id,
				stage = "canceled",
				canceled = true
			});
		}
		catch (Exception ex2)
		{
			Log.Error("Установка " + d.Name, ex2);
			string msg = ((ex2 is HttpRequestException) ? ("Нет связи с сервером: " + ex2.Message) : ex2.Message);
			hub.Publish("tools.progress", new
			{
				id = d.Id,
				stage = "error",
				error = msg
			});
		}
		finally
		{
			_installs.TryRemove(d.Id, out Install _);
			try
			{
				if (Directory.Exists(work))
				{
					Directory.Delete(work, recursive: true);
				}
			}
			catch
			{
			}
		}
	}

	private static void ReplaceFile(string src, string dest)
	{
		try
		{
			File.Move(src, dest, overwrite: true);
		}
		catch (IOException) when (File.Exists(dest))
		{
			string old = dest + ".old";
			try
			{
				File.Delete(old);
			}
			catch
			{
			}
			File.Move(dest, old);
			File.Move(src, dest);
		}
	}

	private void InstallZip(ToolDef d, string zipPath, string dir)
	{
		using ZipArchive zip = ZipFile.OpenRead(zipPath);
		string exe = ExeName(d);
		List<ZipArchiveEntry> entries = ((d.Id == "ffmpeg") ? zip.Entries.Where((ZipArchiveEntry zipArchiveEntry) => zipArchiveEntry.FullName.Replace('\\', '/').Contains("/bin/") && zipArchiveEntry.Name.Length > 0).ToList() : zip.Entries.Where((ZipArchiveEntry zipArchiveEntry) => zipArchiveEntry.Name.Equals(exe, StringComparison.OrdinalIgnoreCase)).ToList());
		if (!entries.Any((ZipArchiveEntry zipArchiveEntry) => zipArchiveEntry.Name.Equals(exe, StringComparison.OrdinalIgnoreCase)))
		{
			throw new IOException("В архиве нет " + exe);
		}
		foreach (ZipArchiveEntry e in entries)
		{
			string tmp = Path.Combine(dir, e.Name + ".new");
			e.ExtractToFile(tmp, overwrite: true);
			ReplaceFile(tmp, Path.Combine(dir, e.Name));
		}
	}

	private static void InstallTarXz(ToolDef d, string archive, string dir)
	{
		string tmp = Path.Combine(dir, ".unpack");
		if (Directory.Exists(tmp))
		{
			Directory.Delete(tmp, recursive: true);
		}
		Directory.CreateDirectory(tmp);
		try
		{
			if (Os.Run("tar", new _003C_003Ez__ReadOnlyArray<string>(new string[4] { "-xJf", archive, "-C", tmp }), 300000).Exit != 0)
			{
				throw new IOException("Не удалось распаковать архив (нужен tar с поддержкой xz)");
			}
			List<string> bins = (from path in Directory.GetFiles(tmp, "*", SearchOption.AllDirectories)
				where Path.GetFileName(Path.GetDirectoryName(path)) == "bin"
				select path).ToList();
			if (!bins.Any((string path) => Path.GetFileName(path) == ExeName(d)))
			{
				throw new IOException("В архиве нет " + ExeName(d));
			}
			foreach (string f in bins)
			{
				ReplaceFile(f, Path.Combine(dir, Path.GetFileName(f)));
			}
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

	private async Task<string> DownloadFile(ToolDef d, Install inst, Asset asset, string part, CancellationToken ct)
	{
		using HttpResponseMessage res = await Http.Streaming.GetAsync(asset.Url, HttpCompletionOption.ResponseHeadersRead, ct);
		res.EnsureSuccessStatusCode();
		long? contentLength = res.Content.Headers.ContentLength;
		if (contentLength.HasValue)
		{
			long len = contentLength.GetValueOrDefault();
			if (len > 0)
			{
				inst.Total = len;
			}
		}
		using IncrementalHash sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
		await using (Stream src = await res.Content.ReadAsStreamAsync(ct))
		{
			await using FileStream fs = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 1048576, useAsync: true);
			byte[] buf = new byte[262144];
			long last = 0L;
			while (true)
			{
				int num;
				int n = (num = await src.ReadAsync(buf, ct));
				if (num <= 0)
				{
					break;
				}
				await fs.WriteAsync(buf.AsMemory(0, n), ct);
				sha.AppendData(buf, 0, n);
				inst.Received += n;
				long now = Environment.TickCount64;
				if (now - last > 300)
				{
					last = now;
					Report(d, inst);
				}
			}
		}
		if (inst.Total > 0 && inst.Received != inst.Total)
		{
			throw new IOException(asset.Name + " скачался не полностью");
		}
		return Convert.ToHexString(sha.GetHashAndReset()).ToLowerInvariant();
	}

	private async Task<Asset> Resolve(ToolDef d, CancellationToken ct)
	{
		switch (d.Id)
		{
		case "yt-dlp":
		{
			JsonNode rel4 = await Http.GetJson("https://api.github.com/repos/yt-dlp/yt-dlp/releases/latest", ct, GitHubHeaders);
			string want2 = (OperatingSystem.IsWindows() ? "yt-dlp.exe" : "yt-dlp_linux");
			return await FromRelease(rel4, (string n) => n == want2, "SHA2-256SUMS", ct);
		}
		case "ffmpeg":
		{
			JsonNode rel2 = await Http.GetJson("https://api.github.com/repos/BtbN/FFmpeg-Builds/releases/latest", ct, GitHubHeaders);
			Regex rx = (OperatingSystem.IsWindows() ? new Regex("^ffmpeg-n(\\d+)\\.(\\d+).*-win64-gpl-shared-[\\d.]+\\.zip$") : new Regex("^ffmpeg-n(\\d+)\\.(\\d+).*-linux64-gpl-[\\d.]+\\.tar\\.xz$"));
			string best = (from a in (rel2["assets"] as JsonArray) ?? new JsonArray()
				select a.Str("name") ?? "" into n
				select (n: n, m: rx.Match(n)) into x
				where x.m.Success
				orderby int.Parse(x.m.Groups[1].Value) descending, int.Parse(x.m.Groups[2].Value) descending
				select x.n).FirstOrDefault();
			string fallback = (OperatingSystem.IsWindows() ? "-win64-gpl-shared.zip" : "-linux64-gpl.tar.xz");
			return await FromRelease(rel2, (string n) => (best == null) ? n.EndsWith(fallback) : (n == best), "checksums.sha256", ct);
		}
		case "deno":
		{
			JsonNode rel3 = await Http.GetJson("https://api.github.com/repos/denoland/deno/releases/latest", ct, GitHubHeaders);
			string zipName = (OperatingSystem.IsWindows() ? "deno-x86_64-pc-windows-msvc.zip" : "deno-x86_64-unknown-linux-gnu.zip");
			return await FromRelease(rel3, (string n) => n == zipName, zipName + ".sha256sum", ct);
		}
		case "gallery-dl":
		{
			JsonNode rel = (((await Http.GetJson("https://codeberg.org/api/v1/repos/mikf/gallery-dl/releases?limit=5", ct)) as JsonArray) ?? new JsonArray()).FirstOrDefault((JsonNode r) => !r.Bool("draft") && !r.Bool("prerelease")) ?? throw new ApiException("Не найден релиз gallery-dl", 502);
			string want = (OperatingSystem.IsWindows() ? "gallery-dl.exe" : "gallery-dl.bin");
			return await FromRelease(rel, (string n) => n == want, "SHA256SUMS", ct);
		}
		default:
			throw new ApiException("Нет источника для " + d.Name);
		}
	}

	private static void GitHubHeaders(HttpRequestMessage req)
	{
		req.Headers.Accept.ParseAdd("application/vnd.github+json");
	}

	private static async Task<Asset> FromRelease(JsonNode rel, Func<string, bool> pick, string sumsName, CancellationToken ct)
	{
		JsonArray assets = (rel["assets"] as JsonArray) ?? new JsonArray();
		JsonNode a = assets.FirstOrDefault((JsonNode x) => pick(x.Str("name") ?? "")) ?? throw new ApiException(OperatingSystem.IsWindows() ? "В релизе нет файла для Windows" : "В релизе нет файла для Linux", 502);
		string name = a.Str("name");
		string url = a.Str("browser_download_url");
		string version = rel.Str("tag_name") ?? "";
		string sha = null;
		string dg = a.Str("digest");
		if (dg != null && dg.StartsWith("sha256:"))
		{
			string text = dg;
			int length = "sha256:".Length;
			sha = text.Substring(length, text.Length - length).ToLowerInvariant();
		}
		if (sha == null)
		{
			string sumsUrl = assets.FirstOrDefault((JsonNode x) => x.Str("name") == sumsName)?.Str("browser_download_url");
			if (sumsUrl != null)
			{
				string[] array = (await Http.Client.GetStringAsync(sumsUrl, ct)).Split('\n');
				foreach (string line in array)
				{
					Match m = Regex.Match(line.Trim(), "^([0-9a-fA-F]{64})\\s+\\*?(.+)$");
					if (m.Success && (m.Groups[2].Value.Trim() == name || sumsName.StartsWith(name)))
					{
						sha = m.Groups[1].Value.ToLowerInvariant();
						break;
					}
				}
			}
		}
		return new Asset(url, name, a.Long("size").GetValueOrDefault(), sha, version);
	}

	public async Task<object> UpdateYtDlp()
	{
		string path = Find("yt-dlp") ?? throw new ApiException("yt-dlp не установлен", 409);
		var (code, output) = await Task.Run(() => Shell.Run(path, "-U", 180000, Encoding.UTF8));
		_versions.TryRemove(path, out (DateTime, string) _);
		string version = await Version(Def("yt-dlp"), path);
		string src = Path.Combine(paths.Data, "tools", "yt-dlp", "source.json");
		if (code == 0 && File.Exists(src) && version != null)
		{
			try
			{
				JsonObject j = (JsonNode.Parse(File.ReadAllText(src)) as JsonObject) ?? new JsonObject();
				j["version"] = version;
				j["updatedAt"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
				File.WriteAllText(src, j.ToJsonString(Json.Pretty));
			}
			catch
			{
			}
		}
		List<string> lines = (from l in output.Split('\n')
			select l.Trim() into l
			where l.Length > 0
			select l).ToList();
		return new
		{
			ok = (code == 0),
			version = version,
			output = string.Join("\n", lines.TakeLast(6))
		};
	}
}
