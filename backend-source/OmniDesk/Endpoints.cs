using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Http.Generated;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.StaticFiles;
using OmniDesk.Core;
using OmniDesk.Services;
using OmniDesk.Services.Ai;
using OmniDesk.Services.Audio;
using OmniDesk.Services.Bots;
using OmniDesk.Services.BrowserBackup;
using OmniDesk.Services.Maintenance;
using OmniDesk.Services.Media;
using OmniDesk.Services.Messenger;
using OmniDesk.Services.PhoneCam;
using OmniDesk.Services.PhoneLink;
using OmniDesk.Services.PhoneRemote;
using OmniDesk.Services.PhoneTablet;
using OmniDesk.Services.Recorder;
using OmniDesk.Services.Servers;

namespace OmniDesk;

public static class Endpoints
{
	public static void Map(WebApplication app)
	{
		RouteGroupBuilder api = app.MapGroup("/api");
		if (Os.IsLinux)
		{
			api.MapPost("/tts/local", async (Linux.LinuxSpeech.Request input, CancellationToken ct) =>
				Results.File(await Linux.LinuxSpeech.Render(input, ct), "audio/wav"));
		}
		AudioEndpoints.Map(api);
		DownloaderEndpoints.Map(api);
		LinkEndpoints.Map(api);
		RecorderEndpoints.Map(api);
		BotEndpoints.Map(api);
		MouseEndpoints.Map(api);
		KeyRemapEndpoints.Map(api);
		SupportEndpoints.Map(api);
		HotkeyCatalogEndpoints.Map(api);
		TelemetryEndpoints.Map(api);
		PhoneLinkEndpoints.Map(api);
		api.Map("/messenger/{**rest}", () => Results.Json(new { error = "Мессенджер пока недоступен" }, statusCode: StatusCodes.Status503ServiceUnavailable));
		MaintenanceEndpoints.Map(api);
		MediaEndpoints.Map(api);
		ServerEndpoints.Map(api);
		KaraokeEndpoints.Map(api);
		api.MapGet31("/notify", (Func<NotificationCenter, object>)((NotificationCenter n) => n.State()));
		api.MapPost32("/notify/clear", (Func<NotificationCenter, object>)((NotificationCenter n) => n.Clear()));
		api.MapPost33("/notify/dnd", (Func<JsonObject, NotificationCenter, object>)((JsonObject b, NotificationCenter n) => n.DndFor((int)b.Long("minutes").GetValueOrDefault())));
		api.MapPost32("/notify/test", (Func<NotificationCenter, object>)((NotificationCenter n) => n.Test()));
		api.MapGet34("/obsidian/vaults", (Func<ObsidianService, List<ObsidianService.Vault>>)((ObsidianService o) => o.Vaults()));
		api.MapGet35("/obsidian/app", (Func<ObsidianApp, object>)((ObsidianApp a) => a.State()));
		api.MapPost36("/obsidian/app/install", (Func<ObsidianApp, object>)((ObsidianApp a) => a.Install()));
		api.MapPost37("/obsidian/open", (Func<JsonObject, ObsidianApp, object>)((JsonObject b, ObsidianApp a) => a.Open(b.Str("vault") ?? "", b.Str("rel"))));
		api.MapPost38("/obsidian/vaults", (Func<JsonObject, ObsidianService, object>)((JsonObject b, ObsidianService o) => o.AddVault(b.Str("path") ?? "")));
		api.MapGet39("/obsidian/notes", (Func<string, ObsidianService, object>)((string vault, ObsidianService o) => o.Notes(vault)));
		api.MapGet40("/obsidian/note", (Func<string, string, ObsidianService, object>)((string vault, string rel, ObsidianService o) => o.Read(vault, rel)));
		api.MapPut41("/obsidian/note", (Func<JsonObject, ObsidianService, object>)((JsonObject b, ObsidianService o) => o.Write(b.Str("vault") ?? "", b.Str("rel") ?? "", b.Str("text") ?? "", b.Long("modified"), b.Bool("force"))));
		api.MapPost38("/obsidian/note", (Func<JsonObject, ObsidianService, object>)((JsonObject b, ObsidianService o) => o.Create(b.Str("vault") ?? "", b.Str("folder"), b.Str("title") ?? "", b.Str("text"))));
		api.MapPost38("/obsidian/rename", (Func<JsonObject, ObsidianService, object>)((JsonObject b, ObsidianService o) => o.Rename(b.Str("vault") ?? "", b.Str("rel") ?? "", b.Str("title") ?? "")));
		api.MapPost38("/obsidian/delete", (Func<JsonObject, ObsidianService, object>)((JsonObject b, ObsidianService o) => o.Delete(b.Str("vault") ?? "", b.Str("rel") ?? "")));
		api.MapPost38("/obsidian/export", (Func<JsonObject, ObsidianService, object>)((JsonObject b, ObsidianService o) => o.Export(b.Str("vault") ?? "")));
		api.MapPost38("/obsidian/import", (Func<JsonObject, ObsidianService, object>)((JsonObject b, ObsidianService o) =>
		{
			string? vault = b.Str("vault") ?? "";
			JsonArray obj = b["rels"] as JsonArray;
			return o.Import(vault, ((obj != null) ? obj.Select((JsonNode x) => (string?)x).OfType<string>().ToList() : null) ?? new List<string>());
		}));
		api.MapGet42("/releases", (Func<bool?, GameReleaseService, HttpContext, Task<object>>)((bool? force, GameReleaseService r, HttpContext ctx) => r.List(force == true, ctx.RequestAborted)));
		api.MapPost43("/releases/art", (Func<JsonNode, GameReleaseService, HttpContext, Task<object>>)((JsonNode b, GameReleaseService r, HttpContext ctx) => r.Art(((b["ids"] as JsonArray) ?? new JsonArray()).Select((JsonNode x) => (string?)x).OfType<string>().ToList(), ctx.RequestAborted)));
		api.MapGet44("/pcparts/{cat}/search", (Func<string, string, PcPartsService, HttpContext, Task<object>>)((string cat, string q, PcPartsService p, HttpContext ctx) => p.Search(cat, q, ctx.RequestAborted)));
		api.MapGet45("/pcparts/{cat}", (Func<string, bool?, bool?, PcPartsService, HttpContext, Task<object>>)((string cat, bool? force, bool? more, PcPartsService p, HttpContext ctx) => p.Parts(cat, force == true, more == true, ctx.RequestAborted)));
		api.MapGet46("/releases/{id}", (Func<string, GameReleaseService, HttpContext, Task<object>>)((string id, GameReleaseService r, HttpContext ctx) => r.Details(id, ctx.RequestAborted)));
		api.MapGet47("/parental", (Func<string, ParentalService, object>)((string? token, ParentalService p) => p.State(token)));
		api.MapPost48("/parental/pin", (Func<JsonObject, ParentalService, object>)((JsonObject b, ParentalService p) => p.SetPin(b.Str("oldPin"), b.Str("pin") ?? "")));
		api.MapPost48("/parental/unlock", (Func<JsonObject, ParentalService, object>)((JsonObject b, ParentalService p) => p.State(p.Unlock(b.Str("pin") ?? "").token)));
		api.MapPut49("/parental/config", (Func<JsonObject, ParentalService, object>)((JsonObject b, ParentalService p) => p.Configure(b.Str("token"), b["config"] ?? new JsonObject())));
		api.MapPost48("/parental/extend", (Func<JsonObject, ParentalService, object>)((JsonObject b, ParentalService p) => p.Extend(b.Str("pin") ?? "", (int)(b.Long("minutes") ?? 30), b.Bool("pause"))));
		api.MapPost50("/parental/sites/apply", (Func<JsonObject, ParentalService, Task<object>>)((JsonObject b, ParentalService p) => p.ApplySites(b.Str("token"))));
		api.MapGet51("/health", (Func<object>)(() => new
		{
			ok = true,
			version = LicenseService.AppVersion,
			pid = Environment.ProcessId,
			dotnet = Environment.Version.ToString()
		}));
		api.MapPost56("/backup/create", (Func<BackupPassBody, BackupService, IResult>)((BackupPassBody b, BackupService s) => Results.Bytes(s.Create(b.Password ?? ""), "application/octet-stream", $"OmniDesk-{DateTime.Now:yyyy-MM-dd}.omnibackup")));
		api.MapPost57("/backup/peek", (Func<HttpRequest, BackupService, CancellationToken, Task<object>>)(async (HttpRequest req, BackupService s, CancellationToken ct) =>
		{
			var (bytes, pass) = await ReadBackupUpload(req, ct);
			return s.Peek(bytes, pass);
		}));
		api.MapPost("/backup/restore", async (HttpRequest request, BackupService backup, CancellationToken ct) =>
		{
			var (bytes, password) = await ReadBackupUpload(request, ct);
			var restored = backup.Restore(bytes, password);
			return Results.Ok(new { ok = true, needsRestart = true, info = restored.Info });
		});
		api.MapGet59("/system/busy", (Func<IServiceProvider, object>)((IServiceProvider sp) => BusyState.Get(sp)));
		api.MapGet60("/store/{col}", (Func<string, DocStore, List<JsonObject>>)((string col, DocStore s) => s.List(col)));
		api.MapGet61("/store/{col}/{id}", (Func<string, string, DocStore, IResult>)((string col, string id, DocStore s) =>
		{
			JsonObject jsonObject = s.Get(col, id);
			return (jsonObject == null) ? Results.NotFound(new
			{
				error = "Не найдено"
			}) : Results.Ok(jsonObject);
		}));
		api.MapPost62("/store/{col}", (Func<string, JsonObject, DocStore, JsonObject>)((string col, JsonObject doc, DocStore s) => s.Put(col, doc)));
		api.MapPut63("/store/{col}/{id}", (Func<string, string, JsonObject, DocStore, JsonObject>)((string col, string id, JsonObject doc, DocStore s) => s.Put(col, doc, id)));
		api.MapPatch64("/store/{col}/{id}", (Func<string, string, JsonObject, DocStore, JsonObject>)((string col, string id, JsonObject doc, DocStore s) => s.Patch(col, id, doc)));
		api.MapDelete65("/store/{col}/{id}", (Func<string, string, DocStore, object>)((string col, string id, DocStore s) => new
		{
			deleted = s.Delete(col, id)
		}));
		api.MapGet66("/settings", (Func<SettingsService, JsonObject>)((SettingsService s) => s.Get()));
		api.MapPatch67("/settings", (Func<JsonObject, SettingsService, JsonObject>)((JsonObject patch, SettingsService s) => s.Patch(patch)));
		api.MapPost68("/settings/reset", (Func<SettingsService, JsonObject>)((SettingsService s) => s.Reset()));
		api.MapGet69("/secrets", (Func<SecretStore, object>)((SecretStore s) => (from k in s.Keys()
			select new
			{
				key = k,
				set = true
			}).ToList()));
		api.MapPut70("/secrets/{key}", (Func<string, SecretBody, SecretStore, object>)((string key, SecretBody b, SecretStore s) =>
		{
			s.Set(key, b.Value);
			return new
			{
				ok = true
			};
		}));
		api.MapGet71("/clipboard/state", (Func<ClipboardService, object>)((ClipboardService c) => c.State()));
		api.MapGet72("/clipboard/days", (Func<ClipboardService, List<ClipDay>>)((ClipboardService c) => c.Days()));
		api.MapGet73("/clipboard/day/{date}", (Func<string, ClipboardService, List<ClipEntry>>)((string date, ClipboardService c) => c.Day(date)));
		api.MapDelete74("/clipboard/day/{date}", (Func<string, bool?, ClipboardService, object>)((string date, bool? all, ClipboardService c) => new
		{
			removed = c.ClearDay(date, all == true)
		}));
		api.MapGet75("/clipboard/pinned", (Func<ClipboardService, List<ClipGroup>>)((ClipboardService c) => c.Pinned()));
		api.MapGet76("/clipboard/search", (Func<string, string, ClipboardService, List<ClipGroup>>)((string? q, string? kind, ClipboardService c) => c.Search(q, kind)));
		api.MapGet77("/clipboard/image/{date}/{id}", (Func<string, string, ClipboardService, IResult>)((string date, string id, ClipboardService c) => Results.File(c.ImagePath(date, id), "image/png")));
		api.MapPost78("/clipboard/{date}/{id}/copy", (Func<string, string, ClipboardService, object>)((string date, string id, ClipboardService c) => new
		{
			by = c.Copy(date, id)
		}));
		api.MapPost79("/clipboard/ingest", (Func<ClipIngestBody, ClipboardService, object>)((ClipIngestBody b, ClipboardService c) =>
		{
			c.Ingest(b.Kind, b.Text, b.Files, string.IsNullOrEmpty(b.Png) ? null : Convert.FromBase64String(b.Png));
			return new
			{
				ok = true
			};
		}));
		api.MapGet51("/clipboard/caret", (Func<object>)(() => ClipPopup.Caret()));
		api.MapGet80("/clipboard/{date}/{id}/text", (Func<string, string, ClipboardService, Task<object>>)(async (string date, string id, ClipboardService c) => new
		{
			text = await c.ImageText(date, id)
		}));
		api.MapPost81("/clipboard/{date}/{id}/paste", (Func<string, string, long?, ClipboardService, Task<object>>)(async (string date, string id, long? hwnd, ClipboardService c) =>
		{
			string by = c.Copy(date, id);
			bool flag = by == "backend";
			bool flag2 = flag;
			if (flag2)
			{
				flag2 = await ClipPopup.Paste(hwnd.GetValueOrDefault());
			}
			bool pasted = flag2;
			return new { by, pasted };
		}));
		api.MapPost82("/clipboard/paste", (Func<long?, Task<object>>)(async (long? hwnd) => new
		{
			pasted = await ClipPopup.Paste(hwnd.GetValueOrDefault())
		}));
		api.MapPatch83("/clipboard/{date}/{id}", (Func<string, string, PinBody, ClipboardService, ClipEntry>)((string date, string id, PinBody b, ClipboardService c) => c.SetPinned(date, id, b.Pinned)));
		api.MapDelete84("/clipboard/{date}/{id}", (Func<string, string, ClipboardService, object>)((string date, string id, ClipboardService c) => new
		{
			deleted = c.Delete(date, id)
		}));
		api.MapGet85("/phoneclip", (Func<PhoneClipService, object>)((PhoneClipService p) => p.State()));
		api.MapPost86("/phoneclip/pair", (Func<PhoneClipService, object>)((PhoneClipService p) => p.Pair()));
		api.MapDelete87("/phoneclip/pair", (Func<PhoneClipService, object>)((PhoneClipService p) => p.CancelPair()));
		api.MapPatch88("/phoneclip/devices/{id}", (Func<string, PhoneRenameBody, PhoneClipService, object>)((string id, PhoneRenameBody b, PhoneClipService p) => p.Rename(id, b.Name)));
		api.MapDelete89("/phoneclip/devices/{id}", (Func<string, PhoneClipService, object>)((string id, PhoneClipService p) => p.Revoke(id)));
		api.MapPost90("/phoneclip/firewall", (Func<PhoneClipService, Task<object>>)((PhoneClipService p) => p.AllowFirewall()));
		api.MapGet91("/remote", (Func<RemoteService, object>)((RemoteService r) => r.State()));
		api.MapPost92("/remote/pair", (Func<RemoteService, object>)((RemoteService r) => r.Pair()));
		api.MapDelete93("/remote/pair", (Func<RemoteService, object>)((RemoteService r) => r.CancelPair()));
		api.MapPatch94("/remote/devices/{id}", (Func<string, PhoneRenameBody, RemoteService, object>)((string id, PhoneRenameBody b, RemoteService r) => r.Rename(id, b.Name)));
		api.MapDelete95("/remote/devices/{id}", (Func<string, RemoteService, object>)((string id, RemoteService r) => r.Revoke(id)));
		api.MapPost92("/remote/disconnect", (Func<RemoteService, object>)((RemoteService r) => r.DisconnectAll()));
		api.MapPost92("/remote/cancel-shutdown", (Func<RemoteService, object>)((RemoteService r) => r.CancelShutdown()));
		api.MapPost96("/remote/firewall", (Func<RemoteService, Task<object>>)((RemoteService r) => r.AllowFirewall()));
		api.MapGet97("/tablet", (Func<TabletService, object>)((TabletService t) => t.State()));
		api.MapPost98("/tablet/pair", (Func<TabletService, object>)((TabletService t) => t.Pair()));
		api.MapDelete99("/tablet/pair", (Func<TabletService, object>)((TabletService t) => t.CancelPair()));
		api.MapPatch100("/tablet/devices/{id}", (Func<string, PhoneRenameBody, TabletService, object>)((string id, PhoneRenameBody b, TabletService t) => t.Rename(id, b.Name)));
		api.MapDelete101("/tablet/devices/{id}", (Func<string, TabletService, object>)((string id, TabletService t) => t.Revoke(id)));
		api.MapPost98("/tablet/disconnect", (Func<TabletService, object>)((TabletService t) => t.DisconnectAll()));
		api.MapPost102("/tablet/firewall", (Func<TabletService, Task<object>>)((TabletService t) => t.AllowFirewall()));
		api.MapPost102("/tablet/display-driver", (Func<TabletService, Task<object>>)((TabletService t) => t.InstallDisplayDriver()));
		api.MapGet103("/hotkeys", (Func<HotkeyService, object>)((HotkeyService h) => new
		{
			active = h.Active,
			conflicts = h.Conflicts()
		}));
		api.MapGet104("/hotkeys/extra", (Func<HotkeyService, List<object>>)((HotkeyService h) => h.ExtraList()));
		api.MapPost105("/hotkeys/fire", (Func<HotkeyFireBody, HotkeyService, object>)((HotkeyFireBody b, HotkeyService h) =>
		{
			h.Fire(b.Id, b.Down);
			return new
			{
				ok = true
			};
		}));
		api.MapPost106("/hotkeys/record", (Func<RecordBody, HotkeyService, object>)((RecordBody b, HotkeyService h) =>
		{
			h.Record(b.On);
			return new
			{
				ok = true
			};
		}));
		KeyStatsService.Map(api);
		ScreenTimeService.Map(api);
		AudiobookService.Map(api);
		api.MapPost107("/desk/layer", (Func<DeskLayerBody, object>)((DeskLayerBody b) => DesktopLayer.Set(b.Hwnd, b.Layer)));
		api.MapPost108("/desk/place", (Func<DeskPlaceBody, object>)((DeskPlaceBody b) => DesktopLayer.Place(b.Hwnd, b.X, b.Y, b.W, b.H)));
		api.MapGet51("/desk/icons", (Func<object>)(() => DesktopLayer.Icons()));
		api.MapGet109("/desk/wallpaper", (Func<WallpaperInfo>)(() => DesktopWallpaper.Info()));
		api.MapPost110("/desk/input", (Func<DeskInputBody, DeskInput, object>)((DeskInputBody b, DeskInput d) => d.SetWindows(b.Hwnds ?? Array.Empty<long>())));
		api.MapPost111("/desk/repaint", (Func<object>)(() =>
		{
			DesktopLayer.Repaint();
			return new
			{
				ok = true
			};
		}));
		api.MapGet112("/shell/monitors", (Func<List<MonitorInfo>>)(() => DesktopShortcut.Monitors()));
		api.MapPost113("/shell/desktop-shortcut", (Func<ShortcutBody, ShortcutResult>)((ShortcutBody b) => DesktopShortcut.Create(b.Name, b.Target, b.Args, b.WorkDir, b.Icon, b.Monitor)));
		api.MapGet114("/fs/icon", (Func<string, int?, IconService, HttpContext, Task<IResult>>)(async (string path, int? size, IconService icons, HttpContext ctx) =>
		{
			byte[] png = await icons.Get(path, size ?? 32);
			if (png == null)
			{
				return Results.NotFound();
			}
			ctx.Response.Headers.CacheControl = "private, max-age=3600";
			return Results.Bytes(png, "image/png");
		}));
		api.MapGet114("/fs/thumb", (Func<string, int?, IconService, HttpContext, Task<IResult>>)(async (string path, int? size, IconService icons, HttpContext ctx) =>
		{
			path = FileSystemService.CheckPath(path);
			ctx.Response.Headers.CacheControl = "private, max-age=3600";
			(byte[], string)? tuple = CoverArt.Read(path);
			if (tuple.HasValue)
			{
				(byte[], string) art = tuple.GetValueOrDefault();
				return Results.Bytes(art.Item1, art.Item2);
			}
			byte[] png = await icons.Thumbnail(path, Math.Clamp(size ?? 256, 32, 512));
			return (png == null) ? Results.NotFound() : Results.Bytes(png, "image/png");
		}));
		api.MapGet115("/screen/capture", (Func<int, int, int, int, IResult>)((int x, int y, int w, int h) => Results.Bytes(ScreenCapture.Capture(x, y, w, h), "application/octet-stream")));
		api.MapGet116("/sys/static", (Func<bool?, SystemInfoService, object>)((bool? refresh, SystemInfoService s) => s.Static(refresh == true)));
		api.MapGet117("/sys/stats", (Func<SystemInfoService, object>)((SystemInfoService s) => s.Latest ?? s.Sample()));
		api.MapGet117("/sys/devices", (Func<SystemInfoService, object>)((SystemInfoService s) => s.Devices()));
		api.MapGet118("/sys/processes", (Func<SystemInfoService, IOrderedEnumerable<ProcInfo>>)((SystemInfoService s) => from p in s.Processes()
			orderby p.Memory descending
			select p));
		api.MapPost119("/sys/kill", (Func<PidsBody, BoosterService, object>)((PidsBody b, BoosterService bs) => new
		{
			killed = bs.Kill(b.Pids.Select((int p) => p.ToString()))
		}));
		api.MapGet120("/fs/drives", (Func<FileSystemService, object>)((FileSystemService fs) => fs.Drives()));
		api.MapGet121("/fs/places", (Func<FileSystemService, CloudService, object>)((FileSystemService fs, CloudService c) => new
		{
			places = fs.Places(),
			clouds = c.LocalFolders()
		}));
		api.MapGet122("/fs/list", (Func<string, bool?, FileSystemService, object>)((string path, bool? hidden, FileSystemService fs) => fs.List(path, hidden == true)));
		api.MapGet123("/fs/info", (Func<string, FileSystemService, object>)((string path, FileSystemService fs) => fs.Info(path)));
		api.MapGet124("/fs/foldersize", (Func<string, FileSystemService, HttpContext, object>)((string path, FileSystemService fs, HttpContext ctx) => fs.FolderSize(path, ctx.RequestAborted)));
		api.MapGet125("/fs/search", (Func<string, string, string, int?, FileSystemService, HttpContext, object>)((string root, string? q, string? content, int? limit, FileSystemService fs, HttpContext ctx) => fs.Search(root, q ?? "", content, Math.Clamp(limit ?? 500, 1, 5000), ctx.RequestAborted)));
		api.MapGet126("/fs/read", (Func<string, long?, FileSystemService, object>)((string path, long? max, FileSystemService fs) => fs.ReadText(path, Math.Clamp(max ?? 20971520, 1024L, 104857600L))));
		api.MapPost127("/fs/write", (Func<TextBody, FileSystemService, object>)((TextBody b, FileSystemService fs) => fs.WriteText(b.Path, b.Text, b.Encoding)));
		api.MapGet128("/fs/bytes", (Func<string, long?, int?, FileSystemService, object>)((string path, long? offset, int? length, FileSystemService fs) => fs.ReadBytes(path, offset.GetValueOrDefault(), length ?? 4096)));
		api.MapGet123("/fs/zip", (Func<string, FileSystemService, object>)((string path, FileSystemService fs) => fs.ZipEntries(path)));
		api.MapPost129("/fs/mkdir", (Func<PathBody, FileSystemService, object>)((PathBody b, FileSystemService fs) =>
		{
			fs.Mkdir(b.Path);
			return new
			{
				path = b.Path
			};
		}));
		api.MapPost129("/fs/newfile", (Func<PathBody, FileSystemService, object>)((PathBody b, FileSystemService fs) => new
		{
			path = fs.NewFile(b.Path)
		}));
		api.MapPost129("/fs/rename", (Func<PathBody, FileSystemService, object>)((PathBody b, FileSystemService fs) => new
		{
			path = fs.Rename(b.Path, b.NewName ?? "")
		}));
		api.MapPost130("/fs/delete", (Func<PathsBody, FileSystemService, object>)((PathsBody b, FileSystemService fs) =>
		{
			fs.Delete(b.Paths, b.Permanent);
			return new
			{
				ok = true
			};
		}));
		api.MapPost130("/fs/copy", (Func<PathsBody, FileSystemService, object>)((PathsBody b, FileSystemService fs) => new
		{
			paths = fs.CopyMove(b.Paths, b.Dest ?? throw new ApiException("Не указана папка назначения"), b.Move)
		}));
		api.MapGet131("/media", (Func<string, IResult>)((string path) =>
		{
			string text = FileSystemService.CheckPath(path);
			if (!File.Exists(text))
			{
				return Results.NotFound();
			}
			if (!new FileExtensionContentTypeProvider().TryGetContentType(text, out string contentType))
			{
				contentType = Path.GetExtension(text).ToLowerInvariant() switch
				{
					".mkv" => "video/x-matroska", 
					".flac" => "audio/flac", 
					".opus" => "audio/ogg", 
					".m4a" => "audio/mp4", 
					_ => "application/octet-stream", 
				};
			}
			return TypedResults.PhysicalFile(text, contentType, null, null, null, enableRangeProcessing: true);
		}));
		api.MapPost132("/fs/open", (Func<PathBody, object>)((PathBody b) =>
		{
			Shell.Open(FileSystemService.CheckPath(b.Path));
			return new
			{
				ok = true
			};
		}));
		api.MapPost129("/fs/reveal", (Func<PathBody, FileSystemService, object>)((PathBody b, FileSystemService fs) =>
		{
			fs.Reveal(b.Path);
			return new
			{
				ok = true
			};
		}));
		api.MapPost133("/tools/hash", (Func<PathBody, FileToolsService, HttpContext, Task<object>>)((PathBody b, FileToolsService t, HttpContext ctx) => t.Hash(b.Path, ctx.RequestAborted)));
		api.MapPost134("/tools/rename/preview", (Func<FileToolsService.RenameRequest, FileToolsService, List<object>>)((FileToolsService.RenameRequest r, FileToolsService t) => t.RenamePreview(r)));
		api.MapPost135("/tools/rename/apply", (Func<List<FileToolsService.RenameItem>, FileToolsService, object>)((List<FileToolsService.RenameItem> items, FileToolsService t) => t.RenameApply(items)));
		api.MapPost136("/tools/zip", (Func<ZipBody, FileToolsService, object>)((ZipBody b, FileToolsService t) => new
		{
			path = t.Zip(b.Paths, b.Dest)
		}));
		api.MapPost137("/tools/unzip", (Func<UnzipBody, FileToolsService, object>)((UnzipBody b, FileToolsService t) => new
		{
			path = t.Unzip(b.Path, b.Dest)
		}));
		api.MapPost138("/tools/split", (Func<SplitBody, FileToolsService, object>)((SplitBody b, FileToolsService t) => t.Split(b.Path, b.PartMb)));
		api.MapPost137("/tools/join", (Func<UnzipBody, FileToolsService, object>)((UnzipBody b, FileToolsService t) => new
		{
			path = t.Join(b.Path, b.Dest)
		}));
		api.MapPost139("/calc", (Func<CalcBody, CalculatorService, Task<CalcResult>>)((CalcBody b, CalculatorService c) => c.Evaluate(b.Expr, b.Degrees)));
		api.MapGet140("/calc/vars", (Func<CalculatorService, Dictionary<string, double>>)((CalculatorService c) => c.Variables()));
		api.MapDelete141("/calc/vars", (Func<CalculatorService, object>)((CalculatorService c) =>
		{
			c.ClearVariables();
			return new
			{
				ok = true
			};
		}));
		api.MapGet142("/currency/names", (Func<CurrencyService, HttpContext, Task<JsonObject>>)((CurrencyService c, HttpContext ctx) => c.Names(ctx.RequestAborted)));
		api.MapGet143("/currency/rates", (Func<string, CurrencyService, HttpContext, Task<object>>)(async (string? @base, CurrencyService c, HttpContext ctx) =>
		{
			var (date, rates, offline) = await c.Rates(@base ?? "usd", ctx.RequestAborted);
			return new
			{
				@base = (@base ?? "usd").ToLowerInvariant(),
				date = date,
				offline = offline,
				rates = rates
			};
		}));
		api.MapGet144("/currency/convert", (Func<string, string, double?, CurrencyService, HttpContext, Task<object>>)(async (string from, string to, double? amount, CurrencyService c, HttpContext ctx) =>
		{
			double rate = (await c.Rate(from, to, ctx.RequestAborted)) ?? throw new ApiException("Курс не найден");
			return new
			{
				from = from,
				to = to,
				rate = rate,
				amount = (amount ?? 1.0),
				result = (amount ?? 1.0) * rate
			};
		}));
		api.MapGet145("/currency/history", (Func<string, string, int?, CurrencyService, HttpContext, Task<List<object>>>)((string from, string to, int? days, CurrencyService c, HttpContext ctx) => c.History(from, to, days ?? 30, ctx.RequestAborted)));
		api.MapGet146("/weather", (Func<double, double, bool?, WeatherService, HttpContext, Task<JsonObject>>)((double lat, double lon, bool? force, WeatherService w, HttpContext ctx) => w.Forecast(lat, lon, force == true, ctx.RequestAborted)));
		api.MapGet147("/weather/search", (Func<string, int?, WeatherService, HttpContext, Task<List<object>>>)((string q, int? count, WeatherService w, HttpContext ctx) => w.Search(q, count ?? 10, ctx.RequestAborted)));
		api.MapGet148("/weather/locate", (Func<bool?, WeatherService, HttpContext, Task<JsonObject>>)((bool? force, WeatherService w, HttpContext ctx) => w.Locate(force == true, ctx.RequestAborted)));
		api.MapPost149("/translate", (Func<TranslateBody, TranslateService, HttpContext, Task<object>>)((TranslateBody b, TranslateService t, HttpContext ctx) => t.Translate(b.Text, b.From ?? "auto", b.To, ctx.RequestAborted)));
		api.MapGet51("/ocr/languages", (Func<object>)(() => ScreenOcrService.Languages()));
		api.MapPost150("/ocr/translate", (Func<JsonNode, ScreenOcrService, HttpContext, Task<object>>)((JsonNode b, ScreenOcrService o, HttpContext ctx) => o.Translate(((int?)b["x"]).GetValueOrDefault(), ((int?)b["y"]).GetValueOrDefault(), ((int?)b["w"]).GetValueOrDefault(), ((int?)b["h"]).GetValueOrDefault(), (string?)b["from"], ((string?)b["to"]) ?? "ru", (string?)b["session"], ctx.RequestAborted)));
		api.MapPost150("/ocr/image", (Func<JsonNode, ScreenOcrService, HttpContext, Task<object>>)((JsonNode b, ScreenOcrService o, HttpContext ctx) =>
		{
			string text = (string?)b["path"];
			return o.TranslateImage((text != null && text.Length > 0) ? File.ReadAllBytes(FileSystemService.CheckPath(text)) : Convert.FromBase64String((((string?)b["image"]) ?? "").Split(',').Last()), (string?)b["from"], ((string?)b["to"]) ?? "ru", ctx.RequestAborted);
		}));
		api.MapGet151("/translate/tts", (Func<string, string, TranslateService, HttpContext, Task<IResult>>)(async (string text, string lang, TranslateService t, HttpContext ctx) => Results.Bytes(await t.Speak(text, lang, ctx.RequestAborted), "audio/mpeg")));
		api.MapGet152("/timers", (Func<SchedulerService, List<TimerItem>>)((SchedulerService s) => s.Timers()));
		api.MapPut153("/timers/{id}", (Func<string, TimerItem, SchedulerService, TimerItem>)((string id, TimerItem t, SchedulerService s) =>
		{
			t.Id = id;
			return s.UpsertTimer(t);
		}));
		api.MapPost154("/timers/quick", (Func<QuickTimerBody, SchedulerService, TimerItem>)((QuickTimerBody b, SchedulerService s) => s.QuickTimer(b.Spec, b.Label)));
		api.MapPost155("/timers/{id}/{cmd}", (Func<string, string, SchedulerService, TimerItem>)((string id, string cmd, SchedulerService s) => s.TimerCommand(id, cmd)));
		api.MapDelete156("/timers/{id}", (Func<string, SchedulerService, object>)((string id, SchedulerService s) =>
		{
			s.DeleteTimer(id);
			return new
			{
				ok = true
			};
		}));
		api.MapGet157("/alarms", (Func<SchedulerService, List<AlarmItem>>)((SchedulerService s) => s.Alarms()));
		api.MapPut158("/alarms/{id}", (Func<string, AlarmItem, SchedulerService, AlarmItem>)((string id, AlarmItem a, SchedulerService s) =>
		{
			a.Id = id;
			return s.UpsertAlarm(a);
		}));
		api.MapDelete156("/alarms/{id}", (Func<string, SchedulerService, object>)((string id, SchedulerService s) =>
		{
			s.DeleteAlarm(id);
			return new
			{
				ok = true
			};
		}));
		api.MapGet159("/stopwatches", (Func<SchedulerService, object>)((SchedulerService s) => new
		{
			now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
			items = s.Stopwatches()
		}));
		api.MapPut160("/stopwatches/{id}", (Func<string, StopwatchItem, SchedulerService, StopwatchItem>)((string id, StopwatchItem sw, SchedulerService s) =>
		{
			sw.Id = id;
			return s.UpsertStopwatch(sw);
		}));
		api.MapPost161("/stopwatches/{id}/{cmd}", (Func<string, string, SchedulerService, StopwatchItem>)((string id, string cmd, SchedulerService s) => s.StopwatchCommand(id, cmd)));
		api.MapDelete156("/stopwatches/{id}", (Func<string, SchedulerService, object>)((string id, SchedulerService s) =>
		{
			s.DeleteStopwatch(id);
			return new
			{
				ok = true
			};
		}));
		api.MapGet162("/actions/types", (Func<string[]>)(() => ActionRunner.Types));
		api.MapPost163("/actions/run", (Func<ActionBody, ActionRunner, Task<object>>)(async (ActionBody b, ActionRunner r) => new
		{
			result = await r.Run(b.Action, b.Source ?? "OmniDesk")
		}));
		api.MapGet164("/booster/plans", (Func<BoosterService, List<PowerPlan>>)((BoosterService b) => b.PowerPlans()));
		api.MapPost165("/booster/plan", (Func<PlanBody, BoosterService, List<PowerPlan>>)((PlanBody p, BoosterService b) =>
		{
			b.SetPowerPlan(p.Guid);
			return b.PowerPlans();
		}));
		api.MapPost166("/booster/ultimate", (Func<BoosterService, object>)((BoosterService b) => new
		{
			guid = b.AddUltimatePlan()
		}));
		api.MapGet167("/booster/state", (Func<BoosterService, object>)((BoosterService b) => b.State()));
		api.MapPost166("/booster/boost", (Func<BoosterService, object>)((BoosterService b) => b.Boost()));
		api.MapPost166("/booster/restore", (Func<BoosterService, object>)((BoosterService b) => b.Restore()));
		api.MapGet167("/booster/candidates", (Func<BoosterService, object>)((BoosterService b) => b.Candidates()));
		api.MapPost168("/booster/trim", (Func<BoosterService, TrimResult>)((BoosterService b) => b.TrimMemory()));
		api.MapPost169("/booster/kill", (Func<NamesBody, BoosterService, object>)((NamesBody n, BoosterService b) => new
		{
			killed = b.Kill(n.Names)
		}));
		api.MapPost170("/booster/priority", (Func<PriorityBody, BoosterService, object>)((PriorityBody p, BoosterService b) =>
		{
			b.SetPriority(p.Pid, p.Level);
			return new
			{
				ok = true
			};
		}));
		api.MapPost171("/gb/legacy-unseal", (Func<UnsealBody, GameBoosterImport, object>)((UnsealBody b, GameBoosterImport g) => new
		{
			values = g.Unseal(b.Values)
		}));
		api.MapGet172("/awake", (Func<KeepAwakeService, object>)((KeepAwakeService a) => a.State()));
		api.MapPost173("/awake", (Func<AwakeBody, KeepAwakeService, object>)((AwakeBody b, KeepAwakeService a) =>
		{
			if (b.Enabled)
			{
				a.Enable(b.KeepDisplay, b.Minutes);
			}
			else
			{
				a.Disable();
			}
			return a.State();
		}));
		api.MapPost174("/awake/toggle", (Func<KeepAwakeService, object>)((KeepAwakeService a) =>
		{
			a.Toggle();
			return a.State();
		}));
		api.MapGet175("/streamer", (Func<StreamerService, object>)((StreamerService st) => st.State()));
		api.MapGet175("/streamer/probe", (Func<StreamerService, object>)((StreamerService st) => st.Probe()));
		api.MapPost176("/streamer", (Func<StreamerBody, StreamerService, object>)((StreamerBody b, StreamerService st) => st.Set(b.On)));
		api.MapPost177("/streamer/toggle", (Func<StreamerService, object>)((StreamerService st) => st.Toggle()));
		api.MapGet178("/clicker", (Func<AutoClickerService, object>)((AutoClickerService c) => c.Overview()));
		api.MapPut179("/clicker/config", (Func<ClickerConfig, AutoClickerService, ClickerConfig>)((ClickerConfig cfg, AutoClickerService c) => c.SaveConfig(cfg)));
		api.MapPost180("/clicker/start", (Func<AutoClickerService, object>)((AutoClickerService c) => c.StartClicker()));
		api.MapPost180("/clicker/stop", (Func<AutoClickerService, object>)((AutoClickerService c) => c.StopAll()));
		api.MapPost180("/clicker/toggle", (Func<AutoClickerService, object>)((AutoClickerService c) => c.ToggleClicker()));
		api.MapPost181("/clicker/pick", (Func<AutoClickerService, HttpContext, Task<object>>)(async (AutoClickerService c, HttpContext ctx) => new
		{
			point = await c.PickPoint(ctx.RequestAborted)
		}));
		api.MapGet182("/macros", (Func<AutoClickerService, List<JsonObject>>)((AutoClickerService c) => c.Macros()));
		api.MapPut183("/macros/{id}", (Func<string, Macro, AutoClickerService, Macro>)((string id, Macro m, AutoClickerService c) => c.SaveMacro(id, m)));
		api.MapDelete184("/macros/{id}", (Func<string, AutoClickerService, object>)((string id, AutoClickerService c) => new
		{
			deleted = c.DeleteMacro(id)
		}));
		api.MapPost185("/macros/{id}/play", (Func<string, AutoClickerService, object>)((string id, AutoClickerService c) => c.PlayMacro(id)));
		api.MapPost186("/macros/record/start", (Func<RecordOptions, AutoClickerService, object>)((RecordOptions o, AutoClickerService c) => c.StartRecording(o)));
		api.MapPost187("/macros/record/stop", (Func<RecordStopBody, AutoClickerService, object>)((RecordStopBody b, AutoClickerService c) => new
		{
			macro = c.StopRecording(b.DropLastClick)
		}));
		api.MapPost188("/projects/detect", (Func<PathBody, ProjectsService, object>)((PathBody b, ProjectsService p) => p.Detect(b.Path)));
		api.MapGet189("/projects/ides", (Func<bool?, ProjectsService, List<IdeInfo>>)((bool? refresh, ProjectsService p) => p.Ides(refresh == true)));
		api.MapPost190("/projects/open", (Func<OpenInBody, ProjectsService, object>)((OpenInBody b, ProjectsService p) =>
		{
			p.OpenIn(b.Path, b.Target);
			return new
			{
				ok = true
			};
		}));
		api.MapGet191("/projects/git", (Func<string, ProjectsService, object>)((string path, ProjectsService p) => p.Git(path)));
		api.MapPost192("/projects/{id}/start", (Func<string, CommandBody, ProjectsService, RunInfo>)((string id, CommandBody b, ProjectsService p) => p.Start(id, b.Command)));
		api.MapPost193("/projects/{id}/stop", (Func<string, ProcessRunner, object>)((string id, ProcessRunner r) =>
		{
			r.StopProject(id);
			return new
			{
				ok = true
			};
		}));
		api.MapGet194("/runs", (Func<ProcessRunner, List<RunInfo>>)((ProcessRunner r) => r.List()));
		api.MapPost195("/runs/adhoc", (Func<AdhocBody, ProcessRunner, RunInfo>)((AdhocBody b, ProcessRunner r) => r.Start("", b.Name ?? "Команда", b.Name ?? "cmd", b.Cmd, FileSystemService.CheckPath(b.Cwd))));
		api.MapGet196("/runs/{id}/output", (Func<string, ProcessRunner, List<object>>)((string id, ProcessRunner r) => r.Output(id)));
		api.MapPost193("/runs/{id}/stop", (Func<string, ProcessRunner, object>)((string id, ProcessRunner r) =>
		{
			r.Stop(id);
			return new
			{
				ok = true
			};
		}));
		api.MapPost197("/runs/{id}/input", (Func<string, InputBody, ProcessRunner, object>)((string id, InputBody b, ProcessRunner r) =>
		{
			r.Input(id, b.Text);
			return new
			{
				ok = true
			};
		}));
		api.MapDelete198("/runs/{id}", (Func<string, ProcessRunner, object>)((string id, ProcessRunner r) =>
		{
			r.Remove(id);
			return new
			{
				ok = true
			};
		}));
		api.MapGet199("/cloud/local", (Func<CloudService, object>)((CloudService c) => c.LocalFolders()));
		api.MapGet199("/cloud/status", (Func<CloudService, object>)((CloudService c) => c.Status()));
		api.MapPut200("/cloud/{p}/token", (Func<string, TokenBody, CloudService, object>)((string p, TokenBody b, CloudService c) =>
		{
			c.SetToken(p, b.Token);
			return c.Status();
		}));
		api.MapPut201("/cloud/{p}/auth", (Func<string, CloudAuthBody, CloudService, object>)((string p, CloudAuthBody b, CloudService c) =>
		{
			c.SetAuth(p, b.Access, b.Refresh, b.ExpiresIn, b.ClientId, b.ClientSecret);
			return c.Status();
		}));
		api.MapGet202("/cloud/{p}/list", (Func<string, string, CloudService, HttpContext, Task<object>>)((string p, string? path, CloudService c, HttpContext ctx) => c.List(p, path, ctx.RequestAborted)));
		api.MapGet203("/cloud/{p}/quota", (Func<string, CloudService, HttpContext, Task<object>>)((string p, CloudService c, HttpContext ctx) => c.Quota(p, ctx.RequestAborted)));
		api.MapPost204("/cloud/{p}/download", (Func<string, CloudDownloadBody, CloudService, HttpContext, Task<object>>)(async (string p, CloudDownloadBody b, CloudService c, HttpContext ctx) => new
		{
			path = await c.Download(p, b.Id, b.Name, b.Dest, ctx.RequestAborted)
		}));
		api.MapPost205("/cloud/{p}/upload", (Func<string, CloudUploadBody, CloudService, HttpContext, Task<object>>)((string p, CloudUploadBody b, CloudService c, HttpContext ctx) => c.Upload(p, b.Path, b.Folder, ctx.RequestAborted)));
		api.MapPost206("/cloud/{p}/delete", (Func<string, CloudIdBody, CloudService, HttpContext, Task<object>>)((string p, CloudIdBody b, CloudService c, HttpContext ctx) => c.Delete(p, b.Id, ctx.RequestAborted)));
		api.MapPost207("/cloud/{p}/rename", (Func<string, CloudRenameBody, CloudService, HttpContext, Task<object>>)((string p, CloudRenameBody b, CloudService c, HttpContext ctx) => c.Rename(p, b.Id, b.Name, ctx.RequestAborted)));
		api.MapPost207("/cloud/{p}/copy", (Func<string, CloudRenameBody, CloudService, HttpContext, Task<object>>)((string p, CloudRenameBody b, CloudService c, HttpContext ctx) => c.Copy(p, b.Id, b.Name, ctx.RequestAborted)));
		api.MapPost208("/cloud/{p}/mkdir", (Func<string, CloudFolderBody, CloudService, HttpContext, Task<object>>)((string p, CloudFolderBody b, CloudService c, HttpContext ctx) => c.CreateFolder(p, b.Parent, b.Name, ctx.RequestAborted)));
		api.MapGet209("/ai/status", (Func<AiService, object>)((AiService a) => a.Status()));
		api.MapPut210("/ai/{p}/key", (Func<string, TokenBody, AiService, object>)((string p, TokenBody b, AiService a) =>
		{
			a.SetKey(p, b.Token);
			return a.Status();
		}));
		api.MapGet211("/ai/models", (Func<string, AiService, HttpContext, Task<List<string>>>)((string? provider, AiService a, HttpContext ctx) => a.Models(provider, ctx.RequestAborted)));
		api.MapGet212("/localai", (Func<LocalModels, HttpContext, Task<object>>)((LocalModels l, HttpContext ctx) => l.State(ctx.RequestAborted)));
		api.MapPost213("/localai/pull", (Func<JsonObject, LocalModels, object>)((JsonObject b, LocalModels l) => l.StartPull(((string?)b["name"]) ?? "")));
		api.MapPost213("/localai/pull/cancel", (Func<JsonObject, LocalModels, object>)((JsonObject b, LocalModels l) => l.CancelPull(((string?)b["name"]) ?? "")));
		api.MapPost214("/localai/delete", (Func<JsonObject, LocalModels, HttpContext, Task<object>>)((JsonObject b, LocalModels l, HttpContext ctx) => l.Delete(((string?)b["name"]) ?? "", ctx.RequestAborted)));
		api.MapPost215("/localai/install-ollama", (Func<LocalModels, object>)((LocalModels l) => l.InstallOllama()));
		api.MapPost214("/localai/models-dir", (Func<JsonObject, LocalModels, HttpContext, Task<object>>)((JsonObject b, LocalModels l, HttpContext ctx) => l.SetModelsDir((string?)b["path"], ctx.RequestAborted)));
		api.MapPost213("/localai/import", (Func<JsonObject, LocalModels, object>)((JsonObject b, LocalModels l) => l.Import(((string?)b["path"]) ?? "")));
		api.MapGet216("/region", (Func<RegionService, object>)((RegionService r) => new
		{
			current = r.Current,
			countries = RegionService.Countries()
		}));
		api.MapPost217("/region/detect", (Func<RegionService, Task<object>>)(async (RegionService r) => new
		{
			current = await r.Detect(),
			countries = RegionService.Countries()
		}));
		api.MapPost218("/region", (Func<JsonObject, RegionService, SettingsService, EventHub, object>)((JsonObject b, RegionService r, SettingsService st, EventHub hub) =>
		{
			string text = (((string?)b["country"]) ?? "").Trim().ToUpperInvariant();
			if (text.Length != 0 && text.Length != 2)
			{
				throw new ApiException("Неверный код страны");
			}
			st.Patch(new JsonObject { ["region"] = new JsonObject { ["country"] = text } });
			hub.Publish("region.changed", r.Current);
			return new
			{
				current = r.Current,
				countries = RegionService.Countries()
			};
		}));
		api.MapPost15("/audio/fix-defaults", (Func<AudioEngine, object>)((AudioEngine e) => new
		{
			changed = DefaultDevices.Fix(e.Enumerator),
			defaults = DefaultDevices.Check(e.Enumerator)
		}));
		api.MapGet219("/tts/voices", (Func<string, TtsService, HttpContext, Task<object>>)((string lang, TtsService t, HttpContext ctx) => t.Voices(lang, ctx.RequestAborted)));
		api.MapPost220("/tts/piper/install", (Func<TtsService, object>)((TtsService t) => t.InstallPiper()));
		api.MapPost221("/tts/voices/{key}/download", (Func<string, TtsService, HttpContext, Task<object>>)((string key, TtsService t, HttpContext ctx) => t.DownloadVoice(key, ctx.RequestAborted)));
		api.MapDelete222("/tts/voices/{key}", (Func<string, TtsService, object>)((string key, TtsService t) => t.DeleteVoice(key)));
		api.MapGet223("/tts/preview", (Func<string, string, string, double?, double?, string, TtsService, HttpContext, Task<IResult>>)(async (string lang, string? engine, string? voice, double? rate, double? volume, string? text, TtsService t, HttpContext ctx) => Results.File(await t.PreviewWav(lang, new TtsService.Options(engine ?? "auto", voice, rate ?? 1.0, volume ?? 1.0), text, ctx.RequestAborted), "audio/wav")));
		api.MapGet224("/livetr", (Func<LiveTranslate, object>)((LiveTranslate l) => l.State()));
		api.MapPost225("/livetr/config", (Func<JsonObject, LiveTranslate, object>)((JsonObject b, LiveTranslate l) => l.SetConfig(b)));
		api.MapPost225("/livetr/download", (Func<JsonObject, LiveTranslate, object>)((JsonObject b, LiveTranslate l) => l.Download(((string?)b["id"]) ?? "")));
		api.MapPost225("/livetr/start", (Func<JsonObject, LiveTranslate, object>)((JsonObject b, LiveTranslate l) => l.Start(((string?)b["dir"]) ?? "me")));
		api.MapPost226("/livetr/test-file", (Func<JsonObject, LiveTranslate, HttpContext, Task<object>>)((JsonObject b, LiveTranslate l, HttpContext ctx) => l.TestFile(((string?)b["path"]) ?? "", ((string?)b["from"]) ?? "auto", ((string?)b["to"]) ?? "en", ((string?)b["model"]) ?? "", ctx.RequestAborted)));
		api.MapGet227("/livetr/mics", (Func<LiveTranslate, HttpContext, Task<object>>)(async (LiveTranslate l, HttpContext ctx) => await l.ScanMics(ctx.RequestAborted)));
		api.MapGet228("/voicenotes", (Func<VoiceNotes, object>)((VoiceNotes v) => v.State()));
		api.MapPost229("/voicenotes/toggle", (Func<VoiceNotes, object>)((VoiceNotes v) => v.Toggle()));
		api.MapPost229("/voicenotes/start", (Func<VoiceNotes, object>)((VoiceNotes v) => v.Start()));
		api.MapPost229("/voicenotes/stop", (Func<VoiceNotes, object>)((VoiceNotes v) => v.Stop()));
		api.MapPost230("/voicenotes/file", (Func<JsonObject, VoiceNotes, object>)((JsonObject b, VoiceNotes v) => v.FromFile(((string?)b["path"]) ?? "")));
		api.MapPost229("/voicenotes/cancel", (Func<VoiceNotes, object>)((VoiceNotes v) => v.Cancel()));
		api.MapPost230("/voicenotes/config", (Func<JsonObject, VoiceNotes, object>)((JsonObject b, VoiceNotes v) => v.SetConfig(b)));
		api.MapGet231("/voicenotes/mics", (Func<VoiceNotes, HttpContext, Task<object>>)(async (VoiceNotes v, HttpContext ctx) => await v.Mics(ctx.RequestAborted)));
		api.MapGet232("/voicenotes/{id}/audio", (Func<string, VoiceNotes, IResult>)((string id, VoiceNotes v) =>
		{
			if (!Regex.IsMatch(id, "^[A-Za-z0-9_.-]{1,80}$"))
			{
				return Results.NotFound();
			}
			string path = v.AudioPath(id);
			return (!File.Exists(path)) ? Results.NotFound() : Results.File(path, "audio/wav", null, null, null, enableRangeProcessing: true);
		}));
		api.MapPost225("/livetr/stop", (Func<JsonObject, LiveTranslate, object>)((JsonObject b, LiveTranslate l) => l.Stop(((string?)b["dir"]) ?? "all")));
		api.MapPost233("/ai/confirm", (Func<JsonObject, object>)((JsonObject b) =>
		{
			bool value = default;
			return new
			{
				ok = AiTools.Answer(((string?)b["id"]) ?? "", (b["ok"] is JsonValue jsonValue && jsonValue.TryGetValue<bool>(out value)) & value)
			};
		}));
		api.MapGet234("/ai/gemini/keys", (Func<GeminiService, List<object>>)((GeminiService g) => g.List()));
		api.MapPost235("/ai/gemini/keys", (Func<GeminiKeysBody, GeminiService, List<object>>)((GeminiKeysBody b, GeminiService g) => g.Add(b)));
		api.MapPatch236("/ai/gemini/keys/{id}", (Func<string, GeminiKeysBody, GeminiService, List<object>>)((string id, GeminiKeysBody b, GeminiService g) => g.Rename(id, b.Label)));
		api.MapDelete237("/ai/gemini/keys/{id}", (Func<string, GeminiService, List<object>>)((string id, GeminiService g) => g.Remove(id)));
		api.MapPost238("/ai/gemini/check", (Func<GeminiCheckBody, GeminiService, HttpContext, Task<List<object>>>)((GeminiCheckBody b, GeminiService g, HttpContext ctx) => g.Check(b, ctx.RequestAborted)));
		api.MapGet239("/ai/keys/{p}", (Func<string, AiService, List<object>>)((string p, AiService a) => a.Keys(p)));
		api.MapPost240("/ai/keys/{p}", (Func<string, AiKeysBody, AiService, List<object>>)((string p, AiKeysBody b, AiService a) => a.AddKeys(p, b)));
		api.MapPost241("/ai/keys/{p}/order", (Func<string, AiKeyOrderBody, AiService, List<object>>)((string p, AiKeyOrderBody b, AiService a) => a.ReorderKeys(p, b.Ids)));
		api.MapPatch242("/ai/keys/{p}/{id}", (Func<string, string, AiKeyPatchBody, AiService, List<object>>)((string p, string id, AiKeyPatchBody b, AiService a) => a.PatchKey(p, id, b)));
		api.MapDelete243("/ai/keys/{p}/{id}", (Func<string, string, AiService, List<object>>)((string p, string id, AiService a) => a.RemoveKey(p, id)));
		api.MapPost244("/ai/keys/{p}/{id}/test", (Func<string, string, AiService, HttpContext, Task<object>>)((string p, string id, AiService a, HttpContext ctx) => a.TestKey(p, id, ctx.RequestAborted)));
		api.MapPost245("/ai/keys/{p}/{id}/reset", (Func<string, string, AiService, List<object>>)((string p, string id, AiService a) => a.ResetKey(p, id)));
		api.MapPost246("/ai/chat", (Func<ChatRequest, AiService, HttpContext, Task>)(async (ChatRequest req, AiService ai, HttpContext ctx) =>
		{
			ctx.Response.ContentType = "application/x-ndjson; charset=utf-8";
			ctx.Response.Headers.CacheControl = "no-cache";
			try
			{
				await foreach (object ev in ai.Stream(req, ctx.RequestAborted))
				{
					await Line(ev);
				}
				await Line(new
				{
					t = "end"
				});
			}
			catch (OperationCanceledException)
			{
			}
			catch (Exception ex2)
			{
				Log.Error("ИИ чат", ex2);
				try
				{
					await Line(new
					{
						t = "err",
						v = ex2.Message
					});
				}
				catch
				{
				}
			}
			async Task Line(object o)
			{
				await ctx.Response.WriteAsync(JsonSerializer.Serialize(o, Json.Options) + "\n", ctx.RequestAborted);
				await ctx.Response.Body.FlushAsync(ctx.RequestAborted);
			}
		}));
		api.MapPost247("/dup/start", (Func<DuplicateScanner.Options, DuplicateScanner, object>)((DuplicateScanner.Options o, DuplicateScanner d) => d.Start(o)));
		api.MapGet248("/dup/status", (Func<DuplicateScanner, object>)((DuplicateScanner d) => d.Status()));
		api.MapPost249("/dup/cancel", (Func<DuplicateScanner, object>)((DuplicateScanner d) =>
		{
			d.Cancel();
			return new
			{
				ok = true
			};
		}));
		api.MapGet250("/dup/results", (Func<int?, int?, DuplicateScanner, object>)((int? offset, int? limit, DuplicateScanner d) => d.Results(offset.GetValueOrDefault(), Math.Clamp(limit ?? 100, 1, 1000))));
		api.MapPost251("/dup/delete", (Func<PathsBody, DuplicateScanner, FileSystemService, object>)((PathsBody b, DuplicateScanner d, FileSystemService fs) =>
		{
			fs.Delete(b.Paths, b.Permanent);
			d.Forget(b.Paths);
			return new
			{
				ok = true
			};
		}));
		api.MapGet252("/junk/scan", (Func<JunkScanner, HttpContext, object>)((JunkScanner j, HttpContext ctx) => j.Scan(ctx.RequestAborted)));
		api.MapPost253("/junk/clean", (Func<IdsBody, JunkScanner, object>)((IdsBody b, JunkScanner j) => j.Clean(b.Ids)));
		api.MapGet254("/junk/empty", (Func<string, JunkScanner, HttpContext, List<string>>)((string path, JunkScanner j, HttpContext ctx) => j.EmptyFolders(path, ctx.RequestAborted)));
		api.MapPost255("/space/start", (Func<SpaceBody, SpaceMapper, object>)((SpaceBody b, SpaceMapper s) => s.Start(b.Path)));
		api.MapGet256("/space/status", (Func<SpaceMapper, object>)((SpaceMapper s) => s.Status()));
		api.MapPost257("/space/cancel", (Func<SpaceMapper, object>)((SpaceMapper s) =>
		{
			s.Cancel();
			return new
			{
				ok = true
			};
		}));
		api.MapGet258("/space/node", (Func<string, int?, SpaceMapper, object>)((string? path, int? depth, SpaceMapper s) => s.Node(path, depth ?? 2)));
		api.MapGet259("/janitor", (Func<DocStore, object>)((DocStore s) => new
		{
			downloads = Native.Downloads(),
			rules = s.ListAs<JanitorRule>("janitor")
		}));
		api.MapPut260("/janitor/{id}", (Func<string, JanitorRule, DocStore, JanitorRule>)((string id, JanitorRule r, DocStore s) =>
		{
			r.Id = id;
			s.PutAs("janitor", id, r);
			return r;
		}));
		api.MapDelete10("/janitor/{id}", (Func<string, DocStore, object>)((string id, DocStore s) => new
		{
			deleted = s.Delete("janitor", id)
		}));
		api.MapPost261("/janitor/{id}/preview", (Func<string, DocStore, JanitorService, List<object>>)((string id, DocStore s, JanitorService j) => j.Run(s.GetAs<JanitorRule>("janitor", id) ?? throw new ApiException("Правило не найдено", 404), dryRun: true)));
		api.MapPost261("/janitor/{id}/run", (Func<string, DocStore, JanitorService, List<object>>)((string id, DocStore s, JanitorService j) => j.Run(s.GetAs<JanitorRule>("janitor", id) ?? throw new ApiException("Правило не найдено", 404), dryRun: false)));
		api.MapGet262("/janitor/log", (Func<DocStore, IOrderedEnumerable<JsonObject>>)((DocStore s) => from x in s.List("janitorlog")
			orderby x.Str("id") descending
			select x));
		api.MapGet263("/mail", (Func<MailService, List<object>>)((MailService m) => m.Boxes()));
		api.MapPost264("/mail", (Func<MailService, HttpContext, Task<object>>)(async (MailService m, HttpContext ctx) =>
		{
			MailBox b = await m.Create(ctx.RequestAborted);
			return new
			{
				id = b.Id,
				address = b.Address
			};
		}));
		api.MapDelete265("/mail/{id}", (Func<string, MailService, object>)((string id, MailService m) =>
		{
			m.Delete(id);
			return new
			{
				ok = true
			};
		}));
		api.MapGet266("/mail/{id}/messages", (Func<string, MailService, HttpContext, Task<object>>)((string id, MailService m, HttpContext ctx) => m.Messages(id, ctx.RequestAborted)));
		api.MapGet267("/mail/{id}/messages/{mid}", (Func<string, string, MailService, HttpContext, Task<object>>)((string id, string mid, MailService m, HttpContext ctx) => m.Message(id, mid, ctx.RequestAborted)));
		BrowserBackupEndpoints.Map(api);
		api.MapGet268("/accounts", (Func<AccountScanService, object>)((AccountScanService a) => a.Overview()));
		api.MapGet269("/accounts/scan", (Func<AccountScanService, AccountScanService.ScanState>)((AccountScanService a) => a.State()));
		api.MapPost270("/accounts/scan", (Func<AccountScanService.ScanBody, AccountScanService, AccountScanService.ScanState>)((AccountScanService.ScanBody b, AccountScanService a) => a.Scan(b)));
		api.MapPost271("/accounts/cancel", (Func<AccountScanService, object>)((AccountScanService a) =>
		{
			a.Cancel();
			return new
			{
				ok = true
			};
		}));
		api.MapPost272("/accounts/mailboxes", (Func<AccountScanService.AddMailboxBody, AccountScanService, HttpContext, Task<object>>)((AccountScanService.AddMailboxBody b, AccountScanService a, HttpContext ctx) => a.AddMailbox(b, ctx.RequestAborted)));
		api.MapDelete273("/accounts/mailboxes/{id}", (Func<string, AccountScanService, object>)((string id, AccountScanService a) =>
		{
			a.RemoveMailbox(id);
			return new
			{
				ok = true
			};
		}));
		api.MapPatch274("/accounts/services/{domain}", (Func<string, AccountScanService.MarkBody, AccountScanService, object>)((string domain, AccountScanService.MarkBody b, AccountScanService a) => a.Mark(domain, b)));
		api.MapDelete275("/accounts", (Func<AccountScanService, object>)((AccountScanService a) =>
		{
			a.Wipe();
			return new
			{
				ok = true
			};
		}));
		api.MapPost276("/passwords", (Func<PasswordOptions, PasswordService, object>)((PasswordOptions o, PasswordService p) => p.Generate(o)));
		api.MapGet277("/workspaces", (Func<DocStore, WorkspaceService, object>)((DocStore s, WorkspaceService w) => new
		{
			items = s.ListAs<Workspace>("workspaces"),
			presets = WorkspaceService.Presets(),
			state = w.State()
		}));
		api.MapPut278("/workspaces/{id}", (Func<string, Workspace, DocStore, Workspace>)((string id, Workspace ws, DocStore s) =>
		{
			ws.Id = id;
			s.PutAs("workspaces", id, ws);
			return ws;
		}));
		api.MapDelete10("/workspaces/{id}", (Func<string, DocStore, object>)((string id, DocStore s) => new
		{
			deleted = s.Delete("workspaces", id)
		}));
		api.MapPost279("/workspaces/{id}/activate", (Func<string, WorkspaceService, Task<object>>)((string id, WorkspaceService w) => w.Activate(id)));
		api.MapPost280("/workspaces/deactivate", (Func<WorkspaceService, Task<object>>)((WorkspaceService w) => w.Deactivate()));
		api.MapGet281("/workspaces/state", (Func<WorkspaceService, object>)((WorkspaceService w) => w.State()));
		api.MapGet282("/net/adapters", (Func<NetworkService, List<NetworkService.AdapterInfo>>)((NetworkService n) => n.Adapters()));
		api.MapGet283("/net/dns/presets", (Func<NetworkService.DnsPreset[]>)(() => NetworkService.Presets));
		api.MapPost284("/net/dns", (Func<DnsBody, NetworkService, Task<List<NetworkService.AdapterInfo>>>)(async (DnsBody b, NetworkService n) => await n.SetDns(b.Index, b.Servers)));
		api.MapPost285("/net/dns/flush", (Func<NetworkService, object>)((NetworkService n) => n.FlushDns()));
		api.MapPost286("/net/dns/bench", (Func<DnsBenchBody, NetworkService, HttpContext, Task<List<object>>>)((DnsBenchBody b, NetworkService n, HttpContext ctx) => n.DnsBench(b.Servers, ctx.RequestAborted)));
		api.MapPost287("/net/speed", (Func<SpeedBody, NetworkService, HttpContext, Task>)((SpeedBody b, NetworkService n, HttpContext ctx) => Ndjson(ctx, n.SpeedTest(b.Seconds ?? 10.0, ctx.RequestAborted))));
		api.MapGet262("/net/speed/history", (Func<DocStore, IOrderedEnumerable<JsonObject>>)((DocStore s) => from d in s.List("speedtests")
			orderby d.Long("at").GetValueOrDefault() descending
			select d));
		api.MapDelete288("/net/speed/history", (Func<DocStore, object>)((DocStore s) =>
		{
			foreach (JsonObject current in s.List("speedtests"))
			{
				string text = current.Str("id");
				if (text != null)
				{
					s.Delete("speedtests", text);
				}
			}
			return new
			{
				ok = true
			};
		}));
		api.MapPost289("/net/ping", (Func<HostBody, NetworkService, HttpContext, Task>)((HostBody b, NetworkService n, HttpContext ctx) => Ndjson(ctx, n.Ping(b.Host, b.Count ?? 10, ctx.RequestAborted))));
		api.MapPost289("/net/trace", (Func<HostBody, NetworkService, HttpContext, Task>)((HostBody b, NetworkService n, HttpContext ctx) => Ndjson(ctx, n.Traceroute(b.Host, b.MaxHops ?? 30, ctx.RequestAborted))));
		api.MapPost290("/net/lan", (Func<LanBody, NetworkService, HttpContext, Task>)((LanBody b, NetworkService n, HttpContext ctx) => Ndjson(ctx, n.ScanLan(b.AdapterId, ctx.RequestAborted))));
		api.MapGet291("/net/vendor", (Func<string, NetworkService, HttpContext, Task<object>>)(async (string mac, NetworkService n, HttpContext ctx) => new
		{
			vendor = await n.Vendor(mac, ctx.RequestAborted)
		}));
		api.MapPost292("/net/ports", (Func<HostBody, NetworkService, HttpContext, Task<List<object>>>)((HostBody b, NetworkService n, HttpContext ctx) => n.Ports(b.Host, ctx.RequestAborted)));
		api.MapPost293("/net/wol", (Func<MacBody, NetworkService, object>)((MacBody b, NetworkService n) => n.Wake(b.Mac)));
		api.MapGet294("/net/wifi", (Func<NetworkService, object>)((NetworkService n) => n.WifiProfiles()));
		api.MapPost295("/net/wifi/elevated", (Func<NetworkService, Task<object>>)((NetworkService n) => n.WifiProfilesElevated()));
		api.MapPost296("/qr", (Func<QrBody, object>)((QrBody b) => new
		{
			svg = Qr.Svg(b.Text, b.Dark ?? "#000000", b.Light ?? "#ffffff")
		}));
		api.MapGet297("/share", (Func<ShareService, object>)((ShareService s) => s.State()));
		api.MapPost298("/share/start", (Func<ShareService.StartOptions, ShareService, Task<object>>)((ShareService.StartOptions o, ShareService s) => s.Start(o)));
		api.MapPost299("/share/stop", (Func<ShareService, Task<object>>)((ShareService s) => s.Stop()));
		api.MapPost300("/share/config", (Func<ShareService.StartOptions, ShareService, object>)((ShareService.StartOptions o, ShareService s) => s.Configure(o)));
		api.MapPost301("/share/items", (Func<PathsBody, ShareService, object>)((PathsBody b, ShareService s) => s.AddItems(b.Paths)));
		api.MapDelete302("/share/items/{id}", (Func<string, ShareService, object>)((string id, ShareService s) => s.RemoveItem(id)));
		api.MapDelete303("/share/items", (Func<ShareService, object>)((ShareService s) => s.ClearItems()));
		api.MapPost304("/share/text", (Func<ShareTextBody, ShareService, object>)((ShareTextBody b, ShareService s) => s.SetText(b.Text)));
		api.MapPost299("/share/firewall", (Func<ShareService, Task<object>>)((ShareService s) => s.AllowFirewall()));
		api.MapGet51("/firewall", (Func<object>)(() =>
		{
			var (allowed, blocked) = ShareService.FirewallState();
			return new
			{
				allowed = allowed,
				blocked = blocked,
				exe = Environment.ProcessPath
			};
		}));
		api.MapGet305("/phonecam", (Func<PhoneCamService, object>)((PhoneCamService c) => c.State()));
		api.MapPost306("/phonecam/config", (Func<PhoneCamService.ConfigBody, PhoneCamService, object>)((PhoneCamService.ConfigBody b, PhoneCamService c) => c.Configure(b)));
		api.MapPost307("/phonecam/phone", (Func<JsonObject, PhoneCamService, object>)((JsonObject patch, PhoneCamService c) => c.SetPhone(patch)));
		api.MapPost308("/phonecam/reset-link", (Func<PhoneCamService, object>)((PhoneCamService c) => c.ResetLink()));
		api.MapPost309("/phonecam/firewall", (Func<PhoneCamService, Task<object>>)((PhoneCamService c) => c.AllowFirewall()));
		api.MapPost309("/phonecam/vcam/install", (Func<PhoneCamService, Task<object>>)((PhoneCamService c) => c.InstallCamera()));
		api.MapPost309("/phonecam/vcam/uninstall", (Func<PhoneCamService, Task<object>>)((PhoneCamService c) => c.UninstallCamera()));
		api.MapGet310("/phonecam/preview", (Func<HttpContext, PhoneCamService, Task>)((HttpContext ctx, PhoneCamService c) => c.Preview(ctx)));
		api.MapGet311("/phonecam/snapshot.jpg", (Func<PhoneCamService, IResult>)((PhoneCamService c) =>
		{
			byte[] array = c.Snapshot();
			return (array == null) ? Results.NotFound(new
			{
				error = "Нет кадра"
			}) : Results.File(array, "image/jpeg");
		}));
		api.MapGet312("/media/state", (Func<MediaSessionService, object>)((MediaSessionService m) => m.State()));
		api.MapPost313("/media/cmd", (Func<MediaCmdBody, MediaSessionService, Task<object>>)(async (MediaCmdBody b, MediaSessionService m) => new
		{
			ok = await m.Command(b.Id, b.Cmd, b.Value)
		}));
		api.MapPost314("/media/select", (Func<MediaSelectBody, MediaSessionService, object>)((MediaSelectBody b, MediaSessionService m) => m.Select(b.Id)));
		api.MapGet312("/media/volume", (Func<MediaSessionService, object>)((MediaSessionService m) => m.VolumeState()));
		api.MapPost315("/media/volume/connect", (Func<MediaSessionService, Task<YandexMusicBridge.ConnectResult>>)(async (MediaSessionService m) => await m.ConnectYandex()));
		api.MapPost316("/media/volume", (Func<MediaVolumeBody, MediaSessionService, VolInfo>)((MediaVolumeBody b, MediaSessionService m) => m.SetVolume(b.Id, b.Volume, b.Delta, b.Muted, b.ToggleMute, b.Scope)));
		api.MapPost317("/media/cycle", (Func<MediaSessionService, object>)((MediaSessionService m) => new
		{
			target = m.Cycle()
		}));
		api.MapPost318("/media/internal", (Func<InternalPlayerState, MediaSessionService, object>)((InternalPlayerState st, MediaSessionService m) =>
		{
			m.SetInternal(st);
			return new
			{
				ok = true
			};
		}));
		api.MapGet319("/media/thumb", (Func<string, MediaSessionService, HttpContext, IResult>)((string id, MediaSessionService m, HttpContext ctx) =>
		{
			(byte[], string)? tuple = m.Thumb(id);
			if (!tuple.HasValue)
			{
				return Results.NotFound();
			}
			(byte[], string) valueOrDefault = tuple.GetValueOrDefault();
			ctx.Response.Headers.CacheControl = "private, max-age=86400";
			return Results.Bytes(valueOrDefault.Item1, valueOrDefault.Item2);
		}));
		api.MapGet320("/media/icon", (Func<string, int?, MediaSessionService, HttpContext, Task<IResult>>)(async (string id, int? size, MediaSessionService m, HttpContext ctx) =>
		{
			byte[] png = await m.AppIcon(id, size ?? 32);
			if (png == null)
			{
				return Results.NotFound();
			}
			ctx.Response.Headers.CacheControl = "private, max-age=3600";
			return Results.Bytes(png, "image/png");
		}));
		api.MapGet321("/giveaways", (Func<GiveawayService, object>)((GiveawayService g) => g.State()));
		api.MapGet162("/giveaways/genres", (Func<string[]>)(() => GiveawayService.AllGenres));
		api.MapGet321("/giveaways/claimed", (Func<GiveawayService, object>)((GiveawayService g) => g.Claimed()));
		api.MapPost322("/giveaways/refresh", (Func<GiveawayService, HttpContext, Task<object>>)((GiveawayService g, HttpContext ctx) => g.Refresh(ctx.RequestAborted)));
		api.MapPost323("/giveaways/flags", (Func<GiveawayFlagsBody, GiveawayService, object>)((GiveawayFlagsBody b, GiveawayService g) => g.SetFlags(b.Id, b.Claimed, b.Hidden)));
		api.MapGet324("/usb/devices", (Func<UsbService, Task<List<UsbService.UsbDevice>>>)((UsbService u) => u.Devices()));
		api.MapGet325("/usb/list", (Func<string, string, UsbService, Task<List<UsbService.Entry>>>)((string device, string? path, UsbService u) => u.List(device, path ?? "")));
		api.MapGet326("/usb/thumb", (Func<string, string, UsbService, HttpContext, Task<IResult>>)(async (string device, string path, UsbService u, HttpContext ctx) =>
		{
			byte[] png = await u.Thumb(device, path);
			if (png == null)
			{
				return Results.NotFound();
			}
			ctx.Response.Headers.CacheControl = "private, max-age=600";
			return Results.Bytes(png, "image/jpeg");
		}));
		api.MapPost327("/usb/mkdir", (Func<UsbPathBody, UsbService, Task<object>>)((UsbPathBody b, UsbService u) => u.Mkdir(b.Device, b.Path, b.Name ?? "")));
		api.MapPost327("/usb/rename", (Func<UsbPathBody, UsbService, Task<object>>)((UsbPathBody b, UsbService u) => u.Rename(b.Device, b.Path, b.Name ?? "")));
		api.MapPost328("/usb/delete", (Func<UsbItemsBody, UsbService, Task<object>>)((UsbItemsBody b, UsbService u) => u.Delete(b.Device, b.Items)));
		api.MapPost327("/usb/eject", (Func<UsbPathBody, UsbService, Task<object>>)((UsbPathBody b, UsbService u) => u.Eject(b.Device)));
		api.MapPost329("/usb/upload", (Func<UsbService.TransferBody, UsbService, Task<UsbService.Job>>)((UsbService.TransferBody b, UsbService u) => u.Upload(b)));
		api.MapPost329("/usb/download", (Func<UsbService.TransferBody, UsbService, Task<UsbService.Job>>)((UsbService.TransferBody b, UsbService u) => u.Download(b)));
		api.MapPost330("/usb/import", (Func<UsbService.ImportBody, UsbService, Task<UsbService.Job>>)((UsbService.ImportBody b, UsbService u) => u.Import(b)));
		api.MapGet331("/usb/jobs", (Func<UsbService, object>)((UsbService u) => u.Jobs()));
		api.MapPost332("/usb/jobs/{id}/cancel", (Func<string, UsbService, object>)((string id, UsbService u) => u.Cancel(id)));
		api.MapGet333("/bg/models", (Func<BgRemoveService, object>)((BgRemoveService b) => b.Status()));
		api.MapPost334("/bg/models/{id}/download", (Func<string, BgRemoveService, object>)((string id, BgRemoveService b) => b.StartDownload(id)));
		api.MapPost334("/bg/models/{id}/cancel", (Func<string, BgRemoveService, object>)((string id, BgRemoveService b) => b.CancelDownload(id)));
		api.MapDelete335("/bg/models/{id}", (Func<string, BgRemoveService, object>)((string id, BgRemoveService b) => b.DeleteModel(id)));
		api.MapPost336("/bg/mask", (Func<string, int, int, BgRemoveService, HttpContext, Task<IResult>>)(async (string model, int w, int h, BgRemoveService b, HttpContext ctx) =>
		{
			using MemoryStream ms = new MemoryStream();
			await ctx.Request.Body.CopyToAsync(ms, ctx.RequestAborted);
			return Results.Bytes(await b.Mask(model, ms.ToArray(), w, h, ctx.RequestAborted), "application/octet-stream");
		}));
	}

