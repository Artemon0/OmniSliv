using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using OmniDesk.Core;

namespace OmniDesk.Services.Bots;

public sealed class TelegramModule : IBotModule
{
	public string Prefix => "telegram";

	public TelegramModule(IServiceProvider sp)
	{
	}

	public static string Token(BotRuntime rt)
	{
		string t = rt.Svc.Secrets.Get(BotService.SecretKey(rt.Flow.Id, "telegram"));
		if (t == null || t.Length <= 0)
		{
			throw new BotException("Не задан токен Telegram — кнопка «Подключения»");
		}
		return t;
	}

	public static async Task<object?> Call(string token, string method, object payload, CancellationToken ct)
	{
		HttpContent content = ((payload is HttpContent hc) ? hc : new StringContent(JsonSerializer.Serialize(payload, Json.Options), Encoding.UTF8, "application/json"));
		using HttpResponseMessage resp = await BotHttp.Client.PostAsync("https://api.telegram.org/bot" + token + "/" + method, content, ct);
		string text = await resp.Content.ReadAsStringAsync(ct);
		JsonNode doc;
		try
		{
			doc = JsonNode.Parse(text);
		}
		catch
		{
			throw new BotException($"Telegram: неожиданный ответ ({(int)resp.StatusCode})");
		}
		if (doc == null || doc["ok"]?.GetValue<bool>() != true)
		{
			throw new BotException("Telegram: " + (doc?["description"]?.GetValue<string>() ?? $"ошибка {(int)resp.StatusCode}"));
		}
		return BotExpr.FromJson(doc["result"]);
	}

	private static string Chat(NodeCtx c)
	{
		string chat = c.S("chatId").Trim();
		if (chat.Length == 0)
		{
			chat = BotExpr.Str(c.Run.Event.Val("chatId"));
		}
		if (chat.Length == 0)
		{
			throw new BotException("Не указан чат: в цепочке без сообщения Telegram задайте chatId");
		}
		return chat;
	}

