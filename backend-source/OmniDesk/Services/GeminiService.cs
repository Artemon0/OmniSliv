using System;
using System.CodeDom.Compiler;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Text.RegularExpressions.Generated;
using System.Threading;
using System.Threading.Tasks;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class GeminiService(SettingsService settings, AiKeyPool pool)
{
	private const string DefaultApi = "https://generativelanguage.googleapis.com/v1beta";

	private readonly ConcurrentDictionary<string, JsonObject> _checks = new ConcurrentDictionary<string, JsonObject>();

	private static readonly Comparer<string> Newest = Comparer<string>.Create((string a, string b) =>
	{
		int num = (Family(a) != "gemini").CompareTo(Family(b) != "gemini");
		if (num == 0)
		{
			num = string.Compare(Family(a), Family(b), StringComparison.OrdinalIgnoreCase);
		}
		if (num == 0)
		{
			num = Version(b).CompareTo(Version(a));
		}
		if (num == 0)
		{
			num = IsPreview(a).CompareTo(IsPreview(b));
		}
		return (num == 0) ? string.Compare(a, b, StringComparison.OrdinalIgnoreCase) : num;
	});

	private string Api
	{
		get
		{
			string u = settings.Str("ai.providers.gemini.baseUrl", "https://generativelanguage.googleapis.com/v1beta").TrimEnd('/');
			if (u == null || u.Length <= 0)
			{
				return "https://generativelanguage.googleapis.com/v1beta";
			}
			return u;
		}
	}

	public bool HasKeys => pool.Has("gemini");

	private List<AiKeyPool.KeyEntry> Load()
	{
		return pool.Load("gemini");
	}

	private static string Mask(string key)
	{
		return AiKeyPool.Mask(key);
	}

	private JsonObject Public(AiKeyPool.KeyEntry k)
	{
		JsonObject o = pool.Public("gemini", k);
		o["check"] = (_checks.TryGetValue(k.Id, out JsonObject c) ? c.DeepClone() : null);
		return o;
	}

	public List<object> List()
	{
		return ((IEnumerable<AiKeyPool.KeyEntry>)Load()).Select((Func<AiKeyPool.KeyEntry, object>)((AiKeyPool.KeyEntry k) => Public(k))).ToList();
	}

	public List<object> Add(GeminiKeysBody body)
	{
		pool.Add("gemini", new AiKeysBody(body.Keys, body.Label), (string p) => KeyRx().IsMatch(p), "Ключ Google AI Studio начинается с «AIza» или «AQ.».");
		return List();
	}

	public List<object> Remove(string id)
	{
		pool.Remove("gemini", id);
		_checks.TryRemove(id, out JsonObject _);
		if (settings.Str("ai.providers.gemini.keyId") == id)
		{
			settings.Patch(new JsonObject { ["ai"] = new JsonObject { ["providers"] = new JsonObject { ["gemini"] = new JsonObject { ["keyId"] = "" } } } });
		}
		return List();
	}

	public List<object> Rename(string id, string? label)
	{
		pool.Patch("gemini", id, new AiKeyPatchBody(label ?? ""));
		return List();
	}

	[GeneratedCode("System.Text.RegularExpressions.Generator", "10.0.13.11305")]
	private static Regex KeyRx()
	{
		return _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__KeyRx_8.Instance;
	}

	private static HttpRequestMessage Request(HttpMethod method, string url, string key, JsonNode? body = null)
	{
		HttpRequestMessage req = new HttpRequestMessage(method, url);
		req.Headers.Add("x-goog-api-key", key);
		if (body != null)
		{
			req.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
		}
		return req;
	}

	private static string Explain(HttpStatusCode code, string body)
	{
		string status = "";
		string message = "";
		try
		{
			JsonNode err = JsonNode.Parse(body)?["error"];
			status = err?["status"]?.GetValue<string>() ?? "";
			message = err?["message"]?.GetValue<string>() ?? "";
		}
		catch
		{
			message = body;
		}
		string lower = message.ToLowerInvariant();
		string text;
		if (lower.Contains("api key not valid") || lower.Contains("api_key_invalid"))
		{
			text = "Ключ недействителен";
		}
		else if (lower.Contains("api key expired"))
		{
			text = "Срок действия ключа истёк — создайте новый в AI Studio";
		}
		else if (body.Contains("ACCESS_TOKEN_TYPE_UNSUPPORTED"))
		{
			text = "Google не принял ключ (ACCESS_TOKEN_TYPE_UNSUPPORTED). Для ключей «AQ.» это известная проблема на стороне Google: попробуйте создать ключ в другом проекте AI Studio";
		}
		else if (!lower.Contains("unrestricted") || !lower.Contains("key"))
		{
			if (code == HttpStatusCode.Unauthorized)
			{
				text = "Ключ не принят (нет авторизации)";
			}
			else if (lower.Contains("location is not supported"))
			{
				text = "Gemini API недоступен в вашем регионе (нужен VPN или другой регион)";
			}
			else if (!(status == "RESOURCE_EXHAUSTED") || !lower.Contains("limit: 0"))
			{
				switch (code)
				{
				case HttpStatusCode.TooManyRequests:
					text = "Квота исчерпана или превышен лимит запросов — попробуйте позже";
					break;
				case HttpStatusCode.Forbidden:
					text = "Доступ запрещён: ключ ограничен или Generative Language API не включён в проекте";
					break;
				case HttpStatusCode.NotFound:
					text = "Модель отключена Google или недоступна для этого ключа";
					break;
				case HttpStatusCode.BadRequest:
					text = ((!lower.Contains("modalit") && !lower.Contains("response_mime") && !lower.Contains("only supports")) ? "Некорректный запрос" : "Модель не поддерживает текстовый чат");
					break;
				case HttpStatusCode.InternalServerError:
				case HttpStatusCode.ServiceUnavailable:
					text = "Сервер Google перегружен или недоступен — попробуйте позже";
					break;
				default:
					text = $"Ошибка {(int)code}";
					break;
				}
			}
			else
			{
				text = "Нет квоты для этой модели на бесплатном тарифе (нужен платный тариф)";
			}
		}
		else
		{
			text = "Старый ключ «AIza» без ограничений больше не принимается — создайте новый ключ в AI Studio или ограничьте этот ключ Gemini API";
		}
		string text2 = text;
		if (!string.IsNullOrWhiteSpace(message))
		{
			return text2 + " (" + Http.Trim(message, 200) + ")";
		}
		return text2;
	}

	private async Task<List<JsonObject>> ListModels(string key, CancellationToken ct)
	{
		List<JsonObject> all = new List<JsonObject>();
		string token = null;
		do
		{
			string url = Api + "/models?pageSize=1000" + ((token != null) ? ("&pageToken=" + Uri.EscapeDataString(token)) : "");
			using HttpRequestMessage req = Request(HttpMethod.Get, url, key);
			using HttpResponseMessage res = await Http.Client.SendAsync(req, ct);
			string body = await res.Content.ReadAsStringAsync(ct);
			if (!res.IsSuccessStatusCode)
			{
				throw new ApiException(Explain(res.StatusCode, body), 502);
			}
			JsonNode j = JsonNode.Parse(body);
			foreach (JsonNode m in j?["models"]?.AsArray() ?? new JsonArray())
			{
				if (m is JsonObject o)
				{
					all.Add(o);
				}
			}
			token = j?["nextPageToken"]?.GetValue<string>();
		}
		while (!string.IsNullOrEmpty(token));
		return all;
	}

	private static bool SupportsChat(JsonObject m)
	{
		return m["supportedGenerationMethods"]?.AsArray().Any((JsonNode x) => x?.GetValue<string>() == "generateContent") ?? false;
	}

	private static string ShortName(JsonObject m)
	{
		return (m.Str("name") ?? "").Replace("models/", "");
	}

	private async Task<(bool ok, string? error)> Probe(string key, string model, CancellationToken ct)
	{
		JsonObject body = new JsonObject
		{
			["contents"] = new JsonArray((JsonNode)new JsonObject
			{
				["role"] = "user",
				["parts"] = new JsonArray((JsonNode)new JsonObject { ["text"] = "Hi" })
			}),
			["generationConfig"] = new JsonObject { ["maxOutputTokens"] = 8 }
		};
		try
		{
			using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
			cts.CancelAfter(TimeSpan.FromSeconds(30L));
			using HttpRequestMessage req = Request(HttpMethod.Post, Api + "/models/" + model + ":generateContent", key, body);
			using HttpResponseMessage res = await Http.Client.SendAsync(req, cts.Token);
			if (res.IsSuccessStatusCode)
			{
				return (ok: true, error: null);
			}
			HttpStatusCode statusCode = res.StatusCode;
			return (ok: false, error: Explain(statusCode, await res.Content.ReadAsStringAsync(cts.Token)));
		}
		catch (OperationCanceledException) when (!ct.IsCancellationRequested)
		{
			return (ok: false, error: "Модель не ответила за 30 секунд");
		}
		catch (HttpRequestException ex2)
		{
			return (ok: false, error: "Сеть: " + ex2.Message);
		}
	}

	private async Task<JsonObject> CheckOne(AiKeyPool.KeyEntry k, bool probe, CancellationToken ct)
	{
		JsonObject result = new JsonObject
		{
			["id"] = k.Id,
			["checkedAt"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
			["probed"] = probe
		};
		List<JsonObject> models;
		try
		{
			models = await ListModels(k.Key, ct);
		}
		catch (Exception ex) when (((ex is ApiException || ex is HttpRequestException || ex is TaskCanceledException) ? true : false) && !ct.IsCancellationRequested)
		{
			result["ok"] = false;
			result["error"] = ((ex is ApiException) ? ex.Message : ("Нет связи с Google: " + ex.Message));
			result["models"] = new JsonArray();
			return result;
		}
		List<JsonObject> chat = models.Where(SupportsChat).ToList();
		List<JsonObject> rows = chat.Select((JsonObject m) => new JsonObject
		{
			["name"] = ShortName(m),
			["displayName"] = m.Str("displayName"),
			["inputTokenLimit"] = m["inputTokenLimit"]?.DeepClone(),
			["outputTokenLimit"] = m["outputTokenLimit"]?.DeepClone()
		}).ToList();
		if (probe)
		{
			SemaphoreSlim gate = new SemaphoreSlim(4);
			try
			{
				await Task.WhenAll(((IEnumerable<JsonObject>)rows).Select((Func<JsonObject, Task>)(async (JsonObject r) =>
				{
					await gate.WaitAsync(ct);
					try
					{
						(bool, string) tuple = await Probe(k.Key, r.Str("name"), ct);
						bool ok = tuple.Item1;
						string error = tuple.Item2;
						r["ok"] = ok;
						if (error != null)
						{
							r["error"] = error;
						}
					}
					finally
					{
						gate.Release();
					}
				})));
			}
			finally
			{
				if (gate != null)
				{
					((IDisposable)gate).Dispose();
				}
			}
		}
		int working = (probe ? Enumerable.Count(rows, (JsonObject r) => r.Bool("ok")) : rows.Count);
		result["ok"] = working > 0;
		result["total"] = rows.Count;
		result["working"] = working;
		if (rows.Count == 0)
		{
			result["error"] = "Ключ рабочий, но моделей для чата нет";
		}
		else if (working == 0)
		{
			result["error"] = "Ключ рабочий, но ни одна модель не ответила (см. ошибки моделей)";
		}
		result["models"] = new JsonArray(((IEnumerable<JsonObject>)rows.OrderByDescending((JsonObject r) => !probe || r.Bool("ok")).ThenBy((JsonObject r) => r.Str("name"), Newest)).Select((Func<JsonObject, JsonNode>)((JsonObject r) => r)).ToArray());
		return result;
	}

	[GeneratedCode("System.Text.RegularExpressions.Generator", "10.0.13.11305")]
	private static Regex VersionRx()
	{
		return _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__VersionRx_9.Instance;
	}

	[GeneratedCode("System.Text.RegularExpressions.Generator", "10.0.13.11305")]
	private static Regex SpecialRx()
	{
		return _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__SpecialRx_10.Instance;
	}

	private static double Version(string name)
	{
		Match m = VersionRx().Match(name);
		if (m == null || !m.Success || !double.TryParse(m.Value, CultureInfo.InvariantCulture, out var v))
		{
			return 0.0;
		}
		return v;
	}

	private static bool IsPreview(string name)
	{
		if (!name.Contains("preview") && !name.Contains("exp"))
		{
			return name.Contains("latest");
		}
		return true;
	}

	private static string Family(string name)
	{
		return name.Split('-')[0];
	}

	private static string? Best(IEnumerable<string> names)
	{
		List<string> chat = names.Where((string n) => !SpecialRx().IsMatch(n)).OrderBy((string n) => n, Newest).ToList();
		return chat.OrderBy(Tier).ThenBy((string n) => n, Newest).FirstOrDefault();
		static int Tier(string n)
		{
			if (!n.StartsWith("gemini") || !n.Contains("flash") || n.Contains("lite"))
			{
				if (!n.StartsWith("gemini") || !n.Contains("pro"))
				{
					if (!n.StartsWith("gemini"))
					{
						return 3;
					}
					return 2;
				}
				return 1;
			}
			return 0;
		}
	}

	public async Task<List<object>> Check(GeminiCheckBody body, CancellationToken ct)
	{
		List<AiKeyPool.KeyEntry> keys = Load();
		if (keys.Count == 0)
		{
			throw new ApiException("Сначала добавьте ключ Gemini");
		}
		List<AiKeyPool.KeyEntry> targets = (string.IsNullOrEmpty(body.Id) ? keys : keys.Where((AiKeyPool.KeyEntry k) => k.Id == body.Id).ToList());
		if (targets.Count == 0)
		{
			throw new ApiException("Ключ не найден", 404);
		}
		JsonObject[] array = await Task.WhenAll(targets.Select((AiKeyPool.KeyEntry k) => CheckOne(k, body.Probe, ct)));
		foreach (JsonObject r in array)
		{
			_checks[r.Str("id")] = r;
			if (r.Bool("ok"))
			{
				pool.Reset("gemini", r.Str("id"));
			}
		}
		return List();
	}

	public async Task<List<string>> Models(CancellationToken ct)
	{
		List<AiKeyPool.KeyEntry> keys = Load();
		if (keys.Count == 0)
		{
			throw new ApiException("Сначала добавьте ключ Gemini в «Настройках ИИ» — список моделей берётся у Google");
		}
		List<string> names = new List<string>();
		Exception last = null;
		foreach (AiKeyPool.KeyEntry k in Ordered(keys, settings.Str("ai.providers.gemini.keyId")))
		{
			if (_checks.TryGetValue(k.Id, out JsonObject c))
			{
				JsonNode? jsonNode = c["models"];
				names.AddRange(((jsonNode != null) ? (from m in jsonNode.AsArray().OfType<JsonObject>()
					where !c.Bool("probed") || m.Bool("ok")
					select m.Str("name")) : null) ?? Array.Empty<string>());
				if (!c.Bool("ok"))
				{
					string err = c.Str("error");
					if (err != null)
					{
						last = new ApiException("Ключ " + (k.Label ?? Mask(k.Key)) + ": " + err, 502);
					}
				}
			}
			else
			{
				try
				{
					List<string> list = names;
					list.AddRange((await ListModels(k.Key, ct)).Where(SupportsChat).Select(ShortName));
				}
				catch (ApiException ex)
				{
					last = ex;
				}
			}
		}
		if (names.Count == 0 && last != null)
		{
			throw last;
		}
		return names.Where((string n) => n.Length > 0).Distinct().OrderBy((string n) => n, Newest)
			.ToList();
	}

	private static IEnumerable<AiKeyPool.KeyEntry> Ordered(List<AiKeyPool.KeyEntry> keys, string preferred)
	{
		return keys.OrderByDescending((AiKeyPool.KeyEntry k) => k.Id == preferred);
	}

	public async Task<string> ResolveModel(string model, ICollection<string> dead, CancellationToken ct)
	{
		model = model.Replace("models/", "").Trim();
		if (model.Length > 0 && model != "auto")
		{
			return model;
		}
		return Best((await Models(ct)).Where((string n) => !dead.Contains(n))) ?? throw new AiCallException("Gemini: ни одной рабочей модели — нажмите «Проверить» в настройках ИИ", AiFailKind.Model);
	}

	public bool KeyAllows(string id, string model)
	{
		if (_checks.TryGetValue(id, out JsonObject c) && c.Bool("probed"))
		{
			JsonNode? jsonNode = c["models"];
			if (jsonNode == null)
			{
				return false;
			}
			return jsonNode.AsArray().OfType<JsonObject>().Any((JsonObject m) => m.Str("name") == model && m.Bool("ok"));
		}
		return true;
	}

	private static AiFailKind Classify(HttpStatusCode code, string text, string body)
	{
		if (text.StartsWith("Ключ недействителен") || text.StartsWith("Срок действия") || body.Contains("ACCESS_TOKEN_TYPE_UNSUPPORTED"))
		{
			return AiFailKind.Auth;
		}
		if (!text.StartsWith("Gemini API недоступен в вашем регионе"))
		{
			if (code < HttpStatusCode.InternalServerError)
			{
				switch (code)
				{
				case HttpStatusCode.TooManyRequests:
					if (text.StartsWith("Нет квоты для этой модели"))
					{
						return AiFailKind.Model;
					}
					return (body.Contains("per day", StringComparison.OrdinalIgnoreCase) || body.Contains("PerDay", StringComparison.Ordinal)) ? AiFailKind.Quota : AiFailKind.RateLimit;
				case HttpStatusCode.Unauthorized:
				case HttpStatusCode.Forbidden:
					return AiFailKind.Auth;
				case HttpStatusCode.NotFound:
					return AiFailKind.Model;
				case HttpStatusCode.BadRequest:
					if (text.StartsWith("Модель не поддерживает"))
					{
						return AiFailKind.Model;
					}
					goto default;
				case HttpStatusCode.RequestTimeout:
					break;
				default:
					return AiFailKind.Fatal;
				}
			}
			return AiFailKind.Transient;
		}
		return AiFailKind.Fatal;
	}

	public async IAsyncEnumerable<string> StreamOnce(AiKeyPool.KeyEntry k, string model, string system, List<ChatMessage> messages, [EnumeratorCancellation] CancellationToken ct)
	{
		JsonObject body = new JsonObject { ["contents"] = new JsonArray(((IEnumerable<ChatMessage>)messages).Select((Func<ChatMessage, JsonNode>)((ChatMessage m) => new JsonObject
		{
			["role"] = ((m.Role == "assistant") ? "model" : "user"),
			["parts"] = new JsonArray((JsonNode)new JsonObject { ["text"] = m.Content })
		})).ToArray()) };
		if (!string.IsNullOrWhiteSpace(system))
		{
			body["systemInstruction"] = new JsonObject { ["parts"] = new JsonArray((JsonNode)new JsonObject { ["text"] = system }) };
		}
		if (settings.At("ai.temperature") is JsonValue tv && tv.TryGetValue<double>(out var temp))
		{
			body["generationConfig"] = new JsonObject { ["temperature"] = temp };
		}
		using HttpRequestMessage req = Request(HttpMethod.Post, Api + "/models/" + Uri.EscapeDataString(model) + ":streamGenerateContent?alt=sse", k.Key, body);
		HttpResponseMessage res;
		try
		{
			res = await Http.Streaming.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
		}
		catch (HttpRequestException ex)
		{
			throw new AiCallException("Нет связи с Google Gemini: " + ex.Message, AiFailKind.Transient);
		}
		using (res)
		{
			if (!res.IsSuccessStatusCode)
			{
				string raw = await res.Content.ReadAsStringAsync(ct);
				string text = Explain(res.StatusCode, raw);
				throw new AiCallException("Gemini: " + text, Classify(res.StatusCode, text, raw), AiCallException.RetryAfterOf(res));
			}
			await using Stream stream = await res.Content.ReadAsStreamAsync(ct);
			using StreamReader reader = new StreamReader(stream, Encoding.UTF8);
			bool isThought = default;
			while (true)
			{
				string line = await reader.ReadLineAsync(ct);
				if (line == null)
				{
					break;
				}
				if (!line.StartsWith("data:"))
				{
					continue;
				}
				JsonNode j;
				try
				{
					string text2 = line;
					j = JsonNode.Parse(text2.Substring(5, text2.Length - 5).Trim());
				}
				catch
				{
					continue;
				}
				if (j?["error"] is JsonObject err)
				{
					throw new AiCallException("Gemini: " + err.Str("message"), AiFailKind.Transient);
				}
				if (j?["promptFeedback"]?["blockReason"] is JsonValue br)
				{
					throw new AiCallException($"Gemini заблокировал запрос: {br}", AiFailKind.Fatal);
				}
				JsonNode cand = j?["candidates"]?[0];
				foreach (JsonNode part in cand?["content"]?["parts"]?.AsArray() ?? new JsonArray())
				{
					if (!((part?["thought"] is JsonValue th && th.TryGetValue<bool>(out isThought)) & isThought))
					{
						string s = part?["text"]?.GetValue<string>();
						if (!string.IsNullOrEmpty(s))
						{
							yield return s;
						}
					}
				}
				bool flag;
				switch (cand?["finishReason"]?.GetValue<string>())
				{
				case "SAFETY":
				case "PROHIBITED_CONTENT":
				case "BLOCKLIST":
				case "SPII":
					flag = true;
					break;
				default:
					flag = false;
					break;
				}
				if (flag)
				{
					throw new AiCallException("Gemini прервал ответ фильтром безопасности", AiFailKind.Fatal);
				}
			}
		}
	}
}
