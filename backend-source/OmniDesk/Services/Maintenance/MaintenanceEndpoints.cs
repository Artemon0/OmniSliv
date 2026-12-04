using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Generated;
using Microsoft.AspNetCore.Routing;
using OmniDesk.Core;

namespace OmniDesk.Services.Maintenance;

public static class MaintenanceEndpoints
{
	private static List<string> Ids(JsonNode b, string key = "ids")
	{
		JsonArray obj = b[key] as JsonArray;
		return ((obj != null) ? obj.Select((JsonNode x) => (string?)x).OfType<string>().ToList() : null) ?? new List<string>();
	}

	public static void Map(RouteGroupBuilder api)
	{
		RouteGroupBuilder g = api.MapGroup("/maint");
		g.MapGet402("/startup", (Func<List<StartupManager.Item>>)(() => StartupManager.List()));
		g.MapPost403("/startup/toggle", (Func<JsonNode, Task<object>>)(async (JsonNode b) =>
		{
			string id = ((string?)b["id"]) ?? "";
			bool on = b.Bool("enabled");
			try
			{
				return StartupManager.SetEnabled(id, on);
			}
			catch (StartupManager.ElevationNeeded)
			{
				await Elevated.Run("startup-hklm", StartupManager.MachineArgs(id, on ? "enable" : "disable"));
				return new
				{
					ok = true
				};
			}
		}));
		g.MapPost403("/startup/remove", (Func<JsonNode, Task<object>>)(async (JsonNode b) =>
		{
			string id = ((string?)b["id"]) ?? "";
			try
			{
				return StartupManager.Remove(id);
			}
			catch (StartupManager.ElevationNeeded)
			{
				await Elevated.Run("startup-hklm", StartupManager.MachineArgs(id, "remove"));
				return new
				{
					ok = true
				};
			}
		}));
		g.MapPost404("/startup/add", (Func<JsonNode, object>)((JsonNode b) => StartupManager.Add(((string?)b["path"]) ?? "", (string?)b["args"])));
		g.MapGet405("/apps", (Func<Uninstaller, List<Uninstaller.App>>)((Uninstaller u) => u.List()));
		g.MapGet406("/apps/sizes", (Func<AppSizes, object>)((AppSizes s) => s.Get()));
		g.MapPost407("/apps/uninstall", (Func<JsonNode, Uninstaller, HttpContext, Task<object>>)((JsonNode b, Uninstaller u, HttpContext ctx) => u.Uninstall(((string?)b["id"]) ?? "", ctx.RequestAborted)));
		g.MapPost408("/apps/forget", (Func<JsonNode, Uninstaller, Task<object>>)((JsonNode b, Uninstaller u) => u.Forget(((string?)b["id"]) ?? "")));
		g.MapPost409("/apps/leftovers", (Func<JsonNode, Uninstaller, object>)((JsonNode b, Uninstaller u) => u.ScanLeftovers(((string?)b["name"]) ?? "", (string?)b["publisher"], (string?)b["location"])));
		g.MapPost408("/apps/leftovers/remove", (Func<JsonNode, Uninstaller, Task<object>>)((JsonNode b, Uninstaller u) => u.RemoveLeftovers(((string?)b["token"]) ?? "", Ids(b))));
		g.MapGet51("/cache", (Func<object>)(() => AppCacheCleaner.Scan()));
		g.MapPost404("/cache/clean", (Func<JsonNode, object>)((JsonNode b) => AppCacheCleaner.Clean(Ids(b))));
		g.MapPost410("/registry/scan", (Func<RegistryTools, object>)((RegistryTools r) => r.Scan()));
		g.MapPost411("/registry/fix", (Func<JsonNode, RegistryTools, Task<object>>)((JsonNode b, RegistryTools r) => r.Fix(Ids(b))));
		g.MapGet412("/registry/backups", (Func<RegistryTools, object>)((RegistryTools r) => r.Backups()));
		g.MapPost411("/registry/restore", (Func<JsonNode, RegistryTools, Task<object>>)((JsonNode b, RegistryTools r) => r.Restore(((string?)b["session"]) ?? "")));
		g.MapGet413("/volumes", (Func<SystemTools, Task<List<SystemTools.Volume>>>)((SystemTools t) => t.Volumes()));
		g.MapGet414("/jobs", (Func<SystemTools, object>)((SystemTools t) => t.Jobs()));
		g.MapPost415("/defrag", (Func<JsonNode, SystemTools, object>)((JsonNode b, SystemTools t) =>
		{
			string drive = ((string?)b["drive"]) ?? "C";
			string mode = (((string?)b["mode"] == "analyze") ? "analyze" : "optimize");
			return new
			{
				job = t.StartJob("defrag", ((mode == "analyze") ? "Анализ" : "Оптимизация") + " диска " + drive + ":", (Action<Elevated.Line> line) => Elevated.Run("defrag", new { drive, mode }, line))
			};
		}));
		g.MapPost416("/sfc", (Func<SystemTools, object>)((SystemTools t) => new
		{
			job = t.StartJob("sfc", "Проверка системных файлов (SFC)", (Action<Elevated.Line> line) => Elevated.Run("sfc", new { }, line))
		}));
		g.MapPost415("/dism", (Func<JsonNode, SystemTools, object>)((JsonNode b, SystemTools t) =>
		{
			string mode = ((string?)b["mode"]) ?? "check";
			return new
			{
				job = t.StartJob("dism", mode switch
				{
					"scan" => "DISM: глубокая проверка хранилища", 
					"restore" => "DISM: восстановление хранилища компонентов", 
					"cleanup" => "DISM: очистка старых компонентов", 
					_ => "DISM: быстрая проверка", 
				}, (Action<Elevated.Line> line) => Elevated.Run("dism", new { mode }, line))
			};
		}));
		g.MapGet51("/restore/status", (Func<object>)(() => new
		{
			protection = SystemTools.ProtectionOn()
		}));
		g.MapPost417("/restore/list", (Func<Task<JsonNode>>)(async () => await Elevated.Run("restore-list", new { })));
		g.MapPost415("/restore/create", (Func<JsonNode, SystemTools, object>)((JsonNode b, SystemTools t) => new
		{
			job = t.StartJob("restore", "Создание точки восстановления", (Action<Elevated.Line> line) => Elevated.Run("restore-create", new
			{
				description = (string?)b["description"]
			}, line))
		}));
		g.MapPost417("/restore/enable", (Func<Task<JsonNode>>)(async () => await Elevated.Run("restore-enable", new { })));
		g.MapPost111("/restore/wizard", (Func<object>)(() =>
		{
			SystemTools.OpenRestoreWizard();
			return new
			{
				ok = true
			};
		}));
	}
}
