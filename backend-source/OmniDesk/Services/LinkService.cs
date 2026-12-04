using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using Microsoft.AspNetCore.Http;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class LinkService
{
	private const int HtmlMax = 1572864;

	private const int ManifestMax = 8388608;

	private static readonly string[] Img = new string[11]
	{
		"png", "jpg", "jpeg", "jfif", "gif", "webp", "bmp", "svg", "ico", "avif",
		"apng"
	};

	private static readonly string[] Vid = new string[6] { "mp4", "webm", "mkv", "mov", "m4v", "ogv" };

	private static readonly string[] Aud = new string[9] { "mp3", "wav", "ogg", "oga", "flac", "m4a", "aac", "opus", "weba" };

	private static readonly string[] Txt = new string[46]
	{
		"txt", "md", "markdown", "json", "jsonc", "xml", "csv", "tsv", "log", "ini",
		"cfg", "toml", "yml", "yaml", "js", "mjs", "cjs", "ts", "tsx", "jsx",
		"css", "scss", "less", "py", "rs", "go", "java", "kt", "cs", "c",
		"h", "cpp", "hpp", "sh", "bash", "ps1", "bat", "cmd", "sql", "php",
		"rb", "lua", "swift", "dart", "srt", "vtt"
	};

	private static readonly string[] EmbedHosts = new string[11]
	{
		"youtube.com", "youtube-nocookie.com", "player.vimeo.com", "player.twitch.tv", "clips.twitch.tv", "vk.com", "vkvideo.ru", "rutube.ru", "tiktok.com", "dailymotion.com",
		"geo.dailymotion.com"
	};

	private static readonly Regex MetaRx = new Regex("<meta\\s[^>]*>", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly Regex LinkRx = new Regex("<link\\s[^>]*>", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly Regex AttrRx = new Regex("([\\w:-]+)\\s*=\\s*(?:\"([^\"]*)\"|'([^']*)'|([^\\s>]+))", RegexOptions.Compiled);

	private static readonly Regex TitleRx = new Regex("<title[^>]*>([\\s\\S]*?)</title>", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly string[] PassHeaders = new string[6] { "Content-Type", "Content-Length", "Content-Range", "Accept-Ranges", "Last-Modified", "ETag" };

	private static readonly Regex UriAttrRx = new Regex("URI=\"([^\"]*)\"", RegexOptions.Compiled);

	public static Uri Check(string? url)
	{
		url = url?.Trim() ?? "";
		if (url.StartsWith("//"))
		{
			url = "https:" + url;
		}
		if (!Regex.IsMatch(url, "^[a-z][a-z0-9+.-]*://", RegexOptions.IgnoreCase))
		{
			url = "https://" + url;
		}
		if (!Uri.TryCreate(url, UriKind.Absolute, out Uri u) || (u.Scheme != "http" && u.Scheme != "https") || string.IsNullOrEmpty(u.Host))
		{
			throw new ApiException("Нужна ссылка http:// или https://");
		}
		return u;
	}

	private static string Ext(Uri u)
	{
		string name = u.AbsolutePath.Split('/').LastOrDefault() ?? "";
		int i = name.LastIndexOf('.');
		if (i >= 0)
		{
			string text = name;
			int num = i + 1;
			return text.Substring(num, text.Length - num).ToLowerInvariant();
		}
		return "";
	}

	private static HttpRequestMessage Request(Uri u, string? accept = null)
	{
		HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, u);
		req.Headers.TryAddWithoutValidation("Accept", accept ?? "text/html,application/xhtml+xml,application/xml;q=0.9,image/avif,image/webp,*/*;q=0.8");
		req.Headers.TryAddWithoutValidation("Accept-Language", "ru-RU,ru;q=0.9,en;q=0.8");
		if (u.Host.EndsWith("youtube.com", StringComparison.OrdinalIgnoreCase) || u.Host.Equals("youtu.be", StringComparison.OrdinalIgnoreCase))
		{
			req.Headers.TryAddWithoutValidation("Cookie", "SOCS=CAI");
		}
		return req;
	}

	public async Task<object> Info(string url, CancellationToken ct)
	{
		Uri uri = Check(url);
		using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
		cts.CancelAfter(TimeSpan.FromSeconds(20L));
		HttpResponseMessage res;
		try
		{
			res = await Http.Streaming.SendAsync(Request(uri), HttpCompletionOption.ResponseHeadersRead, cts.Token);
		}
		catch (OperationCanceledException) when (!ct.IsCancellationRequested)
		{
			throw new ApiException("Сайт не ответил за 20 секунд", 504);
		}
		catch (HttpRequestException ex2)
		{
			throw new ApiException("Не удалось открыть ссылку: " + ex2.Message, 502);
		}
		using (res)
		{
			Uri final = res.RequestMessage?.RequestUri ?? uri;
			string type = res.Content.Headers.ContentType?.MediaType?.ToLowerInvariant() ?? "";
			string charset = res.Content.Headers.ContentType?.CharSet;
			long? size = res.Content.Headers.ContentLength;
			ContentDispositionHeaderValue disp = res.Content.Headers.ContentDisposition;
			string fileName = (disp?.FileNameStar ?? disp?.FileName)?.Trim('"');
			if (string.IsNullOrEmpty(fileName))
			{
				fileName = WebUtility.UrlDecode(final.AbsolutePath.Split('/').LastOrDefault() ?? "");
			}
			string ext = Ext(final);
			string key;
			if (string.IsNullOrEmpty(ext) && fileName.Contains('.'))
			{
				key = fileName;
				int num = fileName.LastIndexOf('.') + 1;
				ext = key.Substring(num, key.Length - num).ToLowerInvariant();
			}
			object result;
			await using (Stream body = await res.Content.ReadAsStreamAsync(cts.Token))
			{
				byte[] head = await ReadUpTo(body, 4096, cts.Token);
				string kind = Classify(type, ext, head);
				Dictionary<string, object?> info = new Dictionary<string, object>
				{
					["url"] = uri.AbsoluteUri,
					["finalUrl"] = final.AbsoluteUri,
					["status"] = (int)res.StatusCode,
					["ok"] = res.IsSuccessStatusCode,
					["kind"] = kind,
					["contentType"] = type,
					["size"] = size,
					["fileName"] = fileName,
					["ext"] = ext,
					["host"] = final.Host
				};
				if (kind == "html")
				{
					byte[] bytes = head.Concat(await ReadUpTo(body, 1572864 - head.Length, cts.Token)).ToArray();
					string html = Decode(bytes, charset);
					foreach (KeyValuePair<string, object> item in ParseMeta(html, final))
					{
						item.Deconstruct(out key, out var value);
						string k = key;
						object v = value;
						info[k] = v;
					}
				}
				result = info;
			}
			return result;
		}
	}

	private static async Task<byte[]> ReadUpTo(Stream s, int max, CancellationToken ct)
	{
		if (max <= 0)
		{
			return Array.Empty<byte>();
		}
		byte[] buf = new byte[max];
		int n;
		int r;
		for (n = 0; n < max; n += r)
		{
			r = await s.ReadAsync(buf.AsMemory(n, max - n), ct);
			if (r == 0)
			{
				break;
			}
		}
		return (n == max) ? buf : buf[..n];
	}

	private static bool StartsWith(byte[] b, params byte[] sig)
	{
		if (b.Length >= sig.Length)
		{
			return ((ReadOnlySpan<byte>)b.AsSpan(0, sig.Length)).SequenceEqual((ReadOnlySpan<byte>)sig);
		}
		return false;
	}

	public static string Classify(string type, string ext, byte[] head)
	{
		string text = Encoding.UTF8.GetString(head, 0, Math.Min(head.Length, 1024)).TrimStart(new char[5] { '\ufeff', ' ', '\r', '\n', '\t' });
		if (type.Contains("mpegurl") || ext == "m3u8" || text.StartsWith("#EXTM3U"))
		{
			return "hls";
		}
		if (type.Contains("dash+xml") || ext == "mpd" || ((text.StartsWith("<?xml") || text.StartsWith("<MPD")) && text.Contains("<MPD")))
		{
			return "dash";
		}
		if (type == "application/pdf" || ext == "pdf" || StartsWith(head, 37, 80, 68, 70))
		{
			return "pdf";
		}
		if (type.StartsWith("image/"))
		{
			return "image";
		}
		if (type.StartsWith("video/"))
		{
			return "video";
		}
		if (type.StartsWith("audio/"))
		{
			if (!type.Contains("mpegurl"))
			{
				return "audio";
			}
			return "hls";
		}
		if ((type == "text/html" || type == "application/xhtml+xml") ? true : false)
		{
			return "html";
		}
		if (StartsWith(head, 137, 80, 78, 71) || StartsWith(head, 255, 216, 255) || StartsWith(head, 71, 73, 70, 56))
		{
			return "image";
		}
		if (head.Length > 12 && StartsWith(head, 82, 73, 70, 70))
		{
			return Encoding.ASCII.GetString(head, 8, 4) switch
			{
				"AVI " => "video", 
				"WAVE" => "audio", 
				"WEBP" => "image", 
				_ => "file", 
			};
		}
		if (head.Length > 12 && Encoding.ASCII.GetString(head, 4, 4) == "ftyp")
		{
			string brand = Encoding.ASCII.GetString(head, 8, 4);
			bool flag;
			switch (brand)
			{
			case "avif":
			case "avis":
			case "heic":
			case "mif1":
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (!flag)
			{
				if (!brand.StartsWith("M4A"))
				{
					return "video";
				}
				return "audio";
			}
			return "image";
		}
		if (StartsWith(head, 26, 69, 223, 163))
		{
			if (!Aud.Contains(ext))
			{
				return "video";
			}
			return "audio";
		}
		if (StartsWith(head, 73, 68, 51) || StartsWith(head, 102, 76, 97, 67) || StartsWith(head, 79, 103, 103, 83))
		{
			if (!(ext == "ogv"))
			{
				return "audio";
			}
			return "video";
		}
		if (Img.Contains(ext))
		{
			return "image";
		}
		if (Vid.Contains(ext))
		{
			return "video";
		}
		if (Aud.Contains(ext))
		{
			return "audio";
		}
		if ((ext == "htm" || ext == "html") ? true : false)
		{
			return "html";
		}
		if (type.StartsWith("text/") || type.Contains("json") || type.Contains("xml") || type.Contains("javascript") || Txt.Contains(ext))
		{
			return "text";
		}
		if (text.StartsWith("<!DOCTYPE html", StringComparison.OrdinalIgnoreCase) || text.StartsWith("<html", StringComparison.OrdinalIgnoreCase))
		{
			return "html";
		}
		if (text.StartsWith("<svg") || (text.StartsWith("<?xml") && text.Contains("<svg")))
		{
			return "image";
		}
		if (head.Length != 0 && !head.Take(1024).Any((byte b) => b == 0))
		{
			return "text";
		}
		return "file";
	}

	private static string Decode(byte[] bytes, string? charset)
	{
		Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
		if (string.IsNullOrEmpty(charset))
		{
			string ascii = Encoding.ASCII.GetString(bytes, 0, Math.Min(bytes.Length, 4096));
			Match m = Regex.Match(ascii, "<meta[^>]+charset\\s*=\\s*[\"']?([\\w-]+)", RegexOptions.IgnoreCase);
			if (m.Success)
			{
				charset = m.Groups[1].Value;
			}
		}
		try
		{
			return (string.IsNullOrEmpty(charset) ? Encoding.UTF8 : Encoding.GetEncoding(charset.Trim('"'))).GetString(bytes);
		}
		catch
		{
			return Encoding.UTF8.GetString(bytes);
		}
	}

	private static Dictionary<string, string> Attrs(string tag)
	{
		Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		foreach (Match m in AttrRx.Matches(tag))
		{
			Dictionary<string, string> dictionary = d;
			string value = m.Groups[1].Value;
			string value2;
			if (m.Groups[2].Success)
			{
				value2 = m.Groups[2].Value;
			}
			else
			{
				value2 = (m.Groups[3].Success ? m.Groups[3].Value : m.Groups[4].Value);
			}
			dictionary.TryAdd(value, WebUtility.HtmlDecode(value2));
		}
		return d;
	}

	private static string? Abs(Uri b, string? s)
	{
		if (!string.IsNullOrWhiteSpace(s))
		{
			if (!Uri.TryCreate(b, s.Trim(), out Uri u))
			{
				return null;
			}
			return u.AbsoluteUri;
		}
		return null;
	}

	public static Dictionary<string, object?> ParseMeta(string html, Uri baseUri)
	{
		Dictionary<string, string> meta = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		foreach (Match m in MetaRx.Matches(html))
		{
			Dictionary<string, string> a = Attrs(m.Value);
			string key = a.GetValueOrDefault("property") ?? a.GetValueOrDefault("name") ?? a.GetValueOrDefault("itemprop");
			if (key != null && a.TryGetValue("content", out var c) && !string.IsNullOrWhiteSpace(c))
			{
				meta.TryAdd(key.Trim(), c.Trim());
			}
		}
		string icon = null;
		foreach (Match m2 in LinkRx.Matches(html))
		{
			Dictionary<string, string> a2 = Attrs(m2.Value);
			string rel = a2.GetValueOrDefault("rel")?.ToLowerInvariant() ?? "";
			if (rel.Contains("icon") && a2.TryGetValue("href", out var href) && (icon == null || rel.Contains("apple-touch")))
			{
				icon = Abs(baseUri, href);
			}
			if (rel == "canonical" && a2.TryGetValue("href", out var can))
			{
				meta.TryAdd("$canonical", can);
			}
		}
		string title = Get(new string[2] { "og:title", "twitter:title" });
		if (title == null)
		{
			Match t = TitleRx.Match(html);
			if (t != null && t.Success)
			{
				title = WebUtility.HtmlDecode(Regex.Replace(t.Groups[1].Value, "\\s+", " ").Trim());
			}
		}
		Dictionary<string, object> dictionary = new Dictionary<string, object>();
		dictionary["title"] = title;
		dictionary["description"] = Get(new string[3] { "og:description", "twitter:description", "description" });
		dictionary["image"] = Abs(baseUri, Get(new string[6] { "og:image:secure_url", "og:image", "og:image:url", "twitter:image", "twitter:image:src", "thumbnailUrl" }));
		dictionary["siteName"] = Get(new string[2] { "og:site_name", "application-name" }) ?? baseUri.Host;
		dictionary["ogType"] = Get(new string[1] { "og:type" });
		dictionary["video"] = Abs(baseUri, Get(new string[3] { "og:video:secure_url", "og:video:url", "og:video" }));
		dictionary["videoType"] = Get(new string[1] { "og:video:type" });
		dictionary["audio"] = Abs(baseUri, Get(new string[2] { "og:audio:secure_url", "og:audio" }));
		dictionary["themeColor"] = Get(new string[1] { "theme-color" });
		dictionary["canonical"] = Abs(baseUri, Get(new string[2] { "og:url", "$canonical" }));
		dictionary["icon"] = icon ?? new Uri(baseUri, "/favicon.ico").AbsoluteUri;
		return dictionary;
		string? Get(params string[] keys)
		{
			return keys.Select((string k) => meta.GetValueOrDefault(k)).FirstOrDefault((string v) => !string.IsNullOrWhiteSpace(v));
		}
	}

	public async Task<object> Text(string url, long max, CancellationToken ct)
	{
		Uri uri = Check(url);
		using HttpResponseMessage res = await Http.Streaming.SendAsync(Request(uri, "text/plain,application/json,*/*;q=0.8"), HttpCompletionOption.ResponseHeadersRead, ct);
		if (!res.IsSuccessStatusCode)
		{
			throw new ApiException($"Сервер ответил {(int)res.StatusCode} {res.ReasonPhrase}", 502);
		}
		object result;
		await using (Stream body = await res.Content.ReadAsStreamAsync(ct))
		{
			byte[] bytes = await ReadUpTo(body, (int)Math.Min(max + 1, 2147483646L), ct);
			bool truncated = bytes.Length > max;
			if (truncated)
			{
				bytes = bytes[..(int)max];
			}
			result = new
			{
				text = Decode(bytes, res.Content.Headers.ContentType?.CharSet),
				truncated = truncated,
				contentType = res.Content.Headers.ContentType?.MediaType,
				size = res.Content.Headers.ContentLength,
				finalUrl = (res.RequestMessage?.RequestUri ?? uri).AbsoluteUri
			};
		}
		return result;
	}

	public async Task Proxy(HttpContext ctx, string url)
	{
		Uri uri = Check(url);
		CancellationToken ct = ctx.RequestAborted;
		using HttpRequestMessage req = Request(uri, "*/*");
		string range = ctx.Request.Headers.Range.ToString();
		if (!string.IsNullOrEmpty(range))
		{
			req.Headers.TryAddWithoutValidation("Range", range);
		}
		req.Headers.Referrer = new Uri(uri.GetLeftPart(UriPartial.Authority) + "/");
		HttpResponseMessage res;
		try
		{
			res = await Http.Streaming.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
		}
		catch (HttpRequestException ex)
		{
			throw new ApiException("Не удалось загрузить: " + ex.Message, 502);
		}
		using (res)
		{
			Uri final = res.RequestMessage?.RequestUri ?? uri;
			string type = res.Content.Headers.ContentType?.MediaType?.ToLowerInvariant() ?? "";
			string ext = Ext(final);
			ctx.Response.Headers.CacheControl = "no-store";
			if (res.IsSuccessStatusCode && (type.Contains("mpegurl") || ext == "m3u8"))
			{
				Encoding uTF = Encoding.UTF8;
				string text = uTF.GetString(await ReadUpTo(await res.Content.ReadAsStreamAsync(ct), 8388608, ct));
				if (text.TrimStart(new char[4] { '\ufeff', ' ', '\r', '\n' }).StartsWith("#EXTM3U"))
				{
					ctx.Response.ContentType = "application/vnd.apple.mpegurl";
					await ctx.Response.WriteAsync(RewriteM3u8(text, final), ct);
				}
				else
				{
					ctx.Response.ContentType = ((type.Length > 0) ? type : "application/octet-stream");
					await ctx.Response.WriteAsync(text, ct);
				}
				return;
			}
			if (res.IsSuccessStatusCode && (type.Contains("dash+xml") || ext == "mpd"))
			{
				Encoding uTF = Encoding.UTF8;
				string text2 = uTF.GetString(await ReadUpTo(await res.Content.ReadAsStreamAsync(ct), 8388608, ct));
				ctx.Response.ContentType = "application/dash+xml";
				await ctx.Response.WriteAsync(RewriteMpd(text2, final), ct);
				return;
			}
			ctx.Response.StatusCode = (int)res.StatusCode;
			string[] passHeaders = PassHeaders;
			foreach (string hname in passHeaders)
			{
				if (res.Content.Headers.TryGetValues(hname, out IEnumerable<string> v) || res.Headers.TryGetValues(hname, out v))
				{
					ctx.Response.Headers[hname] = v.ToArray();
				}
			}
			if (type.Contains("svg") || type.Contains("html"))
			{
				ctx.Response.Headers["Content-Security-Policy"] = "sandbox; default-src 'none'; img-src * data:; style-src 'unsafe-inline'";
			}
			ctx.Response.Headers.ContentDisposition = "inline";
			await using Stream body = await res.Content.ReadAsStreamAsync(ct);
			await body.CopyToAsync(ctx.Response.Body, 65536, ct);
		}
	}

	public static string RewriteM3u8(string text, Uri baseUri)
	{
		StringBuilder sb = new StringBuilder(text.Length + 1024);
		string[] array = text.Split('\n');
		foreach (string raw in array)
		{
			string line = raw.TrimEnd('\r');
			if (line.Length == 0)
			{
				sb.Append('\n');
				continue;
			}
			line = ((!line.StartsWith('#')) ? (Abs(baseUri, line.Trim()) ?? line) : UriAttrRx.Replace(line, (Match m) => "URI=\"" + (Abs(baseUri, m.Groups[1].Value) ?? m.Groups[1].Value) + "\""));
			sb.Append(line).Append('\n');
		}
		return sb.ToString();
	}

	public static string RewriteMpd(string text, Uri baseUri)
	{
		try
		{
			XDocument doc = XDocument.Parse(text, LoadOptions.PreserveWhitespace);
			XElement root = doc.Root;
			XNamespace ns = root.Name.Namespace;
			List<XElement> bases = root.Elements(ns + "BaseURL").ToList();
			if (bases.Count == 0)
			{
				root.AddFirst(new XElement(ns + "BaseURL", new Uri(baseUri, "./").AbsoluteUri));
			}
			else
			{
				foreach (XElement b in bases)
				{
					b.Value = Abs(baseUri, b.Value) ?? b.Value;
				}
			}
			foreach (XElement loc in root.Elements(ns + "Location"))
			{
				loc.Value = Abs(baseUri, loc.Value) ?? loc.Value;
			}
			return doc.Declaration?.ToString() + doc.ToString(SaveOptions.DisableFormatting);
		}
		catch
		{
			return text;
		}
	}

	public static bool EmbedAllowed(Uri u)
	{
		if (u.Scheme == "https")
		{
			return EmbedHosts.Any((string h) => u.Host.Equals(h, StringComparison.OrdinalIgnoreCase) || u.Host.EndsWith("." + h, StringComparison.OrdinalIgnoreCase));
		}
		return false;
	}

	public static string EmbedPage(string src)
	{
		if (!Uri.TryCreate(src, UriKind.Absolute, out Uri u) || !EmbedAllowed(u))
		{
			throw new ApiException("Этот адрес нельзя встроить");
		}
		string s = WebUtility.HtmlEncode(u.AbsoluteUri);
		return "<!doctype html><html><head><meta charset=\"utf-8\"><meta name=\"referrer\" content=\"strict-origin-when-cross-origin\">\n<title>embed</title><style>html,body{margin:0;height:100%;background:#000;overflow:hidden}iframe{border:0;width:100%;height:100%;display:block}</style></head>\n<body><iframe src=\"" + s + "\" allow=\"autoplay; encrypted-media; picture-in-picture; fullscreen; clipboard-write; web-share\" allowfullscreen referrerpolicy=\"strict-origin-when-cross-origin\"></iframe></body></html>";
	}
}
