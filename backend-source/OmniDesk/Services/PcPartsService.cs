using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class PcPartsService(AppPaths paths, EventHub hub)
{
	private const string Site = "https://www.regard.ru";

	private static readonly Dictionary<string, string[]> Sections = new Dictionary<string, string[]>
	{
		["cpu"] = new string[1] { "/catalog/1001/processory" },
		["mobo"] = new string[1] { "/catalog/1000/materinskie-platy" },
		["ram"] = new string[1] { "/catalog/1010/operativnaya-pamyat" },
		["gpu"] = new string[1] { "/catalog/1013/videokarty" },
		["storage"] = new string[2] { "/catalog/1015/nakopiteli-ssd", "/catalog/1014/zhestkie-diski-hdd" },
		["cooler"] = new string[2] { "/catalog/5162/kulery-dlya-processorov", "/catalog/1008/zidkostnoe-oxlazdenie-szo" },
		["psu"] = new string[1] { "/catalog/1225/bloki-pitaniya" },
		["case"] = new string[1] { "/catalog/1032/korpusa" }
	};

	private const int MaxPages = 40;

	private static readonly TimeSpan Fresh = TimeSpan.FromHours(6);

	private readonly Dictionary<string, SemaphoreSlim> _gates = Sections.Keys.ToDictionary((string k) => k, (string _) => new SemaphoreSlim(1, 1));

	private readonly object _rateLock = new object();

	private double _tokens = 6.0;

	private DateTime _refilled = DateTime.UtcNow;

	private DateTime _blockedUntil = DateTime.MinValue;

	private const double Capacity = 6.0;

	private const double PerSecond = 1.0 / 6.0;

	private const int Reserve = 3;

	private const string BusyText = "Магазин временно ограничил число запросов — раздел догрузится сам через минуту";

	private readonly HashSet<string> _filling = new HashSet<string>();

	private static readonly HttpClient Relay = OmniServer.CreateClient(TimeSpan.FromSeconds(40L));

	private static DateTime _directDownUntil = DateTime.MinValue;

	private const bool NoDirect = false;

	private string Dir => paths.Sub("pcparts");

	private static string RelayBase => OmniServer.Url;

	private async Task<bool> Acquire(bool background, CancellationToken ct)
	{
		for (int i = 0; i < 120; i++)
		{
			TimeSpan wait;
			lock (_rateLock)
			{
				DateTime now = DateTime.UtcNow;
				_tokens = Math.Min(6.0, _tokens + (now - _refilled).TotalSeconds * (1.0 / 6.0));
				_refilled = now;
				int need = ((!background) ? 1 : 4);
				if (now < _blockedUntil)
				{
					if (!background)
					{
						return false;
					}
					wait = _blockedUntil - now;
				}
				else
				{
					if (_tokens >= (double)need)
					{
						_tokens--;
						return true;
					}
					wait = TimeSpan.FromSeconds(((double)need - _tokens) / (1.0 / 6.0));
				}
			}
			if (!background && wait > TimeSpan.FromSeconds(20L))
			{
				return false;
			}
			await Task.Delay(wait + TimeSpan.FromMilliseconds(100L), ct);
		}
		return false;
	}

	private void Blocked()
	{
		lock (_rateLock)
		{
			_blockedUntil = DateTime.UtcNow + TimeSpan.FromSeconds(75L);
			_tokens = 0.0;
		}
	}

	private async Task<List<JsonObject>?> Fetch(string path, bool background, CancellationToken ct)
	{
		if (!(await Acquire(background, ct)))
		{
			return null;
		}
		try
		{
			return await Page(path, ct);
		}
		catch (ApiException ex) when (ex.Message.Contains("429"))
		{
			Blocked();
			return null;
		}
	}

	public async Task<object> Parts(string cat, bool force, bool more, CancellationToken ct, bool background = false)
	{
		if (!Sections.TryGetValue(cat, out string[] sections))
		{
			throw new ApiException("Нет такой категории", 404);
		}
		string file = Path.Combine(Dir, cat + ".json");
		JsonObject cached = Read(file);
		bool fresh = cached != null && DateTime.UtcNow - File.GetLastWriteTimeUtc(file) < Fresh;
		if ((!force && !more && !background) & fresh)
		{
			JsonNode? jsonNode = cached["complete"];
			if (jsonNode == null || !jsonNode.GetValue<bool>())
			{
				StartFill(cat);
			}
			return cached;
		}
		await _gates[cat].WaitAsync(ct);
		try
		{
			cached = Read(file);
			bool keep = (more | background) && cached != null && !force;
			JsonArray items = (keep ? ((JsonArray)cached["items"].DeepClone()) : new JsonArray());
			JsonObject done = (keep ? ((cached["pages"]?.DeepClone() as JsonObject) ?? new JsonObject()) : new JsonObject());
			HashSet<string> seen = items.Select((JsonNode i) => (string?)i?["id"]).OfType<string>().ToHashSet();
			bool busy = false;
			string[] array = sections;
			foreach (string section in array)
			{
				int last = ((int?)done[section]).GetValueOrDefault();
				if (last < 0 || last >= 40)
				{
					continue;
				}
				int page = last + 1;
				List<JsonObject> got = await Fetch(section + ((page > 1) ? $"?page={page}" : ""), background, ct);
				if (got == null)
				{
					busy = true;
					break;
				}
				int added = 0;
				foreach (JsonObject o in got)
				{
					JsonObject it = Item(o, section);
					if (it != null && seen.Add((string?)it["id"]))
					{
						items.Add(it);
						added++;
					}
				}
				done[section] = ((added == 0) ? (-1) : page);
			}
			bool complete = sections.All((string s) =>
			{
				int? num2 = (int?)done[s];
				if (num2.HasValue)
				{
					int valueOrDefault = num2.GetValueOrDefault();
					if (valueOrDefault >= 0)
					{
						return valueOrDefault >= 40;
					}
					return true;
				}
				return false;
			});
			if (items.Count == 0)
			{
				if (cached != null)
				{
					cached["notice"] = (busy ? "Магазин временно ограничил число запросов — раздел догрузится сам через минуту" : null);
					return cached;
				}
				if (busy)
				{
					StartFill(cat);
					throw new ApiException("Магазин временно ограничил число запросов — раздел догрузится сам через минуту", 429);
				}
				throw new ApiException("Каталог магазина сейчас недоступен");
			}
			JsonObject result = new JsonObject
			{
				["updated"] = ((!keep) ? ((JsonNode)DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) : cached["updated"]?.DeepClone()),
				["source"] = "Regard",
				["items"] = items,
				["pages"] = done,
				["complete"] = complete,
				["notice"] = ((busy && !background) ? "Магазин временно ограничил число запросов — раздел догрузится сам через минуту" : null)
			};
			DateTime? keepTime = ((keep && File.Exists(file)) ? new DateTime?(File.GetLastWriteTimeUtc(file)) : ((DateTime?)null));
			File.WriteAllText(file, result.ToJsonString());
			if (keepTime.HasValue)
			{
				DateTime t = keepTime.GetValueOrDefault();
				File.SetLastWriteTimeUtc(file, t);
			}
			if (!background)
			{
				Log.Info($"Конструктор ПК: {cat} — {items.Count} товаров с regard.ru{(busy ? " (магазин ограничил запросы)" : "")}");
			}
			if (!complete)
			{
				StartFill(cat);
			}
			return result;
		}
		finally
		{
			_gates[cat].Release();
		}
	}

	private static JsonObject? Read(string file)
	{
		try
		{
			return File.Exists(file) ? (JsonNode.Parse(File.ReadAllText(file)) as JsonObject) : null;
		}
		catch
		{
			return null;
		}
	}

	private static JsonObject? Item(JsonObject o, string section)
	{
		long? num = o.Long("id");
		if (num.HasValue)
		{
			long id = num.GetValueOrDefault();
			if (o.Long("price").GetValueOrDefault() > 0)
			{
				List<string> photos = ((o["photos"]?["urls"] as JsonArray) ?? new JsonArray()).Select((JsonNode x) => (string?)x).OfType<string>().Take(4)
					.ToList();
				if (photos.Count == 0)
				{
					string ph = o.Str("photo");
					if (ph != null)
					{
						photos.Add(ph);
					}
				}
				return new JsonObject
				{
					["id"] = $"rg{id}",
					["name"] = o.Str("title"),
					["price"] = o.Long("price"),
					["brief"] = Clean(o.Str("brief")),
					["vendor"] = o.Str("vendor"),
					["section"] = section,
					["img"] = ((photos.Count > 0) ? ("https://www.regard.ru/api/site/cacheimg/goods" + photos[0] + "/320") : null),
					["photos"] = new JsonArray(((IEnumerable<string>)photos).Select((Func<string, JsonNode>)((string p) => JsonValue.Create("https://www.regard.ru/api/site/cacheimg/goods" + p + "/600"))).ToArray()),
					["url"] = $"{"https://www.regard.ru"}/product/{id}/{o.Str("seo_url")}",
					["popular"] = o.Long("popular").GetValueOrDefault()
				};
			}
		}
		return null;
	}

	private void StartFill(string cat)
	{
		lock (_filling)
		{
			if (!_filling.Add(cat))
			{
				return;
			}
		}
		Task.Run(async () =>
		{
			_ = 2;
			try
			{
				for (int round = 0; round < 80; round++)
				{
					await Task.Delay(1500);
					JsonObject r;
					try
					{
						r = (await Parts(cat, force: false, more: false, CancellationToken.None, background: true)) as JsonObject;
					}
					catch (ApiException)
					{
						await Task.Delay(TimeSpan.FromSeconds(60L));
						continue;
					}
					hub.Publish("pcparts.changed", new
					{
						cat = cat,
						count = ((r?["items"] as JsonArray)?.Count ?? 0),
						complete = (r != null && r["complete"]?.GetValue<bool>() == true)
					});
					if (r != null && r["complete"]?.GetValue<bool>() == true)
					{
						break;
					}
				}
			}
			catch (Exception ex2)
			{
				Log.Info("Конструктор ПК: догрузка " + cat + ": " + ex2.Message);
			}
			finally
			{
				lock (_filling)
				{
					_filling.Remove(cat);
				}
			}
		});
	}

	public JsonArray? Cached(string cat)
	{
		if (Sections.ContainsKey(cat))
		{
			JsonObject c = Read(Path.Combine(Dir, cat + ".json"));
			if (c != null)
			{
				return c["items"] as JsonArray;
			}
		}
		return null;
	}

	public async Task<object> Search(string cat, string q, CancellationToken ct)
	{
		if (!Sections.TryGetValue(cat, out string[] sections))
		{
			throw new ApiException("Нет такой категории", 404);
		}
		q = q.Trim();
		if (q.Length < 2 || q.Length > 60)
		{
			return new JsonArray();
		}
		JsonArray found = new JsonArray();
		string[] array = sections;
		foreach (string section in array)
		{
			List<JsonObject> got = (await Fetch(section + "?search=" + Uri.EscapeDataString(q), background: false, ct)) ?? throw new ApiException("Магазин временно ограничил число запросов — раздел догрузится сам через минуту", 429);
			foreach (JsonObject o in got)
			{
				JsonObject it = Item(o, section);
				if (it != null)
				{
					found.Add(it);
				}
			}
		}
		await _gates[cat].WaitAsync(ct);
		try
		{
			string file = Path.Combine(Dir, cat + ".json");
			JsonObject cached = Read(file);
			if (cached != null && cached["items"] is JsonArray items)
			{
				HashSet<string> ids = items.Select((JsonNode jsonNode) => (string?)jsonNode?["id"]).OfType<string>().ToHashSet();
				foreach (JsonNode it2 in found)
				{
					if (ids.Add((string?)it2["id"]))
					{
						items.Add(it2.DeepClone());
					}
				}
				DateTime t = File.GetLastWriteTimeUtc(file);
				File.WriteAllText(file, cached.ToJsonString());
				File.SetLastWriteTimeUtc(file, t);
			}
		}
		finally
		{
			_gates[cat].Release();
		}
		return found;
	}

	private static async Task<List<JsonObject>> Page(string path, CancellationToken ct)
	{
		if (DateTime.UtcNow >= _directDownUntil)
		{
			try
			{
				return await Direct(path, ct);
			}
			catch (ApiException ex) when (ex.Message.Contains("429"))
			{
				throw;
			}
			catch (Exception ex2) when (((Func<bool>)delegate
			{
				// Could not convert BlockContainer to single expression
				bool flag = !ct.IsCancellationRequested;
				if (flag)
				{
					flag = ((ex2 is HttpRequestException || ex2 is TaskCanceledException || ex2 is ApiException) ? true : false);
				}
				return flag;
			}).Invoke())
			{
				Log.Info("Конструктор ПК: regard.ru напрямую недоступен (" + ex2.Message + ") — беру каталог через сервер OmniDesk");
				_directDownUntil = DateTime.UtcNow.AddHours(1.0);
			}
		}
		return await ViaServer(path, ct);
	}

	private static async Task<List<JsonObject>> Direct(string path, CancellationToken ct)
	{
		using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
		cts.CancelAfter(TimeSpan.FromSeconds(15L));
		using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, "https://www.regard.ru" + path);
		req.Headers.TryAddWithoutValidation("Accept-Language", "ru");
		using HttpResponseMessage res = await Http.Client.SendAsync(req, cts.Token);
		if (!res.IsSuccessStatusCode)
		{
			throw new ApiException($"regard.ru ответил {(int)res.StatusCode}");
		}
		Match m = Regex.Match(await res.Content.ReadAsStringAsync(cts.Token), "<script id=\"__NEXT_DATA__\"[^>]*>(.*?)</script>", RegexOptions.Singleline);
		if (!m.Success)
		{
			throw new ApiException("regard.ru: страница без данных каталога");
		}
		return Parse(m.Groups[1].Value);
	}

	private static async Task<List<JsonObject>> ViaServer(string path, CancellationToken ct)
	{
		HttpResponseMessage res;
		try
		{
			res = await Relay.GetAsync(RelayBase + "/api/v1/pcparts?path=" + Uri.EscapeDataString(path), ct);
		}
		catch (Exception ex) when (((Func<bool>)delegate
		{
			// Could not convert BlockContainer to single expression
			bool flag = !ct.IsCancellationRequested;
			if (flag)
			{
				flag = ((ex is HttpRequestException || ex is TaskCanceledException) ? true : false);
			}
			return flag;
		}).Invoke())
		{
			throw new ApiException("Магазин regard.ru не открывается напрямую, и сервер OmniDesk тоже не ответил. Проверьте интернет и попробуйте позже.");
		}
		using (res)
		{
			if (res.StatusCode == HttpStatusCode.TooManyRequests)
			{
				throw new ApiException("regard.ru ответил 429");
			}
			if (!res.IsSuccessStatusCode)
			{
				throw new ApiException($"Каталог через сервер OmniDesk: ответ {(int)res.StatusCode}");
			}
			return Parse(await res.Content.ReadAsStringAsync(ct));
		}
	}

	private static List<JsonObject> Parse(string json)
	{
		List<JsonObject> list = new List<JsonObject>();
		Collect(JsonNode.Parse(json), list);
		return list;
	}

	private static void Collect(JsonNode? n, List<JsonObject> into)
	{
		if (n is JsonObject o)
		{
			if (!o.ContainsKey("id") || !o.ContainsKey("title") || !o.ContainsKey("price") || !o.ContainsKey("brief"))
			{
				foreach (var (_, v) in o)
				{
					Collect(v, into);
				}
				return;
			}
			into.Add(o);
		}
		else
		{
			if (!(n is JsonArray a))
			{
				return;
			}
			foreach (JsonNode v2 in a)
			{
				Collect(v2, into);
			}
		}
	}

	private static string Clean(string? s)
	{
		if (s != null)
		{
			return Regex.Replace(Regex.Replace(s, "<[^>]+>", ""), "\\s+", " ").Trim();
		}
		return "";
	}
}