	private static JsonObject? Markup(NodeCtx c)
	{
		string inline = c.S("buttons").Trim();
		if (inline.Length > 0)
		{
			JsonArray rows = new JsonArray();
			string[] array = inline.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
			foreach (string line in array)
			{
				JsonArray row = new JsonArray();
				string[] array2 = line.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
				foreach (string b in array2)
				{
					int i2 = b.IndexOf('|');
					string label = ((i2 < 0) ? b : b.Substring(0, i2).Trim());
					string text2;
					if (i2 >= 0)
					{
						string text = b;
						int num = i2 + 1;
						text2 = text.Substring(num, text.Length - num).Trim();
					}
					else
					{
						text2 = b;
					}
					string data = text2;
					row.Add((data.StartsWith("http://") || data.StartsWith("https://") || data.StartsWith("tg://")) ? new JsonObject
					{
						["text"] = label,
						["url"] = data
					} : new JsonObject
					{
						["text"] = label,
						["callback_data"] = ((Encoding.UTF8.GetByteCount(data) > 64) ? data.Substring(0, Math.Min(data.Length, 32)) : data)
					});
				}
				if (row.Count > 0)
				{
					rows.Add(row);
				}
			}
			return new JsonObject { ["inline_keyboard"] = rows };
		}
		string kb = c.S("keyboard").Trim();
		if (kb.Length > 0)
		{
			JsonArray rows2 = new JsonArray();
			string[] array3 = kb.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
			foreach (string line2 in array3)
			{
				rows2.Add(new JsonArray(((IEnumerable<string>)line2.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)).Select((Func<string, JsonNode>)((string t) => new JsonObject { ["text"] = t })).ToArray()));
			}
			return new JsonObject
			{
				["keyboard"] = rows2,
				["resize_keyboard"] = true,
				["one_time_keyboard"] = c.B("oneTime")
			};
		}
		if (!c.B("removeKeyboard"))
		{
			return null;
		}
		return new JsonObject { ["remove_keyboard"] = true };
	}

	private static void Common(NodeCtx c, Dictionary<string, object?> p)
	{
		string pm = c.Raw("parseMode", "none");
		bool flag;
		switch (pm)
		{
		case "HTML":
		case "MarkdownV2":
		case "Markdown":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (flag)
		{
			p["parse_mode"] = pm;
		}
		JsonObject m = Markup(c);
		if (m != null)
		{
			p["reply_markup"] = m;
		}
		if (c.B("reply"))
		{
			object mid = c.Run.Event.Val("messageId");
			if (mid != null)
			{
				p["reply_parameters"] = new Dictionary<string, object>
				{
					["message_id"] = mid,
					["allow_sending_without_reply"] = true
				};
			}
		}
		if (c.B("silent"))
		{
			p["disable_notification"] = true;
		}
	}

	public void Register(Dictionary<string, NodeHandler> h)
	{
		h["telegram.send"] = async (NodeCtx c) =>
		{
			string text = c.S("text");
			if (text.Length == 0)
			{
				throw new BotException("Пустое сообщение");
			}
			Dictionary<string, object> p = new Dictionary<string, object>
			{
				["chat_id"] = Chat(c),
				["text"] = ((text.Length > 4096) ? text.Substring(0, 4096) : text),
				["link_preview_options"] = new
				{
					is_disabled = !c.B("preview")
				}
			};
			Common(c, p);
			c.Save(await Call(Token(c.Bot), "sendMessage", p, c.Ct));
			return "out";
		};
		h["telegram.photo"] = (NodeCtx c) => SendFile(c, "sendPhoto", "photo", c.S("photo"));
		h["telegram.document"] = (NodeCtx c) => SendFile(c, "sendDocument", "document", c.S("file"));
		h["telegram.edit"] = async (NodeCtx c) =>
		{
			string mid = c.S("messageId").Trim();
			if (mid.Length == 0)
			{
				mid = BotExpr.Str(c.Run.Event.Val("messageId"));
			}
			Dictionary<string, object> p = new Dictionary<string, object>
			{
				["chat_id"] = Chat(c),
				["message_id"] = mid,
				["text"] = c.S("text")
			};
			Common(c, p);
			p.Remove("reply_parameters");
			c.Save(await Call(Token(c.Bot), "editMessageText", p, c.Ct));
			return "out";
		};
		h["telegram.answer"] = async (NodeCtx c) =>
		{
			string id = BotExpr.Str(c.Run.Event.Val("callbackId"));
			if (id.Length == 0)
			{
				throw new BotException("«Ответ на кнопку» работает только после триггера «Нажата кнопка»");
			}
			c.Run.Event["_answered"] = true;
			await Call(Token(c.Bot), "answerCallbackQuery", new Dictionary<string, object>
			{
				["callback_query_id"] = id,
				["text"] = c.S("text"),
				["show_alert"] = c.B("alert")
			}, c.Ct);
			return "out";
		};
		h["telegram.broadcast"] = async (NodeCtx c) =>
		{
			string token = Token(c.Bot);
			string text = c.S("text");
			int ok = 0;
			int fail = 0;
			foreach (string chat in c.Bot.Store.Subscribers.Keys.ToList())
			{
				c.Ct.ThrowIfCancellationRequested();
				try
				{
					await Call(token, "sendMessage", new Dictionary<string, object>
					{
						["chat_id"] = chat,
						["text"] = text
					}, c.Ct);
					ok++;
				}
				catch (BotException ex)
				{
					fail++;
					if (ex.Message.Contains("blocked") || ex.Message.Contains("not found") || ex.Message.Contains("deactivated"))
					{
						c.Bot.Store.Subscribers.TryRemove(chat, out string _);
					}
				}
				await Task.Delay(40, c.Ct);
			}
			c.Bot.Store.MarkDirty();
			c.Log($"Рассылка: доставлено {ok}, ошибок {fail}");
			c.Save(new Dictionary<string, object>
			{
				["sent"] = (double)ok,
				["failed"] = (double)fail
			});
			return "out";
		};
		h["telegram.subscribe"] = (NodeCtx c) =>
		{
			string key = Chat(c);
			if (c.Raw("action", "add") == "remove")
			{
				c.Bot.Store.Subscribers.TryRemove(key, out string _);
			}
			else
			{
				c.Bot.Store.Subscribers[key] = BotExpr.Str(c.Run.Event.Val("user"));
			}
			c.Bot.Store.MarkDirty();
			return Task.FromResult("out");
		};
	}

	private static async Task<string?> SendFile(NodeCtx c, string method, string field, string src)
	{
		src = Environment.ExpandEnvironmentVariables(src.Trim());
		if (src.Length == 0)
		{
			throw new BotException("Не указан файл");
		}
		string token = Token(c.Bot);
		string caption = c.S("caption");
		if (File.Exists(src))
		{
			using MultipartFormDataContent form = new MultipartFormDataContent();
			form.Add(new StringContent(Chat(c)), "chat_id");
			if (caption.Length > 0)
			{
				form.Add(new StringContent(caption), "caption");
			}
			Dictionary<string, object> extra = new Dictionary<string, object>();
			Common(c, extra);
			foreach (var (k, v) in extra)
			{
				form.Add(new StringContent((v is string s) ? s : JsonSerializer.Serialize(v, Json.Options)), k);
			}
			ByteArrayContent file = new ByteArrayContent(await File.ReadAllBytesAsync(src, c.Ct));
			file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
			form.Add(file, field, Path.GetFileName(src));
			NodeCtx nodeCtx = c;
			nodeCtx.Save(await Call(token, method, form, c.Ct));
		}
		else
		{
			Dictionary<string, object> p = new Dictionary<string, object>
			{
				["chat_id"] = Chat(c),
				[field] = src
			};
			if (caption.Length > 0)
			{
				p["caption"] = caption;
			}
			Common(c, p);
			NodeCtx nodeCtx = c;
			nodeCtx.Save(await Call(token, method, p, c.Ct));
		}
		return "out";
	}

	public IBotSession? CreateSession(BotRuntime rt)
	{
		if (!rt.Has("telegram."))
		{
			return null;
		}
		string token = rt.Svc.Secrets.Get(BotService.SecretKey(rt.Flow.Id, "telegram"));
		if (string.IsNullOrWhiteSpace(token))
		{
			if (rt.Flow.Nodes.Any((BotNode n) => !n.Disabled && n.Type.StartsWith("telegram.") && BotRuntime.IsTrigger(n.Type)))
			{
				rt.Log("warn", "Есть триггеры Telegram, но не задан токен бота — откройте «Подключения»");
			}
			return null;
		}
		return new TelegramSession(rt, token.Trim());
	}
}
