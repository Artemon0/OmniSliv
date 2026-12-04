using System;
using System.Collections.Generic;
using Microsoft.Extensions.DependencyInjection;
using OmniDesk.Services;
using OmniDesk.Services.Audio;
using OmniDesk.Services.BrowserBackup;
using OmniDesk.Services.Recorder;
using OmniDesk.Services.Servers;

namespace OmniDesk;

public static class BusyState
{
	public static object Get(IServiceProvider sp)
	{
		List<string> reasons = new List<string>();
		Try(() => sp.GetService<ScreenRecorderService>()?.IsRecording ?? false, "идёт запись экрана");
		Try(() => sp.GetService<DownloaderService>()?.Busy ?? false, "идёт загрузка");
		Try(() => sp.GetService<UsbService>()?.Busy ?? false, "идёт перенос файлов по USB");
		Try(() => sp.GetService<BrowserBackupService>()?.State().Running ?? false, "идёт бэкап браузеров");
		Try(() => sp.GetService<AudioEngine>()?.Running ?? false, "включён войсченджер");
		Try(() => sp.GetService<SshService>()?.Busy ?? false, "идёт передача файлов по SFTP");
		return new
		{
			busy = (reasons.Count > 0),
			reasons = reasons
		};
		void Try(Func<bool> test, string reason)
		{
			try
			{
				if (test())
				{
					reasons.Add(reason);
				}
			}
			catch
			{
			}
		}
	}
}
