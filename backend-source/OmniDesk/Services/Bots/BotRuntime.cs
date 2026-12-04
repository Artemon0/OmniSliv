using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using OmniDesk.Core;

namespace OmniDesk.Services.Bots;

public sealed class BotRuntime : IAsyncDisposable
{
	private const int MaxSteps = 100000;

	private const int MaxRuns = 48;

	private static readonly ConcurrentDictionary<string, List<BotLogEntry>> LastLogs = new ConcurrentDictionary<string, List<BotLogEntry>>();

	public volatile bool Debug;

	private readonly Dictionary<string, BotNode> _nodes;

	private readonly Dictionary<(string, string), List<BotEdge>> _edges;

	private readonly List<IBotSession> _sessions = new List<IBotSession>();

	private readonly ConcurrentDictionary<string, BotRun> _active = new ConcurrentDictionary<string, BotRun>();

	private readonly List<BotLogEntry> _logs = new List<BotLogEntry>();

	private long _lastStepPublish;

	public BotService Svc { get; }

	public BotFlow Flow { get; }

	public IServiceProvider Services => Svc.Services;

	public CancellationTokenSource Cts { get; } = new CancellationTokenSource();

	public ConcurrentDictionary<string, object?> Globals { get; } = new ConcurrentDictionary<string, object>();

	public BotStorage Store { get; }

	public long StartedAt { get; } = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

	public bool Autostarted { get; init; }

	public string? Info { get; set; }

	public string? LastError { get; private set; }

	public BotRuntime(BotService svc, BotFlow flow)
	{
		Svc = svc;
		Flow = flow;
		Store = new BotStorage(svc.Docs, flow.Id);
		_nodes = flow.Nodes.ToDictionary((BotNode n) => n.Id);
		_edges = (from e in flow.Edges
			group e by (From: e.From, Port: e.Port)).ToDictionary((IGrouping<(string From, string Port), BotEdge> g) => g.Key, (IGrouping<(string From, string Port), BotEdge> g) => (from e in g
			orderby (!_nodes.TryGetValue(e.To, out BotNode value)) ? 0.0 : value.Y, (!_nodes.TryGetValue(e.To, out BotNode value)) ? 0.0 : value.X
			select e).ToList());
		if (flow.Vars == null)
		{
			return;
		}
		foreach (var (k, v) in flow.Vars)
		{
			Globals[k] = BotExpr.FromJson(v);
		}
	}

	public void ApplyCosmetic(BotFlow f)
	{
		foreach (BotNode n in f.Nodes)
		{
			if (_nodes.TryGetValue(n.Id, out BotNode cur))
			{
				cur.Label = n.Label;
				cur.X = n.X;
				cur.Y = n.Y;
				cur.Breakpoint = n.Breakpoint;
			}
		}
		Flow.Name = f.Name;
		Flow.Description = f.Description;
		Flow.Autostart = f.Autostart;
	}

	public BotNode Node(string id)
	{
		return _nodes.GetValueOrDefault(id) ?? throw new ApiException("Узел не найден");
	}

	public IEnumerable<BotNode> NodesOf(string type)
	{
		return Flow.Nodes.Where((BotNode n) => n.Type == type && !n.Disabled);
	}

	public bool Has(string prefix)
	{
		return Flow.Nodes.Any((BotNode n) => !n.Disabled && n.Type.StartsWith(prefix, StringComparison.Ordinal));
	}

	public T? Session<T>() where T : class, IBotSession
	{
		return _sessions.OfType<T>().FirstOrDefault();
	}

	public async Task Start()
	{
		Store.Load();
		LastLogs.TryRemove(Flow.Id, out List<BotLogEntry> _);
		Log("info", "Запуск");
		foreach (IBotModule m in Svc.Modules)
		{
			IBotSession s = m.CreateSession(this);
			if (s != null)
			{
				_sessions.Add(s);
				await s.Start(Cts.Token);
			}
		}
		if (!Flow.Nodes.Any((BotNode n) => !n.Disabled && IsTrigger(n.Type)))
		{
			Log("warn", "В боте нет ни одного триггера — он ничего не будет делать сам. Добавьте «Запуск вручную» или другой триггер.");
		}
		else
		{
			Log("info", "Бот работает");
		}
	}

