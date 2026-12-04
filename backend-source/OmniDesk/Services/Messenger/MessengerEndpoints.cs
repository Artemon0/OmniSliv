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

namespace OmniDesk.Services.Messenger;

public static class MessengerEndpoints
{
	public static void Map(RouteGroupBuilder api)
	{
		RouteGroupBuilder g = api.MapGroup("/messenger");
		g.MapGet427("/state", (Func<MessengerService, object>)((MessengerService s) => s.State()));
		g.MapPost428("/setup", (Func<JsonNode, MessengerService, Task<object>>)(async (JsonNode b, MessengerService s) => await s.Setup(((string?)b["name"]) ?? "", (string?)b["password"])));
		g.MapPost428("/unlock", (Func<JsonNode, MessengerService, Task<object>>)(async (JsonNode b, MessengerService s) => await s.Unlock(((string?)b["password"]) ?? "")));
		g.MapPost429("/lock", (Func<MessengerService, Task<object>>)(async (MessengerService s) => await s.Lock()));
		g.MapPost429("/reopen", (Func<MessengerService, Task<object>>)(async (MessengerService s) => await s.Reopen()));
		g.MapPost429("/set-aside", (Func<MessengerService, Task<object>>)(async (MessengerService s) => await s.SetAside()));
		g.MapPost428("/password", (Func<JsonNode, MessengerService, Task<object>>)(async (JsonNode b, MessengerService s) => await s.SetPassword((string?)b["password"])));
		g.MapPost428("/wipe", (Func<JsonNode, MessengerService, Task<object>>)(async (JsonNode b, MessengerService s) =>
		{
			if ((string?)b["confirm"] != "DELETE")
			{
				throw new ApiException("Нужно подтверждение");
			}
			return await s.Wipe();
		}));
		g.MapPut430("/profile", (Func<JsonNode, MessengerService, Task<object>>)(async (JsonNode b, MessengerService s) => await s.SetProfile(b)));
		g.MapPut430("/config", (Func<JsonNode, MessengerService, Task<object>>)(async (JsonNode b, MessengerService s) => await s.SetConfig(b)));
		g.MapGet431("/chats", (Func<MessengerService, Task<object>>)(async (MessengerService s) => await s.Chats()));
		g.MapGet432("/chats/{chat}/messages", (Func<string, int?, long?, MessengerService, Task<object>>)(async (string chat, int? limit, long? before, MessengerService s) => await s.Messages(chat, limit ?? 80, before)));
		g.MapPost433("/chats/{chat}/send", (Func<string, JsonNode, MessengerService, Task<object>>)(async (string chat, JsonNode b, MessengerService s) => await s.Send(chat, b)));
		g.MapPost434("/chats/{chat}/read", (Func<string, MessengerService, Task<object>>)(async (string chat, MessengerService s) => await s.Read(chat)));
		g.MapPost434("/chats/{chat}/typing", (Func<string, MessengerService, Task<object>>)(async (string chat, MessengerService s) =>
		{
			await s.Typing(chat);
			return new
			{
				ok = true
			};
		}));
		g.MapPost433("/chats/{chat}/ttl", (Func<string, JsonNode, MessengerService, Task<object>>)(async (string chat, JsonNode b, MessengerService s) => await s.SetTtl(chat, ((int?)b["seconds"]).GetValueOrDefault())));
		g.MapPost433("/chats/{chat}/pin", (Func<string, JsonNode, MessengerService, Task<object>>)(async (string chat, JsonNode b, MessengerService s) => await s.SetPinned(chat, b.Bool("pinned"))));
		g.MapPost434("/chats/{chat}/clear", (Func<string, MessengerService, Task<object>>)(async (string chat, MessengerService s) => await s.ClearChat(chat, remove: false)));
		g.MapDelete435("/chats/{chat}", (Func<string, MessengerService, Task<object>>)(async (string chat, MessengerService s) => await s.ClearChat(chat, remove: true)));
		g.MapPost433("/chats/{chat}/delete", (Func<string, JsonNode, MessengerService, Task<object>>)(async (string chat, JsonNode b, MessengerService s) =>
		{
			JsonArray obj = b["ids"] as JsonArray;
			return await s.DeleteMessages(chat, ((obj != null) ? obj.Select((JsonNode x) => (string?)x).OfType<string>().ToList() : null) ?? new List<string>(), b.Bool("everyone"));
		}));
		g.MapPost433("/chats/{chat}/react", (Func<string, JsonNode, MessengerService, Task<object>>)(async (string chat, JsonNode b, MessengerService s) => await s.React(chat, ((string?)b["id"]) ?? "", ((string?)b["emoji"]) ?? "", b["on"]?.GetValue<bool>() ?? true)));
		g.MapPost433("/chats/{chat}/pin-message", (Func<string, JsonNode, MessengerService, Task<object>>)(async (string chat, JsonNode b, MessengerService s) => await s.PinMessage(chat, ((string?)b["id"]) ?? "", b["on"]?.GetValue<bool>() ?? true)));
		g.MapGet436("/chats/{chat}/search", (Func<string, string, int?, MessengerService, Task<object>>)(async (string chat, string? q, int? limit, MessengerService s) => await s.Search(chat, q ?? "", limit ?? 100)));
		g.MapPost437("/direct/{peer}", (Func<string, MessengerService, Task<object>>)(async (string peer, MessengerService s) => await s.OpenDirect(peer)));
		g.MapPost433("/chats/{chat}/edit", (Func<string, JsonNode, MessengerService, Task<object>>)(async (string chat, JsonNode b, MessengerService s) => await s.Edit(chat, ((string?)b["id"]) ?? "", ((string?)b["text"]) ?? "")));
		g.MapGet438("/file/{chat}/{id}/{idx:int}", (Func<string, string, int, MessengerService, HttpContext, Task<IResult>>)(async (string chat, string id, int idx, MessengerService s, HttpContext ctx) =>
		{
			(byte[], MsgAtt) tuple = await s.ReadAttachment(chat, id, idx);
			byte[] data = tuple.Item1;
			MsgAtt att = tuple.Item2;
			string mime = (((att.Mime.StartsWith("image/") && !att.Mime.Contains("svg")) || att.Mime.StartsWith("audio/") || att.Mime.StartsWith("video/")) ? att.Mime : "application/octet-stream");
			ctx.Response.Headers["Cache-Control"] = "no-store";
			ctx.Response.Headers["Content-Security-Policy"] = "sandbox";
			return Results.Bytes(data, mime, null, enableRangeProcessing: true);
		}));
		g.MapPost439("/file/{chat}/{id}/{idx:int}/fetch", (Func<string, string, int, MessengerService, Task<object>>)(async (string chat, string id, int idx, MessengerService s) => await s.FetchAttachment(chat, id, idx)));
		g.MapPost440("/file/{chat}/{id}/{idx:int}/save", (Func<string, string, int, JsonNode, MessengerService, Task<object>>)(async (string chat, string id, int idx, JsonNode b, MessengerService s) => await s.SaveAttachment(chat, id, idx, (string?)b["dir"])));
		g.MapGet431("/contacts", (Func<MessengerService, Task<object>>)(async (MessengerService s) => await s.Contacts()));
		g.MapPost428("/contacts", (Func<JsonNode, MessengerService, Task<object>>)(async (JsonNode b, MessengerService s) => await s.AddContact(((string?)b["code"]) ?? "", (string?)b["alias"])));
		g.MapPut441("/contacts/{id}", (Func<string, JsonNode, MessengerService, Task<object>>)(async (string id, JsonNode b, MessengerService s) => await s.UpdateContact(id, b)));
		g.MapDelete442("/contacts/{id}", (Func<string, MessengerService, Task<object>>)(async (string id, MessengerService s) => await s.RemoveContact(id)));
		g.MapGet443("/contacts/{id}/safety", (Func<string, MessengerService, Task<object>>)(async (string id, MessengerService s) => await s.Safety(id)));
		g.MapPost428("/groups", (Func<JsonNode, MessengerService, Task<object>>)(async (JsonNode b, MessengerService s) =>
		{
			string? name = ((string?)b["name"]) ?? "";
			JsonArray obj = b["members"] as JsonArray;
			return await s.CreateGroup(name, ((obj != null) ? obj.Select((JsonNode x) => (string?)x).OfType<string>().ToList() : null) ?? new List<string>());
		}));
		g.MapPut444("/groups/{gid}", (Func<string, JsonNode, MessengerService, Task<object>>)(async (string gid, JsonNode b, MessengerService s) => await s.UpdateGroup(gid, b)));
		g.MapGet431("/call", (Func<MessengerService, Task<object>>)(async (MessengerService s) => await s.CallGet()));
		g.MapGet431("/call/turn", (Func<MessengerService, Task<object>>)(async (MessengerService s) => await s.CallTurn()));
		g.MapPost428("/call/start", (Func<JsonNode, MessengerService, Task<object>>)(async (JsonNode b, MessengerService s) => await s.CallStart(((string?)b["peer"]) ?? "", b.Bool("video"))));
		g.MapPost445("/call/{cid}/signal", (Func<string, JsonNode, MessengerService, Task<object>>)(async (string cid, JsonNode b, MessengerService s) => await s.CallSignal(cid, ((string?)b["op"]) ?? "", b)));
		g.MapPost446("/call/{cid}/accept", (Func<string, MessengerService, Task<object>>)(async (string cid, MessengerService s) => await s.CallAccept(cid)));
		g.MapPost445("/call/{cid}/ping", (Func<string, JsonNode, MessengerService, Task<object>>)(async (string cid, JsonNode b, MessengerService s) => await s.CallPing(cid, b.Bool("connected"), (string?)b["quality"])));
		g.MapPost445("/call/{cid}/end", (Func<string, JsonNode, MessengerService, Task<object>>)(async (string cid, JsonNode b, MessengerService s) => await s.CallEnd(cid, (string?)b["reason"])));
	}
}
