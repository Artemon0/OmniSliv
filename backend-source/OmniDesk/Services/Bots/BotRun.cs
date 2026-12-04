using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using OmniDesk.Core;

namespace OmniDesk.Services.Bots;

public sealed class BotRun
{
	public long Steps;

	public int Depth;

	public string? CurrentNode;

	public TaskCompletionSource<bool>? Pause;

	public bool StepMode;

	public object? Result;

	public string? Error;

	public string Id { get; } = DocStore.NewId().Substring(0, 8);

	public required BotRuntime Bot { get; init; }

	public required BotNode Trigger { get; init; }

	public Dictionary<string, object?> Vars { get; } = new Dictionary<string, object>();

	public Dictionary<string, object?> Event { get; init; } = new Dictionary<string, object>();

	public CancellationToken Ct { get; init; }

	public long StartedAt { get; } = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

	public string UserKey => BotExpr.Str(Event.GetValueOrDefault("userId"));

	public object? Resolve(string name)
	{
		object a;
		object v;
		object g;
		return name switch
		{
			"event" => Event, 
			"bot" => Bot.Globals, 
			"store" => Bot.Store.Global, 
			"ustore" => Bot.Store.User(UserKey), 
			"vars" => Vars, 
			"now" => DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"), 
			"isAdmin" => Event.TryGetValue("isAdmin", out a) && BotExpr.Truthy(a), 
			_ => Vars.TryGetValue(name, out v) ? v : (Bot.Globals.TryGetValue(name, out g) ? g : null), 
		};
	}

	public void Set(string name, object? value)
	{
		name = name.Trim().TrimStart('$');
		if (name.Length == 0)
		{
			return;
		}
		string[] parts = name.Split('.', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		int skip = 1;
		IDictionary<string, object> root;
		switch (parts[0])
		{
		case "bot":
			root = Bot.Globals;
			break;
		case "store":
			root = Bot.Store.Global;
			break;
		case "ustore":
			root = Bot.Store.User(UserKey);
			break;
		default:
			root = Vars;
			skip = 0;
			break;
		}
		if (parts.Length <= skip)
		{
			throw new BotException("Не указано имя переменной: " + name);
		}
		IDictionary<string, object> target = root;
		Dictionary<string, object> d;
		for (int i = skip; i < parts.Length - 1; target = d, i++)
		{
			if (target.TryGetValue(parts[i], out var next))
			{
				d = next as Dictionary<string, object>;
				if (d != null)
				{
					continue;
				}
			}
			d = new Dictionary<string, object>();
			target[parts[i]] = d;
		}
		lock (target)
		{
			target[parts[^1]] = value;
		}
		string text = parts[0];
		if ((text == "store" || text == "ustore") ? true : false)
		{
			Bot.Store.MarkDirty();
		}
	}

	public Dictionary<string, object?> Snapshot()
	{
		return new Dictionary<string, object>
		{
			["event"] = BotExpr.Preview(Event),
			["vars"] = BotExpr.Preview(Vars),
			["bot"] = BotExpr.Preview(new Dictionary<string, object>(Bot.Globals)),
			["ustore"] = (Event.ContainsKey("userId") ? BotExpr.Preview(Bot.Store.User(UserKey)) : null)
		};
	}
}
