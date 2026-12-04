using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using OmniDesk.Core;

namespace OmniDesk.Services.Bots;

internal sealed class DiscordSession(BotRuntime rt, string token) : IBotSession, IAsyncDisposable
{
	private const int BaseIntents = 13825;

	private const int PrivilegedIntents = 32770;

	private CancellationTokenSource? _cts;

	private string? _appId;

	private string? _selfId;

	public Task Start(CancellationToken ct)
	{
		_cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
		if (rt.Flow.Nodes.Any((BotNode n) => !n.Disabled && n.Type.StartsWith("discord.") && BotRuntime.IsTrigger(n.Type)))
		{
			Run(_cts.Token);
		}
		else
		{
			CheckToken(_cts.Token);
		}
		return Task.CompletedTask;
	}

	private async Task CheckToken(CancellationToken ct)
	{
		try
		{
			IDictionary<string, object> me = (await DiscordModule.Rest(token, HttpMethod.Get, "/users/@me", null, ct)) as IDictionary<string, object>;
			rt.Info = "Discord: " + BotExpr.Str((me != null) ? me.Val("username") : null);
		}
		catch (Exception ex) when (!ct.IsCancellationRequested)
		{
			rt.Log("warn", "Discord: " + ex.Message);
		}
	}

	private async Task Run(CancellationToken ct)
	{
		bool privileged = true;
		int backoff = 2;
		while (!ct.IsCancellationRequested)
		{
			int? close = null;
			try
			{
				close = await Connect(privileged ? 46595 : 13825, ct, () =>
				{
					backoff = 2;
				});
			}
			catch (OperationCanceledException) when (ct.IsCancellationRequested)
			{
				break;
			}
			catch (Exception ex2)
			{
				rt.Log("warn", "Discord: соединение прервано (" + ex2.Message + ") — переподключаюсь");
			}
			switch (close)
			{
			case 4004:
				rt.Log("error", "Discord: неверный токен бота");
				return;
			case 4014:
				if (privileged)
				{
					privileged = false;
					rt.Log("warn", "Discord: в Developer Portal → Bot не включены Privileged Gateway Intents (Message Content, Server Members). Работаю без них — текст сообщений и входы участников недоступны.");
					break;
				}
				goto case 4010;
			case 4010:
			case 4011:
			case 4012:
			case 4013:
				rt.Log("error", $"Discord: сервер закрыл соединение (код {close})");
				return;
			default:
				try
				{
					await Task.Delay(TimeSpan.FromSeconds(backoff), ct);
				}
				catch
				{
					return;
				}
				backoff = Math.Min(60, backoff * 2);
				break;
			}
		}
	}

