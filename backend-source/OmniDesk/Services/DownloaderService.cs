using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class DownloaderService : IHostedService
{
	public sealed class Job
	{
		[JsonIgnore]
		public Process? Proc;

		[JsonIgnore]
		public string? StopAs;

		[JsonIgnore]
		public long LastPublish;

		[JsonIgnore]
		public readonly HashSet<string> Temp = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

		[JsonIgnore]
		public string? LastFile;

		public string Id { get; set; } = DocStore.NewId();

		public string Url { get; set; } = "";

		public string Kind { get; set; } = "video";

		public string? Quality { get; set; }

		public string? AudioFormat { get; set; }

		public bool WithAudio { get; set; }

		public string? Title { get; set; }

		public string? Thumbnail { get; set; }

		public string? Site { get; set; }

		public double? Duration { get; set; }

		public string? Subdir { get; set; }

		public int? Index { get; set; }

		public int? Count { get; set; }

		public string Status { get; set; } = "queued";

		public double Progress { get; set; }

		public long Downloaded { get; set; }

		public long? Total { get; set; }

		public double? Speed { get; set; }

		public double? Eta { get; set; }

		public int Part { get; set; }

		public string? Stage { get; set; }

		public string? Format { get; set; }

		public string? Dir { get; set; }

		public List<string> Files { get; set; } = new List<string>();

		public string? Error { get; set; }

		public bool Cleared { get; set; }

		public long CreatedAt { get; set; } = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

		public long? StartedAt { get; set; }

		public long? FinishedAt { get; set; }

		[JsonIgnore]
		public bool Active
		{
			get
			{
				string status = Status;
				if (status == "queued" || status == "running")
				{
					return true;
				}
				return false;
			}
		}
	}

	public sealed record Config(string Dir, string Template, int Parallel, string CookiesBrowser, string CookiesFile, bool AutoClipboard, bool EmbedThumb, bool EmbedMeta, bool Subs, string SubLangs, bool Compat, string Container, string RateLimit);

	private const string Col = "downloads";

	private const int MaxHistory = 1000;

	private static readonly string[] ImageExts = new string[9] { "jpg", "jpeg", "png", "webp", "gif", "heic", "heif", "avif", "bmp" };

	private static readonly string[] AudioExts = new string[7] { "mp3", "m4a", "aac", "opus", "ogg", "wav", "flac" };

	private static readonly string[] VideoExts = new string[5] { "mp4", "webm", "mov", "mkv", "m4v" };

	private static readonly string[] PhotoHosts = new string[18]
	{
		"tiktok.com", "instagram.com", "pinterest.", "pin.it", "twitter.com", "x.com", "reddit.com", "redd.it", "vk.com", "vk.ru",
		"imgur.com", "flickr.com", "tumblr.com", "bsky.app", "threads.net", "deviantart.com", "artstation.com", "facebook.com"
	};

	private static readonly Regex Ansi = new Regex("\\x1B\\[[0-9;?]*[ -/]*[@-~]", RegexOptions.Compiled);

	private readonly ExternalTools _tools;

	private readonly EventHub _hub;

	private readonly DocStore _store;

	private readonly SettingsService _settings;

	private readonly ConcurrentDictionary<string, Job> _jobs = new ConcurrentDictionary<string, Job>();

	private readonly object _gate = new object();

	private bool _loaded;

	public const string DefaultTemplate = "%(title).150B [%(id)s].%(ext)s";

	public bool Busy => _jobs.Values.Any((Job j) => j.Active);

	public static string DefaultDir => Path.Combine(Native.Downloads(), "OmniDesk");

	public DownloaderService(ExternalTools tools, EventHub hub, DocStore store, SettingsService settings)
	{
		_tools = tools;
		_hub = hub;
		_store = store;
		_settings = settings;
	}

	public Config Cfg()
	{
		JsonObject o = (_settings.At("downloader") as JsonObject) ?? new JsonObject();
		int par = (int)(o.Long("parallel") ?? 2);
		return new Config(Shell.Expand(S("dir", DefaultDir)), S("template", "%(title).150B [%(id)s].%(ext)s"), Math.Clamp(par, 1, 6), o.Str("cookiesBrowser") ?? "", o.Str("cookiesFile") ?? "", o.Bool("autoClipboard", def: true), o.Bool("embedThumb", def: true), o.Bool("embedMeta", def: true), o.Bool("subs"), S("subLangs", "ru.*,en.*"), o.Bool("compat"), S("container", "mp4"), o.Str("rateLimit") ?? "");
		string S(string k, string def)
		{
			string v = o.Str(k);
			if (v == null || v.Length <= 0)
			{
				return def;
			}
			return v;
		}
	}

	public object ConfigView()
	{
		return new
		{
			config = Cfg(),
			defaults = new
			{
				dir = DefaultDir,
				template = "%(title).150B [%(id)s].%(ext)s"
			}
		};
	}

	private ProcessStartInfo Psi(string exe, IEnumerable<string> args, string? cwd = null)
	{
		ProcessStartInfo psi = new ProcessStartInfo(exe)
		{
			UseShellExecute = false,
			CreateNoWindow = true,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			RedirectStandardInput = true,
			StandardOutputEncoding = Encoding.UTF8,
			StandardErrorEncoding = Encoding.UTF8
		};
		if (cwd != null)
		{
			psi.WorkingDirectory = cwd;
		}
		foreach (string a in args)
		{
			psi.ArgumentList.Add(a);
		}
		psi.Environment["PYTHONIOENCODING"] = "utf-8";
		psi.Environment["PYTHONUTF8"] = "1";
		return psi;
	}

	private List<string> YtBase(Config c)
	{
		List<string> a = new List<string> { "--encoding", "utf-8", "--no-warnings" };
		string ff = _tools.Find("ffmpeg");
		if (ff != null)
		{
			a.AddRange(new _003C_003Ez__ReadOnlyArray<string>(new string[2]
			{
				"--ffmpeg-location",
				Path.GetDirectoryName(ff)
			}));
		}
		string deno = _tools.Find("deno");
		if (deno != null)
		{
			a.AddRange(new _003C_003Ez__ReadOnlyArray<string>(new string[2]
			{
				"--js-runtimes",
				"deno:" + deno
			}));
		}
		a.AddRange(Cookies(c));
		return a;
	}

	private static List<string> Cookies(Config c)
	{
		if (!string.IsNullOrWhiteSpace(c.CookiesFile) && File.Exists(Shell.Expand(c.CookiesFile)))
		{
			int num = 2;
			List<string> list = new List<string>(num);
			CollectionsMarshal.SetCount(list, num);
			Span<string> span = CollectionsMarshal.AsSpan(list);
			int num2 = 0;
			span[num2] = "--cookies";
			num2++;
			span[num2] = Shell.Expand(c.CookiesFile);
			return list;
		}
		if (!string.IsNullOrWhiteSpace(c.CookiesBrowser))
		{
			int num2 = 2;
			List<string> list2 = new List<string>(num2);
			CollectionsMarshal.SetCount(list2, num2);
			Span<string> span2 = CollectionsMarshal.AsSpan(list2);
			int num = 0;
			span2[num] = "--cookies-from-browser";
			num++;
			span2[num] = c.CookiesBrowser;
			return list2;
		}
		return new List<string>();
	}

	private static List<string> GalleryCookies(Config c)
	{
		if (!string.IsNullOrWhiteSpace(c.CookiesFile) && File.Exists(Shell.Expand(c.CookiesFile)))
		{
			int num = 2;
			List<string> list = new List<string>(num);
			CollectionsMarshal.SetCount(list, num);
			Span<string> span = CollectionsMarshal.AsSpan(list);
			int num2 = 0;
			span[num2] = "-C";
			num2++;
			span[num2] = Shell.Expand(c.CookiesFile);
			return list;
		}
		if (!string.IsNullOrWhiteSpace(c.CookiesBrowser))
		{
			int num2 = 2;
			List<string> list2 = new List<string>(num2);
			CollectionsMarshal.SetCount(list2, num2);
			Span<string> span2 = CollectionsMarshal.AsSpan(list2);
			int num = 0;
			span2[num] = "--cookies-from-browser";
			num++;
			span2[num] = c.CookiesBrowser;
			return list2;
		}
		return new List<string>();
	}

	private static async Task<(int Code, string Out, string Err)> RunCapture(ProcessStartInfo psi, int timeoutMs, CancellationToken ct)
	{
		using Process p = Process.Start(psi) ?? throw new ApiException("Не удалось запустить " + psi.FileName);
		p.StandardInput.Close();
		Task<string> stdout = p.StandardOutput.ReadToEndAsync(ct);
		Task<string> stderr = p.StandardError.ReadToEndAsync(ct);
		using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
		cts.CancelAfter(timeoutMs);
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
			throw new ApiException("Сайт слишком долго не отвечает — попробуйте ещё раз", 504);
		}
		int exitCode = p.ExitCode;
		return (Code: exitCode, Out: await stdout, Err: await stderr);
	}

	private static string? LastError(string err)
	{
		List<string> lines = (from l in Ansi.Replace(err, "").Split('\n')
			select l.Trim() into l
			where l.Length > 0
			select l).ToList();
		string e = lines.LastOrDefault((string l) => l.StartsWith("ERROR:")) ?? lines.LastOrDefault((string l) => l.Contains("[error]") || l.Contains("Error"));
		if (e == null)
		{
			return null;
		}
		e = Regex.Replace(e, "^ERROR:\\s*(\\[[^\\]]+\\]\\s*)?([\\w-]+:\\s*)?", "");
		return Friendly(e);
	}

	private static string Friendly(string e)
	{
		string l = e.ToLowerInvariant();
		if (l.Contains("sign in to confirm your age") || l.Contains("age-restricted") || l.Contains("inappropriate for some users"))
		{
			return "Видео с ограничением по возрасту — включите cookies из браузера в настройках загрузчика. " + e;
		}
		if (l.Contains("login required") || l.Contains("log in") || (l.Contains("cookies") && l.Contains("authentication")))
		{
			return "Сайт требует вход — включите cookies из браузера, где вы вошли. " + e;
		}
		if ((l.Contains("could not copy") && l.Contains("cookie")) || l.Contains("failed to decrypt with dpapi"))
		{
			return "Не удалось прочитать cookies браузера: закройте его полностью или выберите Firefox / файл cookies.txt. " + e;
		}
		if (l.Contains("unsupported url"))
		{
			return "Этот адрес не поддерживается. " + e;
		}
		if (l.Contains("private video") || l.Contains("private"))
		{
			return "Видео приватное или удалено. " + e;
		}
		if (l.Contains("sign in to confirm you") && l.Contains("bot"))
		{
			return "YouTube просит подтвердить, что вы не бот — включите cookies из браузера. " + e;
		}
		return e;
	}

	public async Task<JsonObject> Probe(string rawUrl, bool playlist, CancellationToken ct)
	{
		string url = NormalizeUrl(rawUrl);
		string yt = _tools.Find("yt-dlp") ?? throw new ApiException("Нужно установить yt-dlp", 409);
		Config c = Cfg();
		string gallery = _tools.Find("gallery-dl");
		string host = new Uri(url).Host.ToLowerInvariant();
		bool photoSite = PhotoHosts.Any((string h) => host.Contains(h));
		List<string> args = new List<string> { "-J", "--flat-playlist" };
		if (!playlist)
		{
			args.Add("--no-playlist");
		}
		args.AddRange(YtBase(c));
		args.Add(url);
		Task<(int, string, string)> ytTask = RunCapture(Psi(yt, args), 150000, ct);
		Task<List<JsonObject>?> galTask = (((gallery != null) & photoSite) ? GalleryProbe(gallery, url, c, ct) : null);
		JsonObject info = null;
		string ytError = null;
		try
		{
			var (code, outp, err) = await ytTask;
			if (code == 0 || outp.TrimStart().StartsWith('{'))
			{
				try
				{
					info = JsonNode.Parse(outp.Trim().Split('\n').Last()) as JsonObject;
				}
				catch (JsonException)
				{
				}
			}
			if (info == null)
			{
				ytError = LastError(err) ?? $"yt-dlp завершился с кодом {code}";
			}
		}
		catch (ApiException ex2)
		{
			ytError = ex2.Message;
		}
		if (info == null && galTask == null && gallery != null)
		{
			galTask = GalleryProbe(gallery, url, c, ct);
		}
		List<JsonObject> gal = null;
		if (galTask != null)
		{
			try
			{
				gal = await galTask;
			}
			catch (Exception ex3) when (!(ex3 is OperationCanceledException))
			{
				Log.Info("gallery-dl: " + ex3.Message);
			}
		}
		List<JsonObject> images = gal?.Where((JsonObject g) => ImageExts.Contains((g.Str("extension") ?? "").ToLowerInvariant())).ToList() ?? new List<JsonObject>();
		List<JsonObject> list = gal;
		int galVideos = ((list != null) ? Enumerable.Count(list, (JsonObject g) => VideoExts.Contains((g.Str("extension") ?? "").ToLowerInvariant()) && !(g.Str("url") ?? "").StartsWith("ytdl:")) : 0);
		if (info == null && images.Count == 0 && galVideos == 0)
		{
			string hint = (((gallery == null) & photoSite) ? " Если это пост с фото — установите gallery-dl в настройках загрузчика." : "");
			throw new ApiException((ytError ?? "Ничего не найдено по ссылке") + hint, 422);
		}
		JsonObject r = new JsonObject
		{
			["url"] = url,
			["host"] = host
		};
		if (info != null)
		{
			FillInfo(r, info, url, playlist);
		}
		else
		{
			JsonObject first = gal.First();
			r["title"] = first.Str("title") ?? first.Str("description") ?? first.Str("content") ?? first.Str("filename") ?? url;
			r["uploader"] = first.Str("author") ?? first.Str("username") ?? first.Str("uploader");
			r["site"] = first.Str("category");
			r["thumbnail"] = images.FirstOrDefault()?.Str("url");
			r["id"] = first.Str("post_id") ?? first.Str("id");
			r["error"] = ytError;
		}
		r["images"] = new JsonArray(((IEnumerable<JsonObject>)images).Select((Func<JsonObject, JsonNode>)((JsonObject g) => new JsonObject
		{
			["url"] = g.Str("url"),
			["ext"] = g.Str("extension"),
			["width"] = g.Long("width"),
			["height"] = g.Long("height")
		})).ToArray());
		r["galleryVideos"] = galVideos;
		List<JsonObject> list2 = gal;
		r["galleryAudio"] = ((list2 != null) ? Enumerable.Count(list2, (JsonObject g) => AudioExts.Contains((g.Str("extension") ?? "").ToLowerInvariant())) : 0);
		bool hasVideo = r["hasVideo"]?.GetValue<bool>() ?? false;
		bool hasAudio = r["hasAudio"]?.GetValue<bool>() ?? false;
		r["slideshow"] = ((host.Contains("tiktok") && info != null && !hasVideo) & hasAudio) && !(r["isPlaylist"]?.GetValue<bool>() ?? false);
		r["needGallery"] = ((gallery == null) & photoSite) && images.Count == 0 && (r["slideshow"].GetValue<bool>() || info == null || !hasVideo);
		if (images.Count > 0 && r["thumbnail"] == null)
		{
			r["thumbnail"] = images[0].Str("url");
		}
		return r;
	}

	private async Task<List<JsonObject>?> GalleryProbe(string exe, string url, Config c, CancellationToken ct)
	{
		List<string> args = new List<string> { "--config-ignore", "-j" };
		args.AddRange(GalleryCookies(c));
		args.Add(url);
		var (code, outp, err) = await RunCapture(Psi(exe, args), 90000, ct);
		JsonArray arr;
		try
		{
			arr = JsonNode.Parse(outp) as JsonArray;
		}
		catch (JsonException)
		{
			throw new Exception(LastError(err) ?? $"gallery-dl: код {code}");
		}
		if (arr == null)
		{
			return null;
		}
		List<JsonObject> list = new List<JsonObject>();
		foreach (JsonNode msg in arr)
		{
			if (msg is JsonArray { Count: >=2 } m)
			{
				int type = m[0]?.GetValue<int>() ?? 0;
				if (type == -1 && m[1] is JsonObject eo)
				{
					throw new Exception(Friendly(eo.Str("message") ?? eo.Str("error") ?? "gallery-dl: ошибка"));
				}
				if (type == 3 && m.Count >= 3 && m[2] is JsonObject kw)
				{
					JsonObject o = (JsonObject)kw.DeepClone();
					o["url"] = m[1]?.GetValue<string>();
					list.Add(o);
				}
			}
		}
		return list;
	}

	private static void FillInfo(JsonObject r, JsonObject info, string url, bool playlist)
	{
		string text = info.Str("_type");
		bool flag = ((text == "playlist" || text == "multi_video") ? true : false);
		bool isPlaylist = flag;
		r["id"] = info.Str("id");
		r["title"] = info.Str("title") ?? info.Str("fulltitle") ?? url;
		r["uploader"] = info.Str("uploader") ?? info.Str("channel") ?? info.Str("creator");
		r["site"] = info.Str("extractor_key") ?? info.Str("ie_key") ?? info.Str("extractor");
		r["webpageUrl"] = info.Str("webpage_url") ?? url;
		r["thumbnail"] = Thumb(info);
		if (info["duration"] is JsonValue dv && dv.TryGetValue<double>(out var dur))
		{
			r["duration"] = dur;
		}
		r["isPlaylist"] = isPlaylist;
		r["playlistOption"] = !playlist && !isPlaylist && Regex.IsMatch(url, "[?&]list=");
		if (isPlaylist)
		{
			JsonArray entries = new JsonArray();
			int i = 0;
			foreach (JsonNode e in (info["entries"] as JsonArray) ?? new JsonArray())
			{
				i++;
				if (!(e is JsonObject eo))
				{
					continue;
				}
				string eu = eo.Str("url") ?? eo.Str("webpage_url");
				if (eu != null)
				{
					if (!eu.Contains("://") && (eo.Str("ie_key") ?? "").StartsWith("Youtube"))
					{
						eu = "https://www.youtube.com/watch?v=" + eu;
					}
					double? ed = ((eo["duration"] is JsonValue edv && edv.TryGetValue<double>(out var x)) ? new double?(x) : ((double?)null));
					entries.Add(new JsonObject
					{
						["index"] = i,
						["id"] = eo.Str("id"),
						["title"] = eo.Str("title") ?? eo.Str("id") ?? eu,
						["url"] = eu,
						["duration"] = ed,
						["thumbnail"] = Thumb(eo),
						["uploader"] = eo.Str("uploader") ?? eo.Str("channel")
					});
				}
			}
			r["entries"] = entries;
			r["count"] = entries.Count;
			r["hasVideo"] = entries.Count > 0;
			r["hasAudio"] = entries.Count > 0;
			r["playlistTitle"] = info.Str("title");
			if (r["thumbnail"] == null && entries.FirstOrDefault() is JsonObject fe)
			{
				r["thumbnail"] = fe.Str("thumbnail");
			}
			return;
		}
		List<JsonObject> formats = ((info["formats"] as JsonArray) ?? new JsonArray()).OfType<JsonObject>().ToList();
		List<JsonObject> audio = formats.Where((JsonObject f) =>
		{
			if (f.Str("vcodec") == "none")
			{
				string text2 = f.Str("acodec");
				if (text2 != null)
				{
					return text2 != "none";
				}
			}
			return false;
		}).ToList();
		JsonObject bestAudio = audio.OrderByDescending((JsonObject f) => f.Long("abr").GetValueOrDefault()).FirstOrDefault();
		List<JsonObject> videos = formats.Where((JsonObject f) => f.Str("vcodec") != "none" && f.Long("height").GetValueOrDefault() > 0 && f.Str("ext") != "mhtml" && !IsWatermark(f)).ToList();
		JsonArray q = new JsonArray();
		foreach (IGrouping<long, JsonObject> g in from f in videos
			group f by f.Long("height").Value into grouping
			orderby grouping.Key descending
			select grouping)
		{
			JsonObject best = (from f in g
				orderby f.Long("fps").GetValueOrDefault() descending, f.Long("tbr").GetValueOrDefault() descending
				select f).First();
			long fps = best.Long("fps").GetValueOrDefault();
			long? size = Size(best);
			if (size.HasValue && best.Str("acodec") == "none" && bestAudio != null)
			{
				size += Size(bestAudio).GetValueOrDefault();
			}
			q.Add(new JsonObject
			{
				["height"] = g.Key,
				["fps"] = fps,
				["size"] = size,
				["label"] = QualityLabel(g.Key, fps)
			});
		}
		r["qualities"] = q;
		r["hasVideo"] = videos.Count > 0 || (formats.Count == 0 && !(info.Str("vcodec") == "none") && info.Long("height") > 0);
		r["hasAudio"] = audio.Count > 0 || videos.Any((JsonObject f) =>
		{
			string text2 = f.Str("acodec");
			return text2 != null && text2 != "none";
		}) || formats.Count == 0;
		r["audioSize"] = ((bestAudio != null) ? Size(bestAudio) : ((long?)null));
		r["watermarkFree"] = formats.Any(IsWatermark);
		static bool IsWatermark(JsonObject f)
		{
			return (f.Str("format_note") ?? "").Contains("watermark", StringComparison.OrdinalIgnoreCase);
		}
		static long? Size(JsonObject f)
		{
			return f.Long("filesize") ?? f.Long("filesize_approx");
		}
	}

	private static string QualityLabel(long h, long fps)
	{
		string name;
		if (h >= 2160)
		{
			name = "4K";
		}
		else if (h >= 1440)
		{
			name = "2K";
		}
		else
		{
			name = ((h >= 720) ? "HD" : null);
		}
		return $"{h}p{((fps > 30) ? fps.ToString(CultureInfo.InvariantCulture) : "")}{((name != null) ? (" " + name) : "")}";
	}

	private static string? Thumb(JsonObject o)
	{
		string t = o.Str("thumbnail");
		if (t != null && t.Length > 0)
		{
			return t;
		}
		List<JsonObject> arr = ((o["thumbnails"] as JsonArray) ?? new JsonArray()).OfType<JsonObject>().ToList();
		return (from x in arr
			where x.Str("url") != null
			orderby x.Long("preference").GetValueOrDefault(), x.Long("width").GetValueOrDefault()
			select x).LastOrDefault()?.Str("url");
	}

	private static string NormalizeUrl(string raw)
	{
		string url = (raw ?? "").Trim().Trim(new char[4] { '"', '\'', '<', '>' });
		if (url.Length == 0)
		{
			throw new ApiException("Вставьте ссылку");
		}
		if (!Regex.IsMatch(url, "^[a-z][a-z0-9+.-]*://", RegexOptions.IgnoreCase))
		{
			url = "https://" + url;
		}
		if (!Uri.TryCreate(url, UriKind.Absolute, out Uri u) || (u.Scheme != "http" && u.Scheme != "https"))
		{
			throw new ApiException("Это не похоже на ссылку");
		}
		if (u.Host.EndsWith("youtube.com") && Regex.IsMatch(u.AbsolutePath, "^/(@[^/]+|channel/[^/]+|c/[^/]+|user/[^/]+)/?$"))
		{
			url = url.Split('?')[0].TrimEnd('/') + "/videos";
		}
		return url;
	}

	private void EnsureLoaded()
	{
		if (_loaded)
		{
			return;
		}
		lock (_gate)
		{
			if (_loaded)
			{
				return;
			}
			foreach (Job j in _store.ListAs<Job>("downloads"))
			{
				string status = j.Status;
				if ((status == "running" || status == "queued") ? true : false)
				{
					j.Status = "paused";
					j.Speed = null;
					j.Eta = null;
					j.Stage = null;
				}
				_jobs[j.Id] = j;
			}
			_loaded = true;
		}
	}

	public List<Job> List()
	{
		EnsureLoaded();
		return (from j in _jobs.Values
			orderby j.CreatedAt descending, j.Index.GetValueOrDefault() descending
			select j).ToList();
	}

	public List<Job> Add(DlRequest req)
	{
		EnsureLoaded();
		bool flag = !_tools.Has("yt-dlp");
		bool flag2 = flag;
		string kind;
		bool flag3;
		if (flag2)
		{
			kind = req.Kind;
			flag3 = ((kind == "photos" || kind == "all") ? true : false);
			flag2 = !flag3;
		}
		if (flag2)
		{
			throw new ApiException("Нужно установить yt-dlp", 409);
		}
		kind = req.Kind;
		flag3 = ((kind == "photos" || kind == "all") ? true : false);
		if (flag3 && !_tools.Has("gallery-dl"))
		{
			throw new ApiException("Для фото нужно установить gallery-dl", 409);
		}
		switch (req.Kind)
		{
		case "video":
		case "audio":
		case "thumb":
		case "photos":
		case "all":
			flag3 = true;
			break;
		default:
			flag3 = false;
			break;
		}
		if (!flag3)
		{
			throw new ApiException("Неизвестный тип загрузки");
		}
		string url = NormalizeUrl(req.Url);
		List<Job> added = new List<Job>();
		List<DlEntry> entries = req.Entries;
		if (entries != null && entries.Count > 0)
		{
			string sub = SafeName(req.PlaylistTitle ?? req.Title ?? "Плейлист");
			long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
			foreach (DlEntry e in req.Entries)
			{
				Job j = Make(NormalizeUrl(e.Url), e.Title, e.Thumbnail, e.Duration);
				j.Subdir = sub;
				j.Index = e.Index;
				j.CreatedAt = now;
				added.Add(j);
			}
		}
		else
		{
			added.Add(Make(url, req.Title, req.Thumbnail, req.Duration));
		}
		foreach (Job j2 in added)
		{
			_jobs[j2.Id] = j2;
			Save(j2);
			Publish(j2, force: true);
		}
		Prune();
		Pump();
		return added;
		Job Make(string u, string? title, string? thumb, double? dur)
		{
			return new Job
			{
				Url = u,
				Kind = req.Kind,
				Quality = req.Quality,
				AudioFormat = req.AudioFormat,
				WithAudio = req.WithAudio,
				Title = title,
				Thumbnail = thumb,
				Site = req.Site,
				Duration = dur,
				Count = req.Count
			};
		}
	}

	public Job Act(string id, string action)
	{
		EnsureLoaded();
		if (!_jobs.TryGetValue(id, out Job j))
		{
			throw new ApiException("Загрузка не найдена", 404);
		}
		switch (action)
		{
		case "pause":
			if (j.Status == "running")
			{
				Stop(j, "paused");
			}
			else if (j.Status == "queued")
			{
				SetStatus(j, "paused");
			}
			break;
		case "resume":
		case "retry":
		{
			bool flag;
			switch (j.Status)
			{
			case "paused":
			case "error":
			case "canceled":
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (flag || (action == "retry" && j.Status == "done"))
			{
				j.Error = null;
				j.Cleared = false;
				bool flag2 = action == "retry";
				bool flag3 = flag2;
				if (flag3)
				{
					string status = j.Status;
					flag = ((status == "done" || status == "canceled") ? true : false);
					flag3 = flag;
				}
				if (flag3)
				{
					j.Progress = 0.0;
					j.Downloaded = 0L;
					j.Files = new List<string>();
				}
				SetStatus(j, "queued");
			}
			break;
		}
		case "cancel":
		{
			if (j.Status == "running")
			{
				Stop(j, "canceled");
				break;
			}
			string status = j.Status;
			if ((status == "queued" || status == "paused") ? true : false)
			{
				SetStatus(j, "canceled");
				Cleanup(j);
			}
			break;
		}
		}
		Pump();
		return j;
	}

	public object Remove(string id)
	{
		EnsureLoaded();
		if (_jobs.TryGetValue(id, out Job j))
		{
			if (j.Status == "running")
			{
				Stop(j, "canceled");
			}
			_jobs.TryRemove(id, out Job _);
			_store.Delete("downloads", id);
			_hub.Publish("dl.removed", new
			{
				ids = new string[1] { id }
			});
		}
		return new
		{
			ok = true
		};
	}

	public object Clear(string scope)
	{
		EnsureLoaded();
		List<string> ids = new List<string>();
		foreach (Job j in _jobs.Values.Where((Job job) =>
		{
			switch (job.Status)
			{
			case "done":
			case "error":
			case "canceled":
				return true;
			default:
				return false;
			}
		}))
		{
			if (scope == "history")
			{
				_jobs.TryRemove(j.Id, out Job _);
				_store.Delete("downloads", j.Id);
				ids.Add(j.Id);
			}
			else if (!j.Cleared)
			{
				j.Cleared = true;
				Save(j);
				Publish(j, force: true);
			}
		}
		if (ids.Count > 0)
		{
			_hub.Publish("dl.removed", new { ids });
		}
		return new
		{
			ok = true
		};
	}

	private void Prune()
	{
		List<Job> old = (from job in _jobs.Values
			where !job.Active && job.Status != "paused"
			orderby job.CreatedAt descending
			select job).Skip(1000).ToList();
		foreach (Job j in old)
		{
			_jobs.TryRemove(j.Id, out Job _);
			_store.Delete("downloads", j.Id);
		}
	}

	private void Save(Job j)
	{
		try
		{
			_store.PutAs("downloads", j.Id, j);
		}
		catch (Exception ex)
		{
			Log.Error("Сохранение загрузки", ex);
		}
	}

	private void Publish(Job j, bool force = false)
	{
		long now = Environment.TickCount64;
		if (force || now - j.LastPublish >= 250)
		{
			j.LastPublish = now;
			_hub.Publish("dl.job", j);
		}
	}

	private void SetStatus(Job j, string status, string? error = null)
	{
		j.Status = status;
		if (error != null)
		{
			j.Error = error;
		}
		if (!(status == "running"))
		{
			j.Speed = null;
			j.Eta = null;
		}
		bool flag;
		switch (status)
		{
		case "done":
		case "error":
		case "canceled":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (flag)
		{
			j.FinishedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
		}
		Save(j);
		Publish(j, force: true);
	}

	private void Stop(Job j, string asStatus)
	{
		j.StopAs = asStatus;
		try
		{
			j.Proc?.Kill(entireProcessTree: true);
		}
		catch
		{
		}
	}

	private void Pump()
	{
		lock (_gate)
		{
			Config cfg = Cfg();
			int running = Enumerable.Count(_jobs.Values, (Job job) => job.Status == "running");
			foreach (Job j in from job in _jobs.Values
				where job.Status == "queued"
				orderby job.CreatedAt, job.Index.GetValueOrDefault()
				select job)
			{
				if (running >= cfg.Parallel)
				{
					break;
				}
				running++;
				j.Status = "running";
				j.StopAs = null;
				j.StartedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
				Publish(j, force: true);
				Task.Run(() => RunJob(j, cfg));
			}
		}
	}

	private async Task RunJob(Job j, Config cfg)
	{
		_ = 1;
		try
		{
			string kind = j.Kind;
			if ((kind == "photos" || kind == "all") ? true : false)
			{
				await RunGallery(j, cfg);
			}
			else
			{
				await RunYtDlp(j, cfg);
			}
		}
		catch (Exception ex)
		{
			Log.Error("Загрузка " + j.Url, ex);
			SetStatus(j, "error", ex.Message);
		}
		finally
		{
			j.Proc = null;
			Pump();
		}
	}

	private static string Esc(string literal)
	{
		return literal.Replace("%", "%%");
	}

	private static string SafeName(string s)
	{
		char[] bad = Path.GetInvalidFileNameChars();
		string clean = new string(s.Select((char ch) => (!bad.Contains(ch)) ? ch : '_').ToArray()).Trim().TrimEnd('.');
		if (clean.Length > 80)
		{
			clean = clean.Substring(0, 80).Trim();
		}
		if (clean.Length != 0)
		{
			return clean;
		}
		return "Загрузка";
	}

	public static string VideoSelector(string? quality, bool tiktok)
	{
		string h = (int.TryParse(quality, out var hh) ? $"[height<={hh}]" : "");
		string sel = $"bv*{h}{"[format_note!*=?watermark]"}+ba/b{h}{"[format_note!*=?watermark]"}";
		if (h.Length > 0)
		{
			sel += "/bv*[format_note!*=?watermark]+ba/b[format_note!*=?watermark]";
		}
		if (!tiktok)
		{
			sel += "/bv*+ba/b";
		}
		return sel;
	}

	private List<string> YtArgs(Job j, Config cfg)
	{
		List<string> a = new List<string>
		{
			"--newline", "--progress", "--no-mtime", "--no-playlist", "-N", "4", "--continue", "--progress-template", "download:OMNIP %(progress.status)s|%(progress.downloaded_bytes)s|%(progress.total_bytes)s|%(progress.total_bytes_estimate)s|%(progress.speed)s|%(progress.eta)s|%(progress.fragment_index)s|%(progress.fragment_count)s|%(progress.filename)s", "--progress-template",
			"postprocess:OMNIPP %(progress.postprocessor)s|%(progress.status)s", "--print", "before_dl:OMNIB %(format_id)s|%(format_note)s|%(height)s|%(title)s", "--print", "after_move:OMNIF %(filepath)s"
		};
		a.AddRange(YtBase(cfg));
		string dir = cfg.Dir;
		Directory.CreateDirectory(dir);
		a.AddRange(new _003C_003Ez__ReadOnlyArray<string>(new string[2] { "-P", dir }));
		string tpl = cfg.Template;
		if (j.Subdir != null)
		{
			string text = Esc(j.Subdir);
			int? index = j.Index;
			string text2;
			if (index.HasValue)
			{
				int i = index.GetValueOrDefault();
				text2 = $"{i:000} - ";
			}
			else
			{
				text2 = "";
			}
			tpl = text + "/" + text2 + tpl;
		}
		a.AddRange(new _003C_003Ez__ReadOnlyArray<string>(new string[2] { "-o", tpl }));
		if (!string.IsNullOrWhiteSpace(cfg.RateLimit))
		{
			a.AddRange(new _003C_003Ez__ReadOnlyArray<string>(new string[2]
			{
				"-r",
				cfg.RateLimit.Trim()
			}));
		}
		bool tiktok = j.Url.Contains("tiktok.com", StringComparison.OrdinalIgnoreCase);
		switch (j.Kind)
		{
		case "video":
		{
			a.AddRange(new _003C_003Ez__ReadOnlyArray<string>(new string[2]
			{
				"-f",
				VideoSelector(j.Quality, tiktok)
			}));
			if (cfg.Compat)
			{
				a.AddRange(new _003C_003Ez__ReadOnlyArray<string>(new string[2] { "-S", "vcodec:h264,res,acodec:aac" }));
			}
			else if (cfg.Container == "mp4")
			{
				a.AddRange(new _003C_003Ez__ReadOnlyArray<string>(new string[2] { "-S", "res,fps,acodec:aac" }));
			}
			string container = cfg.Container;
			if ((container == "mp4" || container == "mkv") ? true : false)
			{
				a.AddRange(new _003C_003Ez__ReadOnlyArray<string>(new string[2] { "--merge-output-format", cfg.Container }));
			}
			if (cfg.EmbedMeta)
			{
				a.Add("--embed-metadata");
			}
			if (cfg.EmbedThumb)
			{
				a.Add("--embed-thumbnail");
			}
			if (cfg.Subs)
			{
				a.AddRange(new _003C_003Ez__ReadOnlyArray<string>(new string[3] { "--embed-subs", "--sub-langs", cfg.SubLangs }));
			}
			break;
		}
		case "audio":
		{
			string fmt = ((j.AudioFormat == "m4a") ? "m4a" : "mp3");
			a.AddRange(new _003C_003Ez__ReadOnlyArray<string>(new string[7]
			{
				"-f",
				(fmt == "m4a") ? "ba[ext=m4a]/ba/b" : "ba/b",
				"-x",
				"--audio-format",
				fmt,
				"--audio-quality",
				"0"
			}));
			if (cfg.EmbedMeta)
			{
				a.Add("--embed-metadata");
			}
			if (cfg.EmbedThumb)
			{
				a.Add("--embed-thumbnail");
			}
			break;
		}
		case "thumb":
			a.AddRange(new _003C_003Ez__ReadOnlyArray<string>(new string[4] { "--skip-download", "--write-thumbnail", "--convert-thumbnails", "jpg" }));
			break;
		}
		a.Add(j.Url);
		return a;
	}

	private async Task RunYtDlp(Job j, Config cfg)
	{
		string exe = _tools.Find("yt-dlp") ?? throw new ApiException("yt-dlp не установлен");
		if (j.Kind != "thumb" && !_tools.Has("ffmpeg"))
		{
			throw new ApiException("Нужен FFmpeg — установите его в настройках загрузчика");
		}
		j.Dir = ((j.Subdir != null) ? Path.Combine(cfg.Dir, j.Subdir) : cfg.Dir);
		DateTime started = DateTime.Now.AddSeconds(-2.0);
		j.Part = 0;
		j.Stage = "Подготовка";
		List<string> errors = new List<string>();
		int code = await RunTool(exe, YtArgs(j, cfg), j, (string line) =>
		{
			OnYtLine(j, line, errors);
		}, cfg.Dir);
		FinishJob(j, code, errors, started);
	}

	private async Task RunGallery(Job j, Config cfg)
	{
		string exe = _tools.Find("gallery-dl") ?? throw new ApiException("gallery-dl не установлен");
		string title = SafeName(j.Title ?? "Фото");
		string dir;
		if (j.Subdir != null)
		{
			dir = Path.Combine(cfg.Dir, j.Subdir);
		}
		else
		{
			dir = (((j.Count ?? 2) > 1) ? Path.Combine(cfg.Dir, title) : cfg.Dir);
		}
		Directory.CreateDirectory(dir);
		j.Dir = dir;
		List<string> exts = ImageExts.ToList();
		if (j.WithAudio || j.Kind == "all")
		{
			exts.AddRange(AudioExts);
		}
		if (j.Kind == "all")
		{
			exts.AddRange(VideoExts);
		}
		string filter = "str(extension).lower() in (" + string.Join(",", exts.Select((string e) => "'" + e + "'")) + ")";
		List<string> args = new List<string> { "--config-ignore", "-D", dir, "--filter", filter, "--no-mtime" };
		args.AddRange(GalleryCookies(cfg));
		if (!string.IsNullOrWhiteSpace(cfg.RateLimit))
		{
			args.AddRange(new _003C_003Ez__ReadOnlyArray<string>(new string[2]
			{
				"-r",
				cfg.RateLimit.Trim()
			}));
		}
		args.Add(j.Url);
		DateTime started = DateTime.Now.AddSeconds(-2.0);
		j.Stage = "Фото";
		List<string> errors = new List<string>();
		int done = 0;
		int code = await RunTool(exe, args, j, (string line) =>
		{
			string text = Ansi.Replace(line, "").Trim();
			if (text.Length != 0)
			{
				string text2;
				if (!text.StartsWith("# "))
				{
					text2 = text;
				}
				else
				{
					string text3 = text;
					text2 = text3.Substring(2, text3.Length - 2);
				}
				string text4 = text2;
				if (Path.IsPathRooted(text4) && File.Exists(text4))
				{
					if (!j.Files.Contains(text4))
					{
						j.Files.Add(text4);
					}
					done++;
					Job job = j;
					int? count = j.Count;
					job.Progress = ((count.HasValue && count.GetValueOrDefault() > 0) ? Math.Min(1.0, (double)done / (double)j.Count.Value) : 0.0);
					Job job2 = j;
					count = j.Count;
					job2.Stage = ((count.HasValue && count.GetValueOrDefault() > 0) ? $"Фото {done} из {j.Count}" : $"Фото: {done}");
					try
					{
						j.Downloaded += new FileInfo(text4).Length;
					}
					catch
					{
					}
					Publish(j);
				}
				else if (text.Contains("[error]") || text.StartsWith("ERROR"))
				{
					errors.Add(text);
				}
			}
		}, dir);
		FinishJob(j, code, errors, started);
	}

	private async Task<int> RunTool(string exe, List<string> args, Job j, Action<string> onLine, string cwd)
	{
		using (Process p = new Process
		{
			StartInfo = Psi(exe, args, cwd)
		})
		{
			p.Start();
			j.Proc = p;
			if (j.StopAs != null)
			{
				try
				{
					p.Kill(entireProcessTree: true);
				}
				catch
				{
				}
			}
			p.StandardInput.Close();
			Task t1 = Pump(p.StandardOutput);
			Task t2 = Pump(p.StandardError);
			await p.WaitForExitAsync();
			_003C_003Ey__InlineArray2<Task> buffer = default;
			buffer[0] = t1;
			buffer[1] = t2;
			await Task.WhenAll(buffer);
			return p.ExitCode;
		}
		async Task Pump(StreamReader r)
		{
			string line;
			while ((line = await r.ReadLineAsync()) != null)
			{
				try
				{
					lock (j)
					{
						onLine(line);
					}
				}
				catch (Exception ex)
				{
					Log.Error("Разбор вывода загрузчика", ex);
				}
			}
		}
	}

	private static double? Num(string s)
	{
		bool flag;
		switch (s)
		{
		default:
			if (s.Length == 0)
			{
				goto case "NA";
			}
			goto case null;
		case "NA":
		case "None":
			flag = true;
			break;
		case null:
			flag = false;
			break;
		}
		if (!flag)
		{
			if (!double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d))
			{
				return null;
			}
			return d;
		}
		return null;
	}

	private void OnYtLine(Job j, string raw, List<string> errors)
	{
		string line = Ansi.Replace(raw, "").TrimEnd();
		if (line.StartsWith("OMNIP "))
		{
			string text = line;
			string[] f = text.Substring(6, text.Length - 6).Split('|', 9);
			if (f.Length >= 9)
			{
				string file = f[8];
				if (file != "NA" && file != j.LastFile)
				{
					j.LastFile = file;
					j.Part++;
					j.Temp.Add(file);
				}
				double downloaded = Num(f[1]).GetValueOrDefault();
				double? total = Num(f[2]) ?? Num(f[3]);
				double? fi = Num(f[6]);
				double? fc = Num(f[7]);
				j.Downloaded = (long)downloaded;
				j.Total = ((total.HasValue && total.GetValueOrDefault() > 0.0) ? new long?((long)total.Value) : ((long?)null));
				j.Speed = Num(f[4]);
				j.Eta = Num(f[5]);
				Job job = j;
				double progress;
				if (total.HasValue && total.GetValueOrDefault() > 0.0)
				{
					progress = Math.Min(1.0, downloaded / total.Value);
				}
				else
				{
					progress = ((fi.HasValue && fi.GetValueOrDefault() > 0.0 && fc.HasValue && fc.GetValueOrDefault() > 0.0) ? (fi.Value / fc.Value) : j.Progress);
				}
				job.Progress = progress;
				if (f[0] == "finished")
				{
					j.Progress = 1.0;
				}
				Job job2 = j;
				string stage;
				if (j.Kind == "audio")
				{
					stage = "Загрузка звука";
				}
				else
				{
					stage = ((j.Part > 1) ? "Загрузка звука" : "Загрузка");
				}
				job2.Stage = stage;
				Publish(j);
			}
		}
		else if (line.StartsWith("OMNIPP "))
		{
			string text = line;
			string[] f2 = text.Substring(7, text.Length - 7).Split('|');
			if (f2.Length >= 2 && !(f2[1] != "started"))
			{
				switch (f2[0])
				{
				case "Merger":
					text = "Склейка видео и звука";
					break;
				case "ExtractAudio":
					text = ((j.AudioFormat == "m4a") ? "Конвертация в m4a" : "Конвертация в mp3");
					break;
				case "EmbedThumbnail":
					text = "Обложка в файл";
					break;
				case "FFmpegMetadata":
				case "Metadata":
					text = "Метаданные";
					break;
				case "EmbedSubtitle":
					text = "Субтитры";
					break;
				case "VideoRemuxer":
				case "VideoConvertor":
					text = "Перепаковка";
					break;
				case "MoveFiles":
					text = "Готовлю файл";
					break;
				default:
					text = j.Stage;
					break;
				}
				j.Stage = text;
				j.Speed = null;
				j.Eta = null;
				Publish(j, force: true);
			}
		}
		else if (line.StartsWith("OMNIB "))
		{
			string text = line;
			string[] f3 = text.Substring(6, text.Length - 6).Split('|', 4);
			if (f3.Length >= 4)
			{
				text = f3[1];
				bool flag = ((text == "NA" || (text != null && text.Length == 0)) ? true : false);
				j.Format = (flag ? f3[0] : (f3[0] + " (" + f3[1] + ")"));
				if (string.IsNullOrEmpty(j.Title) && f3[3] != "NA")
				{
					j.Title = f3[3];
				}
				Publish(j, force: true);
			}
		}
		else if (line.StartsWith("OMNIF "))
		{
			string text = line;
			string path = text.Substring(6, text.Length - 6).Trim();
			if (!j.Files.Contains(path))
			{
				j.Files.Add(path);
			}
		}
		else if (line.StartsWith("ERROR:"))
		{
			errors.Add(line);
		}
	}

	private void FinishJob(Job j, int code, List<string> errors, DateTime started)
	{
		if (j.StopAs != null)
		{
			string st = j.StopAs;
			j.StopAs = null;
			j.Stage = null;
			if (st == "canceled")
			{
				Cleanup(j);
			}
			SetStatus(j, st);
			return;
		}
		j.Files = j.Files.Where(File.Exists).ToList();
		if (j.Files.Count == 0 && j.Dir != null && Directory.Exists(j.Dir))
		{
			string dir = j.Dir;
			string kind = j.Kind;
			bool flag = ((kind == "photos" || kind == "all") ? true : false);
			j.Files = (from f in Directory.EnumerateFiles(dir, "*", (!flag) ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly)
				where File.GetLastWriteTime(f) >= started && !f.EndsWith(".part") && !f.EndsWith(".ytdl") && !Regex.IsMatch(f, "\\.f\\d+\\.\\w+$")
				select f).Take(500).ToList();
		}
		j.Stage = null;
		if (code == 0 || (j.Files.Count > 0 && errors.Count == 0))
		{
			j.Progress = 1.0;
			try
			{
				j.Downloaded = j.Files.Sum((string f) => new FileInfo(f).Length);
			}
			catch
			{
			}
			j.Total = j.Downloaded;
			SetStatus(j, "done");
			if (Enumerable.Count(_jobs.Values, (Job x) => x.Active) == 0 && !string.IsNullOrEmpty(j.Title))
			{
				_hub.Notify("Загрузка завершена", j.Title, "downloader", "success");
			}
		}
		else
		{
			string msg = ((errors.Count > 0) ? LastError(string.Join("\n", errors)) : null);
			SetStatus(j, "error", msg ?? $"Ошибка загрузки (код {code})");
		}
	}

	private void Cleanup(Job j)
	{
		foreach (string f in j.Temp)
		{
			string[] array = new string[3]
			{
				f,
				f + ".part",
				f + ".ytdl"
			};
			foreach (string p in array)
			{
				try
				{
					if (File.Exists(p) && (p != f || !j.Files.Contains(f)))
					{
						File.Delete(p);
					}
				}
				catch
				{
				}
			}
			try
			{
				string dir = Path.GetDirectoryName(f);
				if (dir == null || !Directory.Exists(dir))
				{
					continue;
				}
				foreach (string frag in Directory.EnumerateFiles(dir, Path.GetFileName(f) + ".part-Frag*"))
				{
					File.Delete(frag);
				}
			}
			catch
			{
			}
		}
		j.Temp.Clear();
	}

	public static object Browsers()
	{
		string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
		string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
		(string, string, string)[] list = new (string, string, string)[8]
		{
			("firefox", "Firefox", Path.Combine(roaming, "Mozilla", "Firefox", "Profiles")),
			("chrome", "Chrome", Path.Combine(local, "Google", "Chrome", "User Data")),
			("edge", "Edge", Path.Combine(local, "Microsoft", "Edge", "User Data")),
			("brave", "Brave", Path.Combine(local, "BraveSoftware", "Brave-Browser", "User Data")),
			("opera", "Opera", Path.Combine(roaming, "Opera Software", "Opera Stable")),
			("vivaldi", "Vivaldi", Path.Combine(local, "Vivaldi", "User Data")),
			("chromium", "Chromium", Path.Combine(local, "Chromium", "User Data")),
			("whale", "Whale", Path.Combine(local, "Naver", "Naver Whale", "User Data"))
		};
		return list.Select(((string id, string name, string dir) b) => new
		{
			id = b.id,
			name = b.name,
			installed = Directory.Exists(b.dir)
		});
	}

	public Task StartAsync(CancellationToken ct)
	{
		return Task.CompletedTask;
	}

	public Task StopAsync(CancellationToken ct)
	{
		foreach (Job j in _jobs.Values.Where((Job job) => job.Status == "running"))
		{
			j.StopAs = "paused";
			try
			{
				j.Proc?.Kill(entireProcessTree: true);
			}
			catch
			{
			}
			j.Status = "paused";
			Save(j);
		}
		foreach (Job j2 in _jobs.Values.Where((Job job) => job.Status == "queued"))
		{
			j2.Status = "paused";
			Save(j2);
		}
		return Task.CompletedTask;
	}
}
