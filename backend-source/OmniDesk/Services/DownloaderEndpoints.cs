using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Generated;
using Microsoft.AspNetCore.Routing;

namespace OmniDesk.Services;

public static class DownloaderEndpoints
{
	public static void Map(RouteGroupBuilder api)
	{
		api.MapGet371("/tools", (Func<ExternalTools, Task<object>>)(async (ExternalTools t) => new
		{
			tools = await t.Status()
		}));
		api.MapPost372("/tools/install", (Func<DlToolsBody, ExternalTools, Task<List<object>>>)(async (DlToolsBody b, ExternalTools t) => await t.StartInstall(b.Ids)));
		api.MapPost373("/tools/yt-dlp/update", (Func<ExternalTools, Task<object>>)(async (ExternalTools t) => await t.UpdateYtDlp()));
		api.MapPost374("/tools/{id}/cancel", (Func<string, ExternalTools, Task<List<object>>>)(async (string id, ExternalTools t) => await t.Cancel(id)));
		api.MapGet375("/dl/jobs", (Func<DownloaderService, object>)((DownloaderService d) =>
		{
			List<DownloaderService.Job> source = d.List();
			return new
			{
				active = source.Where((DownloaderService.Job j) => j.Status == "running").ToList(),
				queue = source.Where((DownloaderService.Job j) => j.Status == "queued").ToList(),
				history = source.Where((DownloaderService.Job j) => j.Status != "running" && j.Status != "queued").ToList()
			};
		}));
		api.MapPost376("/dl/probe", (Func<DlProbeBody, DownloaderService, HttpContext, Task<JsonObject>>)(async (DlProbeBody b, DownloaderService d, HttpContext ctx) => await d.Probe(b.Url, b.Playlist, ctx.RequestAborted)));
		api.MapPost377("/dl/jobs", (Func<DlRequest, DownloaderService, List<DownloaderService.Job>>)((DlRequest b, DownloaderService d) => d.Add(b)));
		api.MapPost378("/dl/jobs/{id}/pause", (Func<string, DownloaderService, DownloaderService.Job>)((string id, DownloaderService d) => d.Act(id, "pause")));
		api.MapPost378("/dl/jobs/{id}/resume", (Func<string, DownloaderService, DownloaderService.Job>)((string id, DownloaderService d) => d.Act(id, "resume")));
		api.MapDelete379("/dl/jobs/{id}", (Func<string, DownloaderService, object>)((string id, DownloaderService d) => d.Remove(id)));
		api.MapPost380("/dl/clear", (Func<DlClearBody, DownloaderService, object>)((DlClearBody b, DownloaderService d) => d.Clear(b.Scope)));
		api.MapGet375("/dl/config", (Func<DownloaderService, object>)((DownloaderService d) => d.ConfigView()));
		api.MapGet51("/dl/browsers", (Func<object>)(() => DownloaderService.Browsers()));
	}
}
