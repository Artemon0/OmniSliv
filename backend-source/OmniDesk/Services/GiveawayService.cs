using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class GiveawayService(EventHub hub, SettingsService settings, DocStore store, AppPaths paths) : IHostedService
{
	private const string Col = "giveaways";

	private const string GamerPowerUrl = "https://www.gamerpower.com/api/giveaways";

	private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);

	private List<Giveaway> _items = new List<Giveaway>();

	private Dictionary<string, string> _resolved = new Dictionary<string, string>();

	private long _lastCheck;

	private string? _error;

	private bool _checking;

	private Timer? _timer;

	private static readonly (string Match, string Key)[] GpPlatforms = new (string, string)[16]
	{
		("Epic Games Store", "epic"),
		("Steam", "steam"),
		("GOG", "gog"),
		("Itch.io", "itch"),
		("Ubisoft", "ubisoft"),
		("Battle.net", "battlenet"),
		("Origin", "ea"),
		("EA", "ea"),
		("Playstation", "ps"),
		("Xbox", "xbox"),
		("Nintendo Switch", "switch"),
		("Android", "android"),
		("iOS", "ios"),
		("DRM-Free", "drm-free"),
		("VR", "vr"),
		("PC", "pc")
	};

	private static readonly string[] PrimaryOrder = new string[16]
	{
		"epic", "steam", "gog", "prime", "ubisoft", "ea", "battlenet", "itch", "xbox", "ps",
		"switch", "android", "ios", "drm-free", "vr", "pc"
	};

	private static readonly (string Host, string Name)[] ClaimSites = new (string, string)[29]
	{
		("alienwarearena.com", "Alienware Arena"),
		("indiegala.com", "IndieGala"),
		("keyhub.gg", "Keyhub"),
		("steelseries.com", "SteelSeries"),
		("gleam.io", "Gleam"),
		("fanatical.com", "Fanatical"),
		("gamesessions.com", "Game Sessions"),
		("mmobomb.com", "MMOBomb"),
		("mmorpg.com", "MMORPG.com"),
		("ign.com", "IGN"),
		("gamersgate.com", "GamersGate"),
		("humblebundle.com", "Humble Bundle"),
		("prizes.gamesradar", "GamesRadar"),
		("lootbar.gg", "LootBar"),
		("itch.io", "itch.io"),
		("gog.com", "GOG"),
		("gaming.amazon.com", "Prime Gaming"),
		("luna.amazon.com", "Prime Gaming"),
		("ubisoft.com", "Ubisoft"),
		("ea.com", "EA"),
		("store.steampowered.com", "Steam"),
		("steamcommunity.com", "Steam"),
		("store.epicgames.com", "Epic Games Store"),
		("microsoft.com", "Microsoft Store"),
		("xbox.com", "Xbox"),
		("playstation.com", "PlayStation Store"),
		("nintendo.com", "Nintendo eShop"),
		("play.google.com", "Google Play"),
		("apps.apple.com", "App Store")
	};

	private static readonly string[] StoreHosts = new string[14]
	{
		"store.steampowered.com", "store.epicgames.com", "gog.com", "itch.io", "gaming.amazon.com", "luna.amazon.com", "store.ubisoft.com", "ea.com", "microsoft.com", "xbox.com",
		"playstation.com", "nintendo.com", "play.google.com", "apps.apple.com"
	};

	private static readonly (string Pattern, string Genre)[] GenreRx = new (string, string)[24]
	{
		("rogue-?(like|lite)|рогалик|roguelike", "Рогалик"),
		("\\bRPG\\b|role-?playing|ролев", "RPG"),
		("strateg|tactic|tower defen|стратег|тактич", "Стратегия"),
		("puzzle|головолом", "Головоломка"),
		("horror|survival horror|хоррор|ужас", "Хоррор"),
		("shooter|\\bFPS\\b|шутер", "Шутер"),
		("racing|driving|гонк", "Гонки"),
		("platformer|платформер", "Платформер"),
		("survival|выживан", "Выживание"),
		("adventure|приключен", "Приключения"),
		("simulat|\\bsim\\b|симулят", "Симулятор"),
		("\\baction\\b|hack.and.slash|экшен|боевик", "Экшен"),
		("fighting|файтинг", "Файтинг"),
		("sports?\\b|football|soccer|спорт", "Спорт"),
		("visual novel|визуальн.. новелл", "Визуальная новелла"),
		("card game|deck-?build|карточн", "Карточная"),
		("city.?build|management|tycoon|менеджмент|градостро", "Менеджмент"),
		("metroidvania|метроидвания", "Метроидвания"),
		("open.world|открыт.. мир", "Открытый мир"),
		("multiplayer|co-?op|\\bMMO|кооператив|мультиплеер", "Мультиплеер"),
		("casual|hidden object|match-?3|казуальн", "Казуальная"),
		("stealth|стелс", "Стелс"),
		("sandbox|песочниц", "Песочница"),
		("idle|clicker|кликер", "Idle")
	};

	public static readonly string[] AllGenres = GenreRx.Select(((string Pattern, string Genre) g) => g.Genre).Distinct().ToArray();

	private static readonly Dictionary<string, string> PlatformNames = new Dictionary<string, string>
	{
		["epic"] = "Epic",
		["steam"] = "Steam",
		["gog"] = "GOG",
		["prime"] = "Prime Gaming",
		["ubisoft"] = "Ubisoft",
		["ea"] = "EA",
		["battlenet"] = "Battle.net",
		["itch"] = "itch.io",
		["xbox"] = "Xbox",
		["ps"] = "PlayStation",
		["switch"] = "Switch",
		["android"] = "Android",
		["ios"] = "iOS",
		["drm-free"] = "DRM-free",
		["vr"] = "VR",
		["pc"] = "ПК",
		["other"] = "раздаче"
	};

	private static readonly string[] WeekdayGen = new string[7] { "воскресенья", "понедельника", "вторника", "среды", "четверга", "пятницы", "субботы" };

	private static string EpicUrl => "https://store-site-backend-static.ak.epicgames.com/freeGamesPromotions?locale=ru&country=" + RegionService.CountryCode + "&allowCountries=" + RegionService.CountryCode;

	private string Dir => paths.Sub("giveaways");

	private string CacheFile => Path.Combine(Dir, "cache.json");

	private string SeenFile => Path.Combine(Dir, "seen.json");

	public GiveawayConfig Config
	{
		get
		{
			try
			{
				JsonNode? jsonNode = settings.At("giveaways");
				return ((jsonNode != null) ? jsonNode.Deserialize<GiveawayConfig>(Json.Options) : null) ?? new GiveawayConfig();
			}
			catch
			{
				return new GiveawayConfig();
			}
		}
	}

	private static long Now()
	{
		return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
	}

	public Task StartAsync(CancellationToken ct)
	{
		try
		{
			if (File.Exists(CacheFile) && JsonNode.Parse(File.ReadAllText(CacheFile)) is JsonObject o)
			{
				JsonNode? jsonNode = o["items"];
				_items = ((jsonNode != null) ? jsonNode.Deserialize<List<Giveaway>>(Json.Options) : null) ?? new List<Giveaway>();
				_lastCheck = o.Long("lastCheck").GetValueOrDefault();
				JsonNode? jsonNode2 = o["resolved"];
				_resolved = ((jsonNode2 != null) ? jsonNode2.Deserialize<Dictionary<string, string>>(Json.Options) : null) ?? new Dictionary<string, string>();
			}
		}
		catch (Exception ex)
		{
			Log.Error("Кэш раздач повреждён", ex);
		}
		_timer = new Timer((object? _) =>
		{
			_ = Tick();
		}, null, TimeSpan.FromSeconds(60L), TimeSpan.FromMinutes(10L));
		return Task.CompletedTask;
	}

	public Task StopAsync(CancellationToken ct)
	{
		_timer?.Dispose();
		return Task.CompletedTask;
	}

	private async Task Tick()
	{
		GiveawayConfig c = Config;
		if (!c.Enabled || (double)(Now() - _lastCheck) < Math.Clamp(c.IntervalHours, 1.0, 48.0) * 3600000.0)
		{
			return;
		}
		try
		{
			await Refresh(CancellationToken.None);
		}
		catch
		{
		}
	}

	public object State()
	{
		Dictionary<string, JsonObject> flags = store.List("giveaways").ToDictionary((JsonObject d) => d.Str("id") ?? "", (JsonObject d) => d);
		long now = Now();
		return new
		{
			lastCheck = _lastCheck,
			checking = _checking,
			error = _error,
			items = (from g in _items
				where !g.End.HasValue || g.End > now
				orderby g.Upcoming, g.Source != "epic", g.FirstSeen descending, g.WorthValue descending
				select g).Select((Giveaway g) =>
			{
				string id = g.Id;
				string source = g.Source;
				string title = g.Title;
				string? description = g.Description;
				string? image = g.Image;
				string url = g.Url;
				string? infoUrl = g.InfoUrl;
				string platform = g.Platform;
				List<string> platforms = g.Platforms;
				string type = g.Type;
				string? worth = g.Worth;
				double worthValue = g.WorthValue;
				long? start = g.Start;
				long? end = g.End;
				bool upcoming = g.Upcoming;
				List<string> genres = g.Genres;
				string? instructions = g.Instructions;
				long firstSeen = g.FirstSeen;
				string? claim = g.Claim;
				bool direct = g.Direct;
				string? appUrl = g.AppUrl;
				string? storeUrl = g.StoreUrl;
				bool verified = g.Verified;
				string kind = g.Kind;
				bool flag = now - g.FirstSeen < 86400000;
				object deadline;
				if (!g.Upcoming)
				{
					long? end2 = g.End;
					if (end2.HasValue)
					{
						long valueOrDefault = end2.GetValueOrDefault();
						deadline = Deadline(valueOrDefault, start: false);
					}
					else
					{
						deadline = null;
					}
				}
				else
				{
					long? end2 = g.Start;
					if (end2.HasValue)
					{
						long valueOrDefault2 = end2.GetValueOrDefault();
						deadline = Deadline(valueOrDefault2, start: true);
					}
					else
					{
						deadline = null;
					}
				}
				JsonObject value;
				JsonObject value2;
				return new
				{
					Id = id,
					Source = source,
					Title = title,
					Description = description,
					Image = image,
					Url = url,
					InfoUrl = infoUrl,
					Platform = platform,
					Platforms = platforms,
					Type = type,
					Worth = worth,
					WorthValue = worthValue,
					Start = start,
					End = end,
					Upcoming = upcoming,
					Genres = genres,
					Instructions = instructions,
					FirstSeen = firstSeen,
					Claim = claim,
					Direct = direct,
					AppUrl = appUrl,
					StoreUrl = storeUrl,
					Verified = verified,
					Kind = kind,
					@new = flag,
					deadline = (string)deadline,
					claimed = (flags.TryGetValue(SafeId(g.Id), out value) && value.Bool("claimed")),
					hidden = (flags.TryGetValue(SafeId(g.Id), out value2) && value2.Bool("hidden"))
				};
			}).ToList()
		};
	}

	public object Claimed()
	{
		return (from d in store.List("giveaways")
			where d.Bool("claimed")
			orderby d.Long("claimedAt").GetValueOrDefault() descending
			select d).ToList();
	}

	public object SetFlags(string id, bool? claimed, bool? hidden)
	{
		string safe = SafeId(id);
		JsonObject doc = store.Get("giveaways", safe) ?? new JsonObject();
		Giveaway g = _items.FirstOrDefault((Giveaway x) => x.Id == id);
		if (g != null)
		{
			doc["title"] = g.Title;
			doc["image"] = g.Image;
			doc["platform"] = g.Platform;
			doc["worth"] = g.Worth;
			doc["worthValue"] = g.WorthValue;
			doc["url"] = g.Url;
			doc["type"] = g.Type;
		}
		if (claimed.HasValue)
		{
			bool c = claimed == true;
			doc["claimed"] = c;
			doc["claimedAt"] = (c ? ((JsonNode)Now()) : null);
		}
		if (hidden.HasValue)
		{
			bool h = hidden == true;
			doc["hidden"] = h;
		}
		store.Put("giveaways", doc, safe);
		hub.Publish("giveaways.changed");
		return State();
	}

	private static string SafeId(string id)
	{
		string s = Regex.Replace(id, "[^A-Za-z0-9_.-]", "_");
		if (s.Length <= 80)
		{
			return s;
		}
		return s.Substring(0, 80);
	}

	public async Task<object> Refresh(CancellationToken ct)
	{
		if (!(await _gate.WaitAsync(0, ct)))
		{
			await _gate.WaitAsync(ct);
			_gate.Release();
			return State();
		}
		_checking = true;
		hub.Publish("giveaways.changed");
		try
		{
			List<string> errors = new List<string>();
			List<Giveaway> epic = new List<Giveaway>();
			List<Giveaway> gp = new List<Giveaway>();
			try
			{
				epic = await FetchEpic(ct);
			}
			catch (Exception ex) when (!(ex is OperationCanceledException) || !ct.IsCancellationRequested)
			{
				errors.Add("Epic: " + ex.Message);
			}
			try
			{
				gp = await FetchGamerPower(ct);
			}
			catch (Exception ex2) when (!(ex2 is OperationCanceledException) || !ct.IsCancellationRequested)
			{
				errors.Add("GamerPower: " + ex2.Message);
			}
			HashSet<string> epicNames = epic.Select((Giveaway e) => Norm(e.Title)).ToHashSet();
			gp = gp.Where((Giveaway g) => !g.Platforms.Contains("epic") || !epicNames.Contains(Norm(g.Title))).ToList();
			try
			{
				gp = await Enrich(gp, ct);
			}
			catch (Exception ex3) when (!(ex3 is OperationCanceledException) || !ct.IsCancellationRequested)
			{
				Log.Error("Раздачи: проверка ссылок", ex3);
			}
			Dictionary<string, long> old = _items.ToDictionary((Giveaway x) => x.Id, (Giveaway x) => x.FirstSeen);
			long now = Now();
			List<Giveaway> fresh = (from g in epic.Concat(gp)
				select g with
				{
					FirstSeen = (old.TryGetValue(g.Id, out var value) ? value : now)
				}).ToList();
			if (errors.Any((string e) => e.StartsWith("Epic")))
			{
				fresh.AddRange(_items.Where((Giveaway x) => x.Source == "epic"));
			}
			if (errors.Any((string e) => e.StartsWith("GamerPower")))
			{
				fresh.AddRange(_items.Where((Giveaway x) => x.Source == "gamerpower"));
			}
			_items = (from x in fresh
				group x by x.Id into x
				select x.First()).ToList();
			_lastCheck = now;
			_error = ((errors.Count > 0) ? string.Join("; ", errors) : null);
			HashSet<string> live = _items.Select((Giveaway x) => x.Id).ToHashSet();
			File.WriteAllText(CacheFile, new JsonObject
			{
				["lastCheck"] = _lastCheck,
				["items"] = JsonSerializer.SerializeToNode(_items, Json.Options),
				["resolved"] = JsonSerializer.SerializeToNode(_resolved.Where((KeyValuePair<string, string> kv) => live.Contains(kv.Key)).ToDictionary((KeyValuePair<string, string> kv) => kv.Key, (KeyValuePair<string, string> kv) => kv.Value), Json.Options)
			}.ToJsonString(Json.Options));
			if (errors.Count < 2)
			{
				await NotifyNew(ct);
			}
			Log.Info($"Раздачи: Epic {epic.Count}, GamerPower {gp.Count}{((_error != null) ? (" (" + _error + ")") : "")}");
		}
		finally
		{
			_checking = false;
			_gate.Release();
			hub.Publish("giveaways.changed");
		}
		return State();
	}

	private async Task<List<Giveaway>> FetchEpic(CancellationToken ct)
	{
		JsonNode root = await Http.GetJson(EpicUrl, ct);
		List<Giveaway> list = new List<Giveaway>();
		DateTimeOffset now = DateTimeOffset.UtcNow;
		foreach (JsonNode el in root["data"]?["Catalog"]?["searchStore"]?["elements"]?.AsArray() ?? new JsonArray())
		{
			JsonObject x = el as JsonObject;
			if (x == null)
			{
				continue;
			}
			(DateTimeOffset, DateTimeOffset)? cur = Pick("promotionalOffers", current: true);
			(DateTimeOffset, DateTimeOffset)? up = ((!cur.HasValue) ? Pick("upcomingPromotionalOffers", current: false) : (((DateTimeOffset, DateTimeOffset)?)null));
			(DateTimeOffset, DateTimeOffset)? period = cur ?? up;
			if (!period.HasValue)
			{
				continue;
			}
			string title = x.Str("title") ?? "Игра";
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
			string url = ((slug != null) ? ("https://store.epicgames.com/ru/p/" + slug) : "https://store.epicgames.com/ru/free-games");
			JsonNode? jsonNode4 = x["keyImages"];
			List<JsonObject> images = ((jsonNode4 != null) ? jsonNode4.AsArray().OfType<JsonObject>().ToList() : null) ?? new List<JsonObject>();
			string image = Img(new string[5] { "OfferImageWide", "DieselStoreFrontWide", "featuredMedia", "Thumbnail", "OfferImageTall" }) ?? images.FirstOrDefault()?.Str("url");
			JsonNode price = x["price"]?["totalPrice"];
			long original = ((price != null) ? price.Long("originalPrice") : ((long?)null)).GetValueOrDefault();
			string worth = ((original <= 0) ? null : price?["fmtPrice"]?.Str("originalPrice"));
			string offerType = x.Str("offerType") ?? "";
			string desc = x.Str("description");
			List<Giveaway> list2 = list;
			string id = "epic-" + (x.Str("id") ?? slug ?? title);
			string title2 = title;
			string description = ((desc == title) ? null : desc);
			string image2 = image;
			string url2 = url;
			string infoUrl = url;
			List<string> platforms = new List<string>(2) { "epic", "pc" };
			bool flag = ((offerType == "ADD_ON" || offerType == "DLC") ? true : false);
			list2.Add(new Giveaway(id, "epic", title2, description, image2, url2, infoUrl, "epic", platforms, flag ? "dlc" : "game", worth, 0.0, period.Value.Item1.ToUnixTimeMilliseconds(), period.Value.Item2.ToUnixTimeMilliseconds(), up.HasValue, Genres(title + " " + desc), null, 0L, "Epic Games Store", Direct: true, (slug != null) ? ("com.epicgames.launcher://store/p/" + slug) : null, url));
			string? Img(params string[] types)
			{
				return types.Select((string t) => images.FirstOrDefault((JsonObject i) => i.Str("type") == t)?.Str("url")).FirstOrDefault((string u) => u != null);
			}
			(DateTimeOffset S, DateTimeOffset E)? Pick(string key, bool current)
			{
				foreach (JsonNode item in x["promotions"]?[key]?.AsArray() ?? new JsonArray())
				{
					foreach (JsonNode o in item?["promotionalOffers"]?.AsArray() ?? new JsonArray())
					{
						if (o != null && o["discountSetting"]?["discountPercentage"]?.GetValue<int>() == 0 && DateTimeOffset.TryParse(o["startDate"]?.GetValue<string>(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var s) && DateTimeOffset.TryParse(o["endDate"]?.GetValue<string>(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var e) && (!current || (!(now < s) && !(now > e))))
						{
							return (s, e);
						}
					}
				}
				return null;
			}
		}
		return list;
	}

	private async Task<List<Giveaway>> FetchGamerPower(CancellationToken ct)
	{
		using HttpResponseMessage res = await Http.Client.GetAsync("https://www.gamerpower.com/api/giveaways", ct);
		if (res.StatusCode == HttpStatusCode.Created)
		{
			return new List<Giveaway>();
		}
		res.EnsureSuccessStatusCode();
		JsonArray arr = (JsonNode.Parse(await res.Content.ReadAsStringAsync(ct)) as JsonArray) ?? new JsonArray();
		List<Giveaway> list = new List<Giveaway>();
		foreach (JsonNode n in arr)
		{
			if (!(n is JsonObject x))
			{
				continue;
			}
			string st = x.Str("status");
			if (st != null && !st.Equals("Active", StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			string raw = x.Str("title") ?? "";
			string desc = x.Str("description") ?? "";
			string instr = x.Str("instructions");
			string[] pl = (x.Str("platforms") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
			List<string> keys = new List<string>();
			string[] array = pl;
			foreach (string p in array)
			{
				string key = GpPlatforms.FirstOrDefault(((string Match, string Key) k) => p.StartsWith(k.Match, StringComparison.OrdinalIgnoreCase)).Key;
				if (key != null && !keys.Contains(key))
				{
					keys.Add(key);
				}
			}
			if (Regex.IsMatch(raw + " " + instr, "Prime Gaming|Amazon Prime|Prime membership", RegexOptions.IgnoreCase))
			{
				keys.Insert(0, "prime");
			}
			if (keys.Count == 0)
			{
				keys.Add("other");
			}
			string primary = PrimaryOrder.FirstOrDefault(keys.Contains) ?? keys[0];
			string type = (x.Str("type") ?? "").ToLowerInvariant() switch
			{
				"game" => "game", 
				"dlc" => "dlc", 
				"early access" => "beta", 
				_ => "other", 
			};
			long? end = (DateTime.TryParseExact(x.Str("end_date"), "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var e) ? new long?(new DateTimeOffset(e).ToUnixTimeMilliseconds()) : ((long?)null));
			long? start = (DateTime.TryParseExact(x.Str("published_date"), "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var s) ? new long?(new DateTimeOffset(s, TimeSpan.Zero).ToUnixTimeMilliseconds()) : ((long?)null));
			string w = x.Str("worth");
			string worth = ((w != null && w != "N/A") ? w : null);
			double worthValue = ((worth != null && double.TryParse(worth.TrimStart(new char[3] { '$', '€', '£' }), NumberStyles.Any, CultureInfo.InvariantCulture, out var wv)) ? wv : 0.0);
			list.Add(new Giveaway("gp-" + x.Long("id"), "gamerpower", CleanTitle(raw), desc, x.Str("image") ?? x.Str("thumbnail"), x.Str("open_giveaway_url") ?? x.Str("gamerpower_url") ?? "https://www.gamerpower.com", x.Str("gamerpower_url"), primary, keys, type, worth, worthValue, start, end, Upcoming: false, Genres(raw + " " + desc), instr, 0L));
		}
		return list;
	}

	private static bool HostIs(string host, string domain)
	{
		if (!(host == domain))
		{
			return host.EndsWith("." + domain, StringComparison.Ordinal);
		}
		return true;
	}

	private async Task<string?> Resolve(string url, CancellationToken ct)
	{
		try
		{
			using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
			cts.CancelAfter(TimeSpan.FromSeconds(15L));
			using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, url);
			using HttpResponseMessage res = await Http.Client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cts.Token);
			return res.RequestMessage?.RequestUri?.ToString();
		}
		catch (Exception ex) when ((ex is HttpRequestException || ex is TaskCanceledException) ? true : false)
		{
			return null;
		}
	}

	private static async Task<bool?> SteamFree(string appId, CancellationToken ct)
	{
		try
		{
			JsonNode d = (await Http.GetJson("https://store.steampowered.com/api/appdetails?appids=" + appId + "&cc=us&filters=price_overview,basic", ct))[appId];
			if (d == null || d["success"]?.GetValue<bool>() != true)
			{
				return null;
			}
			JsonNode data = d["data"];
			if (data != null && data["is_free"]?.GetValue<bool>() == true)
			{
				return true;
			}
			JsonNode p = data?["price_overview"];
			if (p == null)
			{
				return null;
			}
			return p.Long("final") == 0 || p.Long("discount_percent") == 100;
		}
		catch
		{
			return null;
		}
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

	private async Task<List<Giveaway>> Enrich(List<Giveaway> list, CancellationToken ct)
	{
		SemaphoreSlim limit = new SemaphoreSlim(6);
		try
		{
			IEnumerable<Task<Giveaway>> tasks = list.Select(async (Giveaway g) =>
			{
				await limit.WaitAsync(ct);
				try
				{
					if (!_resolved.TryGetValue(g.Id, out string final))
					{
						final = await Resolve(g.Url, ct);
						if (final != null)
						{
							lock (_resolved)
							{
								_resolved[g.Id] = final;
							}
						}
					}
					string host = (Uri.TryCreate(final ?? g.Url, UriKind.Absolute, out Uri u) ? u.Host.ToLowerInvariant() : "");
					bool direct = StoreHosts.Any((string h) => HostIs(host, h));
					string text = ClaimSites.FirstOrDefault(((string Host, string Name) s) => HostIs(host, s.Host)).Name;
					if (text == null)
					{
						if (!host.StartsWith("www."))
						{
							text = host;
						}
						else
						{
							string text2 = host;
							text = text2.Substring(4, text2.Length - 4);
						}
					}
					string claim = text;
					string text3;
					if (g.Type == "beta" || Regex.IsMatch(g.Title, "\\bplaytest\\b|\\bbeta\\b", RegexOptions.IgnoreCase))
					{
						text3 = "playtest";
					}
					else
					{
						string text2 = g.Type;
						bool flag = ((text2 == "dlc" || text2 == "other") ? true : false);
						text3 = ((flag && g.WorthValue <= 0.0) ? "loot" : (direct ? "keep" : "key"));
					}
					string kind = text3;
					string appUrl = null;
					string storeUrl = (direct ? final : null);
					bool verified = direct;
					if (direct && HostIs(host, "store.steampowered.com"))
					{
						Match m = Regex.Match(u.AbsolutePath, "/app/(\\d+)");
						if (m != null && m.Success)
						{
							appUrl = "steam://store/" + m.Groups[1].Value;
							bool? free = await SteamFree(m.Groups[1].Value, ct);
							if (free == false)
							{
								kind = "notfree";
							}
							verified = free == true;
							goto IL_05c4;
						}
					}
					if (direct && HostIs(host, "store.epicgames.com"))
					{
						Match em = Regex.Match(u.AbsolutePath, "/p/([^/?#]+)");
						if (em != null && em.Success)
						{
							appUrl = "com.epicgames.launcher://store/p/" + em.Groups[1].Value;
							goto IL_05c4;
						}
					}
					bool flag2 = !direct && g.Platforms.Contains("steam");
					bool flag3 = flag2;
					if (flag3)
					{
						string text2 = kind;
						bool flag = ((text2 == "key" || text2 == "playtest") ? true : false);
						flag3 = flag;
					}
					bool flag4 = flag3;
					string sid = default;
					if (flag4)
					{
						sid = await SteamSearch(g.Title, ct);
						flag4 = sid != null;
					}
					if (flag4)
					{
						storeUrl = "https://store.steampowered.com/app/" + sid;
						appUrl = "steam://store/" + sid;
					}
					goto IL_05c4;
					IL_05c4:
					return g with
					{
						Url = (final ?? g.Url),
						Claim = claim,
						Direct = direct,
						AppUrl = appUrl,
						StoreUrl = storeUrl,
						Verified = verified,
						Kind = kind
					};
				}
				finally
				{
					limit.Release();
				}
			});
			return (await Task.WhenAll(tasks)).ToList();
		}
		finally
		{
			if (limit != null)
			{
				((IDisposable)limit).Dispose();
			}
		}
	}

	private static string CleanTitle(string t)
	{
		string s = Regex.Replace(t, "\\s*\\((Epic Games|Steam|GOG|IndieGala|Itch\\.io|Prime Gaming|Ubisoft|Origin|PC|Xbox|PS4|PS5)\\)", "", RegexOptions.IgnoreCase);
		s = Regex.Replace(s, "\\s+(Steam\\s+)?(Key\\s+)?Giveaway\\s*$", "", RegexOptions.IgnoreCase);
		s = Regex.Replace(s, "\\s+(Steam|GOG|Epic Games)\\s+Key\\s*$", "", RegexOptions.IgnoreCase);
		if (s.Trim().Length <= 0)
		{
			return t;
		}
		return s.Trim();
	}

	private static string Norm(string s)
	{
		return new string(s.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
	}

	private static List<string> Genres(string text)
	{
		List<string> res = new List<string>();
		(string, string)[] genreRx = GenreRx;
		for (int i = 0; i < genreRx.Length; i++)
		{
			var (p, g) = genreRx[i];
			if (!res.Contains(g) && Regex.IsMatch(text, p, RegexOptions.IgnoreCase))
			{
				res.Add(g);
			}
		}
		return res;
	}

	private async Task NotifyNew(CancellationToken ct)
	{
		bool firstRun = !File.Exists(SeenFile);
		HashSet<string> seen;
		try
		{
			seen = (firstRun ? new HashSet<string>() : (JsonSerializer.Deserialize<HashSet<string>>(File.ReadAllText(SeenFile)) ?? new HashSet<string>()));
		}
		catch
		{
			seen = new HashSet<string>();
		}
		GiveawayConfig c = Config;
		Dictionary<string, JsonObject> flags = store.List("giveaways").ToDictionary((JsonObject d) => d.Str("id") ?? "", (JsonObject d) => d);
		long now = Now();
		List<Giveaway> fresh = _items.Where((Giveaway giveaway) => !seen.Contains(giveaway.Id + (giveaway.Upcoming ? ":soon" : ""))).ToList();
		foreach (Giveaway g in fresh)
		{
			seen.Add(g.Id + (g.Upcoming ? ":soon" : ""));
		}
		seen.IntersectWith(_items.Select((Giveaway giveaway) => giveaway.Id + (giveaway.Upcoming ? ":soon" : "")));
		File.WriteAllText(SeenFile, JsonSerializer.Serialize(seen));
		if (!c.Enabled || !c.Notify)
		{
			return;
		}
		List<Giveaway> match = fresh.Where((Giveaway giveaway) => (!giveaway.End.HasValue || giveaway.End > now) && (!giveaway.Upcoming || c.NotifyUpcoming) && giveaway.Platforms.Any(c.NotifyPlatforms.Contains) && c.NotifyTypes.Contains((giveaway.Kind == "loot") ? "dlc" : ((giveaway.Kind == "playtest") ? "beta" : giveaway.Type)) && giveaway.Kind != "notfree" && (c.NotifyGenres.Count == 0 || giveaway.Genres.Any(c.NotifyGenres.Contains)) && (c.MinWorth <= 0.0 || giveaway.WorthValue >= c.MinWorth || giveaway.Source == "epic") && (!flags.TryGetValue(SafeId(giveaway.Id), out var value) || (!value.Bool("claimed") && !value.Bool("hidden")))).ToList();
		if (firstRun)
		{
			match = match.Where((Giveaway giveaway) => giveaway.Source == "epic" && !giveaway.Upcoming).ToList();
		}
		if (match.Count == 0)
		{
			return;
		}
		if (match.Count > 3)
		{
			IEnumerable<string> top = from giveaway in (from giveaway in match
					orderby giveaway.Source != "epic", giveaway.WorthValue descending
					select giveaway).Take(3)
				select giveaway.Title;
			hub.Notify($"Новые бесплатные игры: {match.Count}", string.Join(", ", top) + " и другие", "giveaways");
			return;
		}
		foreach (Giveaway g2 in match)
		{
			string where = PlatformNames.GetValueOrDefault(g2.Platform, g2.Platform);
			string title;
			if (g2.Upcoming)
			{
				title = "Скоро в " + where + " бесплатно: " + g2.Title;
			}
			else
			{
				title = ((g2.Type == "dlc") ? ("Бесплатное DLC в " + where + ": " + g2.Title) : ("В " + where + " бесплатно: " + g2.Title));
			}
			object obj2;
			if (!g2.Upcoming)
			{
				long? end = g2.End;
				if (end.HasValue)
				{
					long e = end.GetValueOrDefault();
					obj2 = Deadline(e, start: false);
				}
				else
				{
					obj2 = null;
				}
			}
			else
			{
				long? end = g2.Start;
				if (end.HasValue)
				{
					long s = end.GetValueOrDefault();
					obj2 = Deadline(s, start: true);
				}
				else
				{
					obj2 = null;
				}
			}
			string when = (string)obj2;
			string body = string.Join(" · ", new string[2]
			{
				when,
				(g2.Worth != null) ? ("обычно " + g2.Worth) : null
			}.Where((string x) => x != null));
			string image = await CacheImage(g2.Image, ct);
			hub.Notify(title, string.IsNullOrEmpty(body) ? "Нажмите «Забрать»" : body, "giveaways", "success", new
			{
				giveaway = g2.Id,
				url = g2.Url,
				image = image
			});
		}
	}

	private async Task<string?> CacheImage(string? url, CancellationToken ct)
	{
		if (string.IsNullOrEmpty(url))
		{
			return null;
		}
		try
		{
			string dir = Path.Combine(Dir, "img");
			Directory.CreateDirectory(dir);
			string file = Path.Combine(dir, Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(url))).Substring(0, 16).ToLowerInvariant() + ".jpg");
			if (!File.Exists(file))
			{
				string u = ((url.Contains("epicgames.com") && !url.Contains('?')) ? (url + "?h=360&resize=1&w=640") : url);
				await File.WriteAllBytesAsync(file, await Http.Client.GetByteArrayAsync(u, ct), ct);
				foreach (FileInfo f in from fileInfo in new DirectoryInfo(dir).GetFiles()
					where fileInfo.LastWriteTimeUtc < DateTime.UtcNow.AddDays(-30.0)
					select fileInfo)
				{
					try
					{
						f.Delete();
					}
					catch
					{
					}
				}
			}
			return file;
		}
		catch
		{
			return null;
		}
	}

	public static string Deadline(long ms, bool start)
	{
		DateTimeOffset t = DateTimeOffset.FromUnixTimeMilliseconds(ms).ToLocalTime();
		DateTimeOffset now = DateTimeOffset.Now;
		int days = (t.Date - now.Date).Days;
		string time = t.ToString("HH:mm", CultureInfo.InvariantCulture);
		CultureInfo ru = CultureInfo.GetCultureInfo("ru-RU");
		if (start)
		{
			if (days > 0)
			{
				if (days < 7)
				{
					if (days == 1)
					{
						return "завтра с " + time;
					}
					return "с " + WeekdayGen[(int)t.DayOfWeek] + ", " + time;
				}
				return "с " + t.ToString("d MMMM", ru);
			}
			return "сегодня с " + time;
		}
		if (days >= 0)
		{
			if (days < 7)
			{
				return days switch
				{
					0 => "сегодня до " + time, 
					1 => "до завтра, " + time, 
					_ => "до " + WeekdayGen[(int)t.DayOfWeek] + ", " + time, 
				};
			}
			return "до " + t.ToString("d MMMM", ru);
		}
		return "закончилась";
	}
}
