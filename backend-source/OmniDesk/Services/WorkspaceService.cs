using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class WorkspaceService(DocStore store, ActionRunner runner, EventHub hub)
{
	private string? _activeId;

	private List<int> _launched = new List<int>();

	private List<string> _log = new List<string>();

	private DateTime? _since;

	public object State()
	{
		return new
		{
			active = _activeId,
			since = _since,
			log = _log
		};
	}

	public async Task<object> Activate(string id)
	{
		Workspace ws = store.GetAs<Workspace>("workspaces", id) ?? throw new ApiException("Пространство не найдено", 404);
		if (_activeId != null && _activeId != id)
		{
			await Deactivate();
		}
		_activeId = id;
		_since = DateTime.Now;
		_launched = new List<int>();
		_log = await runner.RunAll(ws.Actions, ws.Name, _launched);
		hub.Publish("workspace.changed", State());
		hub.Notify("Пространство «" + ws.Name + "»", $"Включено. Выполнено действий: {ws.Actions.Count}", "workspaces", "success");
		return State();
	}

	public async Task<object> Deactivate()
	{
		if (_activeId == null)
		{
			return State();
		}
		Workspace ws = store.GetAs<Workspace>("workspaces", _activeId);
		foreach (int pid in _launched)
		{
			try
			{
				using Process p = Process.GetProcessById(pid);
				if (!p.CloseMainWindow() || !p.WaitForExit(3000))
				{
					p.Kill(entireProcessTree: true);
				}
			}
			catch
			{
			}
		}
		if (ws != null)
		{
			await runner.RunAll(ws.OnDeactivate, ws.Name);
		}
		hub.Notify("Пространство «" + ws?.Name + "»", "Выключено", "workspaces");
		_activeId = null;
		_since = null;
		_launched = new List<int>();
		_log = new List<string>();
		hub.Publish("workspace.changed", State());
		return State();
	}

	public static List<Workspace> Presets()
	{
		int num = 4;
		List<Workspace> list = new List<Workspace>(num);
		CollectionsMarshal.SetCount(list, num);
		Span<Workspace> span = CollectionsMarshal.AsSpan(list);
		int num2 = 0;
		ref Workspace reference = ref span[num2];
		Workspace workspace = new Workspace
		{
			Id = "preset-gaming",
			Name = "Гейминг",
			Icon = "gamepad-2",
			Color = "#22c55e",
			Description = "Максимальная производительность, не спать, закрыть лишнее"
		};
		int num3 = 4;
		List<ActionDef> list2 = new List<ActionDef>(num3);
		CollectionsMarshal.SetCount(list2, num3);
		Span<ActionDef> span2 = CollectionsMarshal.AsSpan(list2);
		int num4 = 0;
		span2[num4] = new ActionDef("boost", "on");
		num4++;
		span2[num4] = new ActionDef("awake", "on");
		num4++;
		span2[num4] = new ActionDef("kill", "OneDrive,Teams");
		num4++;
		span2[num4] = new ActionDef("run", "C:\\Program Files (x86)\\Steam\\steam.exe", null, CloseOnExit: true);
		workspace.Actions = list2;
		num4 = 2;
		List<ActionDef> list3 = new List<ActionDef>(num4);
		CollectionsMarshal.SetCount(list3, num4);
		Span<ActionDef> span3 = CollectionsMarshal.AsSpan(list3);
		num3 = 0;
		span3[num3] = new ActionDef("boost", "off");
		num3++;
		span3[num3] = new ActionDef("awake", "off");
		workspace.OnDeactivate = list3;
		reference = workspace;
		num2++;
		ref Workspace reference2 = ref span[num2];
		Workspace workspace2 = new Workspace
		{
			Id = "preset-dev",
			Name = "Разработка",
			Icon = "code",
			Color = "#3b82f6",
			Description = "IDE, терминал, документация и фокус-таймер"
		};
		num3 = 4;
		List<ActionDef> list4 = new List<ActionDef>(num3);
		CollectionsMarshal.SetCount(list4, num3);
		Span<ActionDef> span4 = CollectionsMarshal.AsSpan(list4);
		num4 = 0;
		span4[num4] = new ActionDef("ui", "module:projects");
		num4++;
		span4[num4] = new ActionDef("open", "https://developer.mozilla.org");
		num4++;
		span4[num4] = new ActionDef("timer", "50m", "Фокус-сессия");
		num4++;
		span4[num4] = new ActionDef("awake", "on");
		workspace2.Actions = list4;
		num4 = 1;
		List<ActionDef> list5 = new List<ActionDef>(num4);
		CollectionsMarshal.SetCount(list5, num4);
		Span<ActionDef> span5 = CollectionsMarshal.AsSpan(list5);
		num3 = 0;
		span5[num3] = new ActionDef("awake", "off");
		workspace2.OnDeactivate = list5;
		reference2 = workspace2;
		num2++;
		ref Workspace reference3 = ref span[num2];
		Workspace workspace3 = new Workspace
		{
			Id = "preset-study",
			Name = "Учёба",
			Icon = "graduation-cap",
			Color = "#f59e0b",
			Description = "Заметки, помодоро 25/5, переводчик"
		};
		num3 = 3;
		List<ActionDef> list6 = new List<ActionDef>(num3);
		CollectionsMarshal.SetCount(list6, num3);
		Span<ActionDef> span6 = CollectionsMarshal.AsSpan(list6);
		num4 = 0;
		span6[num4] = new ActionDef("ui", "module:notes");
		num4++;
		span6[num4] = new ActionDef("ui", "widget:timers");
		num4++;
		span6[num4] = new ActionDef("timer", "25m", "Помодоро");
		workspace3.Actions = list6;
		reference3 = workspace3;
		num2++;
		ref Workspace reference4 = ref span[num2];
		Workspace workspace4 = new Workspace
		{
			Id = "preset-stream",
			Name = "Стрим",
			Icon = "radio",
			Color = "#ef4444",
			Description = "OBS, Discord, маркер экрана, не спать"
		};
		num4 = 3;
		List<ActionDef> list7 = new List<ActionDef>(num4);
		CollectionsMarshal.SetCount(list7, num4);
		Span<ActionDef> span7 = CollectionsMarshal.AsSpan(list7);
		num3 = 0;
		span7[num3] = new ActionDef("run", "C:\\Program Files\\obs-studio\\bin\\64bit\\obs64.exe", null, CloseOnExit: true);
		num3++;
		span7[num3] = new ActionDef("awake", "on");
		num3++;
		span7[num3] = new ActionDef("powerplan", "high");
		workspace4.Actions = list7;
		num3 = 2;
		List<ActionDef> list8 = new List<ActionDef>(num3);
		CollectionsMarshal.SetCount(list8, num3);
		Span<ActionDef> span8 = CollectionsMarshal.AsSpan(list8);
		num4 = 0;
		span8[num4] = new ActionDef("awake", "off");
		num4++;
		span8[num4] = new ActionDef("powerplan", "balanced");
		workspace4.OnDeactivate = list8;
		reference4 = workspace4;
		return list;
	}
}
