using System;
using Microsoft.AspNetCore.Http.Generated;
using Microsoft.AspNetCore.Routing;

namespace OmniDesk.Services;

public static class TelemetryEndpoints
{
	public sealed record EnableBody(bool On);

	public static void Map(RouteGroupBuilder api)
	{
		api.MapGet517("/telemetry", (Func<TelemetryService, object>)((TelemetryService t) => t.Info()));
		api.MapPost518("/telemetry", (Func<EnableBody, TelemetryService, object>)((EnableBody b, TelemetryService t) => t.SetEnabled(b.On)));
	}
}
