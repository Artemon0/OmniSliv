using System;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Generated;
using Microsoft.AspNetCore.Routing;

namespace OmniDesk.Services;

public static class SupportEndpoints
{
	public sealed record UsageBody(string Id, long Ms, bool Opened);

	public sealed record IdBody(string Id);

	public sealed record AutoBody(bool On);

	public static void Map(RouteGroupBuilder api)
	{
		api.MapGet508("/support/diag", (Func<SupportService, HttpContext, Task<object>>)(async (SupportService s, HttpContext ctx) => await s.Diag(ctx.RequestAborted)));
		api.MapPost509("/support/report", (Func<SupportService.ReportBody, SupportService, HttpContext, Task<object>>)(async (SupportService.ReportBody b, SupportService s, HttpContext ctx) => await s.Send(b, ctx.RequestAborted)));
		api.MapGet508("/support/reports", (Func<SupportService, HttpContext, Task<object>>)(async (SupportService s, HttpContext ctx) => await s.Mine(ctx.RequestAborted)));
		api.MapGet510("/usage/modules", (Func<UsageService, JsonObject>)((UsageService u) => u.Get()));
		api.MapPost511("/usage/module", (Func<UsageBody, UsageService, object>)((UsageBody b, UsageService u) =>
		{
			u.Track(b.Id, b.Ms, b.Opened);
			return new
			{
				ok = true
			};
		}));
		api.MapPost512("/usage/reset", (Func<UsageService, object>)((UsageService u) =>
		{
			u.Reset();
			return new
			{
				ok = true
			};
		}));
		api.MapGet513("/cloud", (Func<CloudBackupService, HttpContext, Task<object>>)(async (CloudBackupService c, HttpContext ctx) => await c.List(ctx.RequestAborted)));
		api.MapPost514("/cloud/backup", (Func<CloudBackupService, HttpContext, Task<object>>)(async (CloudBackupService c, HttpContext ctx) => await c.Create(ctx.RequestAborted)));
		api.MapPost515("/cloud/restore", (Func<IdBody, CloudBackupService, HttpContext, Task<object>>)(async (IdBody b, CloudBackupService c, HttpContext ctx) => await c.Restore(b.Id, ctx.RequestAborted)));
		api.MapPost515("/cloud/delete", (Func<IdBody, CloudBackupService, HttpContext, Task<object>>)(async (IdBody b, CloudBackupService c, HttpContext ctx) => await c.Delete(b.Id, ctx.RequestAborted)));
		api.MapPost516("/cloud/auto", (Func<AutoBody, CloudBackupService, object>)((AutoBody b, CloudBackupService c) => c.SetAuto(b.On)));
	}
}
