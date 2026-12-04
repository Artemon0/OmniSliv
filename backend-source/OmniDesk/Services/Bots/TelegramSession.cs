using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using OmniDesk.Core;

namespace OmniDesk.Services.Bots;

internal sealed class TelegramSession(BotRuntime rt, string token) : IBotSession, IAsyncDisposable
{
	private CancellationTokenSource? _cts;

	public async Task Start(CancellationToken ct)
	{
		_cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
		try
		{
			using CancellationTokenSource to = CancellationTokenSource.CreateLinkedTokenSource(ct);
			to.CancelAfter(TimeSpan.FromSeconds(15L));
			string name = BotExpr.Str((await TelegramModule.Call(token, "getMe", new { }, to.Token) is IDictionary<string, object> me) ? me.Val("username") : null);
			rt.Info = "@" + name;
			rt.Log("info", "Telegram: подключён @" + name);
			await TelegramModule.Call(token, "deleteWebhook", new
			{
				drop_pending_updates = false
			}, to.Token);
		}
		catch (BotException ex) when (ex.Message.Contains("Unauthorized") || ex.Message.Contains("Not Found"))
		{
			throw new BotException("Telegram: неверный токен бота — проверьте его у @BotFather");
		}
		catch (Exception ex2) when (!(ex2 is OperationCanceledException) || !ct.IsCancellationRequested)
		{
			rt.Log("warn", "Telegram: нет связи с api.telegram.org (" + ex2.Message + ") — буду повторять");
		}
		if (rt.Flow.Nodes.Any((BotNode n) => !n.Disabled && n.Type.StartsWith("telegram.") && BotRuntime.IsTrigger(n.Type)))
		{
			PollLoop(_cts.Token);
		}
	}

	private async Task PollLoop(CancellationToken ct)
	{
		long offset = 0L;
		long lastWarn = 0L;
		while (!ct.IsCancellationRequested)
		{
			try
			{
				if (!(await TelegramModule.Call(token, "getUpdates", new
				{
					offset = offset,
					timeout = 25,
					allowed_updates = new string[2] { "message", "callback_query" }
				}, ct) is List<object> updates))
				{
					continue;
				}
				foreach (IDictionary<string, object> u in updates.OfType<IDictionary<string, object>>())
				{
					offset = (long)BotExpr.Num(u.Val("update_id")) + 1;
					try
					{
						Handle(u);
					}
					catch (Exception ex)
					{
						Log.Error("Бот " + rt.Flow.Name + ": обработка обновления Telegram", ex);
					}
				}
			}
			catch (OperationCanceledException) when (ct.IsCancellationRequested)
			{
				break;
			}
			catch (Exception ex3)
			{
				string msg = (ex3.Message.Contains("Conflict") ? "Telegram: этот токен уже опрашивает другая программа или второй запущенный бот — остановите её" : ("Telegram: " + ex3.Message));
				if (Environment.TickCount64 - lastWarn > 60000)
				{
					rt.Log("warn", msg);
					lastWarn = Environment.TickCount64;
				}
				if (ex3.Message.Contains("Unauthorized"))
				{
					rt.Log("error", "Telegram: токен отозван — опрос остановлен");
					break;
				}
				try
				{
					await Task.Delay(5000, ct);
				}
				catch
				{
					break;
				}
			}
		}
	}

	private static string S(IDictionary<string, object?>? d, string k)
	{
		return BotExpr.Str(d?.Val(k));
	}

	private static IDictionary<string, object?>? D(IDictionary<string, object?>? d, string k)
	{
		return d?.Val(k) as IDictionary<string, object>;
	}

	private Dictionary<string, object?> BaseEvent(IDictionary<string, object?>? from, IDictionary<string, object?>? chat)
	{
		JsonObject conn = rt.Flow.Conn("telegram");
		HashSet<string> admins = BotHttp.IdList(conn["admins"]?.ToString());
		string uid = S(from, "id");
		string uname = S(from, "username");
		Dictionary<string, object> dictionary = new Dictionary<string, object>();
		dictionary["source"] = "telegram";
		dictionary["chatId"] = S(chat, "id");
		dictionary["chatType"] = S(chat, "type");
		dictionary["userId"] = uid;
		dictionary["user"] = string.Join(' ', new string[2]
		{
			S(from, "first_name"),
			S(from, "last_name")
		}.Where((string s) => s.Length > 0));
		dictionary["username"] = uname;
		dictionary["lang"] = S(from, "language_code");
		dictionary["isAdmin"] = admins.Contains(uid) || (uname.Length > 0 && admins.Contains(uname.ToLowerInvariant()));
		return dictionary;
	}

	private bool Allowed(Dictionary<string, object?> ev)
	{
		HashSet<string> allow = BotHttp.IdList(rt.Flow.Conn("telegram")["allow"]?.ToString());
		if (allow.Count == 0 || BotExpr.Truthy(ev["isAdmin"]))
		{
			return true;
		}
		if (!allow.Contains(BotExpr.Str(ev["userId"])))
		{
			return allow.Contains(BotExpr.Str(ev["username"]).ToLowerInvariant());
		}
		return true;
	}

	private bool Gate(BotNode n, Dictionary<string, object?> ev)
	{
		if (n.PB("adminOnly") && !BotExpr.Truthy(ev["isAdmin"]))
		{
			rt.Log("info", $"«{n.Title}»: {ev["user"]} ({ev["userId"]}) не админ — пропущено", n.Id);
			return false;
		}
		string chats = n.P("chatType", "any");
		if (!(chats == "any") && !(BotExpr.Str(ev["chatType"]) == chats))
		{
			if (chats == "group")
			{
				return BotExpr.Str(ev["chatType"]) == "supergroup";
			}
			return false;
		}
		return true;
	}

