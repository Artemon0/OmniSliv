using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class TranslateService(SettingsService settings, GeminiService gemini, AiService ai)
{
	private sealed record Piece(string Text, string? Src, string? Translit, JsonArray? Dict, string Provider);

	private sealed class RateLimitedException(TimeSpan? retryAfter) : Exception("HTTP 429")
	{
		public TimeSpan? RetryAfter { get; } = retryAfter;
	}

	private sealed class TransientException(string message, TimeSpan? retryAfter = null) : Exception(message)
	{
		public TimeSpan? RetryAfter { get; } = retryAfter;
	}

	private const string GtxEndpoint = "https://translate.googleapis.com/translate_a/single?client=gtx&ie=UTF-8&oe=UTF-8&dj=1&dt=t";

	private const string Clients5Endpoint = "https://clients5.google.com/translate_a/t?client=dict-chrome-ex";

	private const string MyMemoryEndpoint = "https://api.mymemory.translated.net/get";

	private const int ChunkSize = 4000;

	private const int MaxText = 60000;

	private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);

	private readonly ConcurrentDictionary<string, Piece> _cache = new ConcurrentDictionary<string, Piece>();

	private DateTime _gtxBlockedUntil = DateTime.MinValue;

	private DateTime _c5BlockedUntil = DateTime.MinValue;

	private DateTime _geminiBlockedUntil = DateTime.MinValue;

	public async Task<object> Translate(string text, string from, string to, CancellationToken ct)
	{
		from = (string.IsNullOrWhiteSpace(from) ? "auto" : from);
		if (string.IsNullOrWhiteSpace(text))
		{
			return new
			{
				text = "",
				src = from,
				translit = (string)null,
				dict = Array.Empty<object>(),
				provider = (string)null
			};
		}
		if (string.IsNullOrWhiteSpace(to))
		{
			throw new ApiException("Не выбран язык перевода");
		}
		text = text.Replace("\r\n", "\n");
		if (text.Length > 60000)
		{
			throw new ApiException($"Слишком длинный текст: {text.Length:N0} симв. Максимум — {60000:N0}, переводите по частям.");
		}
		List<string> chunks = Chunk(text, 4000);
		bool single = chunks.Count == 1;
		bool wantDict = single && text.Trim().Length <= 60;
		bool allowMyMemory = text.Trim().Length <= 5000;
		StringBuilder sb = new StringBuilder();
		string src = null;
		string translit = null;
		JsonArray dict = null;
		HashSet<string> providers = new HashSet<string>();
		bool useGate = !single;
		if (useGate)
		{
			await _gate.WaitAsync(ct);
		}
		try
		{
			int sent = 0;
			foreach (string chunk in chunks)
			{
				var (lead, core, trail) = SplitEdges(chunk);
				if (core.Length == 0)
				{
					sb.Append(chunk);
					continue;
				}
				string key = $"{from}|{to}|{wantDict}|{core}";
				if (!_cache.TryGetValue(key, out Piece p))
				{
					if (sent++ > 0)
					{
						await Task.Delay(250, ct);
					}
					p = await TranslateChunk(core, from, to, wantDict, allowMyMemory, ct);
					if (_cache.Count > 400)
					{
						_cache.Clear();
					}
					_cache[key] = p;
				}
				sb.Append(lead).Append(p.Text).Append(trail);
				if (src == null)
				{
					src = p.Src;
				}
				if (single)
				{
					translit = p.Translit;
				}
				if (dict == null)
				{
					dict = p.Dict;
				}
				providers.Add(p.Provider);
			}
		}
		finally
		{
			if (useGate)
			{
				_gate.Release();
			}
		}
		var dictOut = dict?.Select((JsonNode d) =>
		{
			string pos = d?["pos"]?.GetValue<string>();
			JsonArray obj = d?["terms"] as JsonArray;
			return new
			{
				pos = pos,
				terms = ((obj != null) ? obj.Select((JsonNode t) => t?.GetValue<string>()).Take(8) : null)
			};
		}).ToList();
		string provider = providers.FirstOrDefault((string x) => x != "google") ?? "google";
		return new
		{
			text = sb.ToString(),
			src = src,
			translit = translit,
			dict = dictOut,
			provider = provider
		};
	}

	private static (string lead, string core, string trail) SplitEdges(string s)
	{
		string core = s.Trim();
		if (core.Length == 0)
		{
			return (lead: s, core: "", trail: "");
		}
		int lead = s.Length - s.TrimStart().Length;
		string item = s.Substring(0, lead);
		int num = lead + core.Length;
		return (lead: item, core: core, trail: s.Substring(num, s.Length - num));
	}

	private async Task<Piece> TranslateChunk(string text, string from, string to, bool wantDict, bool allowMyMemory, CancellationToken ct)
	{
		List<string> errors = new List<string>();
		bool limited = false;
		string geminiError = null;
		if (DateTime.UtcNow >= _gtxBlockedUntil)
		{
			try
			{
				return await WithRetry(() => Gtx(text, from, to, wantDict, ct), 3, ct);
			}
			catch (RateLimitedException)
			{
				limited = true;
				_gtxBlockedUntil = DateTime.UtcNow.AddSeconds(60.0);
				errors.Add("Google: HTTP 429");
			}
			catch (Exception ex2) when (!ct.IsCancellationRequested)
			{
				errors.Add("Google: " + ex2.Message);
			}
		}
		else
		{
			limited = true;
		}
		if (DateTime.UtcNow >= _c5BlockedUntil)
		{
			try
			{
				return await WithRetry(() => Clients5(text, from, to, ct), 2, ct);
			}
			catch (RateLimitedException)
			{
				limited = true;
				_c5BlockedUntil = DateTime.UtcNow.AddSeconds(60.0);
				errors.Add("Google (запасной): HTTP 429");
			}
			catch (Exception ex4) when (!ct.IsCancellationRequested)
			{
				errors.Add("Google (запасной): " + ex4.Message);
			}
		}
		if (gemini.HasKeys && DateTime.UtcNow >= _geminiBlockedUntil)
		{
			using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
			cts.CancelAfter(TimeSpan.FromSeconds(30L));
			try
			{
				return await Gemini(text, from, to, cts.Token);
			}
			catch (Exception ex5) when (!ct.IsCancellationRequested)
			{
				_geminiBlockedUntil = DateTime.UtcNow.AddSeconds(60.0);
				geminiError = ((ex5 is OperationCanceledException) ? "не ответил за 30 секунд" : ex5.Message);
				errors.Add("Gemini: " + ShortReason(geminiError));
			}
		}
		if (allowMyMemory)
		{
			try
			{
				return await MyMemory(text, from, to, ct);
			}
			catch (Exception ex6) when (!ct.IsCancellationRequested)
			{
				errors.Add("MyMemory: " + ex6.Message);
			}
		}
		Console.Error.WriteLine("[translate] all providers failed: " + string.Join("; ", errors));
		if (limited)
		{
			throw new ApiException((geminiError != null) ? ("Google Переводчик временно ограничил запросы, а запасной Gemini не ответил (" + ShortReason(geminiError) + "). Подождите минуту и повторите.") : "Google Переводчик временно ограничил запросы (HTTP 429). Подождите минуту и повторите — или добавьте ключ Gemini в «ИИ ассистент → Настройки», тогда перевод пойдёт через него.", 502);
		}
		throw new ApiException("Перевод недоступен (" + string.Join("; ", errors) + "). Проверьте подключение к интернету и повторите.", 502);
	}

	private static string ShortReason(string msg)
	{
		int colon = msg.IndexOf("]: ", StringComparison.Ordinal);
		if (colon > 0)
		{
			string text = msg;
			int num = colon + 3;
			msg = text.Substring(num, text.Length - num);
		}
		int paren = msg.IndexOf(" (", StringComparison.Ordinal);
		if (paren > 0)
		{
			msg = msg.Substring(0, paren);
		}
		if (msg.Length <= 120)
		{
			return msg;
		}
		return msg.Substring(0, 120) + "…";
	}

	private static async Task<Piece> WithRetry(Func<Task<Piece>> call, int attempts, CancellationToken ct)
	{
		int n = 0;
		while (true)
		{
			TimeSpan? hint;
			try
			{
				return await call();
			}
			catch (RateLimitedException ex) when (n < attempts - 1)
			{
				hint = ex.RetryAfter;
			}
			catch (TransientException ex2) when (n < attempts - 1)
			{
				hint = ex2.RetryAfter;
			}
			catch (HttpRequestException) when (n < attempts - 1)
			{
				hint = null;
			}
			catch (TaskCanceledException) when (!ct.IsCancellationRequested && n < attempts - 1)
			{
				hint = null;
			}
			TimeSpan delay = hint ?? TimeSpan.FromSeconds(Math.Pow(2.0, n));
			if (delay > TimeSpan.FromSeconds(6L))
			{
				delay = TimeSpan.FromSeconds(6L);
			}
			if (delay < TimeSpan.Zero)
			{
				delay = TimeSpan.Zero;
			}
			await Task.Delay(delay + TimeSpan.FromMilliseconds(Random.Shared.Next(0, 300)), ct);
			n++;
		}
	}

	private static void EnsureOk(HttpResponseMessage res)
	{
		if (res.IsSuccessStatusCode)
		{
			return;
		}
		int code = (int)res.StatusCode;
		RetryConditionHeaderValue h = res.Headers.RetryAfter;
		TimeSpan? timeSpan;
		if (h == null)
		{
			timeSpan = null;
		}
		else
		{
			TimeSpan? delta = h.Delta;
			if (!delta.HasValue)
			{
				DateTimeOffset? date = h.Date;
				if (date.HasValue)
				{
					DateTimeOffset d = date.GetValueOrDefault();
					timeSpan = d - DateTimeOffset.UtcNow;
				}
				else
				{
					timeSpan = null;
				}
			}
			else
			{
				timeSpan = delta;
			}
		}
		TimeSpan? ra = timeSpan;
		if (code == 429)
		{
			throw new RateLimitedException(ra);
		}
		if (code >= 500)
		{
			throw new TransientException($"HTTP {code}", ra);
		}
		throw new ApiException($"HTTP {code}", 502);
	}

	private static async Task<Piece> Gtx(string text, string from, string to, bool wantDict, CancellationToken ct)
	{
		string url = $"{"https://translate.googleapis.com/translate_a/single?client=gtx&ie=UTF-8&oe=UTF-8&dj=1&dt=t"}&dt=rm{(wantDict ? "&dt=bd" : "")}&sl={Uri.EscapeDataString(from)}&tl={Uri.EscapeDataString(to)}";
		using FormUrlEncodedContent content = new FormUrlEncodedContent(new _003C_003Ez__ReadOnlySingleElementList<KeyValuePair<string, string>>(new KeyValuePair<string, string>("q", text)));
		using HttpResponseMessage res = await Http.Client.PostAsync(url, content, ct);
		EnsureOk(res);
		JsonNode json = JsonNode.Parse(await res.Content.ReadAsStringAsync(ct));
		StringBuilder sb = new StringBuilder();
		string translit = null;
		if (json["sentences"] is JsonArray sentences)
		{
			foreach (JsonNode s in sentences)
			{
				if (s?["trans"] is JsonValue t)
				{
					sb.Append(t.GetValue<string>());
				}
				if (s?["translit"] is JsonValue tl)
				{
					translit = tl.GetValue<string>();
				}
			}
		}
		if (sb.Length == 0)
		{
			throw new TransientException("пустой ответ");
		}
		return new Piece(sb.ToString(), json["src"]?.GetValue<string>(), translit, json["dict"] as JsonArray, "google");
	}

	private static async Task<Piece> Clients5(string text, string from, string to, CancellationToken ct)
	{
		string url = $"{"https://clients5.google.com/translate_a/t?client=dict-chrome-ex"}&sl={Uri.EscapeDataString(from)}&tl={Uri.EscapeDataString(to)}";
		using FormUrlEncodedContent content = new FormUrlEncodedContent(new _003C_003Ez__ReadOnlySingleElementList<KeyValuePair<string, string>>(new KeyValuePair<string, string>("q", text)));
		using HttpResponseMessage res = await Http.Client.PostAsync(url, content, ct);
		EnsureOk(res);
		JsonNode first = ((JsonNode.Parse(await res.Content.ReadAsStringAsync(ct)) is JsonArray json) ? json.FirstOrDefault() : null);
		string t = null;
		string src = null;
		if (first is JsonArray a)
		{
			t = a.ElementAtOrDefault(0)?.GetValue<string>();
			src = a.ElementAtOrDefault(1)?.GetValue<string>();
		}
		else if (first is JsonValue v)
		{
			t = v.GetValue<string>();
			src = ((from == "auto") ? null : from);
		}
		if (string.IsNullOrEmpty(t))
		{
			throw new TransientException("пустой ответ");
		}
		return new Piece(t.Replace("\r\n", "\n"), src, null, null, "google");
	}

	private async Task<Piece> Gemini(string text, string from, string to, CancellationToken ct)
	{
		string source = ((from == "auto") ? "" : (" from " + Lang(from)));
		string system = $"You are a professional translator. Translate the user's text{source} into {Lang(to)}. " + "Output only the translation, keep the original line breaks, numbering and formatting, add no comments or quotes.";
		string model = settings.Str("ai.providers.gemini.model");
		StringBuilder sb = new StringBuilder();
		await foreach (string s in ai.Text(new ChatRequest(new List<ChatMessage>(1)
		{
			new ChatMessage("user", text)
		}, "gemini", model, system, new List<AiStep>()), ct))
		{
			sb.Append(s);
		}
		string r = sb.ToString();
		if (r.StartsWith("_Модель ", StringComparison.Ordinal))
		{
			int cut = r.IndexOf("_\n\n", StringComparison.Ordinal);
			if (cut > 0)
			{
				string text2 = r;
				int num = cut + 3;
				r = text2.Substring(num, text2.Length - num);
			}
		}
		if (string.IsNullOrWhiteSpace(r))
		{
			throw new ApiException("Gemini: пустой ответ", 502);
		}
		return new Piece(r.Trim(), (from == "auto") ? null : from, null, null, "gemini");
	}

	private static async Task<Piece> MyMemory(string text, string from, string to, CancellationToken ct)
	{
		string src = ((from == "auto") ? GuessLang(text) : from);
		if (src == to)
		{
			return new Piece(text, src, null, null, "mymemory");
		}
		StringBuilder sb = new StringBuilder();
		int n = 0;
		foreach (string part in Chunk(text, 450))
		{
			var (lead, core, trail) = SplitEdges(part);
			if (core.Length == 0)
			{
				sb.Append(part);
				continue;
			}
			if (n++ > 0)
			{
				await Task.Delay(200, ct);
			}
			string url = $"{"https://api.mymemory.translated.net/get"}?q={Uri.EscapeDataString(core)}&langpair={Uri.EscapeDataString(src)}|{Uri.EscapeDataString(to)}";
			using HttpResponseMessage res = await Http.Client.GetAsync(url, ct);
			EnsureOk(res);
			JsonNode json = JsonNode.Parse(await res.Content.ReadAsStringAsync(ct));
			if (json["quotaFinished"]?.GetValue<bool>() ?? false)
			{
				throw new ApiException("исчерпан дневной лимит", 502);
			}
			string t = json["responseData"]?["translatedText"]?.GetValue<string>();
			if (json["responseStatus"]?.ToString() != "200" || string.IsNullOrEmpty(t))
			{
				string d = json["responseDetails"]?.ToString();
				throw new ApiException((d != null && d.Length > 0) ? d : "ошибка сервиса", 502);
			}
			sb.Append(lead).Append(WebUtility.HtmlDecode(t)).Append(trail);
		}
		return new Piece(sb.ToString(), src, null, null, "mymemory");
	}

	private static string GuessLang(string text)
	{
		int cyr = 0;
		int lat = 0;
		foreach (char c in text)
		{
			if (c >= 'Ѐ' && c <= 'ӿ')
			{
				cyr++;
				continue;
			}
			bool flag;
			switch (c)
			{
			case 'A':
			case 'B':
			case 'C':
			case 'D':
			case 'E':
			case 'F':
			case 'G':
			case 'H':
			case 'I':
			case 'J':
			case 'K':
			case 'L':
			case 'M':
			case 'N':
			case 'O':
			case 'P':
			case 'Q':
			case 'R':
			case 'S':
			case 'T':
			case 'U':
			case 'V':
			case 'W':
			case 'X':
			case 'Y':
			case 'Z':
			case 'a':
			case 'b':
			case 'c':
			case 'd':
			case 'e':
			case 'f':
			case 'g':
			case 'h':
			case 'i':
			case 'j':
			case 'k':
			case 'l':
			case 'm':
			case 'n':
			case 'o':
			case 'p':
			case 'q':
			case 'r':
			case 's':
			case 't':
			case 'u':
			case 'v':
			case 'w':
			case 'x':
			case 'y':
			case 'z':
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (flag)
			{
				lat++;
			}
		}
		if (cyr <= lat)
		{
			return "en";
		}
		if (text.IndexOfAny(new char[3] { 'і', 'ї', 'є' }) < 0)
		{
			return "ru";
		}
		return "uk";
	}

	private static string Lang(string code)
	{
		try
		{
			return new CultureInfo(code).EnglishName;
		}
		catch
		{
			return code;
		}
	}

	public async Task<byte[]> Speak(string text, string lang, CancellationToken ct)
	{
		if (text.Length > 200)
		{
			text = text.Substring(0, 200);
		}
		string url = "https://translate.google.com/translate_tts?ie=UTF-8&client=tw-ob&tl=" + Uri.EscapeDataString(lang) + "&q=" + Uri.EscapeDataString(text);
		return await Http.Client.GetByteArrayAsync(url, ct);
	}

	private static List<string> Chunk(string text, int max)
	{
		if (text.Length <= max)
		{
			int num = 1;
			List<string> list = new List<string>(num);
			CollectionsMarshal.SetCount(list, num);
			Span<string> span = CollectionsMarshal.AsSpan(list);
			int index = 0;
			span[index] = text;
			return list;
		}
		List<string> units = new List<string>();
		string[] array = Regex.Split(text, "(?<=\\n)");
		foreach (string para in array)
		{
			if (para.Length == 0)
			{
				continue;
			}
			if (para.Length <= max)
			{
				units.Add(para);
				continue;
			}
			string[] array2 = Regex.Split(para, "(?<=[.!?…。！？;:]\\s)");
			foreach (string sentence in array2)
			{
				string s = sentence;
				while (s.Length > max)
				{
					int cut = s.LastIndexOf(' ', max - 1);
					if (cut < max / 2)
					{
						cut = max - 1;
					}
					units.Add(s.Substring(0, cut + 1));
					string text2 = s;
					int index = cut + 1;
					s = text2.Substring(index, text2.Length - index);
				}
				if (s.Length > 0)
				{
					units.Add(s);
				}
			}
		}
		List<string> res = new List<string>();
		StringBuilder sb = new StringBuilder();
		foreach (string u in units)
		{
			if (sb.Length + u.Length > max && sb.Length > 0)
			{
				res.Add(sb.ToString());
				sb.Clear();
			}
			sb.Append(u);
		}
		if (sb.Length > 0)
		{
			res.Add(sb.ToString());
		}
		return res;
	}
}
