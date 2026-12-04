using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class WeatherService(DocStore store, EventHub hub)
{
	private const string Col = "weather-cache";

	private const int MaxPlaces = 40;

	private static readonly TimeSpan Fresh = TimeSpan.FromMinutes(10L);

	private static readonly TimeSpan IpFresh = TimeSpan.FromHours(3);

	private const string ForecastUrl = "https://api.open-meteo.com/v1/forecast?latitude={0}&longitude={1}&current=temperature_2m,relative_humidity_2m,apparent_temperature,is_day,precipitation,rain,showers,snowfall,weather_code,cloud_cover,pressure_msl,wind_speed_10m,wind_direction_10m,wind_gusts_10m,uv_index,visibility,dew_point_2m&hourly=temperature_2m,apparent_temperature,relative_humidity_2m,precipitation_probability,precipitation,weather_code,wind_speed_10m,wind_direction_10m,wind_gusts_10m,uv_index,is_day,pressure_msl&daily=weather_code,temperature_2m_max,temperature_2m_min,apparent_temperature_max,apparent_temperature_min,sunrise,sunset,daylight_duration,uv_index_max,precipitation_sum,precipitation_probability_max,precipitation_hours,wind_speed_10m_max,wind_gusts_10m_max,wind_direction_10m_dominant&timezone=auto&forecast_days=14&forecast_hours=48&wind_speed_unit=ms&timeformat=unixtime";

	private const string AirUrl = "https://air-quality-api.open-meteo.com/v1/air-quality?latitude={0}&longitude={1}&current=european_aqi,us_aqi,pm10,pm2_5,carbon_monoxide,nitrogen_dioxide,sulphur_dioxide,ozone&hourly=european_aqi,us_aqi,pm2_5,pm10&forecast_hours=48&timezone=auto&timeformat=unixtime";

	private const string GeoUrl = "https://geocoding-api.open-meteo.com/v1/search?name={0}&count={1}&language=ru&format=json";

	private readonly ConcurrentDictionary<string, (DateTime at, JsonObject data)> _mem = new ConcurrentDictionary<string, (DateTime, JsonObject)>();

	private readonly ConcurrentDictionary<string, SemaphoreSlim> _locks = new ConcurrentDictionary<string, SemaphoreSlim>();

	private (DateTime at, JsonObject data)? _ip;

	private static string F(double v)
	{
		return v.ToString("0.####", CultureInfo.InvariantCulture);
	}

	private static string Key(double lat, double lon)
	{
		return "p" + Math.Round(lat, 2).ToString("0.00", CultureInfo.InvariantCulture) + "_" + Math.Round(lon, 2).ToString("0.00", CultureInfo.InvariantCulture);
	}

	private static long Now()
	{
		return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
	}

	public async Task<JsonObject> Forecast(double lat, double lon, bool force, CancellationToken ct)
	{
		bool flag = double.IsNaN(lat) || double.IsNaN(lon);
		bool flag2 = flag;
		if (!flag2)
		{
			bool flag3 = ((lat < -90.0 || lat > 90.0) ? true : false);
			flag2 = flag3;
		}
		bool flag4 = flag2;
		if (!flag4)
		{
			bool flag3 = ((lon < -180.0 || lon > 180.0) ? true : false);
			flag4 = flag3;
		}
		if (flag4)
		{
			throw new ApiException("Неверные координаты");
		}
		string key = Key(lat, lon);
		if (!force && _mem.TryGetValue(key, out (DateTime, JsonObject) m) && DateTime.UtcNow - m.Item1 < Fresh)
		{
			return Result(m.Item2, offline: false);
		}
		SemaphoreSlim gate = _locks.GetOrAdd(key, (string _) => new SemaphoreSlim(1, 1));
		await gate.WaitAsync(ct);
		try
		{
			if (_mem.TryGetValue(key, out m) && DateTime.UtcNow - m.Item1 < TimeSpan.FromSeconds(force ? 20.0 : Fresh.TotalSeconds))
			{
				return Result(m.Item2, offline: false);
			}
			string la = F(Math.Round(lat, 4));
			string lo = F(Math.Round(lon, 4));
			Task<JsonNode> forecastTask = Http.GetJson($"https://api.open-meteo.com/v1/forecast?latitude={la}&longitude={lo}&current=temperature_2m,relative_humidity_2m,apparent_temperature,is_day,precipitation,rain,showers,snowfall,weather_code,cloud_cover,pressure_msl,wind_speed_10m,wind_direction_10m,wind_gusts_10m,uv_index,visibility,dew_point_2m&hourly=temperature_2m,apparent_temperature,relative_humidity_2m,precipitation_probability,precipitation,weather_code,wind_speed_10m,wind_direction_10m,wind_gusts_10m,uv_index,is_day,pressure_msl&daily=weather_code,temperature_2m_max,temperature_2m_min,apparent_temperature_max,apparent_temperature_min,sunrise,sunset,daylight_duration,uv_index_max,precipitation_sum,precipitation_probability_max,precipitation_hours,wind_speed_10m_max,wind_gusts_10m_max,wind_direction_10m_dominant&timezone=auto&forecast_days=14&forecast_hours=48&wind_speed_unit=ms&timeformat=unixtime", ct);
			Task<JsonNode?> airTask = Air(la, lo, ct);
			JsonNode forecast;
			try
			{
				forecast = await forecastTask;
			}
			catch (Exception ex) when (!ct.IsCancellationRequested)
			{
				JsonObject cached = Cached(key);
				if (cached != null)
				{
					JsonObject r = Result(cached, offline: true);
					r["error"] = ex.Message;
					return r;
				}
				throw new ApiException("Не удалось получить погоду: " + ex.Message, 502);
			}
			JsonNode air = (await airTask) ?? Cached(key)?["air"]?.DeepClone();
			JsonObject doc = new JsonObject
			{
				["lat"] = lat,
				["lon"] = lon,
				["fetchedAt"] = Now(),
				["forecast"] = forecast,
				["air"] = air
			};
			_mem[key] = (DateTime.UtcNow, doc);
			try
			{
				store.Put("weather-cache", doc, key);
				Prune();
			}
			catch (Exception ex2)
			{
				Log.Error("Не удалось сохранить кеш погоды", ex2);
			}
			hub.Publish("weather.updated", new { key, lat, lon });
			return Result(doc, offline: false);
		}
		finally
		{
			gate.Release();
		}
	}

	private static async Task<JsonNode?> Air(string lat, string lon, CancellationToken ct)
	{
		try
		{
			return await Http.GetJson($"https://air-quality-api.open-meteo.com/v1/air-quality?latitude={lat}&longitude={lon}&current=european_aqi,us_aqi,pm10,pm2_5,carbon_monoxide,nitrogen_dioxide,sulphur_dioxide,ozone&hourly=european_aqi,us_aqi,pm2_5,pm10&forecast_hours=48&timezone=auto&timeformat=unixtime", ct);
		}
		catch (Exception ex) when (!ct.IsCancellationRequested)
		{
			Log.Info("Качество воздуха недоступно: " + ex.Message);
			return null;
		}
	}

	private JsonObject? Cached(string key)
	{
		if (_mem.TryGetValue(key, out (DateTime, JsonObject) m))
		{
			return m.Item2;
		}
		JsonObject d = store.Get("weather-cache", key);
		if (d == null)
		{
			return null;
		}
		_mem[key] = (DateTime.MinValue, d);
		return d;
	}

	private static JsonObject Result(JsonObject data, bool offline)
	{
		JsonObject r = (JsonObject)data.DeepClone();
		r.Remove("id");
		r.Remove("createdAt");
		r.Remove("updatedAt");
		r["offline"] = offline;
		return r;
	}

	private void Prune()
	{
		List<JsonObject> docs = (from node in store.List("weather-cache")
			where node.Str("id")?.StartsWith('p') ?? false
			select node).ToList();
		if (docs.Count <= 40)
		{
			return;
		}
		foreach (JsonObject d in docs.OrderByDescending((JsonObject node) => node.Long("updatedAt").GetValueOrDefault()).Skip(40))
		{
			store.Delete("weather-cache", d.Str("id"));
		}
	}

	public async Task<List<object>> Search(string q, int count, CancellationToken ct)
	{
		q = (q ?? "").Trim();
		if (q.Length < 2)
		{
			return new List<object>();
		}
		JsonNode json;
		try
		{
			json = await Http.GetJson($"https://geocoding-api.open-meteo.com/v1/search?name={Uri.EscapeDataString(q)}&count={Math.Clamp(count, 1, 20)}&language=ru&format=json", ct);
		}
		catch (Exception ex) when (!ct.IsCancellationRequested)
		{
			throw new ApiException("Поиск городов недоступен: " + ex.Message, 502);
		}
		List<object> list = new List<object>();
		if (!(json["results"] is JsonArray arr))
		{
			return list;
		}
		foreach (JsonNode r in arr)
		{
			if (r?["latitude"] is JsonValue la && r["longitude"] is JsonValue lo)
			{
				list.Add(new
				{
					name = (r.Str("name") ?? q),
					region = r.Str("admin1"),
					country = r.Str("country"),
					countryCode = r.Str("country_code"),
					lat = la.GetValue<double>(),
					lon = lo.GetValue<double>(),
					tz = r.Str("timezone"),
					population = r.Long("population")
				});
			}
		}
		return list;
	}

	public async Task<JsonObject> Locate(bool force, CancellationToken ct)
	{
		if (!force)
		{
			(DateTime, JsonObject)? ip = _ip;
			if (ip.HasValue)
			{
				(DateTime, JsonObject) c = ip.GetValueOrDefault();
				if (DateTime.UtcNow - c.Item1 < IpFresh)
				{
					return (JsonObject)c.Item2.DeepClone();
				}
			}
		}
		JsonObject found = null;
		string error = null;
		try
		{
			JsonNode j = await Http.GetJson("http://ip-api.com/json/?lang=ru&fields=status,message,country,countryCode,regionName,city,lat,lon,timezone", ct);
			if (j.Str("status") == "success")
			{
				found = Place(j.Str("city"), j.Str("regionName"), j.Str("country"), j.Str("countryCode"), j["lat"], j["lon"], j.Str("timezone"));
			}
			else
			{
				error = j.Str("message");
			}
		}
		catch (Exception ex) when (!ct.IsCancellationRequested)
		{
			error = ex.Message;
		}
		if (found == null)
		{
			try
			{
				JsonNode j2 = await Http.GetJson("https://ipwho.is/?lang=ru&fields=success,message,city,region,country,country_code,latitude,longitude,timezone", ct);
				if (j2.Bool("success"))
				{
					found = Place(j2.Str("city"), j2.Str("region"), j2.Str("country"), j2.Str("country_code"), j2["latitude"], j2["longitude"], j2["timezone"]?.Str("id"));
				}
				else
				{
					error = j2.Str("message") ?? error;
				}
			}
			catch (Exception ex2) when (!ct.IsCancellationRequested)
			{
				error = ex2.Message;
			}
		}
		if (found != null)
		{
			found["at"] = Now();
			_ip = (DateTime.UtcNow, found);
			try
			{
				store.Put("weather-cache", found, "ip");
			}
			catch
			{
			}
			return (JsonObject)found.DeepClone();
		}
		JsonObject saved = _ip?.data ?? store.Get("weather-cache", "ip");
		if (saved != null)
		{
			JsonObject r = (JsonObject)saved.DeepClone();
			r.Remove("id");
			r.Remove("createdAt");
			r.Remove("updatedAt");
			r["offline"] = true;
			return r;
		}
		throw new ApiException("Не удалось определить местоположение: " + error, 502);
	}

	private static JsonObject? Place(string? city, string? region, string? country, string? cc, JsonNode? lat, JsonNode? lon, string? tz)
	{
		if (!(lat is JsonValue la) || !(lon is JsonValue lo))
		{
			return null;
		}
		return new JsonObject
		{
			["name"] = (string.IsNullOrWhiteSpace(city) ? (region ?? country ?? "Здесь") : city),
			["region"] = region,
			["country"] = country,
			["countryCode"] = cc,
			["lat"] = la.GetValue<double>(),
			["lon"] = lo.GetValue<double>(),
			["tz"] = tz,
			["source"] = "ip"
		};
	}
}