	private void Handle(IDictionary<string, object?> u)
	{
		IDictionary<string, object> cb = D(u, "callback_query");
		if (cb != null)
		{
			IDictionary<string, object> msg = D(cb, "message");
			Dictionary<string, object> ev = BaseEvent(D(cb, "from"), D(msg, "chat"));
			if (!Allowed(ev))
			{
				return;
			}
			ev["data"] = S(cb, "data");
			ev["callbackId"] = S(cb, "id");
			ev["messageId"] = ((msg != null) ? msg.Val("message_id") : null);
			ev["text"] = S(msg, "text");
			bool fired = false;
			foreach (BotNode n in rt.NodesOf("telegram.callback"))
			{
				if (Gate(n, ev) && BotHttp.Match(n, BotExpr.Str(ev["data"]), ev, "data"))
				{
					Dictionary<string, object?> copy = new Dictionary<string, object>(ev);
					Task<BotRun> task = rt.Fire(n, copy);
					fired = true;
					task?.ContinueWith((Task<BotRun?> _) => AutoAnswer(copy), TaskScheduler.Default);
				}
			}
			if (!fired)
			{
				AutoAnswer(ev);
			}
			return;
		}
		IDictionary<string, object> m = D(u, "message");
		if (m == null)
		{
			return;
		}
		Dictionary<string, object> e = BaseEvent(D(m, "from"), D(m, "chat"));
		if (BotExpr.Truthy(D(m, "from")?.Val("is_bot")))
		{
			return;
		}
		if (!Allowed(e))
		{
			rt.Log("info", $"Telegram: {e["user"]} ({e["userId"]}) нет в списке разрешённых — сообщение пропущено");
			return;
		}
		string text = S(m, "text");
		if (text.Length == 0)
		{
			text = S(m, "caption");
		}
		e["text"] = text;
		e["messageId"] = m.Val("message_id");
		IDictionary<string, object> rep = D(m, "reply_to_message");
		if (rep != null)
		{
			e["replyTo"] = rep.Val("message_id");
		}
		string[] array = new string[7] { "photo", "document", "voice", "video", "audio", "video_note", "sticker" };
		foreach (string kind in array)
		{
			if (m.TryGetValue(kind, out var f) && f != null)
			{
				object obj;
				if (!(f is List<object> sizes))
				{
					obj = f as IDictionary<string, object>;
				}
				else
				{
					IDictionary<string, object> dictionary = sizes.OfType<IDictionary<string, object>>().LastOrDefault();
					obj = dictionary;
				}
				IDictionary<string, object> file = (IDictionary<string, object>)obj;
				e["fileKind"] = kind;
				e["fileId"] = S(file, "file_id");
				e["fileName"] = S(file, "file_name");
				e["fileSize"] = ((file != null) ? file.Val("file_size") : null);
				break;
			}
		}
		if (e.ContainsKey("fileId"))
		{
			foreach (BotNode n2 in rt.NodesOf("telegram.file"))
			{
				string kinds = n2.P("kinds", "any");
				if (Gate(n2, e) && (kinds == "any" || kinds.Contains(BotExpr.Str(e["fileKind"]))))
				{
					rt.Fire(n2, new Dictionary<string, object>(e));
				}
			}
		}
		if (text.StartsWith('/'))
		{
			string text2 = text;
			string[] parts = text2.Substring(1, text2.Length - 1).Split(new char[2] { ' ', '\n' }, 2);
			string cmd = (string)(e["command"] = parts[0].Split('@')[0].ToLowerInvariant());
			e["args"] = ((parts.Length > 1) ? parts[1].Trim() : "");
			if (cmd == "start" && BotExpr.Str(e["chatType"]) == "private")
			{
				rt.Store.Subscribers[BotExpr.Str(e["chatId"])] = BotExpr.Str(e["user"]);
				rt.Store.MarkDirty();
			}
			bool any = false;
			foreach (BotNode n3 in rt.NodesOf("telegram.command"))
			{
				string expected = n3.P("command").Trim().TrimStart('/')
					.ToLowerInvariant();
				if ((expected.Length == 0 || expected == cmd) && Gate(n3, e))
				{
					rt.Fire(n3, new Dictionary<string, object>(e));
					any = true;
				}
			}
			if (any)
			{
				return;
			}
		}
		if (text.Length == 0)
		{
			return;
		}
		foreach (BotNode n4 in rt.NodesOf("telegram.text"))
		{
			if (!text.StartsWith('/') || n4.PB("commands"))
			{
				Dictionary<string, object> ev2 = new Dictionary<string, object>(e);
				if (Gate(n4, ev2) && BotHttp.Match(n4, text, ev2))
				{
					rt.Fire(n4, ev2);
				}
			}
		}
	}

	private async Task AutoAnswer(Dictionary<string, object?> ev)
	{
		if (ev.ContainsKey("_answered"))
		{
			return;
		}
		try
		{
			await TelegramModule.Call(token, "answerCallbackQuery", new
			{
				callback_query_id = BotExpr.Str(ev["callbackId"])
			}, CancellationToken.None);
		}
		catch
		{
		}
	}

	public ValueTask DisposeAsync()
	{
		_cts?.Cancel();
		return ValueTask.CompletedTask;
	}
}
