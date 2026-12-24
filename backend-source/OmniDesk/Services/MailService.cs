using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Text.RegularExpressions.Generated;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class MailService(DocStore store, EventHub hub) : BackgroundService
{
	private const string GuerrillaApi = "https://api.guerrillamail.com/ajax.php";

	private static readonly string[] Apis = new string[2] { "https://api.mail.tm", "https://api.mail.gw" };

	[GeneratedCode("System.Text.RegularExpressions.Generator", "10.0.13.11305")]
	private static Regex CodeRx()
	{
		return _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__CodeRx_11.Instance;
	}

	private static bool IsGuerrilla(MailBox b)
	{
		return b.Api.StartsWith("https://api.guerrillamail.com", StringComparison.OrdinalIgnoreCase);
	}

	private static async Task<JsonNode> Call(HttpMethod m, string url, string? token, object? body, CancellationToken ct)
	{
		using HttpRequestMessage req = new HttpRequestMessage(m, url);
		req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
		if (token != null)
		{
			req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
		}
		if (body != null)
		{
			req.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
		}
		using HttpResponseMessage res = await Http.Client.SendAsync(req, ct);
		string text = await res.Content.ReadAsStringAsync(ct);
		if (!res.IsSuccessStatusCode)
		{
			throw new ApiException($"Почтовый сервис: HTTP {(int)res.StatusCode} {Http.Trim(text, 160)}", 502);
		}
		return Parse(text, "Почтовый сервис");
	}

	private static JsonNode Parse(string text, string service)
	{
		if (string.IsNullOrWhiteSpace(text))
		{
			return new JsonObject();
		}
		JsonNode? node;
		try
		{
			node = JsonNode.Parse(text);
		}
		catch (JsonException)
		{
			throw new ApiException($"{service}: неожиданный ответ {Http.Trim(text, 160)}", 502);
		}
		if (node is JsonObject obj && obj["error"] is JsonValue err)
		{
			string message = err.TryGetValue<string>(out string? value) ? value : err.ToJsonString();
			throw new ApiException($"{service}: {message}", 502);
		}
		return node ?? new JsonObject();
	}

	private static async Task<JsonNode> Guerrilla(string function, string? token, string? extra, CancellationToken ct)
	{
		string url = GuerrillaApi + "?f=" + Uri.EscapeDataString(function) + "&lang=en";
		if (token != null)
		{
			url += "&sid_token=" + Uri.EscapeDataString(token);
		}
		if (extra != null)
		{
			url += "&" + extra;
		}
		using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, url);
		req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
		using HttpResponseMessage res = await Http.Client.SendAsync(req, ct);
		string text = await res.Content.ReadAsStringAsync(ct);
		if (!res.IsSuccessStatusCode)
		{
			throw new ApiException($"Почтовый сервис: HTTP {(int)res.StatusCode} {Http.Trim(text, 160)}", 502);
		}
		return Parse(text, "Guerrilla Mail");
	}

	private static JsonArray Members(JsonNode n)
	{
		return (n as JsonArray) ?? (n["hydra:member"] as JsonArray) ?? new JsonArray();
	}

	private static string GuerrillaTime(JsonNode m)
	{
		long ts = m.Long("mail_timestamp") ?? 0;
		if (ts <= 0)
		{
			ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
		}
		return DateTimeOffset.FromUnixTimeSeconds(ts).UtcDateTime.ToString("o");
	}

	private static string StripHtml(string html)
	{
		string s = Regex.Replace(html, "<[^>]+>", " ");
		s = System.Net.WebUtility.HtmlDecode(s);
		return Regex.Replace(s, "\\s+", " ").Trim();
	}

	public async Task<MailBox> Create(CancellationToken ct)
	{
		List<string> errors = new List<string>();
		try
		{
			JsonNode issued = await Guerrilla("get_email_address", null, null, ct);
			string address = issued.Str("email_addr") ?? throw new ApiException("Не выдан адрес");
			string token = issued.Str("sid_token") ?? throw new ApiException("Не выдан токен");
			MailBox box = new MailBox
			{
				Api = GuerrillaApi,
				Address = address,
				Password = "",
				Token = token
			};
			store.PutAs("mailboxes", box.Id, box);
			hub.Publish("mail.changed");
			return box;
		}
		catch (OperationCanceledException)
		{
			throw;
		}
		catch (Exception ex)
		{
			errors.Add("Guerrilla Mail: " + ex.Message);
		}
		foreach (string api in Apis)
		{
			try
			{
				JsonArray domains = Members(await Call(HttpMethod.Get, api + "/domains", null, null, ct));
				string domain = domains.FirstOrDefault((JsonNode d) => d.Bool("isActive", def: true))?.Str("domain") ?? throw new ApiException("Нет доступных доменов");
				string login = Convert.ToHexString(RandomNumberGenerator.GetBytes(5)).ToLowerInvariant();
				MailBox box2 = new MailBox
				{
					Api = api,
					Address = login + "@" + domain,
					Password = Convert.ToBase64String(RandomNumberGenerator.GetBytes(12))
				};
				await Call(HttpMethod.Post, api + "/accounts", null, new
				{
					address = box2.Address,
					password = box2.Password
				}, ct);
				box2.Token = (await Call(HttpMethod.Post, api + "/token", null, new
				{
					address = box2.Address,
					password = box2.Password
				}, ct)).Str("token") ?? throw new ApiException("Не получен токен");
				store.PutAs("mailboxes", box2.Id, box2);
				hub.Publish("mail.changed");
				return box2;
			}
			catch (OperationCanceledException)
			{
				throw;
			}
			catch (Exception ex2)
			{
				errors.Add(api + ": " + ex2.Message);
			}
		}
		throw new ApiException("Не удалось создать ящик: " + string.Join("; ", errors), 502);
	}

	public List<object> Boxes()
	{
		return ((IEnumerable<MailBox>)store.ListAs<MailBox>("mailboxes")).Select((Func<MailBox, object>)((MailBox b) => new
		{
			id = b.Id,
			address = b.Address,
			api = b.Api
		})).ToList();
	}

	private MailBox Box(string id)
	{
		return store.GetAs<MailBox>("mailboxes", id) ?? throw new ApiException("Ящик не найден", 404);
	}

	private static bool IsWelcome(JsonNode m)
	{
		return string.Equals(m.Str("mail_from"), "no-reply@guerrillamail.com", StringComparison.OrdinalIgnoreCase)
			&& (m.Str("mail_subject") ?? "").StartsWith("Welcome to Guerrilla Mail", StringComparison.OrdinalIgnoreCase);
	}

	private async Task<List<JsonNode>> FetchList(MailBox b, CancellationToken ct)
	{
		if (IsGuerrilla(b))
		{
			JsonNode res = await Guerrilla("get_email_list", b.Token, "offset=0", ct);
			// При истёкшем или неизвестном sid_token Guerrilla отвечает HTTP 200 без поля list,
			// поэтому пустой список нельзя считать пустым ящиком — это потерянная сессия.
			if (res["list"] is not JsonArray items)
			{
				throw new ApiException("Ящик Guerrilla Mail истёк (письма хранятся 1 час) — создайте новый адрес", 410);
			}
			return items.OfType<JsonNode>().Where((JsonNode m) => !IsWelcome(m)).ToList();
		}
		return Members(await Call(HttpMethod.Get, b.Api + "/messages", b.Token, null, ct)).OfType<JsonNode>().ToList();
	}

	private static string? NodeId(MailBox b, JsonNode m)
	{
		if (!IsGuerrilla(b))
		{
			return m.Str("id");
		}
		return m.Long("mail_id")?.ToString() ?? m.Str("mail_id");
	}

	private static string? NodeSubject(MailBox b, JsonNode m)
	{
		return IsGuerrilla(b) ? m.Str("mail_subject") : m.Str("subject");
	}

	private static string? NodeIntro(MailBox b, JsonNode m)
	{
		return IsGuerrilla(b) ? m.Str("mail_excerpt") : m.Str("intro");
	}

	private static string? NodeFrom(MailBox b, JsonNode m)
	{
		if (!IsGuerrilla(b))
		{
			return m?["from"].Str("address");
		}
		return m.Str("mail_from");
	}

	public async Task<object> Messages(string id, CancellationToken ct)
	{
		MailBox b = Box(id);
		List<JsonNode> list = await FetchList(b, ct);
		return list.Select((JsonNode m) => new
		{
			id = NodeId(b, m),
			from = NodeFrom(b, m),
			fromName = (IsGuerrilla(b) ? null : m?["from"].Str("name")),
			subject = NodeSubject(b, m),
			intro = NodeIntro(b, m),
			seen = (IsGuerrilla(b) ? ((m.Long("mail_read") ?? 0) != 0) : m.Bool("seen")),
			createdAt = (IsGuerrilla(b) ? GuerrillaTime(m) : m.Str("createdAt")),
			code = ExtractCode(NodeSubject(b, m) + " " + NodeIntro(b, m))
		}).ToList();
	}

	public async Task<object> Message(string id, string msgId, CancellationToken ct)
	{
		MailBox b = Box(id);
		if (IsGuerrilla(b))
		{
			JsonNode g = await Guerrilla("fetch_email", b.Token, "email_id=" + Uri.EscapeDataString(msgId), ct);
			if (g is not JsonObject)
			{
				throw new ApiException("Письмо не найдено или уже удалено", 404);
			}
			string subject = g.Str("mail_subject");
			string body = g.Str("mail_body") ?? "";
			string text = StripHtml(body);
			return new
			{
				id = msgId,
				from = g.Str("mail_from"),
				subject = subject,
				text = text,
				html = body,
				createdAt = GuerrillaTime(g),
				code = ExtractCode(subject + " " + text)
			};
		}
		JsonNode m = await Call(HttpMethod.Get, b.Api + "/messages/" + Uri.EscapeDataString(msgId), b.Token, null, ct);
		string html = ((m["html"] is JsonArray arr) ? string.Join("", arr.Select((JsonNode? x) => x?.ToString())) : m.Str("html"));
		string text2 = m.Str("text");
		return new
		{
			id = msgId,
			from = m?["from"].Str("address"),
			subject = m.Str("subject"),
			text = text2,
			html = html,
			createdAt = m.Str("createdAt"),
			code = ExtractCode(m.Str("subject") + " " + text2)
		};
	}

	public void Delete(string id)
	{
		store.Delete("mailboxes", id);
		hub.Publish("mail.changed");
	}

	private static string? ExtractCode(string? s)
	{
		if (string.IsNullOrEmpty(s))
		{
			return null;
		}
		List<string> matches = (from m in CodeRx().Matches(s)
			select m.Groups[1].Value).ToList();
		return matches.FirstOrDefault((string m) => m.Length == 6) ?? matches.FirstOrDefault();
	}

	protected override async Task ExecuteAsync(CancellationToken ct)
	{
		Dictionary<string, string> lastErrors = new Dictionary<string, string>();
		while (!ct.IsCancellationRequested)
		{
			foreach (MailBox b in store.ListAs<MailBox>("mailboxes"))
			{
				try
				{
					List<JsonNode> list = await FetchList(b, ct);
					// Ящик могли удалить, пока шёл сетевой запрос: иначе PutAs ниже воскресил бы его.
					if (store.Get("mailboxes", b.Id) == null)
					{
						continue;
					}
					lastErrors.Remove(b.Id);
					List<JsonNode> fresh = list.Where((JsonNode node) =>
					{
						string text = NodeId(b, node);
						return text != null && !b.Seen.Contains(text);
					}).ToList();
					if (fresh.Count == 0)
					{
						continue;
					}
					foreach (JsonNode m in fresh)
					{
						string id = NodeId(b, m);
						if (id == null)
						{
							continue;
						}
						b.Seen.Add(id);
						string code = ExtractCode(NodeSubject(b, m) + " " + NodeIntro(b, m));
						hub.Notify("✉ " + NodeSubject(b, m), (code != null) ? ("Код: " + code + " — от " + NodeFrom(b, m)) : (NodeIntro(b, m) ?? ""), "mail", "info", new
						{
							mailbox = b.Id,
							code = code
						});
					}
					if (store.Get("mailboxes", b.Id) == null)
					{
						continue;
					}
					store.PutAs("mailboxes", b.Id, b);
					hub.Publish("mail.new", new
					{
						mailbox = b.Id
					});
				}
				catch (OperationCanceledException)
				{
					throw;
				}
				catch (Exception ex)
				{
					if (!lastErrors.TryGetValue(b.Id, out string? previous) || previous != ex.Message)
					{
						lastErrors[b.Id] = ex.Message;
						Log.Error("Проверка почты " + b.Address, ex);
					}
				}
			}
			await Task.Delay(TimeSpan.FromSeconds(6L), ct);
		}
	}
}