	private async Task<int?> Connect(int intents, CancellationToken ct, Action onReady)
	{
		ClientWebSocket ws = new ClientWebSocket();
		SemaphoreSlim sendLock;
		try
		{
			await ws.ConnectAsync(new Uri("wss://gateway.discord.gg/?v=10&encoding=json"), ct);
			CancellationTokenSource hbCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
			try
			{
				long? seq = null;
				sendLock = new SemaphoreSlim(1, 1);
				byte[] buf = new byte[65536];
				MemoryStream ms = new MemoryStream();
				try
				{
					while (ws.State == WebSocketState.Open && !ct.IsCancellationRequested)
					{
						ms.SetLength(0L);
						WebSocketReceiveResult r;
						do
						{
							r = await ws.ReceiveAsync(buf, ct);
							if (r.MessageType == WebSocketMessageType.Close)
							{
								return (int?)ws.CloseStatus;
							}
							ms.Write(buf, 0, r.Count);
						}
						while (!r.EndOfMessage);
						JsonNode msg = JsonNode.Parse(ms.ToArray());
						if (msg == null)
						{
							continue;
						}
						if (msg["s"] is JsonValue sv && sv.TryGetValue<long>(out var s))
						{
							seq = s;
						}
						switch (msg["op"]?.GetValue<int>())
						{
						case 10:
						{
							int interval = msg["d"]?["heartbeat_interval"]?.GetValue<int>() ?? 41250;
							Task.Run(async () =>
							{
								_ = 2;
								try
								{
									await Task.Delay((int)((double)interval * Random.Shared.NextDouble()), hbCts.Token);
									while (!hbCts.IsCancellationRequested)
									{
										await Send(new
										{
											op = 1,
											d = seq
										});
										await Task.Delay(interval, hbCts.Token);
									}
								}
								catch
								{
								}
							});
							await Send(new
							{
								op = 2,
								d = new
								{
									token = token,
									intents = intents,
									properties = new Dictionary<string, string>
									{
										["os"] = "windows",
										["browser"] = "OmniDesk",
										["device"] = "OmniDesk"
									}
								}
							});
							break;
						}
						case 1:
							await Send(new
							{
								op = 1,
								d = seq
							});
							break;
						case 7:
						case 9:
							await ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "reconnect", ct);
							return null;
						case 0:
							try
							{
								await Dispatch(msg["t"]?.GetValue<string>() ?? "", msg["d"], onReady, ct);
							}
							catch (Exception ex) when (!(ex is OperationCanceledException))
							{
								Log.Error("Бот " + rt.Flow.Name + ": событие Discord", ex);
							}
							break;
						}
					}
					return (int?)ws.CloseStatus;
				}
				finally
				{
					hbCts.Cancel();
				}
			}
			finally
			{
				if (hbCts != null)
				{
					((IDisposable)hbCts).Dispose();
				}
			}
		}
		finally
		{
			if (ws != null)
			{
				((IDisposable)ws).Dispose();
			}
		}
		async Task Send(object payload)
		{
			byte[] bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payload, Json.Options));
			await sendLock.WaitAsync(ct);
			try
			{
				await ws.SendAsync(bytes, WebSocketMessageType.Text, endOfMessage: true, ct);
			}
			finally
			{
				sendLock.Release();
			}
		}
	}

	private async Task Dispatch(string type, JsonNode? d, Action onReady, CancellationToken ct)
	{
		IDictionary<string, object> data = BotExpr.FromJson(d) as IDictionary<string, object>;
		HashSet<string> admins = BotHttp.IdList(rt.Flow.Conn("discord")["admins"]?.ToString());
		switch (type)
		{
		case "READY":
			_selfId = S(D(data, "user"), "id");
			_appId = S(D(data, "application"), "id");
			rt.Info = "Discord: " + S(D(data, "user"), "username");
			rt.Log("info", "Discord: подключён " + S(D(data, "user"), "username"));
			onReady();
			await RegisterCommands(ct);
			break;
		case "MESSAGE_CREATE":
		{
			IDictionary<string, object> author = D(data, "author");
			if (BotExpr.Truthy((author != null) ? author.Val("bot") : null) || S(author, "id") == _selfId)
			{
				break;
			}
			Dictionary<string, object> ev4 = Base(author, S(data, "channel_id"), S(data, "guild_id"));
			ev4["text"] = S(data, "content");
			ev4["messageId"] = S(data, "id");
			ev4["isDm"] = S(data, "guild_id").Length == 0;
			{
				foreach (BotNode n4 in rt.NodesOf("discord.message"))
				{
					Dictionary<string, object> e2 = new Dictionary<string, object>(ev4);
					string ch = n4.P("channelId").Trim();
					if ((ch.Length <= 0 || !(ch != S(data, "channel_id"))) && (!n4.PB("adminOnly") || BotExpr.Truthy(e2["isAdmin"])) && BotHttp.Match(n4, BotExpr.Str(e2["text"]), e2))
					{
						rt.Fire(n4, e2);
					}
				}
				break;
			}
		}
		case "INTERACTION_CREATE":
		{
			int kind = (int)BotExpr.Num((data != null) ? data.Val("type") : null);
			IDictionary<string, object> user = D(D(data, "member"), "user") ?? D(data, "user");
			Dictionary<string, object?> ev3 = Base(user, S(data, "channel_id"), S(data, "guild_id"));
			ev3["interactionId"] = S(data, "id");
			ev3["interactionToken"] = S(data, "token");
			ev3["appId"] = S(data, "application_id");
			IDictionary<string, object> idata = D(data, "data");
			List<BotNode> targets;
			bool ephemeral;
			switch (kind)
			{
			case 2:
			{
				string name = S(idata, "name");
				ev3["command"] = name;
				Dictionary<string, object> opts = new Dictionary<string, object>();
				if (((idata != null) ? idata.Val("options") : null) is List<object> ol)
				{
					foreach (IDictionary<string, object> o in ol.OfType<IDictionary<string, object>>())
					{
						opts[S(o, "name")] = o.Val("value");
					}
				}
				ev3["options"] = opts;
				targets = (from botNode in rt.NodesOf("discord.slash")
					where CmdName(botNode) == name && (!botNode.PB("adminOnly") || BotExpr.Truthy(ev3["isAdmin"]))
					select botNode).ToList();
				ephemeral = targets.Any((BotNode botNode) => botNode.PB("ephemeral"));
				break;
			}
			case 3:
			{
				string cid = S(idata, "custom_id");
				ev3["customId"] = cid;
				ev3["data"] = cid;
				ev3["messageId"] = S(D(data, "message"), "id");
				if (((idata != null) ? idata.Val("values") : null) is List<object> vals)
				{
					ev3["values"] = vals;
				}
				targets = (from n5 in rt.NodesOf("discord.button")
					where BotHttp.Match(n5, cid, ev3, "customId")
					select n5).ToList();
				ephemeral = false;
				break;
			}
			default:
				return;
			}
			object ack;
			if (kind != 2)
			{
				ack = new
				{
					type = 6
				};
			}
			else
			{
				ack = (ephemeral ? ((object)new
				{
					type = 5,
					data = new
					{
						flags = 64
					}
				}) : ((object)new
				{
					type = 5
				}));
			}
			try
			{
				await DiscordModule.Rest(token, HttpMethod.Post, $"/interactions/{ev3["interactionId"]}/{ev3["interactionToken"]}/callback", ack, ct);
			}
			catch (Exception ex)
			{
				rt.Log("warn", "Discord: не удалось подтвердить взаимодействие (" + ex.Message + ")");
			}
			if (targets.Count != 0 || kind != 2)
			{
				foreach (BotNode n3 in targets)
				{
					Dictionary<string, object?> e = new Dictionary<string, object>(ev3);
					Task<BotRun> task = rt.Fire(n3, e);
					if (kind == 2)
					{
						task?.ContinueWith((Func<Task<BotRun>, Task>)(async (Task<BotRun?> t) =>
						{
							if (!e.ContainsKey("_replied"))
							{
								DiscordSession discordSession = this;
								Dictionary<string, object?> ev5 = e;
								string err = t.Result?.Error;
								await discordSession.Followup(ev5, (err != null) ? ("Ошибка в боте: " + err) : "✅ Готово", CancellationToken.None);
							}
						}), TaskScheduler.Default);
					}
				}
				break;
			}
			await Followup(ev3, "Эта команда сейчас не настроена в боте.", ct);
			break;
		}
		case "GUILD_MEMBER_ADD":
		{
			Dictionary<string, object> ev2 = Base(D(data, "user"), "", S(data, "guild_id"));
			{
				foreach (BotNode n2 in rt.NodesOf("discord.join"))
				{
					rt.Fire(n2, new Dictionary<string, object>(ev2));
				}
				break;
			}
		}
		case "MESSAGE_REACTION_ADD":
		{
			if (S(data, "user_id") == _selfId)
			{
				break;
			}
			IDictionary<string, object> emoji = D(data, "emoji");
			Dictionary<string, object> ev = Base(D(D(data, "member"), "user") ?? new Dictionary<string, object> { ["id"] = S(data, "user_id") }, S(data, "channel_id"), S(data, "guild_id"));
			ev["messageId"] = S(data, "message_id");
			ev["emoji"] = ((S(emoji, "id").Length > 0) ? (S(emoji, "name") + ":" + S(emoji, "id")) : S(emoji, "name"));
			{
				foreach (BotNode n in rt.NodesOf("discord.reaction"))
				{
					string want = n.P("emoji").Trim();
					if (want.Length == 0 || want == S(emoji, "name") || want == BotExpr.Str(ev["emoji"]))
					{
						rt.Fire(n, new Dictionary<string, object>(ev));
					}
				}
				break;
			}
		}
		}
		Dictionary<string, object?> Base(IDictionary<string, object?>? x, string channel, string guild)
		{
			string uid = S(x, "id");
			Dictionary<string, object> dictionary = new Dictionary<string, object>
			{
				["source"] = "discord",
				["channelId"] = channel,
				["guildId"] = guild,
				["userId"] = uid
			};
			string gn = S(x, "global_name");
			dictionary["user"] = ((gn != null && gn.Length > 0) ? gn : S(x, "username"));
			dictionary["username"] = S(x, "username");
			dictionary["isAdmin"] = admins.Contains(uid) || admins.Contains(S(x, "username").ToLowerInvariant());
			return dictionary;
		}
		static IDictionary<string, object?>? D(IDictionary<string, object?>? x, string k)
		{
			return x?.Val(k) as IDictionary<string, object>;
		}
		static string S(IDictionary<string, object?>? x, string k)
		{
			return BotExpr.Str(x?.Val(k));
		}
	}

	private static string CmdName(BotNode n)
	{
		string name = Regex.Replace(n.P("command").Trim().TrimStart('/')
			.ToLowerInvariant(), "[^\\p{Ll}\\p{N}_-]", "-");
		if (name.Length <= 32)
		{
			return name;
		}
		return name.Substring(0, 32);
	}

	private async Task Followup(Dictionary<string, object?> ev, string text, CancellationToken ct)
	{
		try
		{
			await DiscordModule.Rest(token, HttpMethod.Patch, $"/webhooks/{ev["appId"]}/{ev["interactionToken"]}/messages/@original", new
			{
				content = text
			}, ct);
		}
		catch
		{
		}
	}

	private async Task RegisterCommands(CancellationToken ct)
	{
		List<BotNode> nodes = (from n in rt.NodesOf("discord.slash")
			where CmdName(n).Length > 0
			select n).ToList();
		if (nodes.Count == 0 || string.IsNullOrEmpty(_appId))
		{
			return;
		}
		List<Dictionary<string, object>> cmds = nodes.DistinctBy(CmdName).Select((BotNode n) =>
		{
			Dictionary<string, object> dictionary = new Dictionary<string, object> { ["name"] = CmdName(n) };
			string text = n.P("description").Trim();
			Dictionary<string, object> dictionary2 = dictionary;
			string value = ((text == null || text.Length <= 0) ? n.Title : ((text.Length > 100) ? text.Substring(0, 100) : text));
			dictionary2["description"] = value;
			dictionary["type"] = 1;
			dictionary["options"] = n.P("options").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(25)
				.Select((string line) =>
				{
					int num = line.IndexOf(':');
					string text2 = Regex.Replace(((num < 0) ? line : line.Substring(0, num)).Trim().ToLowerInvariant(), "[^\\p{Ll}\\p{N}_-]", "-");
					string text3;
					if (num >= 0)
					{
						int num2 = num + 1;
						text3 = line.Substring(num2, line.Length - num2).Trim();
					}
					else
					{
						text3 = text2;
					}
					string text4 = text3;
					bool flag = text2.EndsWith('!');
					return new Dictionary<string, object>
					{
						["type"] = 3,
						["name"] = text2.TrimEnd('!'),
						["description"] = ((text4.Length > 0) ? text4 : text2),
						["required"] = flag
					};
				})
				.ToList();
			return dictionary;
		}).ToList();
		string guild = rt.Flow.Conn("discord")["guildId"]?.ToString()?.Trim();
		try
		{
			string path = (string.IsNullOrEmpty(guild) ? ("/applications/" + _appId + "/commands") : $"/applications/{_appId}/guilds/{guild}/commands");
			await DiscordModule.Rest(token, HttpMethod.Put, path, cmds, ct);
			rt.Log("info", string.IsNullOrEmpty(guild) ? ("Discord: зарегистрированы команды " + string.Join(", ", cmds.Select((Dictionary<string, object> c) => "/" + c["name"])) + " (глобальные команды появляются до часа; укажите ID сервера в «Подключениях», чтобы сразу)") : ("Discord: команды " + string.Join(", ", cmds.Select((Dictionary<string, object> c) => "/" + c["name"])) + " добавлены на сервер"));
		}
		catch (Exception ex)
		{
			rt.Log("error", "Discord: не удалось зарегистрировать слэш-команды — " + ex.Message);
		}
	}

	public ValueTask DisposeAsync()
	{
		_cts?.Cancel();
		return ValueTask.CompletedTask;
	}
}
