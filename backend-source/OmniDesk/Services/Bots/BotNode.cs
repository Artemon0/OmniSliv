using System.Globalization;
using System.Text.Json.Nodes;
using OmniDesk.Core;

namespace OmniDesk.Services.Bots;

public sealed class BotNode
{
	public string Id { get; set; } = DocStore.NewId();

	public string Type { get; set; } = "";

	public double X { get; set; }

	public double Y { get; set; }

	public string? Label { get; set; }

	public JsonObject? Props { get; set; }

	public bool Disabled { get; set; }

	public bool Breakpoint { get; set; }

	public string Title
	{
		get
		{
			if (!string.IsNullOrWhiteSpace(Label))
			{
				return Label;
			}
			return Type;
		}
	}

	public string P(string key, string def = "")
	{
		if (!(Props?[key] is JsonValue v))
		{
			return def;
		}
		if (!v.TryGetValue<string>(out string s))
		{
			return v.ToJsonString();
		}
		return s;
	}

	public bool PB(string key, bool def = false)
	{
		if (Props?[key] is JsonValue v)
		{
			bool result;
			if (v.TryGetValue<bool>(out var b))
			{
				result = b;
			}
			else
			{
				bool flag2;
				if (v.TryGetValue<string>(out string s))
				{
					bool flag = ((s == "true" || s == "1") ? true : false);
					flag2 = flag;
				}
				else
				{
					flag2 = def;
				}
				result = flag2;
			}
			return result;
		}
		return def;
	}

	public double PN(string key, double def = 0.0)
	{
		if (!(Props?[key] is JsonValue v))
		{
			return def;
		}
		if (v.TryGetValue<double>(out var d))
		{
			return d;
		}
		if (!v.TryGetValue<string>(out string s) || !double.TryParse(s.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out d))
		{
			return def;
		}
		return d;
	}
}
