using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OmniDesk.Core;

namespace OmniDesk.Services.Bots;

public sealed class BotService(IServiceProvider sp, DocStore docs, EventHub hub, SecretStore secrets, HotkeyService hotkeys) : IHostedService
{
	public const string Col = "bots";

	private static readonly Func<IServiceProvider, IBotModule>[] ModuleFactories = new Func<IServiceProvider, IBotModule>[4]
	{
		(IServiceProvider s) => new CoreModule(s),
		(IServiceProvider s) => new PcModule(s),
		(IServiceProvider s) => new TelegramModule(s),
		(IServiceProvider s) => new DiscordModule(s)
	};

	private readonly ConcurrentDictionary<string, BotRuntime> _running = new ConcurrentDictionary<string, BotRuntime>();

	private CancellationTokenSource? _flushCts;

	public IReadOnlyList<IBotModule> Modules { get; private set; } = Array.Empty<IBotModule>();

	public Dictionary<string, NodeHandler> Handlers { get; } = new Dictionary<string, NodeHandler>();

	public BotWebhookServer Webhooks { get; } = new BotWebhookServer();

	public IServiceProvider Services => sp;

	public EventHub Hub => hub;

	public SecretStore Secrets => secrets;

	public DocStore Docs => docs;

	public Task StartAsync(CancellationToken ct)
	{
		Modules = ModuleFactories.Select((Func<IServiceProvider, IBotModule> f) => f(sp)).ToList();
		foreach (IBotModule m in Modules)
		{
			m.Register(Handlers);
		}
		hotkeys.Triggered += OnHotkey;
		_flushCts = new CancellationTokenSource();
		FlushLoop(_flushCts.Token);
		Task.Run(async () =>
		{
			await Task.Delay(1500);
			foreach (BotFlow f in from botFlow in List()
				where botFlow.Autostart
				select botFlow)
			{
				try
				{
					await Start(f.Id, autostart: true);
				}
				catch (Exception ex)
				{
					Log.Error("Автозапуск бота " + f.Name, ex);
				}
			}
		});
		return Task.CompletedTask;
	}

	public async Task StopAsync(CancellationToken ct)
	{
		hotkeys.Triggered -= OnHotkey;
		_flushCts?.Cancel();
		foreach (string id in _running.Keys.ToList())
		{
			try
			{
				await Stop(id, "OmniDesk закрывается");
			}
			catch
			{
			}
		}
		Webhooks.Stop();
	}

	private async Task FlushLoop(CancellationToken ct)
	{
		try
		{
			while (!ct.IsCancellationRequested)
			{
				await Task.Delay(5000, ct);
				foreach (BotRuntime r in _running.Values)
				{
					r.Store.Flush();
				}
			}
		}
		catch (OperationCanceledException)
		{
		}
	}

