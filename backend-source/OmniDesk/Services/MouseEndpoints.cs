using System;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http.Generated;
using Microsoft.AspNetCore.Routing;

namespace OmniDesk.Services;

public static class MouseEndpoints
{
	public static void Map(RouteGroupBuilder api)
	{
		RouteGroupBuilder g = api.MapGroup("/mouse");
		g.MapGet447("", (Func<MouseService, MouseState>)((MouseService s) => s.GetState()));
		g.MapPost448("/speed", (Func<MouseSpeedBody, MouseService, MouseState>)((MouseSpeedBody b, MouseService s) => s.SetSpeed(b.Speed)));
		g.MapPost449("/precision", (Func<MousePrecisionBody, MouseService, MouseState>)((MousePrecisionBody b, MouseService s) => s.SetPrecision(b.Enabled)));
		g.MapPost450("/scroll", (Func<MouseScrollBody, MouseService, MouseState>)((MouseScrollBody b, MouseService s) => s.SetScrollLines(b.Lines)));
		g.MapPost451("/swap", (Func<MouseSwapBody, MouseService, MouseState>)((MouseSwapBody b, MouseService s) => s.SetSwapButtons(b.Swap)));
		g.MapPost452("/doubleclick", (Func<MouseDoubleClickBody, MouseService, MouseState>)((MouseDoubleClickBody b, MouseService s) => s.SetDoubleClickTimeMs(b.Ms)));
	}
}
