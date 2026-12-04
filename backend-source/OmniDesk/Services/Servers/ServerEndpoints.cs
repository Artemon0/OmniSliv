using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Generated;
using Microsoft.AspNetCore.Routing;

namespace OmniDesk.Services.Servers;

public static class ServerEndpoints
{
	public sealed record HostBody(string Host, int Port = 22, string? Type = null, string? Fingerprint = null);

	public static void Map(RouteGroupBuilder api)
	{
		api.MapGet486("/servers/profiles", (Func<ServerStore, List<object>>)((ServerStore s) => s.List()));
		api.MapPost487("/servers/profiles", (Func<ServerStore.SaveBody, ServerStore, object>)((ServerStore.SaveBody b, ServerStore s) => s.Save(b)));
		api.MapDelete488("/servers/profiles/{id}", (Func<string, ServerStore, object>)((string id, ServerStore s) => s.Delete(id)));
		api.MapPost489("/servers/profiles/{id}/test", (Func<string, SshService.TestBody, SshService, Task<object>>)((string id, SshService.TestBody b, SshService s) => s.Test(id, b)));
		api.MapGet490("/servers/hostkeys", (Func<ServerStore, object>)((ServerStore s) => s.Hosts()));
		api.MapPost491("/servers/hostkeys/trust", (Func<HostBody, ServerStore, object>)((HostBody b, ServerStore s) => s.Trust(b.Host, b.Port, b.Type ?? "", b.Fingerprint ?? "")));
		api.MapPost491("/servers/hostkeys/forget", (Func<HostBody, ServerStore, object>)((HostBody b, ServerStore s) => s.ForgetHost(b.Host, b.Port)));
		api.MapGet492("/servers/tabs", (Func<ServerStore, JsonNode>)((ServerStore s) => s.Tabs()));
		api.MapPut493("/servers/tabs", (Func<JsonNode, ServerStore, object>)((JsonNode b, ServerStore s) => s.SaveTabs(b)));
		api.Map494("/servers/term", (Func<HttpContext, SshService, Task>)((HttpContext ctx, SshService s) => s.TerminalSocket(ctx)));
		api.MapGet495("/servers/status", (Func<SshService, object>)((SshService s) => s.Status()));
		api.MapPost496("/servers/sftp/open", (Func<SshService.SftpOpenBody, SshService, Task<object>>)((SshService.SftpOpenBody b, SshService s) => s.SftpOpen(b)));
		api.MapDelete497("/servers/sftp/{sid}", (Func<string, SshService, object>)((string sid, SshService s) => s.SftpClose(sid)));
		api.MapGet498("/servers/sftp/{sid}/list", (Func<string, string, SshService, Task<object>>)((string sid, string? path, SshService s) => s.List(sid, path)));
		api.MapPost499("/servers/sftp/{sid}/mkdir", (Func<string, SshService.SftpPathBody, SshService, Task<object>>)((string sid, SshService.SftpPathBody b, SshService s) => s.Mkdir(sid, b)));
		api.MapPost499("/servers/sftp/{sid}/rename", (Func<string, SshService.SftpPathBody, SshService, Task<object>>)((string sid, SshService.SftpPathBody b, SshService s) => s.Rename(sid, b)));
		api.MapPost500("/servers/sftp/{sid}/delete", (Func<string, SshService.SftpPathsBody, SshService, Task<object>>)((string sid, SshService.SftpPathsBody b, SshService s) => s.Delete(sid, b)));
		api.MapPost499("/servers/sftp/{sid}/chmod", (Func<string, SshService.SftpPathBody, SshService, Task<object>>)((string sid, SshService.SftpPathBody b, SshService s) => s.Chmod(sid, b)));
		api.MapGet501("/servers/sftp/{sid}/read", (Func<string, string, SshService, Task<object>>)((string sid, string path, SshService s) => s.ReadText(sid, path)));
		api.MapPost502("/servers/sftp/{sid}/write", (Func<string, SshService.WriteBody, SshService, Task<object>>)((string sid, SshService.WriteBody b, SshService s) => s.WriteText(sid, b)));
		api.MapPost503("/servers/sftp/{sid}/upload", (Func<string, SshService.UploadBody, SshService, Task<object>>)((string sid, SshService.UploadBody b, SshService s) => s.Upload(sid, b)));
		api.MapPost504("/servers/sftp/{sid}/download", (Func<string, SshService.DownloadBody, SshService, Task<object>>)((string sid, SshService.DownloadBody b, SshService s) => s.Download(sid, b)));
		api.MapPost505("/servers/transfer/{id}/cancel", (Func<string, SshService, object>)((string id, SshService s) => s.Cancel(id)));
	}
}
