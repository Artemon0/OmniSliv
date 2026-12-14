using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class ActionRunner(EventHub hub, BoosterService booster, KeepAwakeService awake, IServiceProvider sp)
{
	public static readonly string[] Types = new string[23]
	{
		"notify", "ring", "run", "open", "command", "kill", "shutdown", "restart", "cancelShutdown", "sleep",
		"hibernate", "lock", "awake", "powerplan", "boost", "workspace", "project", "timer", "wallpaper", "ui",
		"delay", "macro", "clicker"
	};

	public async Task<string> Run(ActionDef a, string source, List<int>? launched = null)
	{
		string v = a.Value ?? "";
		switch (a.Type)
		{
		case "notify":
			hub.Notify(source, string.IsNullOrWhiteSpace(v) ? "Событие наступило" : v);
			return "Уведомление";
		case "ring":
			hub.Publish("ring", new
			{
				title = source,
				body = v
			});
			return "Сигнал";
		case "run":
		{
			string exe = Shell.Expand(v);
			Process p = Shell.Launch(exe, a.Args, File.Exists(exe) ? Path.GetDirectoryName(exe) : null);
			if (p != null && a.CloseOnExit)
			{
				launched?.Add(p.Id);
			}
			return "Запущено: " + Path.GetFileName(v);
		}
		case "open":
			Shell.Open(v.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? v : Shell.Expand(v));
			return "Открыто: " + v;
		case "command":
		{
			ProcessStartInfo psi = new ProcessStartInfo(Os.IsLinux ? "/bin/sh" : "cmd.exe", Os.IsLinux ? "" : "/c " + v)
			{
				CreateNoWindow = true,
				UseShellExecute = false
			};
			if (Os.IsLinux)
			{
				psi.ArgumentList.Add("-c");
				psi.ArgumentList.Add(v);
			}
			Process.Start(psi)?.Dispose();
			return "Команда: " + v;
		}
		case "kill":
			return $"Завершено процессов: {booster.Kill(v.Split(',', ';'))}";
		case "restart":
		case "shutdown":
		{
			int sec = (int.TryParse(v, out var s) ? s : 60);
			Shell.Run("shutdown", $"{((a.Type == "shutdown") ? "/s" : "/r")} /t {sec}");
			hub.Notify(source, $"{((a.Type == "shutdown") ? "Выключение" : "Перезагрузка")} через {sec} с. Отменить можно в модуле «Часы».", "clock", "warning");
			return a.Type;
		}
		case "cancelShutdown":
			Shell.Run("shutdown", "/a");
			return "Выключение отменено";
		case "sleep":
			Native.SetSuspendState(hibernate: false, forceCritical: false, disableWakeEvent: false);
			return "Сон";
		case "hibernate":
			Native.SetSuspendState(hibernate: true, forceCritical: false, disableWakeEvent: false);
			return "Гибернация";
		case "lock":
			Native.Lock();
			return "Блокировка";
		case "awake":
			if (v == "off")
			{
				awake.Disable();
			}
			else if (v == "toggle")
			{
				awake.Toggle();
			}
			else
			{
				awake.Enable(keepDisplay: true, int.TryParse(a.Args, out var min) ? new int?(min) : ((int?)null));
			}
			return "Не спать: " + v;
		case "powerplan":
			booster.SetPowerPlan(v);
			return "План питания изменён";
		case "boost":
			if (v == "off")
			{
				booster.Restore();
			}
			else
			{
				booster.Boost();
			}
			return "Game Booster";
		case "workspace":
			await sp.GetRequiredService<WorkspaceService>().Activate(v);
			return "Рабочее пространство";
		case "project":
			sp.GetRequiredService<ProjectsService>().Start(v, a.Args);
			return "Проект запущен";
		case "timer":
			sp.GetRequiredService<SchedulerService>().QuickTimer(v, a.Args);
			return "Таймер";
		case "wallpaper":
			Native.SetWallpaper(Shell.Expand(v));
			return "Обои";
		case "ui":
			hub.Publish("ui.action", new
			{
				value = v,
				args = a.Args
			});
			return "UI: " + v;
		case "macro":
			sp.GetRequiredService<AutoClickerService>().PlayMacro(v);
			return "Макрос запущен";
		case "clicker":
		{
			AutoClickerService c = sp.GetRequiredService<AutoClickerService>();
			if (v == "off")
			{
				c.StopAll();
			}
			else if (v == "toggle")
			{
				c.ToggleClicker();
			}
			else
			{
				c.StartClicker();
			}
			return "Автокликер: " + v;
		}
		case "delay":
		{
			await Task.Delay(Math.Clamp(int.TryParse(v, out var ms) ? ms : 1000, 0, 600000));
			return "Пауза " + v + " мс";
		}
		default:
			throw new ApiException("Неизвестный тип действия: " + a.Type);
		}
	}

	public async Task<List<string>> RunAll(IEnumerable<ActionDef>? actions, string source, List<int>? launched = null)
	{
		List<string> log = new List<string>();
		foreach (ActionDef a in actions ?? Array.Empty<ActionDef>())
		{
			try
			{
				List<string> list = log;
				list.Add(await Run(a, source, launched));
			}
			catch (Exception ex)
			{
				log.Add("Ошибка (" + a.Type + "): " + ex.Message);
				Log.Error($"Действие {a.Type} ({source})", ex);
			}
		}
		return log;
	}
}
