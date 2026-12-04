using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class AutoClickerService(SettingsService settings, DocStore store, EventHub hub, HotkeyService hotkeys) : IHostedService
{
	private sealed class Job
	{
		public required string Kind;

		public string? MacroId;

		public required string Name;

		public readonly CancellationTokenSource Cts = new CancellationTokenSource();

		public Thread? Thread;

		public long Count;

		public int Round;

		public long StartedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

		public volatile string? Paused;
	}

	private sealed class Recorder : IDisposable
	{
		private enum Kind
		{
			Move,
			Down,
			Up,
			Wheel,
			HWheel,
			KeyDown,
			KeyUp
		}

		private readonly record struct Ev(long T, Kind K, int X, int Y, string? Button, int Value);

		private readonly RecordOptions _o;

		private readonly List<Ev> _events = new List<Ev>();

		private readonly HashSet<int> _keysDown = new HashSet<int>();

		private readonly Action _changed;

		private readonly InputHooks _hooks;

		private readonly long _start = Stopwatch.GetTimestamp();

		private long _lastMove;

		public int Count
		{
			get
			{
				lock (_events)
				{
					return _events.Count;
				}
			}
		}

		public Recorder(RecordOptions o, Action changed)
		{
			_o = o;
			_changed = changed;
			_hooks = new InputHooks(OnMouse, OnKey);
		}

		private void Add(Ev e)
		{
			lock (_events)
			{
				if (_events.Count < 200000)
				{
					_events.Add(e);
				}
			}
			_changed();
		}

		private bool OnMouse(int msg, int x, int y, uint data, bool injected)
		{
			if (injected)
			{
				return false;
			}
			long t = Stopwatch.GetTimestamp();
			switch (msg)
			{
			case 512:
				if (_o.Moves && t - _lastMove >= Ticks(Math.Max(1, _o.MoveIntervalMs)))
				{
					_lastMove = t;
					Add(new Ev(t, Kind.Move, x, y, null, 0));
				}
				break;
			case 513:
			case 516:
			case 519:
			case 523:
				if (_o.Clicks)
				{
					Add(new Ev(t, Kind.Down, x, y, InputHooks.ButtonOf(msg, data), 0));
				}
				break;
			case 514:
			case 517:
			case 520:
			case 524:
				if (_o.Clicks)
				{
					Add(new Ev(t, Kind.Up, x, y, InputHooks.ButtonOf(msg, data), 0));
				}
				break;
			case 522:
			case 526:
				if (_o.Wheel)
				{
					Add(new Ev(t, (msg == 522) ? Kind.Wheel : Kind.HWheel, x, y, null, (short)(data >> 16)));
				}
				break;
			}
			return false;
		}

		private bool OnKey(int vk, bool down, bool injected)
		{
			if (injected || !_o.Keys)
			{
				return false;
			}
			if (down && !_keysDown.Add(vk))
			{
				return false;
			}
			if (!down)
			{
				_keysDown.Remove(vk);
			}
			Add(new Ev(Stopwatch.GetTimestamp(), down ? Kind.KeyDown : Kind.KeyUp, 0, 0, null, vk));
			return false;
		}

		public void Dispose()
		{
			_hooks.Dispose();
		}

		public List<MacroStep> Finish(bool dropLastClick)
		{
			Dispose();
			List<Ev> ev;
			lock (_events)
			{
				ev = _events.ToList();
			}
			if (dropLastClick)
			{
				int li = ev.FindLastIndex((Ev ev2) => ev2.K == Kind.Down);
				if (li >= 0)
				{
					int from = li;
					while (from > 0 && ev[from - 1].K == Kind.Move)
					{
						from--;
					}
					ev.RemoveRange(from, ev.Count - from);
				}
			}
			HashSet<string> down = new HashSet<string>();
			ev = ev.Where((Ev ev2) =>
			{
				Kind k2 = ev2.K;
				bool flag2 = (uint)(k2 - 1) <= 1u;
				string item2 = (flag2 ? ("m" + ev2.Button) : ("k" + ev2.Value));
				k2 = ev2.K;
				if ((k2 == Kind.Down || k2 == Kind.KeyDown) ? true : false)
				{
					down.Add(item2);
				}
				else
				{
					k2 = ev2.K;
					flag2 = ((k2 == Kind.Up || k2 == Kind.KeyUp) ? true : false);
					if (flag2 && !down.Remove(item2))
					{
						return false;
					}
				}
				return true;
			}).ToList();
			HashSet<string> released = new HashSet<string>();
			for (int i = ev.Count - 1; i >= 0; i--)
			{
				Ev e = ev[i];
				Kind k = e.K;
				bool flag = (uint)(k - 1) <= 1u;
				string id = (flag ? ("m" + e.Button) : ("k" + e.Value));
				k = e.K;
				if ((k == Kind.Up || k == Kind.KeyUp) ? true : false)
				{
					released.Add(id);
				}
				else
				{
					k = e.K;
					flag = ((k == Kind.Down || k == Kind.KeyDown) ? true : false);
					if (flag && !released.Remove(id))
					{
						ev.RemoveAt(i);
					}
				}
			}
			while (ev.Count > 0)
			{
				List<Ev> list = ev;
				if (list[list.Count - 1].K != Kind.Move)
				{
					break;
				}
				ev.RemoveAt(ev.Count - 1);
			}
			List<MacroStep> steps = new List<MacroStep>();
			long prev = ((ev.Count > 0) ? ev[0].T : _start);
			for (int i2 = 0; i2 < ev.Count; i2++)
			{
				Ev e2 = ev[i2];
				double gap = Math.Round((double)(e2.T - prev) * 1000.0 / (double)Stopwatch.Frequency);
				prev = e2.T;
				if (i2 + 1 < ev.Count)
				{
					Ev nx = ev[i2 + 1];
					if ((double)(nx.T - e2.T) * 1000.0 / (double)Stopwatch.Frequency <= 400.0 && ((e2.K == Kind.Down && nx.K == Kind.Up && nx.Button == e2.Button && Math.Abs(nx.X - e2.X) <= 2 && Math.Abs(nx.Y - e2.Y) <= 2) || (e2.K == Kind.KeyDown && nx.K == Kind.KeyUp && nx.Value == e2.Value)))
					{
						AddDelay(steps, gap);
						double hold = Math.Max(1.0, Math.Round((double)(nx.T - e2.T) * 1000.0 / (double)Stopwatch.Frequency));
						steps.Add((e2.K == Kind.Down) ? new MacroStep
						{
							Type = "click",
							X = e2.X,
							Y = e2.Y,
							Button = e2.Button,
							Ms = hold
						} : new MacroStep
						{
							Type = "key",
							Key = KeyName(e2.Value),
							Ms = hold
						});
						prev = nx.T;
						i2++;
						continue;
					}
				}
				AddDelay(steps, gap);
				List<MacroStep> list2 = steps;
				MacroStep item;
				switch (e2.K)
				{
				case Kind.Move:
					item = new MacroStep
					{
						Type = "move",
						X = e2.X,
						Y = e2.Y
					};
					break;
				case Kind.Down:
					item = new MacroStep
					{
						Type = "down",
						X = e2.X,
						Y = e2.Y,
						Button = e2.Button
					};
					break;
				case Kind.Up:
					item = new MacroStep
					{
						Type = "up",
						X = e2.X,
						Y = e2.Y,
						Button = e2.Button
					};
					break;
				case Kind.Wheel:
				case Kind.HWheel:
					item = new MacroStep
					{
						Type = "wheel",
						X = e2.X,
						Y = e2.Y,
						Delta = e2.Value,
						Horizontal = (e2.K == Kind.HWheel)
					};
					break;
				case Kind.KeyDown:
					item = new MacroStep
					{
						Type = "keyDown",
						Key = KeyName(e2.Value)
					};
					break;
				default:
					item = new MacroStep
					{
						Type = "keyUp",
						Key = KeyName(e2.Value)
					};
					break;
				}
				list2.Add(item);
			}
			for (int i3 = steps.Count - 3; i3 >= 0; i3--)
			{
				MacroStep a = steps[i3];
				if (a != null && a.Type == "click")
				{
					MacroStep item = steps[i3 + 1];
					if (item != null && item.Type == "delay" && item.Ms <= 300.0)
					{
						MacroStep b = steps[i3 + 2];
						if (b != null && b.Type == "click" && a.Button == b.Button && a.X == b.X && a.Y == b.Y && a.Count + b.Count <= 3)
						{
							a.Count += b.Count;
							steps.RemoveRange(i3 + 1, 2);
						}
					}
				}
			}
			return steps;
		}

		private static void AddDelay(List<MacroStep> steps, double ms)
		{
			if (!(ms < 1.0) && steps.Count != 0)
			{
				MacroStep d = steps[steps.Count - 1];
				if (d != null && d.Type == "delay")
				{
					d.Ms += ms;
					return;
				}
				steps.Add(new MacroStep
				{
					Type = "delay",
					Ms = ms
				});
			}
		}

		private static string KeyName(int vk)
		{
			return HotkeyService.TokenOf(vk) ?? $"#{vk}";
		}
	}

	private const string Col = "macros";

	private readonly object _gate = new object();

	private Job? _job;

	private Recorder? _rec;

	private string? _lastStop;

	private long _lastPublish;

	private readonly Dictionary<int, string> _procNames = new Dictionary<int, string>();

	private TaskCompletionSource<ClickPoint?>? _pick;

	public object State()
	{
		Job j = _job;
		Recorder r = _rec;
		return new
		{
			running = j?.Kind,
			macroId = j?.MacroId,
			name = j?.Name,
			count = ((j == null) ? 0 : Interlocked.Read(in j.Count)),
			round = (j?.Round ?? 0),
			startedAt = j?.StartedAt,
			paused = ((j != null) ? j.Paused : null),
			recording = (r != null),
			recorded = (r?.Count ?? 0),
			lastStop = _lastStop,
			hookActive = (hotkeys.Active || !OperatingSystem.IsWindows())
		};
	}

	private void Publish(bool force = true)
	{
		long now = Environment.TickCount64;
		if (force || now - Interlocked.Read(in _lastPublish) >= 200)
		{
			Interlocked.Exchange(ref _lastPublish, now);
			hub.Publish("clicker.state", State());
		}
	}

	public ClickerConfig Config()
	{
		JsonNode? jsonNode = settings.At("clicker.config");
		return ((jsonNode != null) ? jsonNode.Deserialize<ClickerConfig>(Json.Options) : null) ?? new ClickerConfig();
	}

	public object Overview()
	{
		return new
		{
			config = Config(),
			hotkeys = settings.At("clicker.hotkeys"),
			lastMacro = settings.Str("clicker.lastMacro"),
			state = State()
		};
	}

	public ClickerConfig SaveConfig(ClickerConfig c)
	{
		settings.Patch(new JsonObject { ["clicker"] = new JsonObject { ["config"] = JsonSerializer.SerializeToNode(c, Json.Options) } });
		return c;
	}

	private void Run(Job job, Action<Job> body)
	{
		Job old;
		lock (_gate)
		{
			old = _job;
			_job = job;
		}
		if (old != null)
		{
			Finish(old, null);
		}
		job.Thread = new Thread(() =>
		{
			InputSim.DpiAware();
			if (OperatingSystem.IsWindows())
			{
				InputSim.timeBeginPeriod(1u);
			}
			string text = null;
			try
			{
				body(job);
			}
			catch (OperationCanceledException)
			{
			}
			catch (Exception ex2)
			{
				text = "Ошибка: " + ex2.Message;
				Log.Error("Автокликер (" + job.Name + ")", ex2);
			}
			finally
			{
				if (OperatingSystem.IsWindows())
				{
					InputSim.timeEndPeriod(1u);
				}
			}
			if (!job.Cts.IsCancellationRequested || text != null)
			{
				lock (_gate)
				{
					if (_job == job)
					{
						_job = null;
					}
				}
				_lastStop = text ?? job.Paused ?? "Готово";
				job.Paused = null;
				Publish();
			}
		})
		{
			IsBackground = true,
			Name = "clicker",
			Priority = ThreadPriority.AboveNormal
		};
		job.Thread.Start();
		Publish();
	}

	private void Finish(Job job, string? reason)
	{
		job.Cts.Cancel();
		if (job.Thread != null && job.Thread != Thread.CurrentThread)
		{
			job.Thread.Join(1500);
		}
		lock (_gate)
		{
			if (_job == job)
			{
				_job = null;
			}
		}
		if (reason != null)
		{
			_lastStop = reason;
		}
	}

	public object StopAll(string reason = "Остановлено")
	{
		Job j = _job;
		if (j != null)
		{
			Finish(j, reason);
		}
		if (_rec != null)
		{
			StopRecording(dropLastClick: false);
		}
		Publish();
		return State();
	}

	public object StartClicker(ClickerConfig? c = null)
	{
		if (c == null)
		{
			c = Config();
		}
		string position = c.Position;
		bool flag = ((position == "fixed" || position == "points") ? true : false);
		if (flag && c.Points.Count == 0)
		{
			throw new ApiException("Добавьте хотя бы одну точку для клика");
		}
		if (c.Position == "area" && (c.AreaFrom == null || c.AreaTo == null))
		{
			throw new ApiException("Задайте оба угла области");
		}
		int[] keys = ((c.Button == "key") ? InputSim.ParseCombo(c.Key) : null);
		if (_rec != null)
		{
			StopRecording(dropLastClick: false);
		}
		Run(new Job
		{
			Kind = "clicker",
			Name = "Автокликер"
		}, (Job j) =>
		{
			RunClicker(c, keys, j);
		});
		return State();
	}

	public object ToggleClicker()
	{
		if (!(_job?.Kind == "clicker"))
		{
			return StartClicker();
		}
		return StopAll();
	}

	public object PlayMacro(string id)
	{
		Macro m = store.GetAs<Macro>("macros", id) ?? throw new ApiException("Макрос не найден", 404);
		if (m.Steps.Count == 0)
		{
			throw new ApiException("В макросе нет шагов");
		}
		foreach (MacroStep s in m.Steps.Where((MacroStep macroStep) =>
		{
			switch (macroStep.Type)
			{
			case "key":
			case "keyDown":
			case "keyUp":
				return true;
			default:
				return false;
			}
		}))
		{
			InputSim.ParseCombo(s.Key ?? "");
		}
		if (_rec != null)
		{
			StopRecording(dropLastClick: false);
		}
		settings.Patch(new JsonObject { ["clicker"] = new JsonObject { ["lastMacro"] = id } });
		Run(new Job
		{
			Kind = "macro",
			MacroId = id,
			Name = m.Name
		}, (Job j) =>
		{
			RunMacro(m, j);
		});
		return State();
	}

	public object ToggleMacro(string id)
	{
		Job j = _job;
		if (j == null || !(j.Kind == "macro") || !(j.MacroId == id))
		{
			return PlayMacro(id);
		}
		return StopAll();
	}

	private static double Jit(double range)
	{
		if (!(range <= 0.0))
		{
			return (Random.Shared.NextDouble() * 2.0 - 1.0) * range;
		}
		return 0.0;
	}

	private static long Ticks(double ms)
	{
		return (long)(ms * (double)Stopwatch.Frequency / 1000.0);
	}

	private void RunClicker(ClickerConfig c, int[]? keys, Job j)
	{
		CancellationToken ct = j.Cts.Token;
		if (c.Activation != "hold")
		{
			InputSim.WaitModifiersUp(ct);
		}
		if (c.StartDelaySec > 0.0)
		{
			j.Paused = $"Старт через {c.StartDelaySec:0.#} с";
			Publish();
			if (!Wait(Stopwatch.GetTimestamp() + Ticks(c.StartDelaySec * 1000.0), j, c.FailSafe))
			{
				return;
			}
			j.Paused = null;
		}
		string position = c.Position;
		List<ClickPoint> list;
		if (position == "fixed")
		{
			list = c.Points.Take(1).ToList();
		}
		else
		{
			list = ((!(position == "points")) ? new List<ClickPoint>() : c.Points);
		}
		List<ClickPoint> points = list;
		long deadline = ((c.Repeat == "time") ? (Stopwatch.GetTimestamp() + Ticks(c.DurationSec * 1000.0)) : long.MaxValue);
		int pi = 0;
		bool holding = false;
		long next = Stopwatch.GetTimestamp();
		try
		{
			while (!ct.IsCancellationRequested)
			{
				if (c.FailSafe && InputSim.InFailSafeCorner())
				{
					j.Paused = "Курсор в углу экрана — защитная остановка";
					break;
				}
				if (!TargetActive(c.TargetProcess))
				{
					if (holding)
					{
						Press(down: false);
						holding = false;
					}
					if (j.Paused == null)
					{
						j.Paused = "Ждёт окно " + c.TargetProcess;
						Publish();
					}
					ct.WaitHandle.WaitOne(150);
					next = Stopwatch.GetTimestamp();
					continue;
				}
				if (j.Paused != null)
				{
					j.Paused = null;
					Publish();
				}
				if (c.ClickType == "hold")
				{
					if (!holding)
					{
						(int, int)? tuple = NextPos(c, points, ref pi);
						if (tuple.HasValue)
						{
							(int, int) p = tuple.GetValueOrDefault();
							InputSim.MoveTo(p.Item1, p.Item2);
						}
						Press(down: true);
						holding = true;
						Interlocked.Increment(ref j.Count);
						Publish();
					}
					if (Stopwatch.GetTimestamp() >= deadline)
					{
						j.Paused = "Время вышло";
						break;
					}
					ct.WaitHandle.WaitOne(30);
					continue;
				}
				(int, int)? pos = NextPos(c, points, ref pi);
				(int, int)? back = ((pos.HasValue && c.ReturnCursor) ? new (int, int)?(InputSim.Cursor()) : (((int, int)?)null));
				if (pos.HasValue)
				{
					(int, int) to = pos.GetValueOrDefault();
					InputSim.MoveTo(to.Item1, to.Item2);
				}
				string clickType = c.ClickType;
				int num = ((clickType == "double") ? 2 : ((!(clickType == "triple")) ? 1 : 3));
				int times = num;
				for (int i = 0; i < times; i++)
				{
					if (ct.IsCancellationRequested)
					{
						break;
					}
					Press(down: true);
					double hold = Math.Max(0.0, c.HoldMs + Jit(c.HoldJitterMs));
					if (hold > 0.0)
					{
						Wait(Stopwatch.GetTimestamp() + Ticks(hold), j, failSafe: false);
					}
					Press(down: false);
					if (i < times - 1)
					{
						Wait(Stopwatch.GetTimestamp() + Ticks(25.0), j, failSafe: false);
					}
				}
				if (back.HasValue)
				{
					(int, int) b = back.GetValueOrDefault();
					InputSim.MoveTo(b.Item1, b.Item2);
				}
				long n = Interlocked.Increment(ref j.Count);
				Publish(force: false);
				if (c.Repeat == "count" && n >= c.Count)
				{
					j.Paused = $"Выполнено кликов: {n}";
					break;
				}
				if (Stopwatch.GetTimestamp() >= deadline)
				{
					j.Paused = "Время вышло";
					break;
				}
				double interval = Math.Max(1.0, c.IntervalMs + Jit(c.JitterMs));
				next += Ticks(interval);
				long now = Stopwatch.GetTimestamp();
				if (next < now - Ticks(Math.Max(50.0, interval)))
				{
					next = now;
				}
				if (Wait(next, j, c.FailSafe))
				{
					continue;
				}
				break;
			}
		}
		finally
		{
			if (holding)
			{
				Press(down: false);
			}
		}
		void Press(bool down)
		{
			if (keys == null)
			{
				InputSim.MouseButton(c.Button, down);
			}
			else
			{
				if (!down)
				{
					foreach (int k in keys.Reverse())
					{
						InputSim.Key(k, down: false);
					}
					return;
				}
				int[] array = keys;
				foreach (int k2 in array)
				{
					InputSim.Key(k2, down: true);
				}
			}
		}
	}

	private static (int X, int Y)? NextPos(ClickerConfig c, List<ClickPoint> points, ref int pi)
	{
		(int, int) p;
		switch (c.Position)
		{
		case "fixed":
		case "points":
			if (points.Count > 0)
			{
				ClickPoint pt = points[pi++ % points.Count];
				p = (pt.X, pt.Y);
				break;
			}
			goto default;
		case "area":
			if (c.AreaFrom != null && c.AreaTo != null)
			{
				int x1 = Math.Min(c.AreaFrom.X, c.AreaTo.X);
				int x2 = Math.Max(c.AreaFrom.X, c.AreaTo.X);
				int y1 = Math.Min(c.AreaFrom.Y, c.AreaTo.Y);
				int y2 = Math.Max(c.AreaFrom.Y, c.AreaTo.Y);
				p = (Random.Shared.Next(x1, x2 + 1), Random.Shared.Next(y1, y2 + 1));
				break;
			}
			goto default;
		default:
			return null;
		}
		if (c.PositionJitter > 0)
		{
			p = (p.Item1 + Random.Shared.Next(-c.PositionJitter, c.PositionJitter + 1), p.Item2 + Random.Shared.Next(-c.PositionJitter, c.PositionJitter + 1));
		}
		return p;
	}

	private bool Wait(long until, Job j, bool failSafe)
	{
		CancellationToken ct = j.Cts.Token;
		while (true)
		{
			if (ct.IsCancellationRequested)
			{
				return false;
			}
			double left = (double)(until - Stopwatch.GetTimestamp()) * 1000.0 / (double)Stopwatch.Frequency;
			if (left <= 0.0)
			{
				return true;
			}
			if (left > 25.0)
			{
				ct.WaitHandle.WaitOne((int)Math.Min(left - 15.0, 50.0));
				if (failSafe && InputSim.InFailSafeCorner())
				{
					break;
				}
			}
			else if (left > 2.0)
			{
				Thread.Sleep(1);
			}
			else
			{
				Thread.SpinWait(40);
			}
		}
		j.Paused = "Курсор в углу экрана — защитная остановка";
		return false;
	}

	private bool TargetActive(string? target)
	{
		if (string.IsNullOrWhiteSpace(target))
		{
			return true;
		}
		int pid = InputSim.ForegroundPid();
		if (pid == 0)
		{
			return false;
		}
		if (!_procNames.TryGetValue(pid, out string name))
		{
			try
			{
				using Process p = Process.GetProcessById(pid);
				name = p.ProcessName;
			}
			catch
			{
				name = "";
			}
			if (_procNames.Count > 200)
			{
				_procNames.Clear();
			}
			_procNames[pid] = name;
		}
		string want = target.Trim();
		if (want.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
		{
			string text = want;
			want = text.Substring(0, text.Length - 4);
		}
		return string.Equals(name, want, StringComparison.OrdinalIgnoreCase);
	}

	private void RunMacro(Macro m, Job j)
	{
		CancellationToken ct = j.Cts.Token;
		InputSim.WaitModifiersUp(ct);
		double speed = Math.Clamp(m.Speed, 0.05, 50.0);
		HashSet<int> held = new HashSet<int>();
		HashSet<string> heldButtons = new HashSet<string>();
		int ox = 0;
		int oy = 0;
		if (m.Relative)
		{
			MacroStep first = m.Steps.FirstOrDefault((MacroStep macroStep) => macroStep.X.HasValue && macroStep.Y.HasValue);
			if (first != null)
			{
				(int, int) cur = InputSim.Cursor();
				int num = cur.Item1 - first.X.Value;
				int num2 = cur.Item2 - first.Y.Value;
				oy = num2;
				ox = num;
			}
		}
		try
		{
			for (int round = 1; m.Repeat <= 0 || round <= m.Repeat; round++)
			{
				j.Round = round;
				foreach (MacroStep s in m.Steps)
				{
					if (ct.IsCancellationRequested)
					{
						return;
					}
					if (InputSim.InFailSafeCorner())
					{
						j.Paused = "Курсор в углу экрана — защитная остановка";
						return;
					}
					double num5;
					double ms;
					switch (s.Type)
					{
					case "delay":
					{
						double? msMax = s.MsMax;
						if (msMax.HasValue)
						{
							double max = msMax.GetValueOrDefault();
							if (max > s.Ms)
							{
								num5 = s.Ms + Random.Shared.NextDouble() * (max - s.Ms);
								goto IL_0328;
							}
						}
						num5 = s.Ms;
						goto IL_0328;
					}
					case "move":
						MoveIf(s);
						break;
					case "click":
					{
						MoveIf(s);
						for (int i = 0; i < Math.Clamp(s.Count, 1, 3); i++)
						{
							if (i > 0 && !Pause(25.0))
							{
								return;
							}
							InputSim.MouseButton(s.Button ?? "left", down: true);
							heldButtons.Add(s.Button ?? "left");
							Pause(Math.Max(s.Ms, 1.0) / speed);
							InputSim.MouseButton(s.Button ?? "left", down: false);
							heldButtons.Remove(s.Button ?? "left");
						}
						break;
					}
					case "down":
					case "up":
						MoveIf(s);
						InputSim.MouseButton(s.Button ?? "left", s.Type == "down");
						if (s.Type == "down")
						{
							heldButtons.Add(s.Button ?? "left");
						}
						else
						{
							heldButtons.Remove(s.Button ?? "left");
						}
						break;
					case "wheel":
						MoveIf(s);
						InputSim.Wheel(s.Delta, s.Horizontal);
						break;
					case "key":
					{
						int[] keys = InputSim.ParseCombo(s.Key ?? "");
						int[] array = keys;
						foreach (int k in array)
						{
							InputSim.Key(k, down: true);
							held.Add(k);
						}
						Pause(Math.Max(s.Ms, 1.0) / speed);
						foreach (int k2 in keys.Reverse())
						{
							InputSim.Key(k2, down: false);
							held.Remove(k2);
						}
						break;
					}
					case "keyDown":
					{
						int[] array2 = InputSim.ParseCombo(s.Key ?? "");
						foreach (int k4 in array2)
						{
							InputSim.Key(k4, down: true);
							held.Add(k4);
						}
						break;
					}
					case "keyUp":
						foreach (int k3 in InputSim.ParseCombo(s.Key ?? "").Reverse())
						{
							InputSim.Key(k3, down: false);
							held.Remove(k3);
						}
						break;
					case "text":
						{
							string text = s.Text ?? "";
							foreach (char ch in text)
							{
								if (ct.IsCancellationRequested)
								{
									return;
								}
								InputSim.Char(ch);
								if (!Pause((s.Ms > 0.0) ? Scaled(s.Ms) : 0.0))
								{
									return;
								}
							}
							break;
						}
						IL_0328:
						ms = num5;
						if (!Pause(Scaled(ms)))
						{
							return;
						}
						break;
					}
					Interlocked.Increment(ref j.Count);
					Publish(force: false);
				}
				if ((m.Repeat <= 0 || round < m.Repeat) && !Pause(Scaled(m.RepeatDelayMs)))
				{
					return;
				}
			}
			j.Paused = ((m.Repeat == 1) ? "Макрос выполнен" : $"Макрос выполнен, повторов: {m.Repeat}");
		}
		finally
		{
			foreach (int k5 in held)
			{
				InputSim.Key(k5, down: false);
			}
			foreach (string b in heldButtons)
			{
				InputSim.MouseButton(b, down: false);
			}
		}
		void MoveIf(MacroStep macroStep)
		{
			if (macroStep.X.HasValue && macroStep.Y.HasValue)
			{
				InputSim.MoveTo(macroStep.X.Value + ox, macroStep.Y.Value + oy);
			}
		}
		bool Pause(double num7)
		{
			if (!(num7 <= 0.0))
			{
				return Wait(Stopwatch.GetTimestamp() + Ticks(num7), j, failSafe: true);
			}
			return true;
		}
		double Scaled(double num7)
		{
			return Math.Max(0.0, num7 / speed + Jit(m.RandomMs));
		}
	}

	public List<JsonObject> Macros()
	{
		return (from m in store.List("macros")
			orderby m.Str("name")
			select m).ToList();
	}

	public Macro SaveMacro(string id, Macro m)
	{
		m.Id = id;
		if (string.IsNullOrWhiteSpace(m.Name))
		{
			m.Name = "Макрос";
		}
		store.PutAs("macros", id, m);
		return m;
	}

	public bool DeleteMacro(string id)
	{
		Job j = _job;
		if (j != null && j.Kind == "macro" && j.MacroId == id)
		{
			Finish(j, "Макрос удалён");
		}
		return store.Delete("macros", id);
	}

	public object StartRecording(RecordOptions? o)
	{
		Job j = _job;
		if (j != null)
		{
			Finish(j, "Началась запись макроса");
		}
		lock (_gate)
		{
			if (_rec != null)
			{
				return State();
			}
			_rec = new Recorder(o ?? new RecordOptions(), () =>
			{
				Publish(force: false);
			});
		}
		Publish();
		return State();
	}

	public JsonObject? StopRecording(bool dropLastClick)
	{
		Recorder r;
		lock (_gate)
		{
			r = _rec;
			_rec = null;
		}
		if (r == null)
		{
			return null;
		}
		List<MacroStep> steps = r.Finish(dropLastClick);
		Publish();
		if (steps.Count == 0)
		{
			_lastStop = "Запись пустая — ничего не сохранено";
			Publish();
			return null;
		}
		Macro m = new Macro
		{
			Name = $"Запись {DateTime.Now:dd.MM HH:mm:ss}",
			Steps = steps
		};
		store.PutAs("macros", m.Id, m);
		settings.Patch(new JsonObject { ["clicker"] = new JsonObject { ["lastMacro"] = m.Id } });
		_lastStop = $"Записано шагов: {steps.Count}";
		hub.Publish("clicker.recorded", new
		{
			id = m.Id,
			name = m.Name,
			steps = steps.Count
		});
		hub.Notify("Макрос записан", $"{m.Name}: шагов {steps.Count}", "clicker", "success");
		Publish();
		return store.Get("macros", m.Id);
	}

	public async Task<ClickPoint?> PickPoint(CancellationToken ct)
	{
		_pick?.TrySetResult(null);
		TaskCompletionSource<ClickPoint?> tcs = new TaskCompletionSource<ClickPoint>(TaskCreationOptions.RunContinuationsAsynchronously);
		_pick = tcs;
		bool swallowUp = false;
		using (new InputHooks((int msg, int x, int y, uint _, bool injected) =>
		{
			if (injected)
			{
				return false;
			}
			if (msg == 513 && !tcs.Task.IsCompleted)
			{
				swallowUp = true;
				tcs.TrySetResult(new ClickPoint
				{
					X = x,
					Y = y
				});
				return true;
			}
			if ((msg == 514) & swallowUp)
			{
				swallowUp = false;
				return true;
			}
			if (msg == 516 && !tcs.Task.IsCompleted)
			{
				tcs.TrySetResult(null);
				return true;
			}
			return false;
		}, (int vk, bool down, bool injected) =>
		{
			if (injected || vk != 27 || !down)
			{
				return false;
			}
			tcs.TrySetResult(null);
			return true;
		}))
		{
			hub.Publish("clicker.picking", new
			{
				on = true
			});
			try
			{
				using (ct.Register(() =>
				{
					tcs.TrySetResult(null);
				}))
				{
					ClickPoint res = ((await Task.WhenAny(tcs.Task, Task.Delay(30000, CancellationToken.None)) == tcs.Task) ? tcs.Task.Result : null);
					for (int i = 0; (i < 40) & swallowUp; i++)
					{
						await Task.Delay(25, CancellationToken.None);
					}
					return res;
				}
			}
			finally
			{
				hub.Publish("clicker.picking", new
				{
					on = false
				});
				if (_pick == tcs)
				{
					_pick = null;
				}
			}
		}
	}

	private void SyncHotkeys()
	{
		List<KeyValuePair<string, string>> list = new List<KeyValuePair<string, string>>();
		if (settings.At("clicker.hotkeys") is JsonObject hk)
		{
			foreach (var (k, v) in hk)
			{
				if (v is JsonValue jv && jv.TryGetValue<string>(out string text2) && !string.IsNullOrWhiteSpace(text2))
				{
					list.Add(new KeyValuePair<string, string>("clicker." + k, text2));
				}
			}
		}
		foreach (JsonObject m in store.List("macros"))
		{
			string text3 = m.Str("hotkey");
			if (text3 != null && text3.Length > 0)
			{
				string id = m.Str("id");
				if (id != null)
				{
					list.Add(new KeyValuePair<string, string>("macro:" + id, text3));
				}
			}
		}
		hotkeys.SetExtra("clicker", list);
	}

	private void OnHotkey(string id, bool down)
	{
		try
		{
			if (id == "clicker.toggle")
			{
				if (Config().Activation == "hold")
				{
					if (down)
					{
						if (_job?.Kind != "clicker")
						{
							StartClicker();
						}
					}
					else if (_job?.Kind == "clicker")
					{
						StopAll();
					}
				}
				else if (down)
				{
					ToggleClicker();
				}
			}
			else
			{
				if (!down)
				{
					return;
				}
				switch (id)
				{
				case "clicker.stop":
					StopAll();
					break;
				case "clicker.record":
				{
					if (_rec != null)
					{
						StopRecording(dropLastClick: false);
						break;
					}
					JsonNode? jsonNode = settings.At("clicker.record");
					StartRecording((jsonNode != null) ? jsonNode.Deserialize<RecordOptions>(Json.Options) : null);
					break;
				}
				case "clicker.play":
					if (_job?.Kind == "macro")
					{
						StopAll();
					}
					else if (_rec == null)
					{
						string last = settings.Str("clicker.lastMacro");
						JsonObject target = ((last != "") ? store.Get("macros", last) : null) ?? (from m in store.List("macros")
							orderby m.Long("updatedAt") descending
							select m).FirstOrDefault();
						string tid = ((target != null) ? target.Str("id") : null);
						if (tid != null)
						{
							PlayMacro(tid);
						}
						else
						{
							hub.Notify("Макросы", "Ещё нет ни одного макроса — запишите его.", "clicker", "warning");
						}
					}
					break;
				default:
					if (id.StartsWith("macro:") && _rec == null)
					{
						ToggleMacro(id.Substring(6, id.Length - 6));
					}
					break;
				}
			}
		}
		catch (ApiException ex)
		{
			hub.Notify("Автокликер", ex.Message, "clicker", "warning");
		}
	}

	public Task StartAsync(CancellationToken ct)
	{
		SyncHotkeys();
		settings.Changed += (JsonObject _) =>
		{
			SyncHotkeys();
		};
		store.Changed += (string col, string _, JsonObject? _) =>
		{
			if (col == "macros")
			{
				SyncHotkeys();
			}
		};
		hotkeys.Triggered += OnHotkey;
		return Task.CompletedTask;
	}

	public Task StopAsync(CancellationToken ct)
	{
		Job j = _job;
		if (j != null)
		{
			Finish(j, null);
		}
		_rec?.Dispose();
		return Task.CompletedTask;
	}
}
