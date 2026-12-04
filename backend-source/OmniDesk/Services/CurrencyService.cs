using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class CurrencyService(AppPaths paths)
{
	private static readonly string[] Mirrors = new string[2] { "https://cdn.jsdelivr.net/npm/@fawazahmed0/currency-api@{0}/v1/{1}", "https://{0}.currency-api.pages.dev/v1/{1}" };

	private readonly ConcurrentDictionary<string, (DateTime at, string date, Dictionary<string, double> rates)> _cache = new ConcurrentDictionary<string, (DateTime, string, Dictionary<string, double>)>();

	private JsonObject? _names;

	private DateTime _namesAt;

	private string CacheFile(string b)
	{
		return Path.Combine(paths.Sub("cache"), "rates_" + b + ".json");
	}

	private static async Task<JsonNode> Fetch(string version, string file, CancellationToken ct)
	{
		Exception last = null;
		string[] mirrors = Mirrors;
		foreach (string m in mirrors)
		{
			string ver = ((m.Contains("pages.dev") && version == "latest") ? "latest" : version);
			try
			{
				return await Http.GetJson(string.Format(m, ver, file), ct);
			}
			catch (Exception ex)
			{
				last = ex;
			}
		}
		throw new ApiException("Не удалось получить курсы валют: " + last?.Message, 502);
	}

	public async Task<JsonObject> Names(CancellationToken ct = default(CancellationToken))
	{
		if (_names != null && DateTime.UtcNow - _namesAt < TimeSpan.FromHours(24))
		{
			return _names;
		}
		string file = Path.Combine(paths.Sub("cache"), "currencies.json");
		try
		{
			_names = (await Fetch("latest", "currencies.min.json", ct)).AsObject();
			_namesAt = DateTime.UtcNow;
			await File.WriteAllTextAsync(file, _names.ToJsonString(), ct);
		}
		catch when (File.Exists(file))
		{
			_names = JsonNode.Parse(await File.ReadAllTextAsync(file, ct)).AsObject();
		}
		return _names;
	}

	public async Task<(string date, Dictionary<string, double> rates, bool offline)> Rates(string baseCode, CancellationToken ct = default(CancellationToken))
	{
		string b = baseCode.ToLowerInvariant();
		if (_cache.TryGetValue(b, out (DateTime, string, Dictionary<string, double>) c) && DateTime.UtcNow - c.Item1 < TimeSpan.FromHours(1))
		{
			return (date: c.Item2, rates: c.Item3, offline: false);
		}
		try
		{
			JsonNode json = await Fetch("latest", "currencies/" + b + ".min.json", ct);
			string date = json["date"]?.GetValue<string>() ?? "";
			Dictionary<string, double> rates = new Dictionary<string, double>();
			if (json[b] is JsonObject o)
			{
				foreach (var (k, v) in o)
				{
					if (v is JsonValue jv && jv.TryGetValue<double>(out var d))
					{
						rates[k] = d;
					}
				}
			}
			_cache[b] = (DateTime.UtcNow, date, rates);
			await File.WriteAllTextAsync(CacheFile(b), JsonSerializer.Serialize(new { date, rates }), ct);
			return (date: date, rates: rates, offline: false);
		}
		catch when (File.Exists(CacheFile(b)))
		{
			JsonNode saved = JsonNode.Parse(await File.ReadAllTextAsync(CacheFile(b), ct));
			Dictionary<string, double> rates2 = saved["rates"].Deserialize<Dictionary<string, double>>();
			return (date: saved["date"].GetValue<string>(), rates: rates2, offline: true);
		}
	}

	public async Task<double?> Rate(string from, string to, CancellationToken ct = default(CancellationToken))
	{
		from = from.ToLowerInvariant();
		to = to.ToLowerInvariant();
		if (from == to)
		{
			return 1.0;
		}
		Dictionary<string, double> rates = (await Rates(from, ct)).Item2;
		double r;
		return rates.TryGetValue(to, out r) ? new double?(r) : ((double?)null);
	}

	public async Task<List<object>> History(string from, string to, int days, CancellationToken ct = default(CancellationToken))
	{
		from = from.ToLowerInvariant();
		to = to.ToLowerInvariant();
		days = Math.Clamp(days, 7, 365);
		int points = Math.Min(days, 30);
		int step = Math.Max(1, days / points);
		List<DateTime> dates = (from i in Enumerable.Range(0, points)
			select DateTime.UtcNow.Date.AddDays(-(i * step) - 1)).Reverse().ToList();
		IEnumerable<Task<object>> tasks = dates.Select(async (DateTime d) =>
		{
			try
			{
				JsonNode v = (await Fetch(d.ToString("yyyy-MM-dd"), "currencies/" + from + ".min.json", ct))[from]?[to];
				return (v == null) ? null : new
				{
					date = d.ToString("yyyy-MM-dd"),
					rate = v.GetValue<double>()
				};
			}
			catch
			{
				return (object)null;
			}
		});
		return (from x in await Task.WhenAll(tasks)
			where x != null
			select (x)).ToList();
	}
}
