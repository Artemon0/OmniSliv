using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using OmniDesk.Core;

namespace OmniDesk.Services.Bots;

public sealed class DiscordModule : IBotModule
{
	private const string Api = "https://discord.com/api/v10";

	public string Prefix => "discord";

	public DiscordModule(IServiceProvider sp)
	{
	}

	public static string Token(BotRuntime rt)
	{
		string t = rt.Svc.Secrets.Get(BotService.SecretKey(rt.Flow.Id, "discord"));
		if (t == null || t.Length <= 0)
		{
			throw new BotException("Не задан токен Discord — кнопка «Подключения»");
		}
		return t.Trim();
	}

	public static async Task<object?> Rest(string token, HttpMethod method, string path, object? body, CancellationToken ct)
	{
		int attempt = 0;
		while (true)
		{
			using (HttpRequestMessage req = new HttpRequestMessage(method, "https://discord.com/api/v10" + path))
			{
				req.Headers.Authorization = new AuthenticationHeaderValue("Bot", token);
				req.Headers.UserAgent.ParseAdd("DiscordBot (https://github.com/omnidesk, 1.0)");
				if (body != null)
				{
					req.Content = new StringContent(JsonSerializer.Serialize(body, Json.Options), Encoding.UTF8, "application/json");
				}
				using HttpResponseMessage resp = await BotHttp.Client.SendAsync(req, ct);
				string text = await resp.Content.ReadAsStringAsync(ct);
				if (resp.StatusCode != HttpStatusCode.TooManyRequests || attempt >= 3)
				{
					if (!resp.IsSuccessStatusCode)
					{
						string msg = text;
						try
						{
							msg = JsonNode.Parse(text)?["message"]?.GetValue<string>() ?? text;
						}
						catch
						{
						}
						throw new BotException($"Discord {(int)resp.StatusCode}: {msg}" + ((resp.StatusCode == HttpStatusCode.Forbidden) ? " (у бота нет прав на это действие)" : ""));
					}
					if (text.Length == 0)
					{
						return null;
					}
					try
					{
						return BotExpr.FromJson(JsonNode.Parse(text));
					}
					catch
					{
						return text;
					}
				}
				double wait = 1.0;
				try
				{
					wait = JsonNode.Parse(text)?["retry_after"]?.GetValue<double>() ?? 1.0;
				}
				catch
				{
				}
				await Task.Delay(TimeSpan.FromSeconds(Math.Clamp(wait, 0.2, 30.0)), ct);
			}
			attempt++;
		}
	}

	private static Dictionary<string, object?> Message(NodeCtx c)
	{
		Dictionary<string, object> msg = new Dictionary<string, object> { ["content"] = c.S("content") };
		string title = c.S("embedTitle");
		string desc = c.S("embedText");
		if (title.Length > 0 || desc.Length > 0)
		{
			string color = c.Raw("embedColor", "#7c5cff").TrimStart('#');
			msg["embeds"] = new Dictionary<string, object>[1]
			{
				new Dictionary<string, object>
				{
					["title"] = ((title.Length > 0) ? title : null),
					["description"] = ((desc.Length > 0) ? desc : null),
					["color"] = (int.TryParse(color, NumberStyles.HexNumber, null, out var col) ? col : 8150271)
				}
			};
		}
		string buttons = c.S("buttons").Trim();
		if (buttons.Length > 0)
		{
			List<object> rows = new List<object>();
			foreach (string line in buttons.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(5))
			{
				List<object> comps = new List<object>();
				foreach (string b in line.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(5))
				{
					int i = b.IndexOf('|');
					string label = ((i < 0) ? b : b.Substring(0, i).Trim());
					string text2;
					if (i >= 0)
					{
						string text = b;
						int num = i + 1;
						text2 = text.Substring(num, text.Length - num).Trim();
					}
					else
					{
						text2 = b;
					}
					string data = text2;
					comps.Add(data.StartsWith("http") ? new Dictionary<string, object>
					{
						["type"] = 2,
						["style"] = 5,
						["label"] = label,
						["url"] = data
					} : new Dictionary<string, object>
					{
						["type"] = 2,
						["style"] = 1,
						["label"] = label,
						["custom_id"] = ((data.Length > 100) ? data.Substring(0, 100) : data)
					});
				}
				if (comps.Count > 0)
				{
					rows.Add(new Dictionary<string, object>
					{
						["type"] = 1,
						["components"] = comps
					});
				}
			}
			msg["components"] = rows;
		}
		if (msg["content"] is string text3 && text3 == "" && !msg.ContainsKey("embeds"))
		{
			throw new BotException("Пустое сообщение");
		}
		return msg;
	}

