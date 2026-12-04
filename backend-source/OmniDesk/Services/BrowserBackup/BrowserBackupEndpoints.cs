using System;
using System.Collections.Generic;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http.Generated;
using Microsoft.AspNetCore.Routing;

namespace OmniDesk.Services.BrowserBackup;

public static class BrowserBackupEndpoints
{
	public static void Map(RouteGroupBuilder api)
	{
		RouteGroupBuilder g = api.MapGroup("/bbackup");
		g.MapGet355("/profiles", (Func<bool?, BrowserBackupService, object>)((bool? sizes, BrowserBackupService b) => b.Profiles(sizes == true)));
		g.MapPost356("/estimate", (Func<EstimateRequest, BrowserBackupService, object>)((EstimateRequest r, BrowserBackupService b) => b.Estimate(r)));
		g.MapPost357("/run", (Func<BackupRequest, BrowserBackupService, object>)((BackupRequest r, BrowserBackupService b) => b.Start(r)));
		g.MapGet358("/state", (Func<BrowserBackupService, BackupState>)((BrowserBackupService b) => b.State()));
		g.MapPost359("/cancel", (Func<BrowserBackupService, object>)((BrowserBackupService b) => b.Cancel()));
		g.MapGet360("/history", (Func<BrowserBackupService, List<BackupEntry>>)((BrowserBackupService b) => b.History()));
		g.MapDelete361("/history/{id}", (Func<string, bool?, BrowserBackupService, object>)((string id, bool? file, BrowserBackupService b) => b.Delete(id, file == true)));
		g.MapPost362("/scan-folder", (Func<FolderRequest, BrowserBackupService, object>)((FolderRequest r, BrowserBackupService b) => b.ScanFolder(r)));
		g.MapGet363("/config", (Func<BrowserBackupService, BackupConfig>)((BrowserBackupService b) => b.Config()));
		g.MapPut364("/config", (Func<ConfigRequest, BrowserBackupService, BackupConfig>)((ConfigRequest r, BrowserBackupService b) => b.SaveConfig(r)));
		g.MapPost359("/config/run", (Func<BrowserBackupService, object>)((BrowserBackupService b) => b.RunScheduledNow()));
		g.MapPost365("/inspect", (Func<ArchiveRequest, BrowserBackupService, object>)((ArchiveRequest r, BrowserBackupService b) => b.Inspect(r)));
		g.MapPost366("/extract", (Func<ExtractRequest, BrowserBackupService, object>)((ExtractRequest r, BrowserBackupService b) => b.Extract(r)));
		g.MapPost367("/restore", (Func<RestoreRequest, BrowserBackupService, object>)((RestoreRequest r, BrowserBackupService b) => b.Restore(r)));
		g.MapGet368("/undo", (Func<BrowserBackupService, object>)((BrowserBackupService b) => b.UndoList()));
		g.MapPost369("/undo", (Func<UndoRequest, BrowserBackupService, object>)((UndoRequest r, BrowserBackupService b) => b.Undo(r)));
		g.MapPost370("/launch", (Func<LaunchRequest, BrowserBackupService, object>)((LaunchRequest r, BrowserBackupService b) => b.Launch(r)));
	}
}
