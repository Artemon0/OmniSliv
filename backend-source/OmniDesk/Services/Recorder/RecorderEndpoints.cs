using System;
using System.Collections.Generic;
using Microsoft.AspNetCore.Http.Generated;
using Microsoft.AspNetCore.Routing;

namespace OmniDesk.Services.Recorder;

public static class RecorderEndpoints
{
	public static void Map(RouteGroupBuilder api)
	{
		api.MapGet476("/recorder/status", (Func<ScreenRecorderService, object>)((ScreenRecorderService r) => r.Status()));
		api.MapGet476("/recorder/targets", (Func<ScreenRecorderService, object>)((ScreenRecorderService r) => r.Targets()));
		api.MapPost477("/recorder/start", (Func<RecordStartBody, ScreenRecorderService, object>)((RecordStartBody b, ScreenRecorderService r) => r.Start(b)));
		api.MapPost478("/recorder/stop", (Func<ScreenRecorderService, object>)((ScreenRecorderService r) => r.Stop()));
		api.MapPost478("/recorder/toggle", (Func<ScreenRecorderService, object>)((ScreenRecorderService r) => r.Toggle()));
		api.MapGet476("/recorder/folder", (Func<ScreenRecorderService, object>)((ScreenRecorderService r) => r.Folder()));
		api.MapPost479("/recorder/folder", (Func<FolderBody, ScreenRecorderService, object>)((FolderBody b, ScreenRecorderService r) => r.SetFolder(b.Dir)));
		api.MapGet480("/recorder/list", (Func<ScreenRecorderService, List<object>>)((ScreenRecorderService r) => r.List()));
		api.MapDelete481("/recorder/file/{name}", (Func<string, ScreenRecorderService, object>)((string name, ScreenRecorderService r) => new
		{
			deleted = r.Delete(name)
		}));
	}
}
