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
	private static readonly string[] Apis = new string[2] { "https://api.mail.tm", "https://api.mail.gw" };

	[GeneratedCode("System.Text.RegularExpressions.Generator", "10.0.13.11305")]
	private static Regex CodeRx()
	{
		return _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__CodeRx_11.Instance;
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
		return string.IsNullOrWhiteSpace(text) ? new JsonObject() : JsonNode.Parse(text);
	}

	private static JsonArray Members(JsonNode n)
	{
		return (n as JsonArray) ?? (n["hydra:member"] as JsonArray) ?? new JsonArray();
	}

	public async Task<MailBox> Create(CancellationToken ct)
	{
		Exception last = null;
		string[] apis = Apis;
		foreach (string api in apis)
		{
			try
			{
				JsonArray domains = Members(await Call(HttpMethod.Get, api + "/domains", null, null, ct));
				string domain = domains.FirstOrDefault((JsonNode d) => d.Bool("isActive", def: true))?.Str("domain") ?? throw new ApiException("Нет доступных доменов");
				string login = Convert.ToHexString(RandomNumberGenerator.GetBytes(5)).ToLowerInvariant();
				MailBox box = new MailBox
				{
					Api = api,
					Address = login + "@" + domain,
					Password = Convert.ToBase64String(RandomNumberGenerator.GetBytes(12))
				};
				await Call(HttpMethod.Post, api + "/accounts", null, new
				{
					address = box.Address,
					password = box.Password
				}, ct);
				box.Token = (await Call(HttpMethod.Post, api + "/token", null, new
				{
					address = box.Address,
					password = box.Password
				}, ct)).Str("token") ?? throw new ApiException("Не получен токен");
				store.PutAs("mailboxes", box.Id, box);
				hub.Publish("mail.changed");
				return box;
			}
			catch (Exception ex)
			{
				last = ex;
			}
		}
		throw new ApiException("Не удалось создать ящик: " + last?.Message, 502);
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

	public async Task<object> Messages(string id, CancellationToken ct)
	{
		MailBox b = Box(id);
		JsonArray list = Members(await Call(HttpMethod.Get, b.Api + "/messages", b.Token, null, ct));
		return list.Select((JsonNode m) => new
		{
			id = m.Str("id"),
			from = m?["from"].Str("address"),
			fromName = m?["from"].Str("name"),
			subject = m.Str("subject"),
			intro = m.Str("intro"),
			seen = m.Bool("seen"),
			createdAt = m.Str("createdAt"),
			code = ExtractCode(m.Str("subject") + " " + m.Str("intro"))
		}).ToList();
	}

	public async Task<object> Message(string id, string msgId, CancellationToken ct)
	{
		MailBox b = Box(id);
		JsonNode m = await Call(HttpMethod.Get, b.Api + "/messages/" + Uri.EscapeDataString(msgId), b.Token, null, ct);
		string html = ((m["html"] is JsonArray arr) ? string.Join("", arr.Select((JsonNode x) => x?.GetValue<string>())) : m.Str("html"));
		string text = m.Str("text");
		return new
		{
			id = msgId,
			from = m["from"].Str("address"),
			subject = m.Str("subject"),
			text = text,
			html = html,
			createdAt = m.Str("createdAt"),
			code = ExtractCode(m.Str("subject") + " " + text)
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
		while (!ct.IsCancellationRequested)
		{
			foreach (MailBox b in store.ListAs<MailBox>("mailboxes"))
			{
				try
				{
					JsonArray list = Members(await Call(HttpMethod.Get, b.Api + "/messages", b.Token, null, ct));
					List<JsonNode> fresh = list.Where((JsonNode node) =>
					{
						string text = node.Str("id");
						return text != null && !b.Seen.Contains(text);
					}).ToList();
					if (fresh.Count == 0)
					{
						continue;
					}
					foreach (JsonNode m in fresh)
					{
						b.Seen.Add(m.Str("id"));
						string code = ExtractCode(m.Str("subject") + " " + m.Str("intro"));
						hub.Notify("✉ " + m.Str("subject"), (code != null) ? ("Код: " + code + " — от " + m?["from"].Str("address")) : (m.Str("intro") ?? ""), "mail", "info", new
						{
							mailbox = b.Id,
							code = code
						});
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
				catch
				{
				}
			}
			await Task.Delay(TimeSpan.FromSeconds(6L), ct);
		}
	}
}
