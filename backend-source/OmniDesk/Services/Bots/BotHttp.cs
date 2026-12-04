using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;

namespace OmniDesk.Services.Bots;

internal static class BotHttp
{
	public static readonly HttpClient Client = new HttpClient
	{
		Timeout = TimeSpan.FromSeconds(90L)
	};

	public static object? Val(this IDictionary<string, object?> d, string key)
	{
		if (!d.TryGetValue(key, out object v))
		{
			return null;
		}
		return v;
	}

	public static bool Match(BotNode n, string text, Dictionary<string, object?> ev, string key = "pattern")
	{
		string pattern = n.P(key).Trim();
		if (pattern.Length == 0)
		{
			return true;
		}
		switch (n.P("match", "contains"))
		{
		case "regex":
			try
			{
				Match m = Regex.Match(text, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200L));
				if (!m.Success)
				{
					return false;
				}
				ev["match"] = m.Groups.Cast<Group>().Select((Func<Group, object>)((Group g) => g.Value)).ToList();
				return true;
			}
			catch
			{
				return false;
			}
		case "exact":
			return string.Equals(text.Trim(), pattern, StringComparison.CurrentCultureIgnoreCase);
		case "starts":
			return text.TrimStart().StartsWith(pattern, StringComparison.CurrentCultureIgnoreCase);
		default:
			return text.Contains(pattern, StringComparison.CurrentCultureIgnoreCase);
		}
	}

	public static HashSet<string> IdList(string? raw)
	{
		return (from s in (raw ?? "").Split(new char[5] { ',', ';', ' ', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
			select s.TrimStart('@').ToLowerInvariant()).ToHashSet();
	}
}
