using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Hashing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Generated;
using Microsoft.AspNetCore.Routing;
using OmniDesk.Core;
using Windows.Storage;
using Windows.Storage.FileProperties;

namespace OmniDesk.Services;

public sealed class AudiobookService(DocStore store, IconService icons)
{
	public sealed record AddBody(List<string>? Paths);

	public sealed record BookFile(string Path, string Title, double Duration);

	public sealed record Chapter(int File, double Start, string Title);

	public sealed record Book(string Id, string Path, string Kind, string Title, string Author, string Narrator, double Duration, List<BookFile> Files, List<Chapter> Chapters, string? CoverFile, long ScannedAt);

	private sealed class Tags
	{
		public string? Title;

		public string? Artist;

		public string? AlbumArtist;

		public string? Album;

		public string? Composer;

		public double Duration;

		public List<(double Start, string Title)> Chapters = new List<(double, string)>();
	}

	public const string Col = "audiobooks";

	public static readonly string[] Exts = new string[10] { ".mp3", ".m4a", ".m4b", ".ogg", ".oga", ".opus", ".flac", ".aac", ".wav", ".wma" };

	private static readonly string[] CoverNames = new string[6] { "cover", "folder", "front", "album", "albumart", "обложка" };

	private static readonly string[] ImageExts = new string[5] { ".jpg", ".jpeg", ".png", ".webp", ".bmp" };

