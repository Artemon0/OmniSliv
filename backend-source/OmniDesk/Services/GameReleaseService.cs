using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class GameReleaseService(AppPaths paths, EventHub hub)
{
	public sealed record Game(string Id, string Name, string? Image, string? DateText, long? Sort, string Precision, bool Released, int Rank, string List, List<string>? Platforms = null, List<string>? Sources = null, string? Genre = null, string? Developer = null, string? Publisher = null, string? SourceUrl = null, string? SourceName = null, string? WikiTitle = null, string? SteamId = null, string? GogLink = null, string? Type = null, string? Region = null, string? EpicLink = null, string? EpicApp = null, long? FreeUntil = null, string? Image2 = null, bool Cover = false);

	private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);

	private List<Game> _games = new List<Game>();

	private long _updated;

	private long _failedAt;

	private bool _loaded;

	private string? _error;

	private readonly SemaphoreSlim _artGate = new SemaphoreSlim(1, 1);

	private Dictionary<string, string>? _art;

	private long _artPausedUntil;

	private int _filling;

	private static readonly Dictionary<string, string> PlatformCodes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
	{
		["WIN"] = "pc",
		["PC"] = "pc",
		["OSX"] = "mac",
		["MAC"] = "mac",
		["LIN"] = "linux",
		["PS5"] = "ps",
		["PS4"] = "ps",
		["PSVR2"] = "ps",
		["PS VR2"] = "ps",
		["XBX/S"] = "xbox",
		["XBO"] = "xbox",
		["XBX"] = "xbox",
		["XBS"] = "xbox",
		["NS"] = "switch",
		["NS2"] = "switch",
		["SWI"] = "switch",
		["Switch"] = "switch",
		["Switch 2"] = "switch",
		["iOS"] = "mobile",
		["DROID"] = "mobile",
		["AND"] = "mobile",
		["Android"] = "mobile",
		["QST"] = "vr",
		["Quest"] = "vr",
		["Meta Quest"] = "vr"
	};

	private static readonly Action<HttpRequestMessage> WikiUa = (HttpRequestMessage req) =>
	{
		req.Headers.UserAgent.Clear();
		req.Headers.UserAgent.ParseAdd("OmniDesk/0.2 (desktop app; game release calendar)");
	};

	private static readonly string[] MonthsEn = new string[12]
	{
		"january", "february", "march", "april", "may", "june", "july", "august", "september", "october",
		"november", "december"
	};

	private string Dir => paths.Sub("releases");

	private string CacheFile => Path.Combine(Dir, "list2.json");

	private string ArtFile => Path.Combine(Dir, "art.json");

	private static long Now()
	{
		return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
	}

	private void Load()
	{
		if (_loaded)
		{
			return;
		}
		_loaded = true;
		try
		{
			if (File.Exists(CacheFile) && JsonNode.Parse(File.ReadAllText(CacheFile)) is JsonObject o)
			{
				JsonNode? jsonNode = o["games"];
				_games = ((jsonNode != null) ? jsonNode.Deserialize<List<Game>>(Json.Options) : null) ?? new List<Game>();
				_updated = o.Long("updated").GetValueOrDefault();
			}
		}
		catch
		{
		}
	}

	public async Task<object> List(bool force, CancellationToken ct)
	{
		Load();
		if (force || _games.Count == 0)
		{
			await Refresh(ct);
		}
		else if (Now() - _updated > 43200000 && _gate.CurrentCount > 0)
		{
			Task.Run(async () =>
			{
				try
				{
					await Refresh(CancellationToken.None);
				}
				catch (Exception ex)
				{
					Log.Info("Календарь игр: фоновое обновление: " + ex.Message);
				}
			});
		}
		else if (_filling == 0 && Enumerable.Count(_games, (Game g) => g.Image == null && g.Image2 == null && !(_art?.ContainsKey(Norm(g.Name)) ?? false)) > 20)
		{
			Task.Run((Func<Task?>)FillArt);
		}
		return new
		{
			updated = _updated,
			error = _error,
			games = _games
		};
	}

	private async Task Refresh(CancellationToken ct)
	{
		if (!(await _gate.WaitAsync(0, ct)))
		{
			await _gate.WaitAsync(ct);
			_gate.Release();
			return;
		}
		try
		{
			if (Now() - _failedAt < 1800000 && _games.Count > 0)
			{
				return;
			}
			List<string> errors = new List<string>();
			List<Game> steam = new List<Game>();
			List<Game> gog = new List<Game>();
			List<Game> wiki = new List<Game>();
			List<Game> epic = new List<Game>();
			try
			{
				steam = await Steam(ct);
			}
			catch (Exception ex) when (!ct.IsCancellationRequested)
			{
				errors.Add("Steam: " + ex.Message);
			}
			try
			{
				gog = await Gog(ct);
			}
			catch (Exception ex2) when (!ct.IsCancellationRequested)
			{
				errors.Add("GOG: " + ex2.Message);
			}
			try
			{
				wiki = await Wikipedia(ct);
			}
			catch (Exception ex3) when (!ct.IsCancellationRequested)
			{
				errors.Add("Википедия: " + ex3.Message);
			}
			try
			{
				epic = await Epic(ct);
			}
			catch (Exception ex4) when (!ct.IsCancellationRequested)
			{
				errors.Add("Epic: " + ex4.Message);
			}
			List<Game> old = _games;
			if (steam.Count == 0)
			{
				steam = old.Where((Game g) => g.Id.StartsWith("steam-")).ToList();
			}
			if (gog.Count == 0)
			{
				gog = old.Where((Game g) =>
				{
					if (g.Id.StartsWith("gog-"))
					{
						List<string>? sources = g.Sources;
						if (sources == null)
						{
							return false;
						}
						return sources.Count == 1;
					}
					return false;
				}).ToList();
			}
			if (wiki.Count == 0)
			{
				wiki = old.Where((Game g) => g.Id.StartsWith("wiki-")).ToList();
			}
			if (epic.Count == 0)
			{
				epic = old.Where((Game g) => g.Id.StartsWith("epic-")).ToList();
			}
			List<Game> merged = Merge(steam, gog, wiki).Select((Game g) => g with { Released = g.Sort is long sort && sort < Now() && g.Precision == "day" }).Concat(epic).ToList();
			try
			{
				merged = await WikiCovers(merged, ct);
			}
			catch (Exception ex5) when (!ct.IsCancellationRequested)
			{
				Log.Info("Календарь игр: обложки из Википедии: " + ex5.Message);
			}
			if (merged.Count == 0)
			{
				_failedAt = Now();
				_error = string.Join("; ", errors);
				if (_games.Count == 0)
				{
					throw new ApiException("Источники сейчас недоступны — попробуйте позже");
				}
				return;
			}
			_games = merged.Where((Game g) =>
			{
				long? sort = g.Sort;
				if (sort.HasValue)
				{
					long valueOrDefault = sort.GetValueOrDefault();
					return valueOrDefault > Now() - 2678400000u;
				}
				return true;
			}).ToList();
			_updated = Now();
			_error = ((errors.Count > 0) ? string.Join("; ", errors) : null);
			if (errors.Count > 0)
			{
				_failedAt = Now();
			}
			File.WriteAllText(CacheFile, new JsonObject
			{
				["updated"] = _updated,
				["games"] = JsonSerializer.SerializeToNode(_games, Json.Options)
			}.ToJsonString());
			hub.Publish("releases.changed");
			Task.Run((Func<Task?>)FillArt);
			Log.Info($"Календарь игр: Steam {steam.Count}, GOG {gog.Count}, Википедия {wiki.Count}, Epic {epic.Count} → {_games.Count}{((_error != null) ? (" (" + _error + ")") : "")}");
		}
		finally
		{
			_gate.Release();
		}
	}

	private static async Task<List<Game>> Steam(CancellationToken ct)
	{
		List<Game> result = new List<Game>();
		(string, int, string)[] array = new (string, int, string)[2]
		{
			("popularwishlist", 100, "wishlist"),
			("popularcomingsoon", 60, "soon")
		};
		for (int i = 0; i < array.Length; i++)
		{
			(string, int, string) tuple = array[i];
			string filter = tuple.Item1;
			int count = tuple.Item2;
			string list = tuple.Item3;
			string html = (await Http.GetJson($"https://store.steampowered.com/search/results/?filter={filter}&infinite=1&start=0&count={count}&cc=us&l=english", ct)).Str("results_html") ?? "";
			int i2 = 0;
			foreach (string a in html.Split("<a ").Skip(1))
			{
				string id = Regex.Match(a, "data-ds-appid=\"(\\d+)\"").Groups[1].Value;
				if (id.Length == 0 || result.Any((Game g) => g.SteamId == id))
				{
					continue;
				}
				string name = WebUtility.HtmlDecode(Regex.Match(a, "<span class=\"title\">(.*?)</span>", RegexOptions.Singleline).Groups[1].Value.Trim());
				string date = WebUtility.HtmlDecode(Regex.Match(a, "search_released[^>]*>\\s*(.*?)\\s*<", RegexOptions.Singleline).Groups[1].Value.Trim());
				string capsule = Regex.Match(a, "<img src=\"([^\"]+capsule_[^\"]+)\"").Groups[1].Value;
				List<string> plats = new List<string> { "pc" };
				if (a.Contains("platform_img mac"))
				{
					plats.Add("mac");
				}
				if (a.Contains("platform_img linux"))
				{
					plats.Add("linux");
				}
				(long? Sort, string Precision) tuple2 = ParseDate(date);
				long? sort = tuple2.Sort;
				string prec = tuple2.Precision;
				string id2 = "steam-" + id;
				string image = "https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/" + id + "/header.jpg";
				string dateText = ((date.Length > 0) ? date : null);
				long? sort2 = sort;
				int released;
				if (sort.HasValue)
				{
					long s0 = sort.GetValueOrDefault();
					if (s0 < Now())
					{
						released = ((prec == "day") ? 1 : 0);
						goto IL_0313;
					}
				}
				released = 0;
				goto IL_0313;
				IL_0313:
				int rank = i2++;
				List<string> sources = new List<string>(1) { "steam" };
				string steamId = id;
				string image2 = ((capsule.Length > 0) ? capsule : null);
				result.Add(new Game(id2, name, image, dateText, sort2, prec, (byte)released != 0, rank, list, plats, sources, null, null, null, null, null, null, steamId, null, null, null, null, null, null, image2));
			}
		}
		return result;
	}

	private static async Task<List<Game>> Gog(CancellationToken ct)
	{
		JsonNode j = await Http.GetJson("https://catalog.gog.com/v1/catalog?limit=100&order=desc:trending&productType=in:game,pack&releaseStatuses=in:upcoming&locale=en-US&currencyCode=USD&countryCode=US", ct);
		List<Game> list = new List<Game>();
		int i = 0;
		foreach (JsonNode p in j["products"]?.AsArray() ?? new JsonArray())
		{
			if (p is JsonObject o)
			{
				string date = o.Str("releaseDate") ?? o.Str("storeReleaseDate");
				long? sort = null;
				string prec = "none";
				if (date != null && DateTime.TryParseExact(date, "yyyy.MM.dd", CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var dt))
				{
					sort = new DateTimeOffset(dt, TimeSpan.Zero).ToUnixTimeMilliseconds();
					prec = "day";
				}
				JsonArray obj = o["operatingSystems"] as JsonArray;
				List<string> os = ((obj != null) ? obj.Select((JsonNode x) => (string?)x).ToList() : null) ?? new List<string>();
				List<string> plats = new List<string> { "pc" };
				if (os.Contains("osx"))
				{
					plats.Add("mac");
				}
				if (os.Contains("linux"))
				{
					plats.Add("linux");
				}
				string cover = o.Str("coverHorizontal");
				string tile = ((cover != null && Regex.IsMatch(cover, "^https://images\\.gog-statics\\.com/[0-9a-f]{64}\\.(png|jpg)$")) ? Regex.Replace(cover, "\\.(png|jpg)$", "_product_tile_extended_432x243.webp") : cover);
				string id = "gog-" + o.Str("slug");
				string? name = o.Str("title") ?? "";
				long? sort2 = sort;
				string precision = prec;
				bool released = sort < Now();
				int rank = i++;
				List<string> sources = new List<string>(1) { "gog" };
				string genre = string.Join(", ", ((o["genres"] as JsonArray) ?? new JsonArray()).Select((JsonNode g) => g?.Str("name")).OfType<string>());
				string developer = string.Join(", ", ((o["developers"] as JsonArray) ?? new JsonArray()).Select((JsonNode x) => (string?)x).OfType<string>());
				string publisher = string.Join(", ", ((o["publishers"] as JsonArray) ?? new JsonArray()).Select((JsonNode x) => (string?)x).OfType<string>());
				string? gogLink = o.Str("storeLink");
				string image = ((tile != cover) ? cover : null);
				list.Add(new Game(id, name, tile, date, sort2, precision, released, rank, "gog", plats, sources, genre, developer, publisher, null, null, null, null, gogLink, null, null, null, null, null, image));
			}
		}
		return list;
	}

	private static async Task<List<Game>> Epic(CancellationToken ct)
	{
		JsonNode root = await Http.GetJson("https://store-site-backend-static.ak.epicgames.com/freeGamesPromotions?locale=ru&country=" + RegionService.CountryCode + "&allowCountries=" + RegionService.CountryCode, ct);
		List<Game> list = new List<Game>();
		DateTimeOffset now = DateTimeOffset.UtcNow;
		int i = 0;
		foreach (JsonNode el in root["data"]?["Catalog"]?["searchStore"]?["elements"]?.AsArray() ?? new JsonArray())
		{
			JsonObject x = el as JsonObject;
			if (x == null)
			{
				continue;
			}
			(DateTimeOffset, DateTimeOffset)? period = Pick("promotionalOffers") ?? Pick("upcomingPromotionalOffers");
			if (!period.HasValue)
			{
				continue;
			}
			string title = x.Str("title") ?? "";
			if (title.Length == 0 || title.Contains("Mystery Game", StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			string ps = x.Str("productSlug");
			object obj = ((ps != null && ps.Length > 0) ? ps.Replace("/home", "") : null);
			if (obj == null)
			{
				JsonNode? jsonNode = x["catalogNs"];
				if (jsonNode == null)
				{
					obj = null;
				}
				else
				{
					JsonNode? jsonNode2 = jsonNode["mappings"];
					obj = ((jsonNode2 == null) ? null : jsonNode2.AsArray().FirstOrDefault()?.Str("pageSlug"));
				}
				if (obj == null)
				{
					JsonNode? jsonNode3 = x["offerMappings"];
					obj = ((jsonNode3 == null) ? null : jsonNode3.AsArray().FirstOrDefault()?.Str("pageSlug"));
				}
			}
			string slug = (string)obj;
			JsonNode? jsonNode4 = x["keyImages"];
			List<JsonObject> images = ((jsonNode4 != null) ? jsonNode4.AsArray().OfType<JsonObject>().ToList() : null) ?? new List<JsonObject>();
			string image = new string[4] { "OfferImageWide", "DieselStoreFrontWide", "Thumbnail", "OfferImageTall" }.Select((string t) => images.FirstOrDefault((JsonObject im) => im.Str("type") == t)?.Str("url")).FirstOrDefault((string u) => u != null) ?? images.FirstOrDefault()?.Str("url");
			DateTimeOffset start = period.Value.Item1;
			list.Add(new Game("epic-" + (x.Str("id") ?? slug), title, image, null, start.ToUnixTimeMilliseconds(), "day", start <= now, i++, "epic", new List<string>(1) { "pc" }, new List<string>(1) { "epic" }, null, null, x["seller"]?.Str("name"), null, null, null, null, null, "free", null, (slug != null) ? ("https://store.epicgames.com/ru/p/" + slug) : "https://store.epicgames.com/ru/free-games", (slug != null) ? ("com.epicgames.launcher://store/p/" + slug) : null, period.Value.Item2.ToUnixTimeMilliseconds()));
			(DateTimeOffset S, DateTimeOffset E)? Pick(string key)
			{
				foreach (JsonNode item in x["promotions"]?[key]?.AsArray() ?? new JsonArray())
				{
					foreach (JsonNode o in item?["promotionalOffers"]?.AsArray() ?? new JsonArray())
					{
						if (o != null && o["discountSetting"]?["discountPercentage"]?.GetValue<int>() == 0 && DateTimeOffset.TryParse(o["startDate"]?.GetValue<string>(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var st) && DateTimeOffset.TryParse(o["endDate"]?.GetValue<string>(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var en) && en > now)
						{
							return (st, en);
						}
					}
				}
				return null;
			}
		}
		return list;
	}

	private async Task<List<Game>> WikiCovers(List<Game> games, CancellationToken ct)
	{
		string cacheFile = Path.Combine(Dir, "covers.json");
		Dictionary<string, string> cache;
		try
		{
			cache = (File.Exists(cacheFile) ? (JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(cacheFile)) ?? new Dictionary<string, string>()) : new Dictionary<string, string>());
		}
		catch
		{
			cache = new Dictionary<string, string>();
		}
		List<string> want = (from g in games
			where g.Image == null && g.WikiTitle != null && OwnPage(g.WikiTitle) && !cache.ContainsKey(g.WikiTitle)
			select g.WikiTitle).Distinct().ToList();
		Dictionary<string, string> found = new Dictionary<string, string>(cache, StringComparer.OrdinalIgnoreCase);
		foreach (string[] chunk in want.Chunk(50))
		{
			string url = "https://en.wikipedia.org/w/api.php?action=query&prop=pageimages&piprop=thumbnail&pithumbsize=500&pilicense=any&format=json&redirects=1&titles=" + Uri.EscapeDataString(string.Join("|", chunk));
			JsonNode j;
			try
			{
				try
				{
					j = await Http.GetJson(url, ct, WikiUa);
				}
				catch (Exception ex) when (ex.Message.Contains("429") && !ct.IsCancellationRequested)
				{
					await Task.Delay(5000, ct);
					j = await Http.GetJson(url, ct, WikiUa);
				}
			}
			catch (Exception ex2) when (!ct.IsCancellationRequested)
			{
				Log.Info("Календарь игр: обложки из Википедии — остановился на части списка: " + ex2.Message);
				break;
			}
			await Task.Delay(1000, ct);
			JsonNode q = j["query"];
			Dictionary<string, string> map = chunk.ToDictionary((string result) => result, (string result) => result);
			string[] array = new string[2] { "normalized", "redirects" };
			foreach (string key in array)
			{
				foreach (JsonNode n in q?[key]?.AsArray() ?? new JsonArray())
				{
					foreach (string k in map.Keys.ToList())
					{
						if (map[k] == n?.Str("from"))
						{
							map[k] = n.Str("to") ?? map[k];
						}
					}
				}
			}
			Dictionary<string, string> byTitle = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			string key2;
			foreach (KeyValuePair<string, JsonNode> item in (q?["pages"] as JsonObject) ?? new JsonObject())
			{
				item.Deconstruct(out key2, out var value);
				JsonNode page = value;
				string t = page?.Str("title");
				if (t != null)
				{
					string src = page["thumbnail"]?.Str("source");
					if (src != null)
					{
						byTitle[t] = src;
					}
				}
			}
			foreach (KeyValuePair<string, string> item2 in map)
			{
				item2.Deconstruct(out key2, out var value2);
				string asked = key2;
				string final = value2;
				value2 = (found[asked] = (cache[asked] = (byTitle.TryGetValue(final, out var src2) ? src2 : "")));
			}
			File.WriteAllText(cacheFile, JsonSerializer.Serialize(cache));
		}
		return games.Select((Game g) => (g.Image != null || g.WikiTitle == null || !found.TryGetValue(g.WikiTitle, out string value3) || value3.Length <= 0) ? g : g with
		{
			Image = value3,
			Cover = true
		}).ToList();
		static bool OwnPage(string text3)
		{
			if (!text3.StartsWith("List of", StringComparison.OrdinalIgnoreCase))
			{
				return !Regex.IsMatch(text3, "\\((series|franchise|video game series)\\)$", RegexOptions.IgnoreCase);
			}
			return false;
		}
	}

	private async Task FillArt()
	{
		if (Interlocked.Exchange(ref _filling, 1) == 1)
		{
			return;
		}
		try
		{
			long now = Now();
			if (_art == null)
			{
				await Art(new List<string>(), CancellationToken.None);
			}
			List<string> want = (from g in _games.Where((Game g) => g.Image == null && g.Image2 == null && g.List != "epic" && !(_art?.ContainsKey(Norm(g.Name)) ?? false)).OrderBy((Game g) =>
				{
					long? sort = g.Sort;
					if (sort.HasValue)
					{
						long valueOrDefault = sort.GetValueOrDefault();
						if (valueOrDefault >= now - 604800000)
						{
							return valueOrDefault;
						}
					}
					return long.MaxValue;
				}).ThenBy((Game g) => g.Rank)
					.Take(240)
				select g.Id).ToList();
			int found = 0;
			foreach (string[] chunk in want.Chunk(12))
			{
				if (await Art(chunk.ToList(), CancellationToken.None) is Dictionary<string, string> r)
				{
					found += Enumerable.Count(r, (KeyValuePair<string, string> kv) => kv.Value != null);
				}
				if (Now() < _artPausedUntil)
				{
					break;
				}
			}
			ApplyArt();
			Log.Info($"Календарь игр: картинки из Steam — найдено {found} из {want.Count}");
		}
		catch (Exception ex)
		{
			Log.Info("Календарь игр: картинки: " + ex.Message);
		}
		finally
		{
			Interlocked.Exchange(ref _filling, 0);
		}
	}

	private void ApplyArt()
	{
		if (_art == null || _art.Count == 0)
		{
			return;
		}
		bool changed = false;
		_games = _games.Select((Game g) =>
		{
			if (g.Image != null || g.Image2 != null || !_art.TryGetValue(Norm(g.Name), out string value) || value.Length == 0)
			{
				return g;
			}
			changed = true;
			return g with
			{
				Image2 = value
			};
		}).ToList();
		if (changed)
		{
			File.WriteAllText(CacheFile, new JsonObject
			{
				["updated"] = _updated,
				["games"] = JsonSerializer.SerializeToNode(_games, Json.Options)
			}.ToJsonString());
			hub.Publish("releases.changed");
		}
	}

	public async Task<object> Art(List<string> ids, CancellationToken ct)
	{
		Load();
		await _artGate.WaitAsync(ct);
		try
		{
			if (_art == null)
			{
				try
				{
					_art = (File.Exists(ArtFile) ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(ArtFile)) : null);
				}
				catch
				{
				}
				if (_art == null)
				{
					_art = new Dictionary<string, string>();
				}
			}
			Dictionary<string, string?> result = new Dictionary<string, string>();
			bool changed = false;
			foreach (string id in ids.Distinct().Take(12))
			{
				Game g = _games.FirstOrDefault((Game x) => x.Id == id);
				if (g == null)
				{
					continue;
				}
				string key = Norm(g.Name);
				if (!_art.TryGetValue(key, out string url))
				{
					if (Now() < _artPausedUntil)
					{
						break;
					}
					try
					{
						JsonObject hit = (((await Http.GetJson("https://store.steampowered.com/api/storesearch/?term=" + Uri.EscapeDataString(g.Name) + "&l=english&cc=us", ct))["items"] as JsonArray) ?? new JsonArray()).OfType<JsonObject>().FirstOrDefault((JsonObject o) => Norm(o.Str("name") ?? "") == key);
						url = ((hit != null) ? hit.Str("tiny_image") : null) ?? "";
						_art[key] = url;
						changed = true;
					}
					catch (Exception ex) when (!ct.IsCancellationRequested)
					{
						_artPausedUntil = Now() + 900000;
						Log.Info("Календарь игр: картинки из Steam на паузе 15 минут (" + ex.Message + ")");
						break;
					}
					await Task.Delay(400, ct);
				}
				result[id] = ((url != null && url.Length > 0) ? url : null);
				url = null;
			}
			if (changed)
			{
				File.WriteAllText(ArtFile, JsonSerializer.Serialize(_art));
			}
			return result;
		}
		finally
		{
			_artGate.Release();
		}
	}

	private static async Task<List<Game>> Wikipedia(CancellationToken ct)
	{
		int year = DateTime.UtcNow.Year;
		List<Game> list = new List<Game>();
		int[] array = new int[2]
		{
			year,
			year + 1
		};
		foreach (int y in array)
		{
			JsonNode j;
			try
			{
				j = await Http.GetJson($"https://en.wikipedia.org/w/api.php?action=parse&page=List_of_video_games_released_in_{y}&prop=wikitext&format=json&redirects=1", ct, WikiUa);
			}
			catch
			{
				continue;
			}
			string text = j["parse"]?["wikitext"]?["*"]?.GetValue<string>();
			if (text != null)
			{
				list.AddRange(ParseWikiList(text, y));
			}
		}
		return list;
	}

	public static List<Game> ParseWikiList(string text, int year)
	{
		List<Game> result = new List<Game>();
		Regex tableRx = new Regex("\\{\\|(.*?)\\n\\|\\}", RegexOptions.Singleline);
		int i = 0;
		foreach (Match tm in tableRx.Matches(text))
		{
			string table = tm.Groups[1].Value;
			string[] rows = Regex.Split(table, "\\n\\|-[^\\n]*");
			List<string> headers = new List<string>();
			string[] array = rows;
			foreach (string row in array)
			{
				foreach (string line in from l in row.Split('\n')
					where l.StartsWith('!')
					select l)
				{
					string[] array2 = line.TrimStart('!').Split("!!");
					foreach (string h in array2)
					{
						headers.Add(CellText(AfterAttrs(h)).ToLowerInvariant());
					}
				}
			}
			int cDate = Col(new string[3] { "release date", "approximate date", "date" });
			int cTitle = Col(new string[1] { "title" });
			int cPlat = Col(new string[1] { "platform" });
			int cType = Col(new string[1] { "type" });
			int cGenre = Col(new string[1] { "genre" });
			int cDev = Col(new string[1] { "developer" });
			int cPub = Col(new string[1] { "publisher" });
			int cRef = headers.FindIndex((string text4) => text4.Contains("ref"));
			if (cTitle < 0 || cPlat < 0)
			{
				continue;
			}
			Dictionary<int, (string, int)> carry = new Dictionary<int, (string, int)>();
			string[] array3 = rows;
			foreach (string row2 in array3)
			{
				List<string> cells = new List<string>();
				string[] array4 = row2.Split('\n');
				foreach (string line2 in array4)
				{
					if (line2.StartsWith('|') && !line2.StartsWith("|}") && !line2.StartsWith("|+") && !line2.StartsWith("|-"))
					{
						string text2 = line2;
						cells.AddRange(text2.Substring(1, text2.Length - 1).Split("||"));
					}
				}
				if (cells.Count == 0)
				{
					continue;
				}
				string?[] full = new string[headers.Count];
				int ci = 0;
				int num4;
				for (int c = 0; c < headers.Count; c++)
				{
					if (full[c] != null)
					{
						continue;
					}
					if (carry.TryGetValue(c, out var cr) && cr.Item2 > 0)
					{
						full[c] = cr.Item1;
						carry[c] = (cr.Item1, cr.Item2 - 1);
						continue;
					}
					if (ci >= cells.Count)
					{
						break;
					}
					string raw = cells[ci++];
					string attrs = ((raw.Contains('|') && !raw.TrimStart().StartsWith("{{") && !raw.TrimStart().StartsWith("''") && !raw.TrimStart().StartsWith("[[")) ? raw.Substring(0, raw.IndexOf('|')) : "");
					string text3;
					if (attrs.Length <= 0)
					{
						text3 = raw;
					}
					else
					{
						string text2 = raw;
						num4 = raw.IndexOf('|') + 1;
						text3 = text2.Substring(num4, text2.Length - num4);
					}
					string value = text3;
					Match rs = Regex.Match(attrs, "rowspan\\s*=\\s*\"?(\\d+)");
					Match cs = Regex.Match(attrs, "colspan\\s*=\\s*\"?(\\d+)");
					full[c] = value;
					if (rs.Success && int.Parse(rs.Groups[1].Value) > 1)
					{
						carry[c] = (value, int.Parse(rs.Groups[1].Value) - 1);
					}
					if (cs.Success)
					{
						for (int k = 1; k < int.Parse(cs.Groups[1].Value) && c + k < headers.Count; k++)
						{
							full[c + k] = value;
						}
					}
				}
				string titleRaw = Get(cTitle);
				if (string.IsNullOrWhiteSpace(titleRaw))
				{
					continue;
				}
				string name = CellText(titleRaw);
				string region = Regex.Match(name, "\\((JP|NA|EU|KR|CN|WW|AS)\\)\\s*$").Groups[1].Value;
				name = Regex.Replace(name, "\\s*\\((JP|NA|EU|KR|CN|WW|AS)\\)\\s*$", "").Trim();
				if (name.Length == 0)
				{
					continue;
				}
				string link = Regex.Match(titleRaw, "\\[\\[([^\\]|#]+)").Groups[1].Value.Trim();
				string[] platCodes = CellText(Get(cPlat) ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
				List<string> plats = platCodes.Select((string p) => PlatformCodes.GetValueOrDefault(p)).OfType<string>().Distinct()
					.ToList();
				if (plats.Count == 0)
				{
					plats.Add("other");
				}
				string dateText = CellText(Get(cDate) ?? "");
				(long? Sort, string Precision, string? Label) tuple = ParseWikiDate(Get(cDate) ?? "", year);
				long? sort = tuple.Sort;
				string prec = tuple.Precision;
				string label = tuple.Label;
				string rr = Get(cRef);
				string refRaw = ((rr != null && rr.Length > 0 && rr.Contains("url")) ? rr : row2);
				string url = Regex.Match(refRaw, "\\|\\s*url\\s*=\\s*([^|}\\s]+)").Groups[1].Value;
				string site = CellText(Regex.Match(refRaw, "\\|\\s*(?:website|work)\\s*=\\s*((?:\\[\\[[^\\]]*\\]\\]|[^|}\\[])+)").Groups[1].Value);
				string id = $"wiki-{year}-{Math.Abs(StringComparer.Ordinal.GetHashCode(name + "|" + dateText + "|" + region)) % 100000000:x}";
				string name2 = name;
				long? sort2 = sort;
				int released;
				if (sort.HasValue)
				{
					long s0 = sort.GetValueOrDefault();
					if (s0 < Now())
					{
						released = ((prec == "day") ? 1 : 0);
						goto IL_072b;
					}
				}
				released = 0;
				goto IL_072b;
				IL_072b:
				int rank = i++;
				num4 = 1;
				List<string> list = new List<string>(num4);
				CollectionsMarshal.SetCount(list, num4);
				Span<string> span = CollectionsMarshal.AsSpan(list);
				int index = 0;
				span[index] = "wiki";
				result.Add(new Game(id, name2, null, label, sort2, prec, (byte)released != 0, rank, "wiki", plats, list, CellText(Get(cGenre) ?? ""), CellText(Get(cDev) ?? ""), CellText(Get(cPub) ?? ""), (url.Length > 0) ? url : null, (site.Length > 0) ? site : null, (link.Length > 0) ? link : null, null, null, CellText(Get(cType) ?? ""), (region.Length > 0) ? region : null));
				string? Get(int num5)
				{
					if (num5 < 0 || num5 >= full.Length)
					{
						return null;
					}
					return full[num5];
				}
			}
			int Col(params string[] names)
			{
				return headers.FindIndex((string text4) => names.Any((string n) => text4.Contains(n)));
			}
		}
		return result;
	}

	private static string AfterAttrs(string h)
	{
		if (!Regex.IsMatch(h, "^\\s*(class|style|scope|rowspan|colspan|data-)[^|]*\\|"))
		{
			return h;
		}
		int num = h.IndexOf('|') + 1;
		return h.Substring(num, h.Length - num);
	}

	private static string CellText(string s)
	{
		s = Regex.Replace(s, "<ref[^>]*/>|<ref[^>]*>.*?</ref>", "", RegexOptions.Singleline);
		s = Regex.Replace(s, "\\[\\[(?:[^\\]|]*\\|)?([^\\]]*)\\]\\]", "$1");
		s = Regex.Replace(s, "\\{\\{(?:dts|dtsort)\\|([^}]*)\\}\\}", (Match m) => string.Join(" ", from x in m.Groups[1].Value.Split('|')
			where !x.Contains('=')
			select x));
		s = Regex.Replace(s, "\\{\\{sort\\|([^}]*)\\}\\}", (Match m) => (from x in m.Groups[1].Value.Split('|')
			where !x.Contains('=')
			select x).LastOrDefault() ?? "");
		s = Regex.Replace(s, "\\{\\{(?:nihongo|nihongo2|nihongo foot|lang|transl)\\|([^}]*)\\}\\}", (Match m) => (from x in m.Groups[1].Value.Split('|')
			where !x.Contains('=')
			select x).Skip((m.Value.StartsWith("{{lang") || m.Value.StartsWith("{{transl")) ? 1 : 0).FirstOrDefault() ?? "", RegexOptions.IgnoreCase);
		s = Regex.Replace(s, "\\{\\{(?:nowrap|nobr)\\|([^}]*)\\}\\}", "$1");
		s = Regex.Replace(s, "\\{\\{[^{}]*\\}\\}", "");
		s = Regex.Replace(s, "\\[https?://\\S+\\s+([^\\]]+)\\]", "$1");
		s = Regex.Replace(s, "<br\\s*/?>", ", ");
		s = Regex.Replace(s, "<[^>]+>", "");
		s = s.Replace("'''", "").Replace("''", "");
		return WebUtility.HtmlDecode(Regex.Replace(s, "\\s+", " ")).Trim(new char[2] { ' ', ',' });
	}

	private static (long? Sort, string Precision, string? Label) ParseWikiDate(string raw, int year)
	{
		string t = CellText(raw).ToLowerInvariant();
		Match ym = Regex.Match(t, "\\b(20\\d\\d)\\b");
		int y = ((ym != null && ym.Success) ? int.Parse(ym.Value) : year);
		int mi = Array.FindIndex(MonthsEn, (string m) => Regex.IsMatch(t, "\\b" + m + "\\b"));
		if (mi >= 0)
		{
			Match d = Regex.Match(Regex.Replace(t, "\\b20\\d\\d\\b", ""), "\\b(\\d{1,2})\\b");
			if (d.Success)
			{
				int day = int.Parse(d.Value);
				if (day >= 1 && day <= 31 && day <= DateTime.DaysInMonth(y, mi + 1))
				{
					return (Sort: new DateTimeOffset(new DateTime(y, mi + 1, day), TimeSpan.Zero).ToUnixTimeMilliseconds(), Precision: "day", Label: null);
				}
			}
			return (Sort: new DateTimeOffset(new DateTime(y, mi + 1, 1).AddMonths(1).AddDays(-1.0), TimeSpan.Zero).ToUnixTimeMilliseconds(), Precision: "month", Label: null);
		}
		Match q = Regex.Match(t, "\\bq([1-4])\\b");
		if (q.Success)
		{
			return (Sort: new DateTimeOffset(new DateTime(y, int.Parse(q.Groups[1].Value) * 3, 1).AddMonths(1).AddDays(-1.0), TimeSpan.Zero).ToUnixTimeMilliseconds(), Precision: "quarter", Label: null);
		}
		(string, int, string) season = new (string, int, string)[6]
		{
			("spring", 5, "весна"),
			("summer", 8, "лето"),
			("fall", 11, "осень"),
			("autumn", 11, "осень"),
			("winter", 12, "зима"),
			("holiday", 12, "праздники")
		}.FirstOrDefault(((string, int, string) x) => t.Contains(x.Item1));
		if (season.Item1 != null)
		{
			return (Sort: new DateTimeOffset(new DateTime(y, season.Item2, 1).AddMonths(1).AddDays(-1.0), TimeSpan.Zero).ToUnixTimeMilliseconds(), Precision: "season", Label: $"{season.Item3} {y}");
		}
		if (Regex.IsMatch(t, "^\\s*20\\d\\d\\s*$"))
		{
			return (Sort: new DateTimeOffset(new DateTime(y, 12, 31), TimeSpan.Zero).ToUnixTimeMilliseconds(), Precision: "year", Label: null);
		}
		return (Sort: null, Precision: "none", Label: null);
	}

	private static List<Game> Merge(List<Game> steam, List<Game> gog, List<Game> wiki)
	{
		List<Game> all = new List<Game>(steam);
		Dictionary<string, int> byName = new Dictionary<string, int>();
		for (int i = 0; i < all.Count; i++)
		{
			byName.TryAdd(Norm(all[i].Name), i);
		}
		foreach (Game g in gog)
		{
			Add(g);
		}
		foreach (Game g2 in wiki)
		{
			Add(g2);
		}
		return all;
		void Add(Game game)
		{
			string key = Norm(game.Name);
			if (key.Length > 0 && byName.TryGetValue(key, out var idx))
			{
				Game e = all[idx];
				all[idx] = e with
				{
					Platforms = (e.Platforms ?? new List<string>()).Union(game.Platforms ?? new List<string>()).ToList(),
					Sources = (e.Sources ?? new List<string>()).Union(game.Sources ?? new List<string>()).ToList(),
					Image = (e.Image ?? game.Image),
					Image2 = (e.Image2 ?? game.Image2),
					Cover = (e.Image == null && game.Cover),
					Sort = (e.Sort ?? game.Sort),
					Precision = (e.Sort.HasValue ? e.Precision : game.Precision),
					DateText = (e.DateText ?? game.DateText),
					Genre = (string.IsNullOrEmpty(e.Genre) ? game.Genre : e.Genre),
					Developer = (string.IsNullOrEmpty(e.Developer) ? game.Developer : e.Developer),
					Publisher = (string.IsNullOrEmpty(e.Publisher) ? game.Publisher : e.Publisher),
					SourceUrl = (e.SourceUrl ?? game.SourceUrl),
					SourceName = (e.SourceName ?? game.SourceName),
					WikiTitle = (e.WikiTitle ?? game.WikiTitle),
					GogLink = (e.GogLink ?? game.GogLink),
					Type = (e.Type ?? game.Type)
				};
			}
			else
			{
				byName[key] = all.Count;
				all.Add(game);
			}
		}
	}

	public static (long? Sort, string Precision) ParseDate(string? s)
	{
		if (string.IsNullOrWhiteSpace(s))
		{
			return (Sort: null, Precision: "none");
		}
		s = s.Trim();
		CultureInfo inv = CultureInfo.InvariantCulture;
		string[] array = new string[6] { "MMM d, yyyy", "d MMM, yyyy", "MMMM d, yyyy", "d MMMM, yyyy", "MMM d yyyy", "d MMM yyyy" };
		foreach (string f in array)
		{
			if (DateTime.TryParseExact(s.Replace("Sept", "Sep"), f, inv, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var dt))
			{
				return (Sort: new DateTimeOffset(dt, TimeSpan.Zero).ToUnixTimeMilliseconds(), Precision: "day");
			}
		}
		string[] array2 = new string[2] { "MMMM yyyy", "MMM yyyy" };
		foreach (string f2 in array2)
		{
			if (DateTime.TryParseExact(s, f2, inv, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var dt2))
			{
				return (Sort: new DateTimeOffset(dt2.AddMonths(1).AddDays(-1.0), TimeSpan.Zero).ToUnixTimeMilliseconds(), Precision: "month");
			}
		}
		Match q = Regex.Match(s, "Q([1-4])\\s*(\\d{4})", RegexOptions.IgnoreCase);
		if (q.Success)
		{
			return (Sort: new DateTimeOffset(new DateTime(int.Parse(q.Groups[2].Value), int.Parse(q.Groups[1].Value) * 3, 1).AddMonths(1).AddDays(-1.0), TimeSpan.Zero).ToUnixTimeMilliseconds(), Precision: "quarter");
		}
		Match y = Regex.Match(s, "^(\\d{4})$");
		if (y.Success)
		{
			return (Sort: new DateTimeOffset(new DateTime(int.Parse(y.Value), 12, 31), TimeSpan.Zero).ToUnixTimeMilliseconds(), Precision: "year");
		}
		return (Sort: null, Precision: "none");
	}

	public async Task<object> Details(string id, CancellationToken ct)
	{
		Load();
		Game g = _games.FirstOrDefault((Game x) => x.Id == id);
		object obj = g?.SteamId;
		if (obj == null)
		{
			if (!Regex.IsMatch(id, "^\\d{1,10}$"))
			{
				if (!id.StartsWith("steam-"))
				{
					obj = null;
				}
				else
				{
					string text = id;
					obj = text.Substring(6, text.Length - 6);
				}
			}
			else
			{
				obj = id;
			}
		}
		string steamId = (string)obj;
		if (g == null && steamId == null)
		{
			throw new ApiException("Игра не найдена — обновите список", 404);
		}
		JsonObject o;
		if (steamId != null && Regex.IsMatch(steamId, "^\\d{1,10}$"))
		{
			o = await SteamDetails(steamId, ct);
		}
		else
		{
			string sid = await SteamSearch(g.Name, ct);
			JsonObject jsonObject = ((sid == null) ? new JsonObject
			{
				["id"] = id,
				["name"] = g.Name,
				["header"] = g.Image,
				["comingSoon"] = !g.Released,
				["screenshots"] = new JsonArray(),
				["movies"] = new JsonArray()
			} : (await SteamDetails(sid, ct)));
			o = jsonObject;
		}
		if (g != null)
		{
			o["listPlatforms"] = JsonSerializer.SerializeToNode(g.Platforms ?? new List<string>(), Json.Options);
			o["sources"] = JsonSerializer.SerializeToNode(g.Sources ?? new List<string>(), Json.Options);
			List<string>? sources = g.Sources;
			if (sources == null || !sources.Contains("steam"))
			{
				o["date"] = null;
				o["comingSoon"] = !g.Released;
			}
			if (!string.IsNullOrEmpty(g.Developer) && !(o["developers"] is JsonArray { Count: >0 }))
			{
				o["developers"] = new JsonArray((JsonNode?)g.Developer);
			}
			if (!string.IsNullOrEmpty(g.Publisher) && !(o["publishers"] is JsonArray { Count: >0 }))
			{
				o["publishers"] = new JsonArray((JsonNode?)g.Publisher);
			}
			if (!string.IsNullOrEmpty(g.Genre) && !(o["genres"] is JsonArray { Count: >0 }))
			{
				o["genres"] = new JsonArray((JsonNode?)g.Genre);
			}
			o["sourceUrl"] = g.SourceUrl;
			o["sourceName"] = g.SourceName;
			o["gog"] = g.GogLink;
			o["epic"] = g.EpicLink;
			o["epicApp"] = g.EpicApp;
			o["freeUntil"] = g.FreeUntil;
			o["type"] = g.Type;
			o["region"] = g.Region;
			if (g.WikiTitle != null && o["wiki"] == null)
			{
				o["wiki"] = new JsonObject
				{
					["title"] = g.WikiTitle,
					["url"] = "https://en.wikipedia.org/wiki/" + Uri.EscapeDataString(g.WikiTitle.Replace(' ', '_')),
					["lang"] = "en",
					["description"] = "статья о игре"
				};
			}
			if (o["short"] == null && g.WikiTitle != null)
			{
				try
				{
					JsonNode s = await Http.GetJson("https://en.wikipedia.org/api/rest_v1/page/summary/" + Uri.EscapeDataString(g.WikiTitle.Replace(' ', '_')), ct);
					o["short"] = s.Str("extract");
					JsonObject jsonObject2 = o;
					if (jsonObject2["header"] == null)
					{
						jsonObject2["header"] = s["originalimage"]?.Str("source") ?? s["thumbnail"]?.Str("source");
					}
				}
				catch
				{
				}
			}
		}
		return o;
	}

	private async Task<JsonObject> SteamDetails(string id, CancellationToken ct)
	{
		string file = Path.Combine(Dir, "app-" + id + ".json");
		if (File.Exists(file) && DateTime.UtcNow - File.GetLastWriteTimeUtc(file) < TimeSpan.FromHours(12))
		{
			try
			{
				return JsonNode.Parse(File.ReadAllText(file)) as JsonObject;
			}
			catch
			{
			}
		}
		JsonObject d = null;
		foreach (string cc in new string[2]
		{
			RegionService.CountryCode.ToLowerInvariant(),
			"us"
		}.Distinct())
		{
			JsonObject jsonObject;
			d = (jsonObject = (await Http.GetJson($"https://store.steampowered.com/api/appdetails?appids={id}&cc={cc}&l=russian", ct))[id]?["data"] as JsonObject);
			if (jsonObject != null)
			{
				break;
			}
		}
		if (d == null)
		{
			throw new ApiException("Steam не отдал данные об игре", 404);
		}
		string name = d.Str("name") ?? "";
		object wiki = await Wiki(name, ct);
		JsonObject jsonObject2 = new JsonObject
		{
			["id"] = id,
			["name"] = name,
			["short"] = d.Str("short_description"),
			["about"] = Strip(d.Str("about_the_game")),
			["header"] = d.Str("header_image"),
			["date"] = d["release_date"]?.Str("date"),
			["comingSoon"] = d["release_date"]?["coming_soon"]?.GetValue<bool>() == true,
			["developers"] = d["developers"]?.DeepClone(),
			["publishers"] = d["publishers"]?.DeepClone(),
			["genres"] = new JsonArray(((IEnumerable<JsonNode>)(d["genres"]?.AsArray() ?? new JsonArray())).Select((Func<JsonNode, JsonNode>)((JsonNode g) => JsonValue.Create(g?.Str("description")))).ToArray()),
			["platforms"] = d["platforms"]?.DeepClone()
		};
		string w = d.Str("website");
		jsonObject2["website"] = ((w != null && Uri.TryCreate(w, UriKind.Absolute, out Uri wu) && wu.Scheme.StartsWith("http")) ? w : null);
		jsonObject2["price"] = ((d["is_free"]?.GetValue<bool>() ?? false) ? "Бесплатно" : d["price_overview"]?.Str("final_formatted"));
		jsonObject2["metacritic"] = d["metacritic"]?["score"]?.DeepClone();
		jsonObject2["screenshots"] = new JsonArray((d["screenshots"]?.AsArray() ?? new JsonArray()).Take(12).Select((Func<JsonNode, JsonNode>)((JsonNode s) => JsonValue.Create(s?.Str("path_full")))).ToArray());
		jsonObject2["movies"] = new JsonArray((d["movies"]?.AsArray() ?? new JsonArray()).Take(6).Select((Func<JsonNode, JsonNode>)((JsonNode m) => new JsonObject
		{
			["name"] = m?.Str("name"),
			["thumb"] = m?.Str("thumbnail"),
			["hls"] = m?.Str("hls_h264"),
			["mp4"] = m?["mp4"]?.Str("max") ?? m?["mp4"]?.Str("480")
		})).ToArray());
		jsonObject2["steam"] = "https://store.steampowered.com/app/" + id + "/";
		jsonObject2["steamApp"] = "steam://store/" + id;
		jsonObject2["wiki"] = ((wiki == null) ? null : JsonSerializer.SerializeToNode(wiki, Json.Options));
		JsonObject o = jsonObject2;
		File.WriteAllText(file, o.ToJsonString());
		return o;
	}

	private static async Task<string?> SteamSearch(string title, CancellationToken ct)
	{
		try
		{
			JsonNode j = await Http.GetJson("https://store.steampowered.com/api/storesearch/?term=" + Uri.EscapeDataString(title) + "&l=english&cc=us", ct);
			string want = Norm(title);
			foreach (JsonNode it in j["items"]?.AsArray() ?? new JsonArray())
			{
				if (it is JsonObject o && Norm(o.Str("name") ?? "") == want)
				{
					long? num = o.Long("id");
					if (num.HasValue)
					{
						return num.GetValueOrDefault().ToString();
					}
				}
			}
		}
		catch
		{
		}
		return null;
	}

	private static string? Strip(string? html)
	{
		if (html == null)
		{
			return null;
		}
		string t = Regex.Replace(html, "<br\\s*/?>|</p>|</li>|</h\\d>", "\n", RegexOptions.IgnoreCase);
		t = Regex.Replace(t, "<[^>]+>", "");
		t = WebUtility.HtmlDecode(t);
		t = Regex.Replace(t, "\\n{3,}", "\n\n").Trim();
		if (t.Length <= 4000)
		{
			return t;
		}
		return t.Substring(0, 4000) + "…";
	}

	private static async Task<object?> Wiki(string name, CancellationToken ct)
	{
		(string, string)[] array = new (string, string)[2]
		{
			("ru", "игр"),
			("en", "game")
		};
		for (int i = 0; i < array.Length; i++)
		{
			var (lang, mark) = array[i];
			try
			{
				foreach (JsonNode item in (await Http.GetJson($"https://{lang}.wikipedia.org/w/api.php?action=query&list=search&srsearch={Uri.EscapeDataString(name)}&srlimit=3&format=json", ct))["query"]?["search"]?.AsArray() ?? new JsonArray())
				{
					string title = item?.Str("title");
					if (title != null && Norm(title).StartsWith(Norm(name).Substring(0, Math.Min(Norm(name).Length, 12))))
					{
						JsonObject obj = (await Http.GetJson($"https://{lang}.wikipedia.org/w/api.php?action=query&prop=description&titles={Uri.EscapeDataString(title)}&format=json", ct))["query"]?["pages"] as JsonObject;
						string desc = ((obj != null) ? obj.Select((KeyValuePair<string, JsonNode> kv) => kv.Value?.Str("description")).FirstOrDefault((string x) => x != null) : null) ?? "";
						if (desc.Contains(mark, StringComparison.OrdinalIgnoreCase))
						{
							return new
							{
								title = title,
								url = "https://" + lang + ".wikipedia.org/wiki/" + Uri.EscapeDataString(title.Replace(' ', '_')),
								lang = lang,
								description = desc
							};
						}
					}
				}
			}
			catch
			{
			}
		}
		return null;
	}

	private static string Norm(string s)
	{
		return new string(s.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
	}
}
