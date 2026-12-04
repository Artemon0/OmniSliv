using System;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Generated;
using Microsoft.AspNetCore.Routing;

namespace OmniDesk.Services.Media;

public static class KaraokeEndpoints
{
	public sealed record ChooseBody(string Path, string Id);

	public sealed record CustomBody(string Path, string? Text, double? Duration);

	public sealed record OffsetBody(string Path, double Offset);

	public static void Map(RouteGroupBuilder api)
	{
		api.MapGet418("/karaoke/lyrics", (Func<string, double?, bool?, string, string, KaraokeService, HttpContext, Task<JsonObject>>)(async (string path, double? duration, bool? force, string? artist, string? title, KaraokeService k, HttpContext ctx) => await k.Lyrics(path, duration.GetValueOrDefault(), force == true, artist, title, ctx.RequestAborted)));
		api.MapPost419("/karaoke/choose", (Func<ChooseBody, KaraokeService, JsonObject>)((ChooseBody b, KaraokeService k) => k.Choose(b.Path, b.Id)));
		api.MapPost420("/karaoke/custom", (Func<CustomBody, KaraokeService, JsonObject>)((CustomBody b, KaraokeService k) => k.Custom(b.Path, b.Text, b.Duration.GetValueOrDefault())));
		api.MapPost421("/karaoke/offset", (Func<OffsetBody, KaraokeService, object>)((OffsetBody b, KaraokeService k) => k.Offset(b.Path, b.Offset)));
	}
}
