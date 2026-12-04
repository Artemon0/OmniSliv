using System;
using System.Threading;

namespace OmniDesk.Services.Bots;

public sealed class NodeCtx(BotRun run, BotNode node)
{
	public BotRun Run { get; } = run;

	public BotNode Node { get; } = node;

	public BotRuntime Bot => Run.Bot;

	public CancellationToken Ct => Run.Ct;

	public IServiceProvider Services => Run.Bot.Services;

	public string S(string key, string def = "")
	{
		return BotExpr.Template(Node.P(key, def), Run.Resolve);
	}

	public object? V(string key)
	{
		return BotExpr.TemplateValue((Node.Props?[key] == null) ? null : Node.P(key), Run.Resolve);
	}

	public object? E(string key, string def = "")
	{
		string src = Node.P(key, def).Trim();
		if (src.StartsWith("{{") && src.EndsWith("}}"))
		{
			string text = src;
			src = text.Substring(2, text.Length - 2 - 2);
		}
		if (!string.IsNullOrWhiteSpace(src))
		{
			return BotExpr.Eval(src, Run.Resolve);
		}
		return null;
	}

	public double N(string key, double def = 0.0)
	{
		string raw = Node.P(key);
		if (string.IsNullOrWhiteSpace(raw))
		{
			return def;
		}
		double v = BotExpr.Num(BotExpr.TemplateValue(raw, Run.Resolve));
		if (!double.IsNaN(v))
		{
			return v;
		}
		return def;
	}

	public bool B(string key, bool def = false)
	{
		return Node.PB(key, def);
	}

	public string Raw(string key, string def = "")
	{
		return Node.P(key, def);
	}

	public void Save(object? value, string key = "saveTo")
	{
		string name = Node.P(key).Trim();
		if (name.Length > 0)
		{
			Run.Set(name, BotExpr.Normalize(value));
		}
	}

	public void Log(string text, string level = "info")
	{
		Bot.Log(level, text, Node.Id, Run.Id);
	}
}
