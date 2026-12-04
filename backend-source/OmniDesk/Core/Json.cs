using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace OmniDesk.Core;

public static class Json
{
	public static readonly JsonSerializerOptions Options = Create(indented: false);

	public static readonly JsonSerializerOptions Pretty = Create(indented: true);

	private static JsonSerializerOptions Create(bool indented)
	{
		JsonSerializerOptions o = new JsonSerializerOptions(JsonSerializerDefaults.Web)
		{
			WriteIndented = indented
		};
		o.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
		return o;
	}

	public static string? Str(this JsonNode? node, string key)
	{
		if (node is JsonObject o && o[key] is JsonValue v)
		{
			if (v.TryGetValue<string>(out string s))
			{
				return s;
			}
			return v.ToJsonString();
		}
		return null;
	}

	public static long? Long(this JsonNode? node, string key)
	{
		if (node is JsonObject o && o[key] is JsonValue v)
		{
			if (v.TryGetValue<long>(out var l))
			{
				return l;
			}
			if (v.TryGetValue<double>(out var d))
			{
				return (long)d;
			}
			if (v.TryGetValue<string>(out string s) && long.TryParse(s, out l))
			{
				return l;
			}
		}
		return null;
	}

	public static bool Bool(this JsonNode? node, string key, bool def = false)
	{
		if (node is JsonObject o && o[key] is JsonValue v && v.TryGetValue<bool>(out var b))
		{
			return b;
		}
		return def;
	}
}
