using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class NotificationCenter(EventHub hub, SettingsService settings, AppPaths paths) : IHostedService
{
	public sealed record Entry(string Id, long At, string Title, string Body, string? Module, string Kind, bool Shown);

	private readonly object _gate = new object();

	private List<Entry> _log = new List<Entry>();

	private long _savedAt;

	private string File => Path.Combine(paths.Data, "notifications.json");

	public Task StartAsync(CancellationToken ct)
	{
		try
		{
			if (System.IO.File.Exists(File))
			{
				_log = JsonSerializer.Deserialize<List<Entry>>(System.IO.File.ReadAllText(File), Json.Options) ?? new List<Entry>();
			}
		}
		catch
		{
			_log = new List<Entry>();
		}
		hub.NotifyFilter = Allow;
		hub.Notified += (string title, string body, string? module, string kind, bool shown) =>
		{
			Entry entry = new Entry(Guid.NewGuid().ToString("N").Substring(0, 12), DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), Clip(title, 200), Clip(body, 600), module, kind, shown);
			lock (_gate)
			{
				_log.Add(entry);
				long cutoff = entry.At - (long)KeepDays() * 86400000L;
				_log.RemoveAll((Entry x) => x.At < cutoff);
				if (_log.Count > 500)
				{
					_log.RemoveRange(0, _log.Count - 500);
				}
			}
			hub.Publish("notify.log", entry);
			Save(force: false);
		};
		return Task.CompletedTask;
	}

	public Task StopAsync(CancellationToken ct)
	{
		hub.NotifyFilter = null;
		Save(force: true);
		return Task.CompletedTask;
	}

	private static string Clip(string s, int n)
	{
		if (s.Length <= n)
		{
			return s;
		}
		return s.Substring(0, n) + "…";
	}

	private JsonObject Cfg()
	{
		return (settings.At("notify") as JsonObject) ?? new JsonObject();
	}

	private int KeepDays()
	{
		return (int)Math.Clamp(Cfg().Long("keepDays") ?? 7, 1L, 90L);
	}

	public (bool On, string? Why, long? Until) Dnd()
	{
		JsonObject c = Cfg();
		long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
		if (c.Bool("dnd"))
		{
			return (On: true, Why: "включено вручную", Until: null);
		}
		long? num = c.Long("dndUntil");
		if (num.HasValue)
		{
			long until = num.GetValueOrDefault();
			if (until > now)
			{
				return (On: true, Why: "до " + DateTimeOffset.FromUnixTimeMilliseconds(until).ToLocalTime().ToString("HH:mm"), Until: until);
			}
		}
		if (c["schedule"] is JsonObject s && s.Bool("on") && TimeSpan.TryParse(s.Str("from") ?? "23:00", CultureInfo.InvariantCulture, out var from) && TimeSpan.TryParse(s.Str("to") ?? "08:00", CultureInfo.InvariantCulture, out var to))
		{
			TimeSpan t = DateTime.Now.TimeOfDay;
			bool num2;
			if (!(from <= to))
			{
				if (t >= from)
				{
					goto IL_0153;
				}
				num2 = t < to;
			}
			else
			{
				if (!(t >= from))
				{
					goto IL_0189;
				}
				num2 = t < to;
			}
			if (num2)
			{
				goto IL_0153;
			}
		}
		goto IL_0189;
		IL_0153:
		return (On: true, Why: "по расписанию " + s.Str("from") + "–" + s.Str("to"), Until: null);
		IL_0189:
		return (On: false, Why: null, Until: null);
	}

	private bool Allow(string? module, string kind)
	{
		JsonObject c = Cfg();
		if (module != null && c["muted"] is JsonObject m && m.Bool(module))
		{
			return false;
		}
		if (Dnd().On)
		{
			if (kind == "alarm")
			{
				return c.Bool("dndAllowAlarms", def: true);
			}
			return false;
		}
		return true;
	}

	private void Save(bool force)
	{
		long now = Environment.TickCount64;
		if (!force && now - _savedAt < 3000)
		{
			return;
		}
		_savedAt = now;
		try
		{
			string json;
			lock (_gate)
			{
				json = JsonSerializer.Serialize(_log, Json.Options);
			}
			System.IO.File.WriteAllText(File + ".tmp", json);
			System.IO.File.Move(File + ".tmp", File, overwrite: true);
		}
		catch
		{
		}
	}

	public object State()
	{
		var (on, why, until) = Dnd();
		List<Entry> log;
		lock (_gate)
		{
			log = _log.AsEnumerable().Reverse().ToList();
		}
		return new
		{
			dnd = new { on, why, until },
			log = log,
			settings = Cfg()
		};
	}

	public object Clear()
	{
		lock (_gate)
		{
			_log.Clear();
		}
		Save(force: true);
		hub.Publish("notify.cleared");
		return State();
	}

	public object DndFor(int minutes)
	{
		long until = ((minutes > 0) ? DateTimeOffset.UtcNow.AddMinutes(minutes).ToUnixTimeMilliseconds() : 0);
		settings.Patch(new JsonObject { ["notify"] = new JsonObject
		{
			["dndUntil"] = until,
			["dnd"] = false
		} });
		return State();
	}

	public object Test()
	{
		hub.Notify("Проверка уведомлений", "Так выглядит уведомление OmniDesk", "notifications");
		return State();
	}
}
