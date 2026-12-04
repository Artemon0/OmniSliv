using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Generated;
using Microsoft.AspNetCore.Routing;

namespace OmniDesk.Services;

public static class LinkEndpoints
{
	public static void Map(RouteGroupBuilder api)
	{
		api.MapGet398("/link/info", (Func<string, LinkService, HttpContext, Task<object>>)(async (string url, LinkService s, HttpContext ctx) => await s.Info(url, ctx.RequestAborted)));
		api.MapGet399("/link/text", (Func<string, long?, LinkService, HttpContext, Task<object>>)(async (string url, long? max, LinkService s, HttpContext ctx) => await s.Text(url, max ?? 200000, ctx.RequestAborted)));
		api.MapGet400("/link/proxy", (Func<string, LinkService, HttpContext, Task>)(async (string url, LinkService s, HttpContext ctx) =>
		{
			await s.Proxy(ctx, url);
		}));
		api.MapGet401("/link/embed", (Func<string, IResult>)((string src) => Results.Content(LinkService.EmbedPage(src), "text/html; charset=utf-8")));
	}
}
