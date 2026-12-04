using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http.Generated;
using Microsoft.AspNetCore.Routing;

namespace OmniDesk.Services.Bots;

public static class BotEndpoints
{
	public static void Map(RouteGroupBuilder api)
	{
		api.MapGet341("/bots", (Func<BotService, object>)((BotService b) => b.Overview()));
		api.MapGet342("/bots/{id}", (Func<string, BotService, BotFlow>)((string id, BotService b) => b.Get(id)));
		api.MapPost343("/bots/{id}", (Func<string, BotFlow, BotService, Task<BotFlow>>)(async (string id, BotFlow flow, BotService b) => await b.Save(id, flow)));
		api.MapDelete344("/bots/{id}", (Func<string, BotService, Task<object>>)(async (string id, BotService b) => new
		{
			deleted = await b.Delete(id)
		}));
		api.MapPost345("/bots/import", (Func<JsonObject, BotService, BotFlow>)((JsonObject body, BotService b) => b.Import(body)));
		api.MapGet346("/bots/{id}/state", (Func<string, BotService, object>)((string id, BotService b) => b.State(id)));
		api.MapPost347("/bots/{id}/start", (Func<string, BotService, Task<object>>)(async (string id, BotService b) => await b.Start(id)));
		api.MapPost347("/bots/{id}/stop", (Func<string, BotService, Task<object>>)(async (string id, BotService b) => await b.Stop(id)));
		api.MapPost348("/bots/{id}/run", (Func<string, RunManualBody, BotService, Task<object>>)(async (string id, RunManualBody body, BotService b) => await b.RunManual(id, body.NodeId, body.Vars, body.Wait)));
		api.MapGet349("/bots/{id}/logs", (Func<string, BotService, List<BotLogEntry>>)((string id, BotService b) => b.Logs(id)));
		api.MapGet346("/bots/{id}/tokens", (Func<string, BotService, object>)((string id, BotService b) => b.Tokens(id)));
		api.MapPost350("/bots/{id}/tokens/{kind}", (Func<string, string, TokenBody, BotService, object>)((string id, string kind, TokenBody body, BotService b) =>
		{
			b.SetToken(id, kind, body.Token);
			return new
			{
				ok = true
			};
		}));
		api.MapGet351("/bots/windows", (Func<List<PcNative.WinInfo>>)(() => PcNative.ListWindows()));
		api.MapGet51("/bots/cursor", (Func<object>)(() =>
		{
			var (x, y) = InputSim.Cursor();
			return new { x, y };
		}));
		api.MapPost352("/bots/{id}/debug", (Func<string, DebugBody, BotService, object>)((string id, DebugBody body, BotService b) => b.SetDebug(id, body.On)));
		api.MapPost353("/bots/{id}/continue", (Func<string, ContinueBody, BotService, object>)((string id, ContinueBody body, BotService b) => b.Continue(id, body.Run, body.Step)));
		api.MapGet346("/bots/{id}/storage", (Func<string, BotService, object>)((string id, BotService b) => b.Storage(id)));
		api.MapDelete354("/bots/{id}/storage", (Func<string, BotService, object>)((string id, BotService b) =>
		{
			b.ClearStorage(id);
			return new
			{
				ok = true
			};
		}));
	}
}
