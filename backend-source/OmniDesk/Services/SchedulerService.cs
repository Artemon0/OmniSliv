using System;
using System.CodeDom.Compiler;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Text.RegularExpressions.Generated;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class SchedulerService(EventHub hub, DocStore store, ActionRunner runner) : BackgroundService
{
	private readonly object _lock = new object();

	private Dictionary<string, TimerItem> _timers = new Dictionary<string, TimerItem>();

	private Dictionary<string, AlarmItem> _alarms = new Dictionary<string, AlarmItem>();

	private Dictionary<string, StopwatchItem> _stopwatches = new Dictionary<string, StopwatchItem>();

	private DateTime _lastCalendarCheck = DateTime.Now;

	private static long Now => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

	protected override async Task ExecuteAsync(CancellationToken ct)
	{
		lock (_lock)
		{
			_timers = store.ListAs<TimerItem>("timers").ToDictionary((TimerItem t) => t.Id);
			_alarms = store.ListAs<AlarmItem>("alarms").ToDictionary((AlarmItem a) => a.Id);
			_stopwatches = store.ListAs<StopwatchItem>("stopwatches").ToDictionary((StopwatchItem s) => s.Id);
		}
		int tick = 0;
		while (!ct.IsCancellationRequested)
		{
			try
			{
				CheckTimers();
				CheckStopwatches();
				if (tick % 4 == 0)
				{
					CheckAlarms();
				}
				if (tick % 20 == 0)
				{
					CheckCalendar();
				}
			}
			catch (Exception ex)
			{
				Log.Error("Планировщик", ex);
			}
			tick++;
			await Task.Delay(250, ct);
		}
	}

	private void Fire(string source, List<ActionDef> actions, string fallbackBody)
	{
		List<ActionDef> list;
		if (actions.Count <= 0)
		{
			int num = 1;
			list = new List<ActionDef>(num);
			CollectionsMarshal.SetCount(list, num);
			Span<ActionDef> span = CollectionsMarshal.AsSpan(list);
			int index = 0;
			span[index] = new ActionDef("ring", fallbackBody);
		}
		else
		{
			list = actions;
		}
		List<ActionDef> list2 = list;
		runner.RunAll(list2, source);
	}

	private void CheckTimers()
	{
		long now = Now;
		List<TimerItem> due;
		lock (_lock)
		{
			due = _timers.Values.Where((TimerItem timerItem) => timerItem.State == "running" && timerItem.EndsAt <= now).ToList();
		}
		foreach (TimerItem t in due)
		{
			if (t.Repeat)
			{
				t.EndsAt = now + t.DurationMs;
			}
			else
			{
				t.State = "done";
				t.EndsAt = null;
				t.RemainingMs = 0L;
			}
			SaveTimer(t);
			Fire("⏰ " + t.Label, t.Actions, "Таймер «" + t.Label + "» завершён");
			hub.Publish("timer.done", t);
		}
	}

	public List<TimerItem> Timers()
	{
		lock (_lock)
		{
			return (from t in _timers.Values
				orderby t.State == "done", t.EndsAt ?? long.MaxValue
				select t).ToList();
		}
	}

	private void SaveTimer(TimerItem t)
	{
		lock (_lock)
		{
			_timers[t.Id] = t;
		}
		store.PutAs("timers", t.Id, t);
		hub.Publish("timers.changed", Timers());
	}

	public TimerItem UpsertTimer(TimerItem t)
	{
		if (t.DurationMs <= 0)
		{
			throw new ApiException("Длительность таймера должна быть больше нуля");
		}
		lock (_lock)
		{
			if (_timers.TryGetValue(t.Id, out TimerItem old) && old.State == "running" && old.DurationMs == t.DurationMs)
			{
				t.State = old.State;
				t.EndsAt = old.EndsAt;
			}
		}
		if (t.State == "idle")
		{
			t.RemainingMs = t.DurationMs;
		}
		SaveTimer(t);
		return t;
	}

	public TimerItem TimerCommand(string id, string cmd)
	{
		TimerItem t;
		lock (_lock)
		{
			t = _timers.GetValueOrDefault(id) ?? throw new ApiException("Таймер не найден", 404);
		}
		long now = Now;
		switch (cmd)
		{
		case "start":
		{
			long remaining = ((t.State == "paused") ? t.RemainingMs : t.DurationMs);
			if (remaining <= 0)
			{
				remaining = t.DurationMs;
			}
			t.EndsAt = now + remaining;
			t.State = "running";
			break;
		}
		case "pause":
			if (t.State == "running" && t.EndsAt.HasValue)
			{
				t.RemainingMs = Math.Max(0L, t.EndsAt.Value - now);
				t.EndsAt = null;
				t.State = "paused";
			}
			break;
		case "reset":
			t.State = "idle";
			t.EndsAt = null;
			t.RemainingMs = t.DurationMs;
			break;
		case "add1m":
			if (t.State == "running" && t.EndsAt.HasValue)
			{
				t.EndsAt += 60000L;
			}
			else
			{
				t.RemainingMs += 60000L;
			}
			break;
		default:
			throw new ApiException("Неизвестная команда");
		}
		SaveTimer(t);
		return t;
	}

	public void DeleteTimer(string id)
	{
		lock (_lock)
		{
			_timers.Remove(id);
		}
		store.Delete("timers", id);
		hub.Publish("timers.changed", Timers());
	}

	[GeneratedCode("System.Text.RegularExpressions.Generator", "10.0.13.11305")]
	private static Regex DurationPartRx()
	{
		return _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__DurationPartRx_1.Instance;
	}

	public static long ParseDuration(string spec)
	{
		spec = spec.Trim();
		if (Regex.IsMatch(spec, "^\\d+:\\d{1,2}(:\\d{1,2})?$"))
		{
			long[] parts = spec.Split(':').Select(long.Parse).ToArray();
			if (parts.Length != 2)
			{
				return ((parts[0] * 60 + parts[1]) * 60 + parts[2]) * 1000;
			}
			return (parts[0] * 60 + parts[1]) * 1000;
		}
		double total = 0.0;
		bool any = false;
		IEnumerator enumerator = DurationPartRx().Matches(spec).GetEnumerator();
		try
		{
			double num;
			double num2;
			for (; enumerator.MoveNext(); total = num + num2)
			{
				Match m = (Match)enumerator.Current;
				any = true;
				double n = double.Parse(m.Groups[1].Value.Replace(',', '.'), CultureInfo.InvariantCulture);
				string u = m.Groups[2].Value.ToLowerInvariant();
				num = total;
				if (u != null)
				{
					int length = u.Length;
					if (length != 1)
					{
						if (length == 3)
						{
							char c = u[0];
							if (c != 's')
							{
								if (c != 'с')
								{
									if (c == 'ч' && u == "час")
									{
										goto IL_018f;
									}
								}
								else if (u == "сек")
								{
									goto IL_019f;
								}
							}
							else if (u == "sec")
							{
								goto IL_019f;
							}
						}
					}
					else
					{
						char c = u[0];
						if ((uint)c <= 115u)
						{
							if (c == 'h')
							{
								goto IL_018f;
							}
							if (c == 's')
							{
								goto IL_019f;
							}
						}
						else
						{
							if (c == 'с')
							{
								goto IL_019f;
							}
							if (c == 'ч')
							{
								goto IL_018f;
							}
						}
					}
				}
				num2 = n * 60.0;
				continue;
				IL_018f:
				num2 = n * 3600.0;
				continue;
				IL_019f:
				num2 = n;
			}
		}
		finally
		{
			IDisposable disposable = enumerator as IDisposable;
			if (disposable != null)
			{
				disposable.Dispose();
			}
		}
		if (!any || total <= 0.0)
		{
			throw new ApiException("Не удалось разобрать длительность. Примеры: 10m, 1h30m, 25:00");
		}
		return (long)(total * 1000.0);
	}

	public TimerItem QuickTimer(string spec, string? label)
	{
		long ms = ParseDuration(spec);
		TimerItem t = new TimerItem
		{
			Label = (string.IsNullOrWhiteSpace(label) ? ("Таймер " + spec) : label),
			DurationMs = ms,
			RemainingMs = ms,
			State = "running",
			EndsAt = Now + ms
		};
		SaveTimer(t);
		hub.Notify("Таймер запущен", t.Label + " — " + FormatMs(ms), "clock");
		return t;
	}

	public static string FormatMs(long ms)
	{
		TimeSpan ts = TimeSpan.FromMilliseconds(ms);
		if (ts.TotalHours >= 1.0)
		{
			return $"{(int)ts.TotalHours}:{ts.Minutes:00}:{ts.Seconds:00}";
		}
		return $"{ts.Minutes:00}:{ts.Seconds:00}";
	}

	private void CheckAlarms()
	{
		DateTime now = DateTime.Now;
		string stamp = now.ToString("yyyy-MM-dd HH:mm");
		string hm = now.ToString("HH:mm");
		List<AlarmItem> due;
		lock (_lock)
		{
			due = _alarms.Values.Where((AlarmItem alarmItem) => alarmItem.Enabled && alarmItem.Time == hm && alarmItem.LastFired != stamp && (alarmItem.Days.Count == 0 || alarmItem.Days.Contains((int)now.DayOfWeek))).ToList();
		}
		foreach (AlarmItem a in due)
		{
			a.LastFired = stamp;
			if (a.Days.Count == 0)
			{
				a.Enabled = false;
			}
			SaveAlarm(a);
			Fire("⏰ " + a.Label, a.Actions, "Будильник " + a.Time);
		}
	}

	public List<AlarmItem> Alarms()
	{
		lock (_lock)
		{
			return _alarms.Values.OrderBy((AlarmItem a) => a.Time).ToList();
		}
	}

	private void SaveAlarm(AlarmItem a)
	{
		lock (_lock)
		{
			_alarms[a.Id] = a;
		}
		store.PutAs("alarms", a.Id, a);
		hub.Publish("alarms.changed", Alarms());
	}

	public AlarmItem UpsertAlarm(AlarmItem a)
	{
		if (!Regex.IsMatch(a.Time, "^\\d{2}:\\d{2}$"))
		{
			throw new ApiException("Время в формате ЧЧ:ММ");
		}
		SaveAlarm(a);
		return a;
	}

	public void DeleteAlarm(string id)
	{
		lock (_lock)
		{
			_alarms.Remove(id);
		}
		store.Delete("alarms", id);
		hub.Publish("alarms.changed", Alarms());
	}

	private void CheckStopwatches()
	{
		long now = Now;
		List<(StopwatchItem, StopwatchTrigger)> due = new List<(StopwatchItem, StopwatchTrigger)>();
		lock (_lock)
		{
			foreach (StopwatchItem sw in _stopwatches.Values.Where((StopwatchItem s) => s.Running))
			{
				foreach (StopwatchTrigger tr in sw.Triggers.Where((StopwatchTrigger t) => !t.Fired && sw.Elapsed(now) >= t.AtMs))
				{
					due.Add((sw, tr));
				}
			}
		}
		foreach (var item in due)
		{
			StopwatchItem sw2 = item.Item1;
			StopwatchTrigger tr2 = item.Item2;
			tr2.Fired = true;
			SaveStopwatch(sw2);
			Fire("⏱ " + sw2.Label, tr2.Actions, "Секундомер достиг " + FormatMs(tr2.AtMs));
		}
	}

	public List<StopwatchItem> Stopwatches()
	{
		lock (_lock)
		{
			return _stopwatches.Values.ToList();
		}
	}

	private void SaveStopwatch(StopwatchItem s)
	{
		lock (_lock)
		{
			_stopwatches[s.Id] = s;
		}
		store.PutAs("stopwatches", s.Id, s);
		hub.Publish("stopwatches.changed", new
		{
			now = Now,
			items = Stopwatches()
		});
	}

	public StopwatchItem UpsertStopwatch(StopwatchItem s)
	{
		lock (_lock)
		{
			if (_stopwatches.TryGetValue(s.Id, out StopwatchItem old))
			{
				s.StartedAt = old.StartedAt;
				s.AccumulatedMs = old.AccumulatedMs;
				s.Running = old.Running;
				s.Laps = old.Laps;
			}
		}
		SaveStopwatch(s);
		return s;
	}

	public StopwatchItem StopwatchCommand(string id, string cmd)
	{
		StopwatchItem s;
		lock (_lock)
		{
			s = _stopwatches.GetValueOrDefault(id) ?? throw new ApiException("Секундомер не найден", 404);
		}
		long now = Now;
		switch (cmd)
		{
		case "start":
			if (!s.Running)
			{
				s.StartedAt = now;
				s.Running = true;
			}
			break;
		case "stop":
			if (s.Running)
			{
				s.AccumulatedMs = s.Elapsed(now);
				s.Running = false;
				s.StartedAt = null;
			}
			break;
		case "lap":
			s.Laps.Add(s.Elapsed(now));
			break;
		case "reset":
			s.Running = false;
			s.StartedAt = null;
			s.AccumulatedMs = 0L;
			s.Laps.Clear();
			foreach (StopwatchTrigger t in s.Triggers)
			{
				t.Fired = false;
			}
			break;
		default:
			throw new ApiException("Неизвестная команда");
		}
		SaveStopwatch(s);
		return s;
	}

	public void DeleteStopwatch(string id)
	{
		lock (_lock)
		{
			_stopwatches.Remove(id);
		}
		store.Delete("stopwatches", id);
		hub.Publish("stopwatches.changed", new
		{
			now = Now,
			items = Stopwatches()
		});
	}

	private void CheckCalendar()
	{
		DateTime now = DateTime.Now;
		DateTime from = _lastCalendarCheck;
		_lastCalendarCheck = now;
		foreach (JsonObject ev in store.List("events"))
		{
			if (!DateTime.TryParse(ev.Str("start"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var start))
			{
				continue;
			}
			JsonArray obj = ev["reminders"] as JsonArray;
			List<int> reminders = ((obj != null) ? (from r in obj
				select (!(r is JsonValue jsonValue) || !jsonValue.TryGetValue<double>(out var value)) ? (-1) : ((int)value) into x
				where x >= 0
				select x).ToList() : null) ?? new List<int>();
			if (reminders.Count == 0)
			{
				continue;
			}
			string repeat = ev.Str("repeat") ?? "none";
			if (ev.Bool("allDay"))
			{
				start = start.Date.AddHours(9.0);
			}
			foreach (DateTime occ in Occurrences(start, repeat, now.AddDays(-1.0), now.AddDays(8.0)))
			{
				foreach (int m in reminders)
				{
					DateTime fireAt = occ.AddMinutes(-m);
					if (fireAt > from && fireAt <= now)
					{
						string title = ev.Str("title") ?? "Событие";
						string when;
						if (m != 0)
						{
							if (m < 60)
							{
								when = $"через {m} мин";
							}
							else
							{
								when = ((m < 1440) ? $"через {m / 60} ч" : $"через {m / 1440} дн");
							}
						}
						else
						{
							when = "начинается сейчас";
						}
						hub.Notify("\ud83d\udcc5 " + title, $"{when} — {occ:dd.MM HH:mm}", "calendar");
						JsonArray obj2 = ev["actions"] as JsonArray;
						List<ActionDef> actions = ((obj2 != null) ? obj2.Deserialize<List<ActionDef>>(Json.Options) : null);
						if (actions != null && actions.Count > 0 && m == reminders.Min())
						{
							runner.RunAll(actions, title);
						}
					}
				}
			}
		}
	}

	private static IEnumerable<DateTime> Occurrences(DateTime start, string repeat, DateTime from, DateTime to)
	{
		if (repeat == "none")
		{
			if (start >= from && start <= to)
			{
				yield return start;
			}
			yield break;
		}
		DateTime day = from.Date;
		while (day <= to.Date)
		{
			if (!(day < start.Date))
			{
				bool flag;
				switch (repeat)
				{
				case "daily":
					flag = true;
					break;
				case "weekdays":
				{
					DayOfWeek dayOfWeek = day.DayOfWeek;
					bool flag2 = ((dayOfWeek == DayOfWeek.Sunday || dayOfWeek == DayOfWeek.Saturday) ? true : false);
					flag = !flag2;
					break;
				}
				case "weekly":
					flag = day.DayOfWeek == start.DayOfWeek;
					break;
				case "monthly":
					flag = day.Day == start.Day;
					break;
				case "yearly":
					flag = day.Day == start.Day && day.Month == start.Month;
					break;
				default:
					flag = false;
					break;
				}
				if (flag)
				{
					yield return day + start.TimeOfDay;
				}
			}
			day = day.AddDays(1.0);
		}
	}
}
