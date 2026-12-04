using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Text.RegularExpressions.Generated;
using System.Threading;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class BoosterService(EventHub hub, SettingsService settings, SystemInfoService sys)
{
	public const string UltimateGuid = "e9a42b02-d5df-448d-aa00-03f14749eb61";

	public const string HighGuid = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";

	public const string BalancedGuid = "381b4222-f694-41f0-9685-ff5bb260df2e";

	public const string SaverGuid = "a1841308-3541-4fab-bc81-f71556f20b4a";

	private string? _savedPlan;

	private readonly List<string> _lastReport = new List<string>();

	public bool Boosted { get; private set; }

	public DateTime? BoostedAt { get; private set; }

	[GeneratedCode("System.Text.RegularExpressions.Generator", "10.0.13.11305")]
	private static Regex PlanRx()
	{
		return _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__PlanRx_0.Instance;
	}

	public List<PowerPlan> PowerPlans()
	{
		if (!Os.IsWindows)
		{
			return new List<PowerPlan>();
		}
		string output = Shell.Run("powercfg", "/list").Output;
		return (from m in PlanRx().Matches(output)
			select new PowerPlan(m.Groups[1].Value.ToLowerInvariant(), m.Groups[2].Value.Trim(), m.Groups[3].Success)).ToList();
	}

	public string ResolvePlan(string value)
	{
		switch (value.ToLowerInvariant())
		{
		case "high":
		case "высокая":
			return "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";
		case "balanced":
		case "сбалансированная":
			return "381b4222-f694-41f0-9685-ff5bb260df2e";
		case "экономия":
		case "saver":
			return "a1841308-3541-4fab-bc81-f71556f20b4a";
		case "ultimate":
		case "максимальная":
			return PowerPlans().FirstOrDefault((PowerPlan p) => p.Name.Contains("Ultimate", StringComparison.OrdinalIgnoreCase) || p.Name.Contains("Максимальная", StringComparison.OrdinalIgnoreCase))?.Guid ?? AddUltimatePlan();
		default:
			return value;
		}
	}

	public void SetPowerPlan(string guidOrAlias)
	{
		string guid = ResolvePlan(guidOrAlias);
		var (code, output) = Shell.Run("powercfg", "/setactive " + guid);
		if (code != 0)
		{
			throw new ApiException("powercfg: " + output.Trim());
		}
		hub.Publish("booster.changed", State());
	}

	public string AddUltimatePlan()
	{
		(int Exit, string Output) tuple = Shell.Run("powercfg", "-duplicatescheme e9a42b02-d5df-448d-aa00-03f14749eb61");
		int code = tuple.Exit;
		string output = tuple.Output;
		Match m = Regex.Match(output, "[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}");
		if (code != 0 || !m.Success)
		{
			throw new ApiException("Не удалось добавить план «Максимальная производительность»");
		}
		return m.Value.ToLowerInvariant();
	}

	public int Kill(IEnumerable<string> namesOrPids)
	{
		int self = Environment.ProcessId;
		int killed = 0;
		foreach (string raw in namesOrPids)
		{
			string token = raw.Trim();
			if (token.Length == 0)
			{
				continue;
			}
			Process[] procs = (int.TryParse(token, out var pid) ? (from result in new Process[1] { SafeGet(pid) }
				where result != null
				select (result)).ToArray() : Process.GetProcessesByName(Path.GetFileNameWithoutExtension(token)));
			Process[] array = procs;
			foreach (Process p in array)
			{
				using (p)
				{
					if (p.Id != self && p.Id > 4)
					{
						try
						{
							p.Kill(entireProcessTree: true);
							killed++;
						}
						catch
						{
						}
					}
				}
			}
		}
		return killed;
	}

	private static Process? SafeGet(int pid)
	{
		try
		{
			return Process.GetProcessById(pid);
		}
		catch
		{
			return null;
		}
	}

	public TrimResult TrimMemory()
	{
		ulong before = Native.Memory().AvailPhys;
		int trimmed = 0;
		Process[] processes = Process.GetProcesses();
		foreach (Process p in processes)
		{
			using (p)
			{
				try
				{
					if (p.Id > 4 && Native.EmptyWorkingSet(p.Handle))
					{
						trimmed++;
					}
				}
				catch
				{
				}
			}
		}
		Thread.Sleep(300);
		ulong after = Native.Memory().AvailPhys;
		return new TrimResult(trimmed, (after > before) ? (after - before) : 0, before, after);
	}

	public void SetPriority(int pid, string level)
	{
		using Process p = Process.GetProcessById(pid);
		Process process = p;
		process.PriorityClass = level switch
		{
			"realtime" => ProcessPriorityClass.RealTime, 
			"high" => ProcessPriorityClass.High, 
			"above" => ProcessPriorityClass.AboveNormal, 
			"below" => ProcessPriorityClass.BelowNormal, 
			"idle" => ProcessPriorityClass.Idle, 
			_ => ProcessPriorityClass.Normal, 
		};
	}

	public object Boost()
	{
		JsonObject cfg = (settings.At("booster") as JsonObject) ?? new JsonObject();
		List<string> report = new List<string>();
		try
		{
			PowerPlan active = PowerPlans().FirstOrDefault((PowerPlan p) => p.Active);
			if (_savedPlan == null)
			{
				_savedPlan = active?.Guid;
			}
			string plan = cfg.Str("powerPlan");
			if (string.IsNullOrWhiteSpace(plan))
			{
				plan = "high";
			}
			SetPowerPlan(plan);
			report.Add("План питания: " + PowerPlans().FirstOrDefault((PowerPlan p) => p.Active)?.Name);
		}
		catch (Exception ex)
		{
			report.Add("План питания не изменён: " + ex.Message);
		}
		if (cfg["killList"] is JsonArray { Count: >0 } kill)
		{
			int n = Kill(kill.Select((JsonNode k) => k?.GetValue<string>() ?? ""));
			report.Add($"Завершено процессов: {n}");
		}
		if (cfg.Bool("trimMemory", def: true))
		{
			TrimResult t = TrimMemory();
			report.Add($"Освобождено памяти: {t.Freed / 1024 / 1024} МБ");
		}
		Boosted = true;
		BoostedAt = DateTime.Now;
		_lastReport.Clear();
		_lastReport.AddRange(report);
		hub.Publish("booster.changed", State());
		hub.Notify("Game Booster", "Режим ускорения включён\n" + string.Join("\n", report), "booster", "success");
		return State();
	}

	public object Restore()
	{
		if (_savedPlan != null)
		{
			try
			{
				SetPowerPlan(_savedPlan);
			}
			catch
			{
			}
			_savedPlan = null;
		}
		Boosted = false;
		BoostedAt = null;
		hub.Publish("booster.changed", State());
		hub.Notify("Game Booster", "Обычный режим восстановлен", "booster");
		return State();
	}

	public object State()
	{
		return new
		{
			boosted = Boosted,
			boostedAt = BoostedAt,
			report = _lastReport
		};
	}

	public object Candidates()
	{
		sys.Processes();
		Thread.Sleep(500);
		string[] system = new string[33]
		{
			"System", "Idle", "svchost", "csrss", "wininit", "winlogon", "services", "lsass", "smss", "dwm",
			"explorer", "fontdrvhost", "Registry", "Memory Compression", "OmniDesk.Backend", "electron", "OmniDesk", "booster-core", "BoosterService", "Game Booster",
			"audiodg", "spoolsv", "SearchHost", "StartMenuExperienceHost", "ShellExperienceHost", "ctfmon", "sihost", "taskhostw", "RuntimeBroker", "conhost",
			"MsMpEng", "SecurityHealthService", "NisSrv"
		};
		return (from g in (from p in sys.Processes()
				where !system.Contains(p.Name, StringComparer.OrdinalIgnoreCase)
				select p).GroupBy((ProcInfo p) => p.Name, StringComparer.OrdinalIgnoreCase)
			select new
			{
				name = g.Key,
				count = g.Count(),
				memory = g.Sum((ProcInfo x) => x.Memory),
				cpu = Math.Round(g.Sum((ProcInfo x) => x.Cpu), 1),
				title = g.Select((ProcInfo x) => x.Title).FirstOrDefault((string t) => !string.IsNullOrEmpty(t))
			} into x
			orderby x.memory descending
			select x).Take(60).ToList();
	}
}