	private static string Ev(NodeCtx c, string field, string key)
	{
		string v = c.S(field).Trim();
		if (v.Length <= 0)
		{
			return BotExpr.Str(c.Run.Event.Val(key));
		}
		return v;
	}

	public void Register(Dictionary<string, NodeHandler> h)
	{
		h["discord.send"] = async (NodeCtx c) =>
		{
			string ch = Ev(c, "channelId", "channelId");
			if (ch.Length == 0)
			{
				throw new BotException("Не указан канал (channelId)");
			}
			c.Save(await Rest(Token(c.Bot), HttpMethod.Post, "/channels/" + ch + "/messages", Message(c), c.Ct));
			return "out";
		};
		h["discord.reply"] = async (NodeCtx c) =>
		{
			Dictionary<string, object> ev = c.Run.Event;
			string token = Token(c.Bot);
			Dictionary<string, object> msg = Message(c);
			NodeCtx nodeCtx;
			if (ev.Val("interactionToken") is string itoken && ev.Val("appId") is string app)
			{
				if (c.B("ephemeral"))
				{
					msg["flags"] = 64;
				}
				bool first = !ev.ContainsKey("_replied");
				ev["_replied"] = true;
				nodeCtx = c;
				object value = ((!first) ? (await Rest(token, HttpMethod.Post, "/webhooks/" + app + "/" + itoken, msg, c.Ct)) : (await Rest(token, HttpMethod.Patch, $"/webhooks/{app}/{itoken}/messages/@original", msg, c.Ct)));
				nodeCtx.Save(value);
				return "out";
			}
			string ch = BotExpr.Str(ev.Val("channelId"));
			if (ch.Length == 0)
			{
				throw new BotException("«Ответить» работает после триггера Discord");
			}
			if (ev.Val("messageId") is string mid)
			{
				msg["message_reference"] = new
				{
					message_id = mid,
					fail_if_not_exists = false
				};
			}
			nodeCtx = c;
			nodeCtx.Save(await Rest(token, HttpMethod.Post, "/channels/" + ch + "/messages", msg, c.Ct));
			return "out";
		};
		h["discord.dm"] = async (NodeCtx c) =>
		{
			string token = Token(c.Bot);
			string user = Ev(c, "userId", "userId");
			if (user.Length == 0)
			{
				throw new BotException("Не указан пользователь");
			}
			IDictionary<string, object> dm = (await Rest(token, HttpMethod.Post, "/users/@me/channels", new
			{
				recipient_id = user
			}, c.Ct)) as IDictionary<string, object>;
			c.Save(await Rest(token, HttpMethod.Post, "/channels/" + BotExpr.Str(dm?["id"]) + "/messages", Message(c), c.Ct));
			return "out";
		};
		h["discord.react"] = async (NodeCtx c) =>
		{
			string ch = Ev(c, "channelId", "channelId");
			string mid = Ev(c, "messageId", "messageId");
			string emoji = c.S("emoji").Trim();
			if (ch.Length == 0 || mid.Length == 0 || emoji.Length == 0)
			{
				throw new BotException("Нужны канал, сообщение и эмодзи");
			}
			await Rest(Token(c.Bot), HttpMethod.Put, $"/channels/{ch}/messages/{mid}/reactions/{Uri.EscapeDataString(emoji)}/@me", null, c.Ct);
			return "out";
		};
		h["discord.role"] = async (NodeCtx c) =>
		{
			string guild = Ev(c, "guildId", "guildId");
			string user = Ev(c, "userId", "userId");
			string role = c.S("roleId").Trim();
			if (guild.Length == 0 || user.Length == 0 || role.Length == 0)
			{
				throw new BotException("Нужны сервер, пользователь и роль (ID)");
			}
			await Rest(Token(c.Bot), (c.Raw("action", "add") == "remove") ? HttpMethod.Delete : HttpMethod.Put, $"/guilds/{guild}/members/{user}/roles/{role}", null, c.Ct);
			return "out";
		};
	}

	public IBotSession? CreateSession(BotRuntime rt)
	{
		if (!rt.Has("discord."))
		{
			return null;
		}
		string token = rt.Svc.Secrets.Get(BotService.SecretKey(rt.Flow.Id, "discord"));
		if (string.IsNullOrWhiteSpace(token))
		{
			if (rt.Flow.Nodes.Any((BotNode n) => !n.Disabled && n.Type.StartsWith("discord.") && BotRuntime.IsTrigger(n.Type)))
			{
				rt.Log("warn", "Есть триггеры Discord, но не задан токен бота — откройте «Подключения»");
			}
			return null;
		}
		return new DiscordSession(rt, token.Trim());
	}
}
