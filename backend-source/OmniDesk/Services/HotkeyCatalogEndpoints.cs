using System;
using Microsoft.AspNetCore.Http.Generated;
using Microsoft.AspNetCore.Routing;

namespace OmniDesk.Services;

public static class HotkeyCatalogEndpoints
{
	public sealed record SetBody(string Id, string? Keys);

	public static void Map(RouteGroupBuilder api)
	{
		api.MapGet381("/hotkeys/all", (Func<string, IServiceProvider, object>)((string? find, IServiceProvider sp) => HotkeyCatalog.List(sp, find)));
		api.MapPost382("/hotkeys/binding", (Func<SetBody, IServiceProvider, object>)((SetBody b, IServiceProvider sp) => HotkeyCatalog.Set(sp, b.Id, b.Keys)));
	}
}
