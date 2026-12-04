using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http.Generated;
using Microsoft.AspNetCore.Routing;
using OmniDesk.Core;
using OmniDesk.Services.Ai;

namespace OmniDesk.Services.PhoneLink;

public static class PhoneLinkEndpoints
{
	public sealed record EnableBody(bool On);

	public sealed record IdBody(string Id);

	public sealed record ToolBody(string Name, JsonObject? Args);

	public sealed record ConfigBody(bool? Relay = null, bool? Helper = null, bool? Modules = null);

	public sealed record FixBody(string? Adapter = null, bool? FastStartup = null);

	public sealed record WanBody(string? Host = null, int? Port = null);

	private static readonly HashSet<string> PcTools = new HashSet<string>
	{
		"lock_pc", "power", "open_app", "open_file", "open_folder", "open_website", "web_search", "copy_to_clipboard", "list_running_apps", "close_app",
		"get_system_info", "set_volume", "media_control"
	};

	public static void Map(RouteGroupBuilder api)
	{
		api.MapGet465("/phonelink", (Func<PhoneLinkService, object>)((PhoneLinkService s) => s.State()));
		api.MapPost466("/phonelink/enable", (Func<EnableBody, PhoneLinkService, Task<object>>)(async (EnableBody b, PhoneLinkService s) => await s.SetEnabled(b.On)));
		api.MapPost467("/phonelink/pair", (Func<PhoneLinkService, object>)((PhoneLinkService s) => s.StartPairing()));
		api.MapPost468("/phonelink/unpair", (Func<IdBody, PhoneLinkService, object>)((IdBody b, PhoneLinkService s) => s.Unpair(b.Id)));
		api.MapPost469("/phonelink/config", (Func<ConfigBody, PhoneLinkService, Task<object>>)(async (ConfigBody b, PhoneLinkService s) => await s.Configure(b.Relay, b.Helper, b.Modules)));
		api.MapGet470("/phonelink/wol", (Func<PhoneLinkService, Task<object>>)(async (PhoneLinkService s) => await s.WolState()));
		api.MapPost("/phonelink/wol/fix", (Func<FixBody, Task<object>>)(async (FixBody b) =>
		{
			await WakeOnLan.Fix(b.Adapter, b.FastStartup == false);
			return new
			{
				ok = true
			};
		}));
		api.MapPost471("/phonelink/wol/scan", (Func<PhoneLinkService, Task<object>>)(async (PhoneLinkService s) => await s.ScanHelpers()));
		api.MapPost472("/phonelink/wol/wan", (Func<WanBody, PhoneLinkService, object>)((WanBody b, PhoneLinkService s) => s.SetWan(b.Host, b.Port)));
		api.MapPost473("/pc/tool", (Func<ToolBody, AiTools, Task<object>>)(async (ToolBody b, AiTools tools) =>
		{
			if (!PcTools.Contains(b.Name))
			{
				throw new ApiException("Такого действия нет");
			}
			AiTools.Tool tool = AiTools.All.First((AiTools.Tool t) => t.Name == b.Name);
			return new
			{
				ok = true,
				result = await tools.Run(tool, b.Args ?? new JsonObject())
			};
		}));
	}
}