	private static readonly Regex DiscRx = new Regex("^\\s*((cd|disc|disk|диск|часть|част|part|том|vol(ume)?|книга|book)\\s*[-_.]?\\s*)?\\d{1,3}\\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	public static bool IsAudio(string path)
	{
		return Exts.Contains(Path.GetExtension(path).ToLowerInvariant());
	}

	public static string IdOf(string path)
	{
		return Convert.ToHexString(XxHash64.Hash(Encoding.UTF8.GetBytes(Path.GetFullPath(path).TrimEnd('\\').ToLowerInvariant()))).ToLowerInvariant();
	}

	[DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
	private static extern int StrCmpLogicalW(string a, string b);

	private static int Natural(string a, string b)
	{
		return Os.IsLinux
			? System.Globalization.CultureInfo.InvariantCulture.CompareInfo.Compare(a, b,
				System.Globalization.CompareOptions.NumericOrdering | System.Globalization.CompareOptions.IgnoreCase)
			: StrCmpLogicalW(a, b);
	}

	public async Task<List<JsonObject>> Add(List<string> paths, CancellationToken ct)
	{
		List<(string, bool)> books = new List<(string, bool)>();
		foreach (string raw in paths)
		{
			string p = FileSystemService.CheckPath(raw);
			if (File.Exists(p))
			{
				if (IsAudio(p))
				{
					books.Add((p, false));
				}
				continue;
			}
			if (!Directory.Exists(p))
			{
				throw new ApiException("Не найдено: " + p, 404);
			}
			books.AddRange(from d in SplitLibrary(p)
				select (d: d, true));
		}
		if (books.Count == 0)
		{
			throw new ApiException("Здесь нет аудиофайлов (mp3, m4a, m4b, ogg, flac)");
		}
		List<JsonObject> result = new List<JsonObject>();
		foreach (var (path, dir) in books.Take(500))
		{
			ct.ThrowIfCancellationRequested();
			List<JsonObject> list = result;
			list.Add(await Save(path, dir, ct));
		}
		return result;
	}

	public async Task<JsonObject> Rescan(string id, CancellationToken ct)
	{
		JsonObject doc = store.Get("audiobooks", id) ?? throw new ApiException("Книга не найдена", 404);
		string path = doc.Str("path") ?? throw new ApiException("У книги нет пути");
		if (!File.Exists(path) && !Directory.Exists(path))
		{
			throw new ApiException("Папка или файл книги не найдены: " + path, 404);
		}
		return await Save(path, Directory.Exists(path), ct);
	}

	private async Task<JsonObject> Save(string path, bool dir, CancellationToken ct)
	{
		Book scan = await Scan(path, dir, ct);
		string id = IdOf(path);
		JsonObject old = store.Get("audiobooks", id);
		JsonObject doc = JsonSerializer.SerializeToNode(scan, Json.Options).AsObject();
		if (old != null)
		{
			foreach (var (k, v) in old)
			{
				if (!doc.ContainsKey(k))
				{
					doc[k] = v?.DeepClone();
				}
			}
			if (old["customTitle"]?.GetValue<bool>() ?? false)
			{
				doc["title"] = old["title"]?.DeepClone();
			}
			if (old["customAuthor"]?.GetValue<bool>() ?? false)
			{
				doc["author"] = old["author"]?.DeepClone();
			}
		}
		JsonObject jsonObject = doc;
		if (jsonObject["addedAt"] == null)
		{
			jsonObject["addedAt"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
		}
		return store.Put("audiobooks", doc, id);
	}

	private static List<string> SplitLibrary(string root)
	{
		if (HasAudio(root, SearchOption.TopDirectoryOnly))
		{
			int num = 1;
			List<string> list = new List<string>(num);
			CollectionsMarshal.SetCount(list, num);
			Span<string> span = CollectionsMarshal.AsSpan(list);
			int index = 0;
			span[index] = root;
			return list;
		}
		string[] subs;
		try
		{
			subs = Directory.GetDirectories(root);
		}
		catch
		{
			subs = Array.Empty<string>();
		}
		List<string> withAudio = subs.Where((string d2) => HasAudio(d2, SearchOption.AllDirectories)).ToList();
		if (withAudio.Count == 0)
		{
			return new List<string>();
		}
		if (withAudio.Count == 1 || withAudio.All((string path) => DiscRx.IsMatch(Path.GetFileName(path))))
		{
			int index = 1;
			List<string> list2 = new List<string>(index);
			CollectionsMarshal.SetCount(list2, index);
			Span<string> span2 = CollectionsMarshal.AsSpan(list2);
			int num = 0;
			span2[num] = root;
			return list2;
		}
		List<string> res = new List<string>();
		foreach (string d in withAudio)
		{
			if (res.Count >= 500)
			{
				break;
			}
			res.AddRange(SplitLibrary(d));
		}
		return res;
		static bool HasAudio(string path, SearchOption o)
		{
			try
			{
				return Directory.EnumerateFiles(path, "*", o).Any(IsAudio);
			}
			catch
			{
				return false;
			}
		}
	}

	public async Task<Book> Scan(string path, bool dir, CancellationToken ct)
	{
		List<string> files;
		if (dir)
		{
			files = (from x in (from f in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories).Where(IsAudio)
					select (f: f, rel: Path.GetRelativePath(path, f))).OrderBy(((string f, string rel) x) => x.rel, Comparer<string>.Create(Natural))
				select x.f).Take(3000).ToList();
			if (files.Count == 0)
			{
				throw new ApiException("В папке нет аудиофайлов");
			}
		}
		else
		{
			files = new List<string>(1) { path };
		}
		Tags[] tags = new Tags[files.Count];
		await Parallel.ForEachAsync(Enumerable.Range(0, files.Count), new ParallelOptions
		{
			MaxDegreeOfParallelism = 6,
			CancellationToken = ct
		}, async (int num, CancellationToken _) =>
		{
			Tags[] array = tags;
			array[num] = await ReadTags(files[num]);
		});
		List<BookFile> list = files.Select((string f, int num) => new BookFile(f, Clean(tags[num].Title) ?? Path.GetFileNameWithoutExtension(f), Math.Round(tags[num].Duration, 3))).ToList();
		if (list.Count > 1 && list.Select((BookFile f) => f.Title).Distinct().Count() == 1)
		{
			list = list.Select((BookFile f) => f with
			{
				Title = Path.GetFileNameWithoutExtension(f.Path)
			}).ToList();
		}
		List<Chapter> chapters = new List<Chapter>();
		for (int i = 0; i < files.Count; i++)
		{
			List<(double, string)> ch = (from tuple in tags[i].Chapters
				where tuple.Start >= 0.0
				orderby tuple.Start
				select tuple).ToList();
			if (ch.Count > 0)
			{
				if (ch[0].Item1 > 1.0)
				{
					chapters.Add(new Chapter(i, 0.0, list[i].Title));
				}
				foreach (var c in ch)
				{
					chapters.Add(new Chapter(i, Math.Round(c.Item1, 3), string.IsNullOrWhiteSpace(c.Item2) ? $"Глава {chapters.Count + 1}" : c.Item2.Trim()));
				}
			}
			else
			{
				chapters.Add(new Chapter(i, 0.0, list[i].Title));
			}
		}
		Tags first = tags[0];
		string name = (dir ? Path.GetFileName(path.TrimEnd('\\')) : Path.GetFileNameWithoutExtension(path));
		string nameAuthor = null;
		string nameTitle = name;
		Match dash = Regex.Match(name, "^(.{2,80}?)\\s+[-–—]\\s+(.{2,})$");
		if (dash.Success)
		{
			nameAuthor = dash.Groups[1].Value.Trim();
			nameTitle = dash.Groups[2].Value.Trim();
		}
		string album = Clean(first.Album);
		string title = (dir ? (album ?? nameTitle) : (Clean(first.Title) ?? album ?? nameTitle));
		string author = Clean(first.AlbumArtist) ?? Clean(first.Artist) ?? nameAuthor ?? "";
		string art = Clean(first.Artist);
		string narrator = ((art != null && art != author) ? art : "");
		if (author == "")
		{
			string comp = Clean(first.Composer);
			if (comp != null)
			{
				author = comp;
			}
		}
		object obj;
		if (!dir)
		{
			obj = FindImage(Path.GetDirectoryName(path), Path.GetFileNameWithoutExtension(path));
		}
		else
		{
			obj = FindImage(path, null);
			if (obj == null)
			{
				string sub = Path.GetDirectoryName(files[0]);
				obj = ((sub != null && sub != path) ? FindImage(sub, null) : null);
			}
		}
		string coverFile = (string)obj;
		return new Book(IdOf(path), path, dir ? "folder" : "file", title ?? name, author, narrator, Math.Round(list.Sum((BookFile f) => f.Duration), 3), list, chapters, coverFile, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
	}

	private static string? Clean(string? s)
	{
		s = s?.Replace("\0", "").Trim();
		if (!string.IsNullOrEmpty(s))
		{
			return s;
		}
		return null;
	}

	private static async Task<Tags> ReadTags(string file)
	{
		Tags t = new Tags();
		string ext = Path.GetExtension(file).ToLowerInvariant();
		try
		{
			bool flag;
			switch (ext)
			{
			case ".m4a":
			case ".m4b":
			case ".mp4":
			case ".aac":
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (!flag)
			{
				goto IL_00f6;
			}
			Mp4Meta.Info m = Mp4Meta.Read(file, wantCover: false);
			if (m == null)
			{
				goto IL_00f6;
			}
			t.Title = m.Title;
			t.Artist = m.Artist;
			t.AlbumArtist = m.AlbumArtist;
			t.Album = m.Album;
			t.Composer = m.Composer;
			t.Duration = m.Duration;
			t.Chapters = m.Chapters;
			goto end_IL_002a;
			IL_00f6:
			if (ext == ".mp3")
			{
				t.Chapters = Id3Chapters.Read(file);
			}
			end_IL_002a:;
		}
		catch (Exception ex)
		{
			Log.Error("Аудиокниги: теги " + file, ex);
		}
		if (Os.IsLinux && (t.Duration <= 0 || t.Title == null) && Os.Has("ffprobe"))
		{
			// Limit local tag reads to files, without following network playlists.
			var probe = Os.Run("ffprobe", ["-v", "error", "-protocol_whitelist", "file", "-show_entries",
				"format=duration:format_tags=title,artist,album_artist,album,composer", "-of", "json", file], 8000);
			if (probe.Exit == 0)
			{
				try
				{
					var format = JsonNode.Parse(probe.Out)?["format"];
					var tags = format?["tags"];
					t.Title ??= tags?["title"]?.ToString();
					t.Artist ??= tags?["artist"]?.ToString();
					t.AlbumArtist ??= tags?["album_artist"]?.ToString();
					t.Album ??= tags?["album"]?.ToString();
					t.Composer ??= tags?["composer"]?.ToString();
					if (t.Duration <= 0 && double.TryParse(format?["duration"]?.ToString(), System.Globalization.CultureInfo.InvariantCulture, out var duration)
						&& double.IsFinite(duration) && duration > 0) t.Duration = duration;
				}
				catch (JsonException) { /* Keep the tags already read from the file. */ }
			}
		}
		if (Os.IsWindows && (t.Duration <= 0.0 || (t.Title == null && t.Album == null)))
		{
			try
			{
				MusicProperties mp = await (await StorageFile.GetFileFromPathAsync(file)).Properties.GetMusicPropertiesAsync();
				if (t.Duration <= 0.0)
				{
					t.Duration = mp.Duration.TotalSeconds;
				}
				Tags tags = t;
				if (tags.Title == null)
				{
					tags.Title = mp.Title;
				}
				tags = t;
				if (tags.Artist == null)
				{
					tags.Artist = mp.Artist;
				}
				tags = t;
				if (tags.AlbumArtist == null)
				{
					tags.AlbumArtist = mp.AlbumArtist;
				}
				tags = t;
				if (tags.Album == null)
				{
					tags.Album = mp.Album;
				}
				tags = t;
				if (tags.Composer == null)
				{
					tags.Composer = mp.Composers.FirstOrDefault();
				}
			}
			catch
			{
			}
		}
		return t;
	}

	public async Task<IResult> Cover(string path, int size)
	{
		path = FileSystemService.CheckPath(path);
		string firstAudio = null;
		if (Directory.Exists(path))
		{
			string img = FindImage(path, null);
			if (img != null)
			{
				return Image(img);
			}
			try
			{
				firstAudio = Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories).Where(IsAudio).OrderBy((string f) => Path.GetRelativePath(path, f), Comparer<string>.Create(Natural))
					.FirstOrDefault();
			}
			catch
			{
			}
			if (firstAudio != null)
			{
				string sub = Path.GetDirectoryName(firstAudio);
				if (sub != null && sub != path)
				{
					string img2 = FindImage(sub, null);
					if (img2 != null)
					{
						return Image(img2);
					}
				}
			}
		}
		else if (File.Exists(path))
		{
			firstAudio = path;
			string img3 = FindImage(Path.GetDirectoryName(path), Path.GetFileNameWithoutExtension(path));
			if (img3 != null)
			{
				return Image(img3);
			}
		}
		if (firstAudio == null)
		{
			return Results.NotFound();
		}
		bool flag;
		switch (Path.GetExtension(firstAudio).ToLowerInvariant())
		{
		case ".m4a":
		case ".m4b":
		case ".mp4":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (flag)
		{
			Mp4Meta.Info m = Mp4Meta.Read(firstAudio, wantCover: true);
			if (m != null)
			{
				byte[] c = m.Cover;
				if (c != null)
				{
					return Results.Bytes(c, m.CoverMime ?? "image/jpeg");
				}
			}
		}
		(byte[], string)? tuple = CoverArt.Read(firstAudio);
		if (tuple.HasValue)
		{
			(byte[], string) art = tuple.GetValueOrDefault();
			return Results.Bytes(art.Item1, art.Item2);
		}
		byte[] png = await icons.Thumbnail(firstAudio, Math.Clamp(size, 64, 512));
		return (png == null) ? Results.NotFound() : Results.Bytes(png, "image/png");
	}

	private static IResult Image(string file)
	{
		return TypedResults.PhysicalFile(file, Path.GetExtension(file).ToLowerInvariant() switch
		{
			".png" => "image/png", 
			".webp" => "image/webp", 
			".bmp" => "image/bmp", 
			_ => "image/jpeg", 
		});
	}

	private static string? FindImage(string dir, string? sameName)
	{
		try
		{
			List<string> imgs = (from f in Directory.EnumerateFiles(dir)
				where ImageExts.Contains(Path.GetExtension(f).ToLowerInvariant())
				select f).ToList();
			if (imgs.Count == 0)
			{
				return null;
			}
			if (sameName != null)
			{
				return imgs.FirstOrDefault((string f) => string.Equals(Path.GetFileNameWithoutExtension(f), sameName, StringComparison.OrdinalIgnoreCase));
			}
			string[] coverNames = CoverNames;
			foreach (string n in coverNames)
			{
				string hit = imgs.FirstOrDefault((string f) => Path.GetFileNameWithoutExtension(f).StartsWith(n, StringComparison.OrdinalIgnoreCase));
				if (hit != null)
				{
					return hit;
				}
			}
			return imgs.OrderByDescending((string f) => new FileInfo(f).Length).First();
		}
		catch
		{
			return null;
		}
	}

	public static IResult Stream(string path)
	{
		string full = FileSystemService.CheckPath(path);
		if (!File.Exists(full) || !IsAudio(full))
		{
			return Results.NotFound();
		}
		string text = Path.GetExtension(full).ToLowerInvariant();
		string text2;
		if (text != null)
		{
			int length = text.Length;
			if (length != 4)
			{
				if (length == 5)
				{
					char c = text[1];
					if (c != 'f')
					{
						if (c == 'o' && text == ".opus")
						{
							goto IL_0142;
						}
					}
					else if (text == ".flac")
					{
						text2 = "audio/flac";
						goto IL_0160;
					}
				}
			}
			else
			{
				switch (text[3])
				{
				case '3':
					break;
				case 'a':
					if (!(text == ".m4a"))
					{
						goto IL_00c6;
					}
					goto IL_013a;
				case 'b':
					if (text == ".m4b")
					{
						goto IL_013a;
					}
					goto IL_015a;
				case 'c':
					if (text == ".aac")
					{
						goto IL_013a;
					}
					goto IL_015a;
				case 'g':
					goto IL_00f6;
				case 'v':
					if (!(text == ".wav"))
					{
						goto IL_015a;
					}
					text2 = "audio/wav";
					goto IL_0160;
				default:
					goto IL_015a;
					IL_013a:
					text2 = "audio/mp4";
					goto IL_0160;
				}
				if (text == ".mp3")
				{
					text2 = "audio/mpeg";
					goto IL_0160;
				}
			}
		}
		goto IL_015a;
		IL_015a:
		text2 = "application/octet-stream";
		goto IL_0160;
		IL_00c6:
		if (text == ".oga")
		{
			goto IL_0142;
		}
		goto IL_015a;
		IL_0142:
		text2 = "audio/ogg";
		goto IL_0160;
		IL_00f6:
		if (text == ".ogg")
		{
			goto IL_0142;
		}
		goto IL_015a;
		IL_0160:
		string type = text2;
		return TypedResults.PhysicalFile(full, type, null, null, null, enableRangeProcessing: true);
	}

	public static void Map(RouteGroupBuilder api)
	{
		api.MapPost338("/audiobooks/add", (Func<AddBody, AudiobookService, HttpContext, Task<List<JsonObject>>>)(async (AddBody b, AudiobookService s, HttpContext ctx) => await s.Add(b.Paths ?? new List<string>(), ctx.RequestAborted)));
		api.MapPost339("/audiobooks/{id}/rescan", (Func<string, AudiobookService, HttpContext, Task<JsonObject>>)(async (string id, AudiobookService s, HttpContext ctx) => await s.Rescan(id, ctx.RequestAborted)));
		api.MapGet340("/audiobooks/cover", (Func<string, int?, AudiobookService, HttpContext, Task<IResult>>)(async (string path, int? size, AudiobookService s, HttpContext ctx) =>
		{
			ctx.Response.Headers.CacheControl = "private, max-age=600";
			return await s.Cover(path, size ?? 320);
		}));
		api.MapGet131("/audiobooks/stream", (Func<string, IResult>)((string path) => Stream(path)));
	}
}
