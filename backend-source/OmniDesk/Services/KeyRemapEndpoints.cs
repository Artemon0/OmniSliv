using System;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http.Generated;
using Microsoft.AspNetCore.Routing;

namespace OmniDesk.Services;

public static class KeyRemapEndpoints
{
	public static void Map(RouteGroupBuilder api)
	{
		RouteGroupBuilder g = api.MapGroup("/remaps");
		g.MapGet383("", (Func<KeyRemapService, object>)((KeyRemapService s) => s.State()));
		g.MapPost384("", (Func<KeyRemapRule, KeyRemapService, object>)((KeyRemapRule rule, KeyRemapService s) =>
		{
			s.Save(rule);
			return new
			{
				ok = true
			};
		}));
		g.MapPost385("/{id}/toggle", (Func<string, JsonObject, KeyRemapService, object>)((string id, JsonObject b, KeyRemapService s) =>
		{
			bool enabled = b["enabled"]?.GetValue<bool>() ?? false;
			s.Toggle(id, enabled);
			return new
			{
				ok = true,
				enabled = enabled
			};
		}));
		g.MapPost386("/{id}/reset", (Func<string, KeyRemapService, object>)((string id, KeyRemapService s) =>
		{
			s.Reset(id);
			return new
			{
				ok = true
			};
		}));
		g.MapPost387("/reset-all", (Func<KeyRemapService, object>)((KeyRemapService s) =>
		{
			s.ResetAll();
			return new
			{
				ok = true
			};
		}));
		g.MapPost388("/scan", (Func<HotkeyService, KeyboardProfile, object>)((HotkeyService h, KeyboardProfile k) =>
		{
			h.Record(on: true);
			k.Invalidate();
			return new
			{
				ok = true
			};
		}));
	}
}