	public static bool IsTrigger(string type)
	{
		return BotCatalog.Triggers.Contains(type);
	}

	public async ValueTask DisposeAsync()
	{
		Cts.Cancel();
		ResumeAll(step: false);
		foreach (IBotSession s in _sessions)
		{
			try
			{
				await s.DisposeAsync();
			}
			catch (Exception ex)
			{
				OmniDesk.Core.Log.Error("Бот " + Flow.Name + ": остановка модуля", ex);
			}
		}
		_sessions.Clear();
		long until = Environment.TickCount64 + 1500;
		while (!_active.IsEmpty && Environment.TickCount64 < until)
		{
			await Task.Delay(50);
		}
		Store.Flush(force: true);
		lock (_logs)
		{
			LastLogs[Flow.Id] = _logs.ToList();
		}
	}

	public void Log(string level, string text, string? node = null, string? run = null)
	{
		BotLogEntry e = new BotLogEntry(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), level, text, node, run);
		lock (_logs)
		{
			_logs.Add(e);
			if (_logs.Count > 1000)
			{
				_logs.RemoveRange(0, _logs.Count - 1000);
			}
		}
		if (level == "error")
		{
			LastError = text;
		}
		Svc.Hub.Publish("bots.log", new
		{
			bot = Flow.Id,
			entry = e
		});
	}

	public List<BotLogEntry> Logs()
	{
		lock (_logs)
		{
			return _logs.ToList();
		}
	}

	public static List<BotLogEntry> PastLogs(string id)
	{
		return LastLogs.GetValueOrDefault(id) ?? new List<BotLogEntry>();
	}

	public List<object> ActiveRuns()
	{
		return ((IEnumerable<BotRun>)_active.Values).Select((Func<BotRun, object>)((BotRun r) => new
		{
			id = r.Id,
			trigger = r.Trigger.Id,
			node = r.CurrentNode,
			paused = (r.Pause != null),
			startedAt = r.StartedAt
		})).ToList();
	}

	public Task<BotRun?>? Fire(BotNode trigger, Dictionary<string, object?> ev)
	{
		if (Cts.IsCancellationRequested || trigger.Disabled)
		{
			return null;
		}
		if (_active.Count >= 48)
		{
			Log("warn", $"Слишком много одновременных запусков ({48}) — событие «{trigger.Title}» пропущено", trigger.Id);
			return null;
		}
		if (trigger.PB("single") && _active.Values.Any((BotRun r) => r.Trigger.Id == trigger.Id))
		{
			return null;
		}
		BotRun run = new BotRun
		{
			Bot = this,
			Trigger = trigger,
			Event = ev,
			Ct = Cts.Token
		};
		_active[run.Id] = run;
		return Task.Run(async () =>
		{
			Stopwatch sw = Stopwatch.StartNew();
			try
			{
				await RunChain(run, trigger.Id);
				if (Debug)
				{
					Log("debug", $"Запуск {run.Id} завершён за {sw.ElapsedMilliseconds} мс, шагов {run.Steps}", null, run.Id);
				}
			}
			catch (BotStopException)
			{
			}
			catch (BotBreakException)
			{
			}
			catch (OperationCanceledException) when (Cts.IsCancellationRequested)
			{
			}
			catch (BotNodeException ex4)
			{
				run.Error = "«" + ex4.Node.Title + "»: " + (ex4.InnerException?.Message ?? ex4.Message);
				Log("error", run.Error, ex4.Node.Id, run.Id);
				Step(run, ex4.Node, "error", ex4.InnerException?.Message);
			}
			catch (Exception ex5)
			{
				run.Error = ex5.Message;
				Log("error", ex5.Message, run.CurrentNode, run.Id);
			}
			finally
			{
				_active.TryRemove(run.Id, out BotRun _);
				Svc.Hub.Publish("bots.step", new
				{
					bot = Flow.Id,
					run = run.Id,
					status = "end"
				});
			}
			return run;
		});
	}

	public async Task RunPort(BotRun r, string nodeId, string port)
	{
		if (!_edges.TryGetValue((nodeId, port), out List<BotEdge> outs))
		{
			return;
		}
		foreach (BotEdge e in outs)
		{
			await RunChain(r, e.To);
		}
	}

	public bool HasPort(string nodeId, string port)
	{
		return _edges.ContainsKey((nodeId, port));
	}

	private async Task RunChain(BotRun r, string startId)
	{
		if (++r.Depth > 300)
		{
			throw new BotException("Слишком глубокая вложенность веток");
		}
		try
		{
			string cur = startId;
			while (cur != null)
			{
				r.Ct.ThrowIfCancellationRequested();
				if (!_nodes.TryGetValue(cur, out BotNode node))
				{
					break;
				}
				if (Interlocked.Increment(ref r.Steps) > 100000)
				{
					throw new BotException($"Превышен лимит шагов ({100000}) — похоже на бесконечный цикл");
				}
				string port;
				if (node.Disabled)
				{
					port = ((node.Type == "logic.if") ? "false" : "out");
				}
				else
				{
					r.CurrentNode = node.Id;
					await BeforeNode(r, node);
					try
					{
						port = await Exec(r, node);
					}
					catch (Exception ex) when ((!(ex is BotStopException) && !(ex is BotBreakException) && !(ex is BotNodeException) && !(ex is OperationCanceledException)) || 1 == 0)
					{
						throw new BotNodeException(node, ex);
					}
					catch (OperationCanceledException) when (!r.Ct.IsCancellationRequested)
					{
						throw new BotNodeException(node, new BotException("Превышено время ожидания"));
					}
					if (Debug)
					{
						Step(r, node, "done", null, port);
					}
				}
				if (port != null && _edges.TryGetValue((cur, port), out List<BotEdge> outs) && outs.Count != 0)
				{
					for (int i = 0; i < outs.Count - 1; i++)
					{
						await RunChain(r, outs[i].To);
					}
					List<BotEdge> list = outs;
					cur = list[list.Count - 1].To;
					node = null;
					outs = null;
					continue;
				}
				break;
			}
		}
		finally
		{
			r.Depth--;
		}
	}

	private async Task<string?> Exec(BotRun r, BotNode node)
	{
		string type = node.Type;
		if (!(type == "logic.loop"))
		{
			if (type == "logic.try")
			{
				try
				{
					await RunPort(r, node.Id, "try");
				}
				catch (Exception ex) when (((!(ex is BotStopException) && !(ex is BotBreakException)) || 1 == 0) && !r.Ct.IsCancellationRequested)
				{
					string msg = ((ex is BotNodeException bn) ? (bn.Node.Title + ": " + bn.InnerException?.Message) : ex.Message);
					r.Vars["error"] = msg;
					Log("warn", "Перехвачена ошибка: " + msg, node.Id, r.Id);
					await RunPort(r, node.Id, "catch");
				}
				return "out";
			}
			if (Svc.Handlers.TryGetValue(node.Type, out NodeHandler h))
			{
				return await h(new NodeCtx(r, node));
			}
			if (IsTrigger(node.Type))
			{
				return "out";
			}
			throw new BotException("Неизвестный тип узла: " + node.Type);
		}
		return await Loop(r, node);
	}

	private async Task<string?> Loop(BotRun r, BotNode node)
	{
		NodeCtx c = new NodeCtx(r, node);
		string itemVar = node.P("var", "item").Trim();
		if (itemVar.Length == 0)
		{
			itemVar = "item";
		}
		int max = (int)Math.Clamp(node.PN("max", 10000.0), 1.0, 1000000.0);
		switch (node.P("mode", "count"))
		{
		case "list":
		{
			object src = c.E("list");
			List<object> list;
			if (!(src is List<object> l))
			{
				if (!(src is IDictionary<string, object> d))
				{
					if (src == null)
					{
						list = new List<object>();
					}
					else
					{
						object s = src;
						list = ((IEnumerable<string>)BotExpr.Str(s).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)).Select((Func<string, object>)((string x) => x)).ToList();
					}
				}
				else
				{
					list = ((IEnumerable<KeyValuePair<string, object>>)d).Select((Func<KeyValuePair<string, object>, object>)((KeyValuePair<string, object> kv) => new Dictionary<string, object>
					{
						["key"] = kv.Key,
						["value"] = kv.Value
					})).ToList();
				}
			}
			else
			{
				list = l;
			}
			List<object?> list2 = list;
			for (int i = 0; i < list2.Count && i < max && await Body(i, list2[i]); i++)
			{
			}
			break;
		}
		case "while":
		{
			for (int i = 0; i < max; i++)
			{
				if (!BotExpr.Truthy(c.E("cond")))
				{
					break;
				}
				if (!(await Body(i, (double)i)))
				{
					break;
				}
			}
			break;
		}
		case "forever":
		{
			int i = 0;
			while (!r.Ct.IsCancellationRequested && await Body(i, (double)i))
			{
				await Task.Yield();
				i++;
			}
			break;
		}
		default:
		{
			int i = (int)Math.Clamp(c.N("count", 3.0), 0.0, max);
			for (int j = 0; j < i && await Body(j, (double)(j + 1)); j++)
			{
			}
			break;
		}
		}
		return "done";
		async Task<bool> Body(int num, object? item)
		{
			r.Set("index", (double)num);
			r.Set(itemVar, item);
			try
			{
				await RunPort(r, node.Id, "body");
			}
			catch (BotBreakException)
			{
				return false;
			}
			return true;
		}
	}

	private async Task BeforeNode(BotRun r, BotNode node)
	{
		if (Debug && (node.Breakpoint || r.StepMode))
		{
			r.StepMode = false;
			TaskCompletionSource<bool> tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
			r.Pause = tcs;
			Step(r, node, "paused");
			Log("debug", "Пауза на «" + node.Title + "»", node.Id, r.Id);
			using (r.Ct.Register(() =>
			{
				tcs.TrySetCanceled();
			}))
			{
				await tcs.Task;
			}
			r.Pause = null;
		}
		Step(r, node, "run");
	}

	public void Step(BotRun r, BotNode node, string status, string? error = null, string? port = null)
	{
		if (!Debug && status == "run")
		{
			long now = Environment.TickCount64;
			if (now - Interlocked.Read(in _lastStepPublish) < 33)
			{
				return;
			}
			Interlocked.Exchange(ref _lastStepPublish, now);
		}
		EventHub hub = Svc.Hub;
		string id = Flow.Id;
		string id2 = r.Id;
		string id3 = node.Id;
		bool debug = Debug;
		bool flag = debug;
		if (!flag)
		{
			bool flag2 = ((status == "paused" || status == "error") ? true : false);
			flag = flag2;
		}
		hub.Publish("bots.step", new
		{
			bot = id,
			run = id2,
			node = id3,
			status = status,
			error = error,
			port = port,
			vars = (flag ? r.Snapshot() : null)
		});
	}

	public void Resume(string? runId, bool step)
	{
		foreach (BotRun r in _active.Values)
		{
			if (runId == null || !(r.Id != runId))
			{
				TaskCompletionSource<bool> p = r.Pause;
				if (p != null)
				{
					r.StepMode = step;
					p.TrySetResult(result: true);
				}
			}
		}
	}

	public void ResumeAll(bool step)
	{
		Resume(null, step);
	}
}