	public List<BotFlow> List()
	{
		return docs.ListAs<BotFlow>("bots").OrderBy((BotFlow f) => f.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
	}

	public BotFlow Get(string id)
	{
		return docs.GetAs<BotFlow>("bots", id) ?? throw new ApiException("Бот не найден", 404);
	}

	public async Task<BotFlow> Save(string id, BotFlow flow)
	{
		flow.Id = id;
		Validate(flow);
		BotFlow before = docs.GetAs<BotFlow>("bots", id);
		docs.PutAs("bots", id, flow);
		BotFlow saved = Get(id);
		if (_running.TryGetValue(id, out BotRuntime live) && before != null && LogicSignature(before) == LogicSignature(saved))
		{
			live.ApplyCosmetic(saved);
		}
		else if (_running.ContainsKey(id))
		{
			await Stop(id, "Схема изменена — перезапуск");
			await Start(id);
		}
		PublishState();
		return saved;
	}

	private static string LogicSignature(BotFlow f)
	{
		return JsonSerializer.Serialize(new
		{
			nodes = f.Nodes.Select((BotNode n) => new
			{
				Id = n.Id,
				Type = n.Type,
				Disabled = n.Disabled,
				props = n.Props?.ToJsonString()
			}),
			edges = f.Edges.Select((BotEdge e) => $"{e.From}|{e.Port}|{e.To}").Order(),
			vars = f.Vars?.ToJsonString(),
			conn = f.Connectors?.ToJsonString()
		});
	}

	private static void Validate(BotFlow f)
	{
		if (string.IsNullOrWhiteSpace(f.Name))
		{
			f.Name = "Бот";
		}
		BotFlow botFlow = f;
		if (botFlow.Nodes == null)
		{
			List<BotNode> list = (botFlow.Nodes = new List<BotNode>());
		}
		botFlow = f;
		if (botFlow.Edges == null)
		{
			List<BotEdge> list3 = (botFlow.Edges = new List<BotEdge>());
		}
		HashSet<string> ids = f.Nodes.Select((BotNode n) => n.Id).ToHashSet();
		if (ids.Count != f.Nodes.Count)
		{
			throw new ApiException("Повторяются id узлов");
		}
		f.Edges = f.Edges.Where((BotEdge e) => ids.Contains(e.From) && ids.Contains(e.To) && e.From != e.To).DistinctBy((BotEdge e) => (From: e.From, Port: e.Port, To: e.To)).ToList();
	}

	public async Task<bool> Delete(string id)
	{
		if (_running.ContainsKey(id))
		{
			await Stop(id, "Бот удалён");
		}
		string[] array = new string[2] { "telegram", "discord" };
		foreach (string k in array)
		{
			secrets.Set(SecretKey(id, k), null);
		}
		docs.Delete("botdata", id);
		bool ok = docs.Delete("bots", id);
		PublishState();
		return ok;
	}

	public BotFlow Import(JsonObject raw)
	{
		BotFlow flow = raw.Deserialize<BotFlow>(Json.Options) ?? throw new ApiException("Неверный файл бота");
		Dictionary<string, string> map = flow.Nodes.ToDictionary((BotNode botNode) => botNode.Id, (BotNode _) => DocStore.NewId());
		foreach (BotNode n in flow.Nodes)
		{
			n.Id = map[n.Id];
		}
		flow.Edges = (from e in flow.Edges
			where map.ContainsKey(e.From) && map.ContainsKey(e.To)
			select new BotEdge
			{
				From = map[e.From],
				Port = e.Port,
				To = map[e.To]
			}).ToList();
		flow.Id = DocStore.NewId();
		flow.Autostart = false;
		Validate(flow);
		docs.PutAs("bots", flow.Id, flow);
		PublishState();
		return Get(flow.Id);
	}

	public static string SecretKey(string botId, string kind)
	{
		return "bots." + botId + "." + kind;
	}

	public void SetToken(string botId, string kind, string? value)
	{
		if ((!(kind == "telegram") && !(kind == "discord")) || 1 == 0)
		{
			throw new ApiException("Неизвестное подключение");
		}
		Get(botId);
		secrets.Set(SecretKey(botId, kind), string.IsNullOrWhiteSpace(value) ? null : value.Trim());
		if (!_running.ContainsKey(botId))
		{
			return;
		}
		Task.Run(async () =>
		{
			_ = 1;
			try
			{
				await Stop(botId, "Токен изменён — перезапуск");
				await Start(botId);
			}
			catch (Exception ex)
			{
				Log.Error("Перезапуск бота " + botId, ex);
			}
		});
	}

	public object Tokens(string botId)
	{
		return new
		{
			telegram = secrets.Has(SecretKey(botId, "telegram")),
			discord = secrets.Has(SecretKey(botId, "discord"))
		};
	}

	public bool IsRunning(string id)
	{
		return _running.ContainsKey(id);
	}

	public BotRuntime? Runtime(string id)
	{
		return _running.GetValueOrDefault(id);
	}

	public async Task<object> Start(string id, bool autostart = false)
	{
		if (_running.ContainsKey(id))
		{
			return State(id);
		}
		BotFlow flow = Get(id);
		BotRuntime rt = new BotRuntime(this, flow)
		{
			Autostarted = autostart
		};
		if (!_running.TryAdd(id, rt))
		{
			return State(id);
		}
		try
		{
			await rt.Start();
		}
		catch (Exception ex)
		{
			_running.TryRemove(id, out BotRuntime _);
			rt.Log("error", "Не запустился: " + ex.Message);
			await rt.DisposeAsync();
			RefreshHotkeys();
			PublishState();
			throw new ApiException(ex.Message);
		}
		RefreshHotkeys();
		PublishState();
		return State(id);
	}

	public async Task<object> Stop(string id, string reason = "Остановлен")
	{
		if (_running.TryRemove(id, out BotRuntime rt))
		{
			rt.Log("info", reason);
			await rt.DisposeAsync();
			RefreshHotkeys();
			PublishState();
		}
		return State(id);
	}

	public async Task<object> RunManual(string id, string? nodeId, JsonObject? vars, bool wait)
	{
		bool temporary = !_running.ContainsKey(id);
		if (temporary)
		{
			BotFlow flow = Get(id);
			BotNode start = ((nodeId != null) ? flow.Nodes.FirstOrDefault((BotNode n) => n.Id == nodeId) : flow.Nodes.FirstOrDefault((BotNode n) => n.Type == "core.manual" && !n.Disabled));
			if (start == null)
			{
				throw new ApiException("В боте нет узла «Запуск вручную» — добавьте его или запустите с конкретного триггера");
			}
			await Start(id);
		}
		BotRuntime rt = _running.GetValueOrDefault(id) ?? throw new ApiException("Бот не запущен");
		BotNode node = ((nodeId != null) ? rt.Node(nodeId) : rt.Flow.Nodes.FirstOrDefault((BotNode n) => n.Type == "core.manual" && !n.Disabled));
		if (node == null)
		{
			throw new ApiException("В боте нет узла «Запуск вручную»");
		}
		Dictionary<string, object> ev = new Dictionary<string, object>
		{
			["source"] = "manual",
			["test"] = true
		};
		if (vars != null)
		{
			foreach (var (k, v) in vars)
			{
				ev[k] = BotExpr.FromJson(v);
			}
		}
		Task<BotRun> task = rt.Fire(node, ev);
		if (task == null)
		{
			if (temporary)
			{
				await Stop(id, "Тестовый запуск не начался");
			}
			throw new ApiException(node.Disabled ? "Узел выключен" : "Бот занят");
		}
		if (temporary)
		{
			task.ContinueWith((Func<Task<BotRun>, Task>)(async (Task<BotRun?> _) =>
			{
				if (_running.TryGetValue(id, out BotRuntime cur) && cur == rt)
				{
					await Stop(id, "Тестовый запуск завершён");
				}
			}), TaskScheduler.Default);
		}
		if (!wait)
		{
			return new
			{
				started = true,
				temporary = temporary
			};
		}
		BotRun run = await task.WaitAsync(TimeSpan.FromSeconds(120L));
		return new
		{
			started = true,
			temporary = temporary,
			error = run?.Error,
			result = BotExpr.Preview(run?.Result),
			steps = (run?.Steps ?? 0)
		};
	}

	public object State(string id)
	{
		BotRuntime rt = _running.GetValueOrDefault(id);
		return new
		{
			id = id,
			running = (rt != null),
			startedAt = rt?.StartedAt,
			debug = (rt != null && rt.Debug),
			runs = (rt?.ActiveRuns() ?? new List<object>()),
			info = rt?.Info
		};
	}

	public object Overview()
	{
		return List().Select((BotFlow f) =>
		{
			BotRuntime valueOrDefault = _running.GetValueOrDefault(f.Id);
			return new
			{
				Id = f.Id,
				Name = f.Name,
				Description = f.Description,
				Icon = f.Icon,
				Color = f.Color,
				Autostart = f.Autostart,
				UpdatedAt = f.UpdatedAt,
				nodes = f.Nodes.Count,
				kinds = f.Nodes.Select((BotNode n) => n.Type.Split('.')[0]).Where((string k) =>
				{
					switch (k)
					{
					case "telegram":
					case "discord":
					case "pc":
						return true;
					default:
						return false;
					}
				}).Distinct()
					.ToList(),
				running = (valueOrDefault != null),
				startedAt = valueOrDefault?.StartedAt,
				info = valueOrDefault?.Info,
				runs = (valueOrDefault?.ActiveRuns().Count ?? 0),
				lastError = valueOrDefault?.LastError
			};
		}).ToList();
	}

	public void PublishState()
	{
		hub.Publish("bots.state", Overview());
	}

	public List<BotLogEntry> Logs(string id)
	{
		return _running.GetValueOrDefault(id)?.Logs() ?? BotRuntime.PastLogs(id);
	}

	public object SetDebug(string id, bool on)
	{
		BotRuntime rt = _running.GetValueOrDefault(id) ?? throw new ApiException("Бот не запущен");
		rt.Debug = on;
		if (!on)
		{
			rt.ResumeAll(step: false);
		}
		PublishState();
		return State(id);
	}

	public object Continue(string id, string? runId, bool step)
	{
		BotRuntime rt = _running.GetValueOrDefault(id) ?? throw new ApiException("Бот не запущен");
		rt.Resume(runId, step);
		return State(id);
	}

	public object Storage(string id)
	{
		return (_running.GetValueOrDefault(id)?.Store ?? LoadStore(id)).Summary();
	}

	private BotStorage LoadStore(string id)
	{
		BotStorage s = new BotStorage(docs, id);
		s.Load();
		return s;
	}

	public void ClearStorage(string id)
	{
		(_running.GetValueOrDefault(id)?.Store ?? LoadStore(id)).Clear();
	}

	public void RefreshHotkeys()
	{
		List<KeyValuePair<string, string>> items = _running.Values.SelectMany((BotRuntime rt) => from n in rt.Flow.Nodes
			where n.Type == "pc.hotkey" && !n.Disabled && !string.IsNullOrWhiteSpace(n.P("combo"))
			select new KeyValuePair<string, string>("bot:" + rt.Flow.Id + ":" + n.Id, n.P("combo"))).ToList();
		hotkeys.SetExtra("bots", items);
	}

	private void OnHotkey(string id, bool down)
	{
		if (!down || !id.StartsWith("bot:"))
		{
			return;
		}
		string[] parts = id.Split(':');
		if (parts.Length != 3)
		{
			return;
		}
		BotRuntime rt = _running.GetValueOrDefault(parts[1]);
		if (rt != null)
		{
			BotNode node = rt.Flow.Nodes.FirstOrDefault((BotNode n) => n.Id == parts[2]);
			if (node != null)
			{
				rt.Fire(node, new Dictionary<string, object>
				{
					["source"] = "hotkey",
					["combo"] = node.P("combo")
				});
			}
		}
	}

	public async Task<string> AskAi(List<ChatMessage> messages, string? system, CancellationToken ct)
	{
		AiService ai = sp.GetRequiredService<AiService>();
		StringBuilder sb = new StringBuilder();
		await foreach (object chunk in ai.Stream(new ChatRequest(messages, null, null, string.IsNullOrWhiteSpace(system) ? null : system), ct))
		{
			sb.Append(chunk);
		}
		return sb.ToString().Trim();
	}
}
