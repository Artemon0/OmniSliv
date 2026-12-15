using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using OmniDesk.Core;

namespace OmniDesk.Services.Media;

public sealed class KaraokeService(AppPaths paths)
{
	private struct PropKey(Guid fmtid, uint pid)
	{
		public Guid Fmtid = fmtid;

		public uint Pid = pid;
	}

	private struct PropVariant
	{
		public ushort Vt;

		public ushort R1;

		public ushort R2;

		public ushort R3;

		public nint P1;

		public nint P2;
	}

	[ComImport]
	[Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99")]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	private interface IPropertyStore
	{
		[PreserveSig]
		int GetCount(out uint count);

		[PreserveSig]
		int GetAt(uint index, out PropKey key);

		[PreserveSig]
		int GetValue(ref PropKey key, ref PropVariant value);

		[PreserveSig]
		int SetValue(ref PropKey key, ref PropVariant value);

		[PreserveSig]
		int Commit();
	}

	private sealed class Cand
	{
		public string Id = "";

		public string Source = "";

		public string Artist = "";

		public string Title = "";

		public string Kind = "exact";

		public string? Album;

		public string? Synced;

		public string? Plain;

		public string? Note;

		public double Duration;

		public double Scale = 1.0;

		public double Score;

		public bool Instrumental;

		public JsonObject ToJson()
		{
			return new JsonObject
			{
				["id"] = Id,
				["source"] = Source,
				["artist"] = Artist,
				["title"] = Title,
				["album"] = Album,
				["duration"] = Duration,
				["kind"] = Kind,
				["note"] = Note,
				["scale"] = Scale,
				["score"] = Math.Round(Score),
				["instrumental"] = Instrumental,
				["synced"] = Synced,
				["plain"] = Plain
			};
		}

		public static Cand FromJson(JsonObject o)
		{
			return new Cand
			{
				Id = (o.Str("id") ?? ""),
				Source = (o.Str("source") ?? ""),
				Artist = (o.Str("artist") ?? ""),
				Title = (o.Str("title") ?? ""),
				Album = o.Str("album"),
				Duration = (o["duration"]?.GetValue<double>() ?? 0.0),
				Kind = (o.Str("kind") ?? "exact"),
				Note = o.Str("note"),
				Scale = (o["scale"]?.GetValue<double>() ?? 1.0),
				Score = (o["score"]?.GetValue<double>() ?? 0.0),
				Instrumental = (o["instrumental"]?.GetValue<bool>() ?? false),
				Synced = o.Str("synced"),
				Plain = o.Str("plain")
			};
		}

		public JsonObject Meta()
		{
			return new JsonObject
			{
				["id"] = Id,
				["source"] = Source,
				["artist"] = Artist,
				["title"] = Title,
				["album"] = Album,
				["duration"] = Math.Round(Duration, 1),
				["kind"] = Kind,
				["note"] = Note,
				["synced"] = Synced != null,
				["words"] = Synced?.Contains('<') ?? false,
				["instrumental"] = Instrumental
			};
		}
	}

	private sealed record Variant(string Label, bool Tempo, int Speed);

	private sealed class Query
	{
		public string Artist = "";

		public string Title = "";

		public string BaseTitle = "";

		public Variant? Variant;

		public double Duration;

		private static readonly Regex Feat = new Regex("^(feat\\.?|ft\\.?|featuring|with|prod\\.?( by)?|при уч\\.?|при участии|уч\\.)\\s", RegexOptions.IgnoreCase);

		private static readonly Regex Tempo = new Regex("slow|reverb|sped|speed ?up|nightcore|daycore|замедл|ускор", RegexOptions.IgnoreCase);

		private static readonly Regex Noise = new Regex("remaster|radio edit|original mix|explicit|clean|official|lyric|audio|video|visuali[sz]er|clip|клип|^hq$|^hd$|4k|mono|stereo|bonus|deluxe|single version|album version|\\.(ru|com|net|fm|org|me|cc|io|su|biz|info)\\b|^\\d{4}$|премьера|текст", RegexOptions.IgnoreCase);

		private static readonly Regex Strong = new Regex("remix|rmx|bootleg|flip|\\bvip\\b|rework|cover|acoustic|live|кавер|ремикс|акустик|mashup|мэшап|instrumental|piano", RegexOptions.IgnoreCase);

		private static readonly Regex Version = new Regex("remix|rmx|\\bmix\\b|edit|bootleg|flip|\\bvip\\b|rework|cover|acoustic|live|version|piano|instrumental|кавер|ремикс|акустик|концерт|версия|mashup|мэшап|bass boost|8d", RegexOptions.IgnoreCase);

		private static readonly Regex Group = new Regex("\\s*[\\(\\[\\{【]([^\\)\\]\\}】]*)[\\)\\]\\}】]");

		private static readonly Regex DashTail = new Regex("\\s+[-–—]\\s+([^-–—]+)$");

		public static Query From(string artist, string title, double duration)
		{
			Query q = new Query
			{
				Duration = duration
			};
			artist = Regex.Replace(artist, "\\s+(feat\\.?|ft\\.?|featuring)\\s.*$", "", RegexOptions.IgnoreCase).Trim();
			q.Artist = artist;
			string basePart;
			string t = (basePart = title.Trim());
			List<string> keep = new List<string>();
			Variant v = null;
			foreach (Match m in Group.Matches(t))
			{
				Consider(m.Groups[1].Value, () =>
				{
					basePart = basePart.Replace(m.Value, " ");
				});
			}
			Match dm = DashTail.Match(basePart);
			if (dm.Success && (Version.IsMatch(dm.Groups[1].Value) || Tempo.IsMatch(dm.Groups[1].Value) || Noise.IsMatch(dm.Groups[1].Value) || Feat.IsMatch(dm.Groups[1].Value)))
			{
				Consider(dm.Groups[1].Value, () =>
				{
					basePart = basePart.Substring(0, dm.Index);
				});
			}
			basePart = Regex.Replace(basePart, "\\s+(feat\\.?|ft\\.?|featuring)\\s.*$", "", RegexOptions.IgnoreCase);
			basePart = Regex.Replace(basePart, "\\s+", " ").Trim();
			basePart = Regex.Replace(basePart, "\\s*[-–—]+$", "").Trim();
			if (basePart.Length == 0)
			{
				basePart = t;
			}
			q.BaseTitle = basePart;
			q.Variant = v;
			q.Title = ((v != null) ? (basePart + " (" + v.Label + ")") : basePart);
			return q;
			void Consider(string g, Action remove)
			{
				string s = g.Trim();
				if (s.Length == 0 || Feat.IsMatch(s) || (Noise.IsMatch(s) && !Strong.IsMatch(s) && !Tempo.IsMatch(s)))
				{
					remove();
				}
				else if (Tempo.IsMatch(s))
				{
					if ((object)v == null)
					{
						v = new Variant(s, Tempo: true, Regex.IsMatch(s, "sped|speed|nightcore|ускор", RegexOptions.IgnoreCase) ? 1 : (-1));
					}
					keep.Add(s);
					remove();
				}
				else if (Version.IsMatch(s))
				{
					if ((object)v == null)
					{
						v = new Variant(s, Tempo: false, 0);
					}
					keep.Add(s);
					remove();
				}
			}
		}

		public static Query FromNowPlaying(string key, double duration)
		{
			bool browser = key.StartsWith("npb:", StringComparison.Ordinal);
			string text = key;
			int num = (browser ? 4 : 3);
			string body = text.Substring(num, text.Length - num);
			int nl = body.IndexOf('\n');
			string artist = ((nl >= 0) ? body.Substring(0, nl) : "");
			string text2;
			if (nl < 0)
			{
				text2 = body;
			}
			else
			{
				text = body;
				num = nl + 1;
				text2 = text.Substring(num, text.Length - num);
			}
			string title = text2.Trim();
			artist = Regex.Replace(artist, "(\\s*-\\s*Topic|\\s*VEVO|\\s+Official( Channel)?)\\s*$", "", RegexOptions.IgnoreCase).Trim();
			Match m = Regex.Match(title, "^(.+?)\\s+[-–—]\\s+(.+)$");
			if (m.Success)
			{
				string head = m.Groups[1].Value;
				string tail = Group.Replace(m.Groups[2].Value, " ").Trim();
				bool tailIsTag = tail.Length == 0 || Version.IsMatch(tail) || Tempo.IsMatch(tail) || Noise.IsMatch(tail);
				if ((artist.Length > 0 && (Flat(head).Contains(Flat(artist)) || Flat(artist).Contains(Flat(head)))) || artist.Length == 0 || (browser && !tailIsTag))
				{
					return FromFileName(title, duration);
				}
			}
			return From(artist, title, duration);
			static string Flat(string x)
			{
				return Norm(x).Replace(" ", "");
			}
		}

		public static Query FromFileName(string name, double duration)
		{
			string s = name.Replace('_', ' ');
			s = Regex.Replace(s, "^\\s*\\d{1,3}\\s*[.\\-–)]\\s*", "");
			s = Regex.Replace(s, "\\s+", " ").Trim();
			Match m = Regex.Match(s, "^(.+?)\\s+[-–—]\\s+(.+)$");
			if (!m.Success)
			{
				return From("", s, duration);
			}
			return From(m.Groups[1].Value, m.Groups[2].Value, duration);
		}

		public static string SearchArtist(string a)
		{
			return Regex.Split(a, "\\s*(,|;|•|\\bfeat\\.?|\\bft\\.?)\\s*", RegexOptions.IgnoreCase)[0].Trim();
		}

		public static string[] Artists(string a)
		{
			return (from x in Regex.Split(a, "\\s*(?:,|;|&|\\bx\\b|\\bи\\b|\\band\\b|\\bfeat\\.?|\\bft\\.?|\\bwith\\b|•)\\s*", RegexOptions.IgnoreCase)
				select x.Trim() into x
				where x.Length > 0
				select x).ToArray();
		}

		public static string MainArtist(string a)
		{
			return Regex.Split(a, "\\s*(,|;|&|\\bx\\b|\\bи\\b|\\band\\b|\\bfeat\\.?|\\bft\\.?|\\bwith\\b|•)\\s*", RegexOptions.IgnoreCase)[0].Trim();
		}

		public JsonObject ToJson()
		{
			return new JsonObject
			{
				["artist"] = Artist,
				["title"] = Title,
				["baseTitle"] = BaseTitle,
				["duration"] = Duration,
				["variant"] = ((Variant == null) ? null : new JsonObject
				{
					["label"] = Variant.Label,
					["tempo"] = Variant.Tempo,
					["speed"] = Variant.Speed
				})
			};
		}
	}

	private readonly string _dir = paths.Sub("lyrics");

	private static readonly TimeSpan RetryNotFound = TimeSpan.FromDays(3);

	private static readonly SemaphoreSlim Gate = new SemaphoreSlim(1, 1);

	private const int RulesVersion = 3;

	private static readonly string[] VariantWords = new string[15]
	{
		"remix", "rmx", "mix", "edit", "version", "rework", "bootleg", "flip", "vip", "the",
		"official", "extended", "club", "ремикс", "версия"
	};

	private static readonly PropKey PkTitle = new PropKey(new Guid("F29F85E0-4FF9-1068-AB91-08002B27B3D9"), 2u);

	private static readonly PropKey PkArtist = new PropKey(new Guid("56A3372E-CE9C-11D2-9F0E-006097C686F6"), 2u);

	private static readonly PropKey PkAlbumArtist = new PropKey(new Guid("56A3372E-CE9C-11D2-9F0E-006097C686F6"), 13u);

	private static string Resolve(string path)
	{
		if (!IsNp(path))
		{
			return FileSystemService.CheckPath(path);
		}
		return path.Trim();
	}

	private static bool IsNp(string path)
	{
		if (!path.StartsWith("np:", StringComparison.Ordinal))
		{
			return path.StartsWith("npb:", StringComparison.Ordinal);
		}
		return true;
	}

	public async Task<JsonObject> Lyrics(string path, double duration, bool force, string? artist, string? title, CancellationToken ct)
	{
		string full = Resolve(path);
		string file = CacheFile(full);
		JsonObject doc = Read(file);
		bool custom = !string.IsNullOrWhiteSpace(artist) || !string.IsNullOrWhiteSpace(title);
		long age = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - (doc?["fetchedAt"]?.GetValue<long>()).GetValueOrDefault();
		if (((doc == null) | force | custom) || ((doc["retry"]?.GetValue<bool>() ?? false) && age > 60000))
		{
			goto IL_01c2;
		}
		if ((doc["v"]?.GetValue<int>() ?? 1) < 3)
		{
			JsonNode? jsonNode = doc["manual"];
			if (jsonNode == null || !jsonNode.GetValue<bool>())
			{
				goto IL_01c2;
			}
		}
		int num = ((((doc["candidates"] as JsonArray)?.Count ?? 0) == 0 && doc["custom"] == null && (double)(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - (doc["fetchedAt"]?.GetValue<long>() ?? 0)) > RetryNotFound.TotalMilliseconds) ? 1 : 0);
		goto IL_01c3;
		IL_01c3:
		bool stale = (byte)num != 0;
		if (doc != null && duration > 0.0 && (doc["duration"]?.GetValue<double>() ?? 0.0) <= 0.0)
		{
			doc["duration"] = duration;
		}
		if (!stale)
		{
			return Build(doc);
		}
		Query q;
		if (custom)
		{
			q = Query.From(artist ?? "", title ?? "", duration);
		}
		else if (IsNp(full))
		{
			q = Query.FromNowPlaying(full, duration);
		}
		else
		{
			(string? artist, string? title) tuple = ReadTags(full);
			string ta = tuple.artist;
			string tt = tuple.title;
			q = ((!string.IsNullOrWhiteSpace(tt)) ? Query.From(ta ?? "", tt, duration) : Query.FromFileName(Path.GetFileNameWithoutExtension(full), duration));
		}
		List<Cand> cands = new List<Cand>();
		string lrc = (IsNp(full) ? null : SidecarLrc(full));
		if (lrc != null)
		{
			cands.Add(new Cand
			{
				Id = "file",
				Source = "Файл .lrc рядом с треком",
				Artist = q.Artist,
				Title = q.Title,
				Duration = duration,
				Synced = lrc,
				Kind = "exact",
				Score = 5000.0
			});
		}
		await Gate.WaitAsync(ct);
		bool failed = false;
		try
		{
			var (found, f) = await Search(q, ct);
			cands.AddRange(found);
			failed = f;
		}
		finally
		{
			Gate.Release();
		}
		JsonArray obj = doc?["candidates"] as JsonArray;
		List<Cand> old = ((obj != null) ? (from c in obj.OfType<JsonObject>().Select(Cand.FromJson)
			where c.Id != "file"
			select c).ToList() : null) ?? new List<Cand>();
		if (!cands.Any((Cand c) => c.Synced != null) && old.Any((Cand c) => c.Synced != null))
		{
			PreferByDuration(q, old);
			cands = (from c in cands.Concat(old.Where((Cand o) => cands.All((Cand c) => c.Id != o.Id)))
				orderby c.Score descending
				select c).ToList();
			failed = true;
		}
		if (doc == null)
		{
			doc = new JsonObject();
		}
		doc["path"] = full;
		doc["duration"] = ((duration > 0.0) ? duration : (doc["duration"]?.GetValue<double>() ?? 0.0));
		doc["query"] = q.ToJson();
		doc["candidates"] = new JsonArray(((IEnumerable<Cand>)cands).Select((Func<Cand, JsonNode>)((Cand c) => c.ToJson())).ToArray());
		doc["fetchedAt"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
		if (failed)
		{
			doc["retry"] = true;
		}
		else
		{
			doc.Remove("retry");
		}
		doc["v"] = 3;
		string chosen = doc.Str("chosen");
		if (!(chosen == "user") && (!(doc["manual"]?.GetValue<bool>() ?? false) || !cands.Any((Cand c) => c.Id == chosen)))
		{
			doc["chosen"] = cands.FirstOrDefault()?.Id;
			doc.Remove("manual");
		}
		Write(file, doc);
		return Build(doc);
		IL_01c2:
		num = 1;
		goto IL_01c3;
	}

	public JsonObject Choose(string path, string id)
	{
		string file = CacheFile(Resolve(path));
		JsonObject doc = Read(file) ?? throw new ApiException("Сначала найдите текст");
		bool num;
		if (!(id == "user"))
		{
			JsonArray obj = doc["candidates"] as JsonArray;
			if (obj == null)
			{
				goto IL_0083;
			}
			num = obj.Any((JsonNode c) => c?.Str("id") == id);
		}
		else
		{
			num = doc["custom"] != null;
		}
		if (num)
		{
			doc["chosen"] = id;
			doc["manual"] = true;
			Write(file, doc);
			return Build(doc);
		}
		goto IL_0083;
		IL_0083:
		throw new ApiException("Такого варианта нет");
	}

	public JsonObject Custom(string path, string? text, double duration)
	{
		string full = Resolve(path);
		string file = CacheFile(full);
		JsonObject doc = Read(file) ?? new JsonObject
		{
			["path"] = full,
			["candidates"] = new JsonArray(),
			["fetchedAt"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
		};
		if (duration > 0.0)
		{
			doc["duration"] = duration;
		}
		if (string.IsNullOrWhiteSpace(text))
		{
			doc.Remove("custom");
			if (doc.Str("chosen") == "user")
			{
				string before = doc.Str("chosenBefore");
				JsonArray obj = doc["candidates"] as JsonArray;
				List<string> ids = ((obj != null) ? obj.Select((JsonNode c) => c?.Str("id")).ToList() : null) ?? new List<string>();
				doc["chosen"] = ((before != null && ids.Contains(before)) ? before : ids.FirstOrDefault());
			}
		}
		else
		{
			if (text.Length > 200000)
			{
				throw new ApiException("Слишком длинный текст");
			}
			doc["custom"] = text.Replace("\r\n", "\n");
			string prev = doc.Str("chosen");
			if (prev != null && prev != "user")
			{
				doc["chosenBefore"] = prev;
			}
			doc["chosen"] = "user";
		}
		Write(file, doc);
		return Build(doc);
	}

	public object Offset(string path, double offset)
	{
		string full = Resolve(path);
		string file = CacheFile(full);
		JsonObject doc = Read(file) ?? new JsonObject
		{
			["path"] = full,
			["candidates"] = new JsonArray()
		};
		doc["offset"] = Math.Round(Math.Clamp(offset, -30.0, 30.0), 2);
		Write(file, doc);
		return new
		{
			ok = true,
			offset = doc["offset"].GetValue<double>()
		};
	}

	private string CacheFile(string fullPath)
	{
		string hash = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(fullPath.ToLowerInvariant()))).ToLowerInvariant();
		return Path.Combine(_dir, hash + ".json");
	}

	private static JsonObject? Read(string file)
	{
		try
		{
			return File.Exists(file) ? (JsonNode.Parse(File.ReadAllText(file)) as JsonObject) : null;
		}
		catch (Exception ex)
		{
			Log.Error("Караоке: повреждён кэш " + file, ex);
			return null;
		}
	}

	private static void Write(string file, JsonObject doc)
	{
		string tmp = file + ".tmp";
		File.WriteAllText(tmp, doc.ToJsonString(Json.Options));
		File.Move(tmp, file, overwrite: true);
	}

	private static JsonObject Build(JsonObject doc)
	{
		double duration = doc["duration"]?.GetValue<double>() ?? 0.0;
		List<Cand> cands = ((doc["candidates"] as JsonArray) ?? new JsonArray()).OfType<JsonObject>().Select(Cand.FromJson).ToList();
		string chosen = doc.Str("chosen");
		JsonArray list = new JsonArray(((IEnumerable<Cand>)cands).Select((Func<Cand, JsonNode>)((Cand cand) => cand.Meta())).ToArray());
		string custom = doc.Str("custom");
		if (custom != null)
		{
			list.Add(new JsonObject
			{
				["id"] = "user",
				["source"] = "Свой текст",
				["title"] = "Вставленный вручную",
				["synced"] = LrcParser.HasTimes(custom),
				["kind"] = "exact"
			});
		}
		JsonObject lyrics = null;
		if (chosen == "user" && custom != null)
		{
			lyrics = Parsed(LrcParser.HasTimes(custom) ? custom : null, LrcParser.HasTimes(custom) ? null : custom, 1.0, duration, "user", "exact", null);
		}
		else
		{
			Cand c = cands.FirstOrDefault((Cand cand) => cand.Id == chosen);
			if (c != null)
			{
				lyrics = Parsed(c.Synced, c.Plain, c.Scale, duration, c.Id, c.Kind, c.Note);
			}
		}
		return new JsonObject
		{
			["found"] = lyrics != null,
			["query"] = doc["query"]?.DeepClone(),
			["chosen"] = ((lyrics != null) ? chosen : null),
			["candidates"] = list,
			["offset"] = doc["offset"]?.GetValue<double>() ?? 0.0,
			["retry"] = doc["retry"]?.GetValue<bool>() ?? false,
			["lyrics"] = lyrics
		};
	}

	private static JsonObject? Parsed(string? synced, string? plain, double scale, double duration, string id, string kind, string? note)
	{
		List<LrcParser.Line> lines;
		bool isSynced;
		if (!string.IsNullOrWhiteSpace(synced) && (lines = LrcParser.Parse(synced, scale)).Count > 0)
		{
			isSynced = true;
		}
		else
		{
			if (string.IsNullOrWhiteSpace(plain))
			{
				return null;
			}
			lines = LrcParser.Plain(plain, duration);
			isSynced = false;
		}
		if (lines.Count == 0)
		{
			return null;
		}
		return new JsonObject
		{
			["id"] = id,
			["kind"] = kind,
			["note"] = note,
			["synced"] = isSynced,
			["wordSynced"] = isSynced && lines.Any((LrcParser.Line l) => l.WordTimed),
			["scale"] = Math.Round(scale, 4),
			["lines"] = new JsonArray(((IEnumerable<LrcParser.Line>)lines).Select((Func<LrcParser.Line, JsonNode>)((LrcParser.Line l) => new JsonObject
			{
				["t"] = Math.Round(l.Start, 3),
				["e"] = Math.Round(l.End, 3),
				["words"] = new JsonArray(((IEnumerable<LrcParser.Word>)l.Words).Select((Func<LrcParser.Word, JsonNode>)((LrcParser.Word w) =>
				{
					_003C_003Ey__InlineArray3<JsonNode> buffer = default;
					buffer[0] = Math.Round(w.Start, 3);
					buffer[1] = Math.Round(w.End, 3);
					buffer[2] = w.Text;
					return new JsonArray(buffer);
				})).ToArray())
			})).ToArray())
		};
	}

	private async Task<(List<Cand> cands, bool failed)> Search(Query q, CancellationToken ct)
	{
		List<JsonObject> raw = new List<JsonObject>();
		bool failed = false;
		int n = 0;
		string sa = Query.SearchArtist(q.Artist);
		if (sa.Length > 0)
		{
			n = await Step($"{"https://lrclib.net/api/"}search?artist_name={E(sa)}&track_name={E(q.Title)}");
		}
		if (n == 0)
		{
			n = await Step("https://lrclib.net/api/search?q=" + E((sa + " " + q.Title).Trim()));
		}
		if (n == 0 && sa.Length > 0)
		{
			await Step("https://lrclib.net/api/search?track_name=" + E(q.Title));
		}
		if (q.Variant != null)
		{
			int num = ((sa.Length > 0) ? (await Step($"{"https://lrclib.net/api/"}search?artist_name={E(sa)}&track_name={E(q.BaseTitle)}")) : 0);
			int m = num;
			if (m == 0)
			{
				m = await Step("https://lrclib.net/api/search?q=" + E((sa + " " + q.BaseTitle).Trim()));
			}
			if (m == 0 && sa.Length > 0)
			{
				await Step("https://lrclib.net/api/search?track_name=" + E(q.BaseTitle));
			}
		}
		List<Cand> cands = new List<Cand>();
		foreach (JsonObject r in raw.DistinctBy((JsonObject jsonObject) => jsonObject["id"]?.ToString()))
		{
			Cand c = Classify(q, "lrc" + r["id"], "LRCLIB", r.Str("artistName") ?? "", r.Str("trackName") ?? "", r.Str("albumName"), r["duration"]?.GetValue<double>() ?? 0.0, r.Str("syncedLyrics"), r.Str("plainLyrics"), r["instrumental"]?.GetValue<bool>() ?? false);
			if (c != null)
			{
				cands.Add(c);
			}
		}
		if (!cands.Any((Cand cand) => cand.Synced != null && cand.Kind == "exact" && Fits(cand)))
		{
			var (ne, neFailed) = await NetEase(q, ct);
			cands.AddRange(ne);
			failed |= neFailed && cands.Count == 0;
		}
		if (cands.Count == 0)
		{
			List<Cand> list = cands;
			list.AddRange(await LyricsOvh(q, ct));
		}
		PreferByDuration(q, cands);
		foreach (Cand c2 in cands)
		{
			c2.Score += Math.Min(8, Enumerable.Count(cands, (Cand o) => o.Kind == c2.Kind && Math.Abs(o.Duration - c2.Duration) < 2.0)) * 8;
		}
		return (cands: (from cand in cands
			where cand.Score > -5000.0
			orderby cand.Score descending
			select cand).Take(30).ToList(), failed: failed);
		static string E(string s)
		{
			return Uri.EscapeDataString(s);
		}
		bool Fits(Cand cand)
		{
			if (!(q.Duration <= 0.0) && !(cand.Duration <= 0.0))
			{
				return Math.Abs(cand.Duration - q.Duration) <= 3.0;
			}
			return true;
		}
		async Task Lrclib(string url)
		{
			for (int attempt = 0; attempt < 2; attempt++)
			{
				try
				{
					JsonNode j = await Http.GetJson(url, ct);
					List<JsonObject> found;
					if (j is JsonArray a)
					{
						found = (from x in a.OfType<JsonObject>()
							select (JsonObject)x.DeepClone()).ToList();
					}
					else
					{
						found = ((j is JsonObject o && o["id"] != null) ? new List<JsonObject>(1) { (JsonObject)o.DeepClone() } : new List<JsonObject>());
					}
					lock (raw)
					{
						raw.AddRange(found);
						break;
					}
				}
				catch (ApiException ex) when (ex.Message.StartsWith("HTTP 404"))
				{
					break;
				}
				catch (Exception ex2) when (!ct.IsCancellationRequested)
				{
					if (attempt != 1)
					{
						await Task.Delay(ex2.Message.StartsWith("HTTP 429") ? 2500 : 1000, ct);
					}
					else
					{
						failed = true;
						Log.Info("Караоке: LRCLIB недоступен (" + ex2.Message + ")");
					}
				}
			}
		}
		async Task<int> Step(string url)
		{
			int before;
			lock (raw)
			{
				before = raw.Count;
			}
			await Lrclib(url);
			lock (raw)
			{
				return raw.Count - before;
			}
		}
	}

	private static void PreferByDuration(Query q, List<Cand> cands)
	{
		if (q.Duration <= 0.0)
		{
			return;
		}
		bool exactFits = cands.Any((Cand cand) => cand.Kind == "exact" && cand.Synced != null && Math.Abs(cand.Duration - q.Duration) <= 3.0);
		foreach (Cand c in cands.Where((Cand cand) => cand.Kind != "exact" && cand.Duration > 0.0 && Math.Abs(cand.Duration - q.Duration) <= 1.5 && !cand.Instrumental))
		{
			if (!exactFits)
			{
				c.Kind = "exact";
				c.Note = "Версия определена по длительности: " + c.Title;
				c.Score += 1200.0;
			}
		}
		foreach (Cand c2 in cands.Where((Cand cand) => cand.Kind == "exact" && cand.Note == null && cand.Duration > 0.0 && Math.Abs(cand.Duration - q.Duration) > 3.0))
		{
			c2.Note = $"Длительность отличается на {Math.Abs(c2.Duration - q.Duration):0} с — текст может спешить или отставать. Поправьте сдвигом или выберите другой вариант";
		}
	}

	private static Cand? Classify(Query q, string id, string source, string artist, string title, string? album, double dur, string? synced, string? plain, bool instrumental)
	{
		if (string.IsNullOrWhiteSpace(synced) && string.IsNullOrWhiteSpace(plain) && !instrumental)
		{
			return null;
		}
		Query cq = Query.From(artist, title, dur);
		if (!TitleMatch(q.BaseTitle, cq.BaseTitle))
		{
			return null;
		}
		Cand c = new Cand
		{
			Id = id,
			Source = source,
			Artist = artist,
			Title = title,
			Album = album,
			Duration = dur,
			Synced = NullIfEmpty(synced),
			Plain = NullIfEmpty(plain),
			Instrumental = instrumental
		};
		double score = 0.0;
		bool artistOk = q.Artist.Length == 0 || ArtistMatch(q.Artist, artist);
		double ddArtist = ((q.Duration > 0.0 && dur > 0.0) ? Math.Abs(q.Duration - dur) : double.MaxValue);
		if (!artistOk && ddArtist > 3.0)
		{
			return null;
		}
		if (!artistOk)
		{
			score -= 300.0;
		}
		else if (q.Artist.Length > 0)
		{
			score += 200.0;
		}
		double dd = ((q.Duration > 0.0 && dur > 0.0) ? Math.Abs(q.Duration - dur) : 0.0);
		Variant mine = q.Variant;
		Variant theirs = cq.Variant;
		if (mine == null)
		{
			if (theirs == null)
			{
				c.Kind = "exact";
				score += 1000.0 - Math.Min(dd, 60.0) * 15.0;
			}
			else
			{
				if (theirs.Tempo && q.Duration > 0.0 && dur > 0.0)
				{
					double num = q.Duration / dur;
					if (num > 0.55 && num < 1.8)
					{
						c.Kind = "other";
						c.Scale = q.Duration / dur;
						c.Note = $"Текст версии «{theirs.Label}», тайминги пересчитаны под этот трек (×{c.Scale.ToString("0.00", CultureInfo.GetCultureInfo("ru-RU"))})";
						score += 450.0;
						goto IL_04d6;
					}
				}
				c.Kind = "other";
				c.Note = "Другая версия: " + theirs.Label;
				score += 100.0 - Math.Min(dd, 60.0) * 5.0;
			}
		}
		else if (theirs != null && SameVariant(mine, theirs))
		{
			c.Kind = "exact";
			score += 1100.0 - Math.Min(dd, 60.0) * 15.0;
		}
		else if (theirs == null)
		{
			c.Kind = "original";
			if (mine.Tempo && q.Duration > 0.0 && dur > 0.0)
			{
				double ratio = q.Duration / dur;
				if (ratio > 0.55 && ratio < 1.8)
				{
					c.Scale = ratio;
					c.Note = $"Текст оригинала, тайминги пересчитаны под {mine.Label} (×{ratio.ToString("0.00", CultureInfo.GetCultureInfo("ru-RU"))})";
					score += 700.0;
				}
				else
				{
					c.Note = "Текст оригинала (длительность сильно отличается — тайминги могут не совпасть)";
					score += 300.0;
				}
			}
			else
			{
				c.Note = "Текст оригинала — для этого ремикса текст не найден" + ((dd > 5.0) ? ", тайминги могут не совпадать" : "");
				score += 600.0 - Math.Min(dd, 60.0) * 4.0;
			}
		}
		else
		{
			c.Kind = "other";
			c.Note = "Другая версия: " + theirs.Label;
			score += 50.0;
		}
		goto IL_04d6;
		IL_04d6:
		if (c.Synced != null)
		{
			score += 300.0;
		}
		int rows = (c.Synced ?? c.Plain ?? "").Split('\n').Count((string l) => Regex.Replace(l, "\\[[^\\]]*\\]|<[^>]*>", "").Trim().Length > 0);
		if (!instrumental && rows < 6)
		{
			score -= 900.0;
		}
		if (c.Synced != null && c.Synced.Contains('<'))
		{
			score += 50.0;
		}
		if (instrumental)
		{
			score -= 2000.0;
			c.Note = "Инструментал — без слов";
		}
		c.Score = score;
		return c;
	}

	private static string? NullIfEmpty(string? s)
	{
		if (!string.IsNullOrWhiteSpace(s))
		{
			return s;
		}
		return null;
	}

	private static bool TitleMatch(string a, string b)
	{
		a = Norm(a);
		b = Norm(b);
		if (a.Length == 0 || b.Length == 0)
		{
			return false;
		}
		if (a == b)
		{
			return true;
		}
		if (Math.Min(a.Length, b.Length) >= 4 && (a.Contains(b) || b.Contains(a)))
		{
			return Math.Abs(a.Length - b.Length) <= Math.Max(6, Math.Min(a.Length, b.Length) / 2);
		}
		return false;
	}

	private static bool ArtistMatch(string a, string b)
	{
		string[] array = Query.Artists(a);
		foreach (string x in array)
		{
			string[] array2 = Query.Artists(b);
			foreach (string y in array2)
			{
				string fx = Flat(x);
				string fy = Flat(y);
				if (fx.Length != 0 && fy.Length != 0 && (fx.Contains(fy) || fy.Contains(fx) || (Tokens(x).SetEquals(Tokens(y)) && Tokens(x).Count > 0)))
				{
					return true;
				}
			}
		}
		return false;
		static string Flat(string s)
		{
			return Norm(s).Replace(" ", "");
		}
		static HashSet<string> Tokens(string s)
		{
			return Norm(s).Split(' ').Where((string t) =>
			{
				bool flag = t.Length >= 3;
				bool flag2 = flag;
				if (flag2)
				{
					bool flag3;
					switch (t)
					{
					case "the":
					case "and":
					case "feat":
					case "with":
					case "lil":
						flag3 = true;
						break;
					default:
						flag3 = false;
						break;
					}
					flag2 = !flag3;
				}
				return flag2;
			}).ToHashSet();
		}
	}

	private static bool SameVariant(Variant a, Variant b)
	{
		if (a.Tempo != b.Tempo)
		{
			return false;
		}
		if (a.Tempo)
		{
			return a.Speed == b.Speed;
		}
		HashSet<string> wa = Words(a.Label);
		HashSet<string> wb = Words(b.Label);
		HashSet<string> na = wa.Except(VariantWords).ToHashSet();
		HashSet<string> nb = wb.Except(VariantWords).ToHashSet();
		if (na.Count == 0 || nb.Count == 0)
		{
			return wa.Intersect(wb).Any();
		}
		return na.Overlaps(nb);
	}

	private static HashSet<string> Words(string s)
	{
		return Norm(s).Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
	}

	public static string Norm(string s)
	{
		string d = s.ToLowerInvariant().Replace('ё', 'е').Normalize(NormalizationForm.FormD);
		StringBuilder sb = new StringBuilder(d.Length);
		string text = d;
		foreach (char ch in text)
		{
			UnicodeCategory cat = CharUnicodeInfo.GetUnicodeCategory(ch);
			if (cat != UnicodeCategory.NonSpacingMark)
			{
				sb.Append(char.IsLetterOrDigit(ch) ? ch : ' ');
			}
		}
		return Regex.Replace(sb.ToString(), "\\s+", " ").Trim();
	}

	private static async Task<(List<Cand> cands, bool failed)> NetEase(Query q, CancellationToken ct)
	{
		List<Cand> res = new List<Cand>();
		bool failed = false;
		string[] array = ((!(q.Variant != null)) ? new string[1] { q.Title } : new string[2] { q.Title, q.BaseTitle });
		foreach (string title in array)
		{
			try
			{
				JsonNode s = await Http.GetJson("https://music.163.com/api/search/get?s=" + Uri.EscapeDataString((Query.SearchArtist(q.Artist) + " " + title).Trim()) + "&type=1&limit=6", ct, NeteaseHeaders);
				JsonArray obj = s["result"]?["songs"] as JsonArray;
				List<JsonObject> songs = ((obj != null) ? obj.OfType<JsonObject>().ToList() : null) ?? new List<JsonObject>();
				if (songs.Count == 0 || songs.Count > 6)
				{
					failed = true;
					Log.Info("Караоке: NetEase не дал результатов (" + Http.Trim(s.ToJsonString(), 120) + ")");
					break;
				}
				List<(JsonObject, string, string, string, double)> picked = (from jsonObject in songs
					select (song: jsonObject, id: jsonObject["id"]?.ToString(), artist: string.Join(", ", ((jsonObject["artists"] as JsonArray) ?? new JsonArray()).Select((JsonNode a) => a?.Str("name")).OfType<string>()), name: jsonObject.Str("name") ?? "", dur: (jsonObject["duration"]?.GetValue<double>() ?? 0.0) / 1000.0) into x
					where x.id != null && res.All((Cand r) => r.Id != "ne" + x.id) && TitleMatch(q.BaseTitle, Query.From(x.artist, x.name, x.dur).BaseTitle)
					orderby (!(q.Duration > 0.0)) ? 0.0 : Math.Abs(x.dur - q.Duration)
					select x).Take(3).ToList();
				foreach (var item in picked)
				{
					JsonObject song = item.Item1;
					string id = item.Item2;
					string artist = item.Item3;
					string name = item.Item4;
					double dur = item.Item5;
					JsonNode l = await Http.GetJson("https://music.163.com/api/song/lyric?id=" + id + "&lv=-1&kv=-1&tv=-1", ct, NeteaseHeaders);
					if (l["lrc"] == null)
					{
						failed = true;
						Log.Info("Караоке: NetEase не отдал текст (" + Http.Trim(l.ToJsonString(), 120) + ")");
						break;
					}
					string lrc = l["lrc"]?.Str("lyric");
					if (string.IsNullOrWhiteSpace(lrc) || lrc.Contains("暂无歌词") || lrc.Contains("纯音乐"))
					{
						continue;
					}
					string clean = LrcParser.StripCredits(lrc);
					bool timed = LrcParser.HasTimes(clean) && LrcParser.Parse(clean, 1.0).Count >= 3;
					string plainText = (timed ? null : Regex.Replace(clean, "\\[[^\\]]*\\]", "").Trim());
					if (timed || (plainText ?? "").Split('\n').Count((string text) => text.Trim().Length > 0) >= 4)
					{
						Query q2 = q;
						string id2 = "ne" + id;
						JsonObject obj2 = song["album"] as JsonObject;
						Cand c = Classify(q2, id2, "NetEase", artist, name, (obj2 != null) ? obj2.Str("name") : null, dur, timed ? clean : null, plainText, instrumental: false);
						if (c != null)
						{
							c.Score -= 150.0;
							res.Add(c);
						}
					}
				}
			}
			catch (Exception ex) when (!ct.IsCancellationRequested)
			{
				failed = true;
				Log.Info("Караоке: NetEase недоступен (" + ex.Message + ")");
				break;
			}
		}
		return (cands: res, failed: failed);
	}

	private static void NeteaseHeaders(HttpRequestMessage r)
	{
		r.Headers.Referrer = new Uri("https://music.163.com/");
	}

	private static async Task<List<Cand>> LyricsOvh(Query q, CancellationToken ct)
	{
		if (q.Artist.Length == 0)
		{
			return new List<Cand>();
		}
		(string BaseTitle, string)[] array = ((!(q.Variant != null)) ? new (string, string)[1] { (q.Title, "exact") } : new (string, string)[1] { (q.BaseTitle, "original") });
		for (int i = 0; i < array.Length; i++)
		{
			var (title, kind) = array[i];
			try
			{
				using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
				cts.CancelAfter(TimeSpan.FromSeconds(12L));
				string text = (await Http.GetJson("https://api.lyrics.ovh/v1/" + Uri.EscapeDataString(Query.MainArtist(q.Artist)) + "/" + Uri.EscapeDataString(title), cts.Token)).Str("lyrics");
				if (string.IsNullOrWhiteSpace(text))
				{
					continue;
				}
				text = Regex.Replace(text, "^Paroles de la chanson.*?\\r?\\n", "", RegexOptions.IgnoreCase);
				return new List<Cand>(1)
				{
					new Cand
					{
						Id = "ovh-" + kind,
						Source = "lyrics.ovh",
						Artist = q.Artist,
						Title = title,
						Plain = text.Trim(),
						Kind = kind,
						Score = 0.0,
						Note = ((kind == "original") ? "Текст оригинала, без таймингов" : "Текст без таймингов — подсветка примерная")
					}
				};
			}
			catch (Exception ex) when (!ct.IsCancellationRequested)
			{
				Log.Info("Караоке: lyrics.ovh — " + ex.Message);
			}
		}
		return new List<Cand>();
	}

	private static string? SidecarLrc(string full)
	{
		try
		{
			string lrc = Path.ChangeExtension(full, ".lrc");
			if (!File.Exists(lrc) || new FileInfo(lrc).Length > 1000000)
			{
				return null;
			}
			string text = File.ReadAllText(lrc);
			return LrcParser.HasTimes(text) ? text : null;
		}
		catch
		{
			return null;
		}
	}

	public static (string? artist, string? title) ReadTags(string path)
	{
		if (Os.IsLinux)
		{
			var tags = Linux.MediaProbe.Read(path)?["tags"];
			return (tags?["artist"]?.ToString() ?? tags?["album_artist"]?.ToString(), tags?["title"]?.ToString());
		}
		try
		{
			Guid iid = typeof(IPropertyStore).GUID;
			if (SHGetPropertyStoreFromParsingName(path, 0, 0, ref iid, out IPropertyStore store) != 0 || store == null)
			{
				return (artist: null, title: null);
			}
			try
			{
				string title = Prop(store, PkTitle);
				return (artist: (Prop(store, PkArtist) ?? Prop(store, PkAlbumArtist))?.Replace("; ", ", "), title: title);
			}
			finally
			{
				Marshal.ReleaseComObject(store);
			}
		}
		catch (Exception ex)
		{
			Log.Info("Караоке: теги не прочитаны (" + ex.Message + ")");
			return (artist: null, title: null);
		}
	}

	private static string? Prop(IPropertyStore store, PropKey key)
	{
		PropVariant pv = default;
		try
		{
			if (store.GetValue(ref key, ref pv) != 0 || pv.Vt == 0)
			{
				return null;
			}
			if (PropVariantToStringAlloc(ref pv, out var p) != 0 || p == 0)
			{
				return null;
			}
			try
			{
				string s = Marshal.PtrToStringUni(p)?.Trim();
				return string.IsNullOrEmpty(s) ? null : s;
			}
			finally
			{
				Marshal.FreeCoTaskMem(p);
			}
		}
		finally
		{
			PropVariantClear(ref pv);
		}
	}

	[DllImport("shell32.dll", CharSet = CharSet.Unicode)]
	private static extern int SHGetPropertyStoreFromParsingName(string path, nint bindCtx, int flags, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out IPropertyStore? store);

	[DllImport("propsys.dll")]
	private static extern int PropVariantToStringAlloc(ref PropVariant pv, out nint str);

	[DllImport("ole32.dll")]
	private static extern int PropVariantClear(ref PropVariant pv);
}
