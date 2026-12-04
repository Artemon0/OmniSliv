using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace OmniDesk.Services.Bots;

public sealed class CoreModule : IBotModule
{
	private static readonly Task<string?> Out = Task.FromResult("out");

	public string Prefix => "logic";

	public CoreModule(IServiceProvider sp)
	{
	}

	public IBotSession? CreateSession(BotRuntime rt)
	{
		return null;
	}

	public void Register(Dictionary<string, NodeHandler> h)
	{
		h["logic.if"] = (NodeCtx c) => Task.FromResult(BotExpr.Truthy(c.E("cond")) ? "true" : "false");
		h["logic.switch"] = (NodeCtx c) =>
		{
			string b = BotExpr.Str(c.V("value")).Trim();
			string[] array = c.Raw("cases").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
			foreach (string text in array)
			{
				if (string.Equals(text, b, StringComparison.CurrentCultureIgnoreCase))
				{
					return Task.FromResult("c:" + text);
				}
			}
			return Task.FromResult("default");
		};
		h["logic.set"] = (NodeCtx c) =>
		{
			string text = c.Raw("name").Trim();
			if (text.Length == 0)
			{
				throw new BotException("Не указано имя переменной");
			}
			object value = ((c.Raw("mode", "text") == "expr") ? c.E("value") : c.V("value"));
			c.Run.Set(text, value);
			return Out;
		};
		h["logic.log"] = (NodeCtx c) =>
		{
			c.Log(c.S("text"), c.Raw("level", "info"));
			return Out;
		};
		h["logic.wait"] = async (NodeCtx c) =>
		{
			double ms = c.N("ms", 1000.0);
			if (c.Raw("unit") == "s")
			{
				ms *= 1000.0;
			}
			else if (c.Raw("unit") == "m")
			{
				ms *= 60000.0;
			}
			await Task.Delay(TimeSpan.FromMilliseconds(Math.Clamp(ms, 0.0, 86400000.0)), c.Ct);
			return "out";
		};
		h["logic.stop"] = (NodeCtx _) =>
		{
			throw new BotStopException();
		};
		h["logic.break"] = (NodeCtx _) =>
		{
			throw new BotBreakException();
		};
		h["logic.comment"] = (NodeCtx _) => Out;
		h["logic.respond"] = (NodeCtx c) =>
		{
			c.Run.Result = c.V("body");
			return Out;
		};
		h["logic.runBot"] = async (NodeCtx c) =>
		{
			BotService svc = c.Bot.Svc;
			string id = c.S("bot");
			if (string.IsNullOrWhiteSpace(id))
			{
				id = c.Bot.Flow.Id;
			}
			if (!svc.IsRunning(id))
			{
				await svc.Start(id);
			}
			BotRuntime rt = svc.Runtime(id) ?? throw new BotException("Бот не запустился");
			BotNode node = rt.Flow.Nodes.FirstOrDefault((BotNode n) => n.Type == "core.manual" && !n.Disabled && (c.Raw("trigger").Length == 0 || n.Id == c.Raw("trigger") || n.Label == c.Raw("trigger"))) ?? throw new BotException("У бота нет узла «Запуск вручную»");
			Dictionary<string, object> ev = new Dictionary<string, object>
			{
				["source"] = "bot",
				["from"] = c.Bot.Flow.Name,
				["input"] = c.V("input")
			};
			Task<BotRun> task = rt.Fire(node, ev) ?? throw new BotException("Бот занят");
			if (!c.B("wait", def: true))
			{
				return "out";
			}
			BotRun run = await task.WaitAsync(c.Ct);
			c.Save(run?.Result);
			return "out";
		};
		h["data.store"] = (NodeCtx c) =>
		{
			string text = ((c.Raw("scope", "ustore") == "store") ? "store" : "ustore");
			string text2 = c.S("key").Trim();
			if (text2.Length == 0)
			{
				throw new BotException("Не указан ключ");
			}
			ConcurrentDictionary<string, object> concurrentDictionary = ((text == "store") ? c.Bot.Store.Global : c.Bot.Store.User(c.Run.UserKey));
			switch (c.Raw("action", "set"))
			{
			case "get":
			{
				c.Save(concurrentDictionary.TryGetValue(text2, out var value2) ? value2 : c.V("value"));
				break;
			}
			case "delete":
			{
				concurrentDictionary.TryRemove(text2, out var _);
				c.Bot.Store.MarkDirty();
				break;
			}
			case "push":
			{
				List<object> list = ((concurrentDictionary.TryGetValue(text2, out var value3) && value3 is List<object> collection) ? new List<object>(collection) : new List<object>());
				list.Add(c.V("value"));
				int num4 = (int)c.N("max");
				if (num4 > 0 && list.Count > num4)
				{
					list.RemoveRange(0, list.Count - num4);
				}
				concurrentDictionary[text2] = list;
				c.Bot.Store.MarkDirty();
				c.Save(list);
				break;
			}
			case "inc":
			{
				double num = BotExpr.Num(concurrentDictionary.GetValueOrDefault(text2));
				double num2 = c.N("value", 1.0);
				double num3 = (double.IsNaN(num) ? 0.0 : num) + num2;
				concurrentDictionary[text2] = num3;
				c.Bot.Store.MarkDirty();
				c.Save(num3);
				break;
			}
			default:
				concurrentDictionary[text2] = c.V("value");
				c.Bot.Store.MarkDirty();
				break;
			}
			return Out;
		};
		h["ai.ask"] = async (NodeCtx c) =>
		{
			string prompt = c.S("prompt");
			if (string.IsNullOrWhiteSpace(prompt))
			{
				throw new BotException("Пустой запрос к ИИ");
			}
			int memory = (int)Math.Clamp(c.N("memory"), 0.0, 50.0);
			string key = "_ai:" + c.Run.UserKey + ":" + c.Node.Id;
			List<ChatMessage> history = ((memory > 0 && c.Bot.Globals.TryGetValue(key, out object hv) && hv is List<ChatMessage> hl) ? hl : new List<ChatMessage>());
			List<ChatMessage> messages = history.Append(new ChatMessage("user", prompt)).ToList();
			using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(c.Ct);
			cts.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(c.N("timeout", 120.0), 5.0, 600.0)));
			string answer = await c.Bot.Svc.AskAi(messages, c.S("system"), cts.Token);
			if (memory > 0)
			{
				messages.Add(new ChatMessage("assistant", answer));
				if (messages.Count > memory * 2)
				{
					messages.RemoveRange(0, messages.Count - memory * 2);
				}
				c.Bot.Globals[key] = messages;
			}
			c.Save(answer);
			return "out";
		};
	}
}
