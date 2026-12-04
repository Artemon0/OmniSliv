using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class AiCallException(string message, AiFailKind kind, TimeSpan? retryAfter = null) : Exception(message)
{
	public AiFailKind Kind { get; } = kind;

	public TimeSpan? RetryAfter { get; } = retryAfter;

	public static AiCallException FromHttp(string who, HttpStatusCode code, string body, TimeSpan? retryAfter)
	{
		string message = body;
		try
		{
			JsonNode err = JsonNode.Parse(body)?["error"];
			message = ((err is JsonObject o) ? (o.Str("message") ?? body) : (err?.GetValue<string>() ?? body));
		}
		catch
		{
		}
		string lower = (message + " " + body).ToLowerInvariant();
		if (code >= HttpStatusCode.InternalServerError)
		{
			goto IL_01a4;
		}
		switch (code)
		{
		case HttpStatusCode.PaymentRequired:
			break;
		case HttpStatusCode.TooManyRequests:
			goto IL_00df;
		case HttpStatusCode.Unauthorized:
		case HttpStatusCode.Forbidden:
			goto IL_012d;
		case HttpStatusCode.NotFound:
			goto IL_0132;
		case HttpStatusCode.BadRequest:
		case HttpStatusCode.UnprocessableEntity:
			goto IL_0137;
		case HttpStatusCode.RequestTimeout:
		case HttpStatusCode.Conflict:
			goto IL_01a4;
		default:
			goto IL_01a9;
		}
		AiFailKind aiFailKind = AiFailKind.Quota;
		goto IL_01ac;
		IL_00df:
		aiFailKind = ((lower.Contains("insufficient_quota") || lower.Contains("quota") || lower.Contains("credit") || lower.Contains("billing") || lower.Contains("balance")) ? AiFailKind.Quota : AiFailKind.RateLimit);
		goto IL_01ac;
		IL_01a9:
		aiFailKind = AiFailKind.Fatal;
		goto IL_01ac;
		IL_01ac:
		AiFailKind kind = aiFailKind;
		string text = (string.IsNullOrWhiteSpace(message) ? $"HTTP {(int)code}" : $"{(int)code}: {Http.Trim(message.Trim(), 200)}");
		return new AiCallException(who + " ответил " + text, kind, retryAfter);
		IL_012d:
		aiFailKind = AiFailKind.Auth;
		goto IL_01ac;
		IL_0132:
		aiFailKind = AiFailKind.Model;
		goto IL_01ac;
		IL_01a4:
		aiFailKind = AiFailKind.Transient;
		goto IL_01ac;
		IL_0137:
		if (!lower.Contains("model") || (!lower.Contains("not found") && !lower.Contains("does not exist") && !lower.Contains("invalid model") && !lower.Contains("decommission") && !lower.Contains("not supported") && !lower.Contains("no endpoints") && !lower.Contains("unknown model")))
		{
			goto IL_01a9;
		}
		aiFailKind = AiFailKind.Model;
		goto IL_01ac;
	}

	public static TimeSpan? RetryAfterOf(HttpResponseMessage res)
	{
		RetryConditionHeaderValue ra = res.Headers.RetryAfter;
		if (ra != null)
		{
			TimeSpan? delta = ra.Delta;
			if (delta.HasValue)
			{
				return delta.GetValueOrDefault();
			}
			DateTimeOffset? date = ra.Date;
			if (date.HasValue)
			{
				DateTimeOffset date2 = date.GetValueOrDefault();
				return date2 - DateTimeOffset.UtcNow;
			}
		}
		if (res.Headers.TryGetValues("x-ratelimit-reset-requests", out IEnumerable<string> vals))
		{
			TimeSpan? delta = ParseGoDuration(vals.FirstOrDefault());
			if (delta.HasValue)
			{
				return delta.GetValueOrDefault();
			}
		}
		return null;
	}

	private static TimeSpan? ParseGoDuration(string? s)
	{
		if (string.IsNullOrWhiteSpace(s))
		{
			return null;
		}
		double total = 0.0;
		foreach (Match m in Regex.Matches(s, "([\\d.]+)(ms|h|m|s)"))
		{
			double v = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
			double num = total;
			total = num + m.Groups[2].Value switch
			{
				"ms" => v / 1000.0, 
				"h" => v * 3600.0, 
				"m" => v * 60.0, 
				_ => v, 
			};
		}
		if (!(total > 0.0))
		{
			return null;
		}
		return TimeSpan.FromSeconds(total);
	}
}