	private static async Task Ndjson(HttpContext ctx, IAsyncEnumerable<object> items)
	{
		ctx.Response.ContentType = "application/x-ndjson; charset=utf-8";
		ctx.Response.Headers.CacheControl = "no-cache";
		try
		{
			await foreach (object x in items.WithCancellation(ctx.RequestAborted))
			{
				await Line(x);
			}
		}
		catch (OperationCanceledException)
		{
		}
		catch (Exception ex2)
		{
			if (!(ex2 is ApiException))
			{
				Log.Error($"{ctx.Request.Path}", ex2);
			}
			try
			{
				await Line(new
				{
					t = "err",
					v = ex2.Message
				});
			}
			catch
			{
			}
		}
		async Task Line(object o)
		{
			await ctx.Response.WriteAsync(JsonSerializer.Serialize(o, Json.Options) + "\n", ctx.RequestAborted);
			await ctx.Response.Body.FlushAsync(ctx.RequestAborted);
		}
	}

	private static async Task<(byte[] bytes, string pass)> ReadBackupUpload(HttpRequest req, CancellationToken ct)
	{
		IHttpMaxRequestBodySizeFeature limit = req.HttpContext.Features.Get<IHttpMaxRequestBodySizeFeature>();
		if (limit != null && !limit.IsReadOnly)
		{
			limit.MaxRequestBodySize = 2147483648L;
		}
		if (req.HasFormContentType)
		{
			IFormCollection form = await req.ReadFormAsync(new FormOptions
			{
				MultipartBodyLengthLimit = 2147483648L
			}, ct);
			IFormFile file = form.Files["file"] ?? form.Files.FirstOrDefault() ?? throw new ApiException("Не передан файл бекапа");
			using MemoryStream ms = new MemoryStream();
			await file.CopyToAsync(ms, ct);
			return (bytes: ms.ToArray(), pass: form["password"].ToString());
		}
		using MemoryStream raw = new MemoryStream();
		await req.Body.CopyToAsync(raw, ct);
		return (bytes: raw.ToArray(), pass: req.Headers["X-Backup-Pass"].ToString());
	}
}
