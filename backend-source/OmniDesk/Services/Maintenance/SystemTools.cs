using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Win32;
using OmniDesk.Core;

namespace OmniDesk.Services.Maintenance;

public sealed class SystemTools(EventHub hub)
{
	public sealed record Volume(string Letter, string Label, string Fs, long Size, long Free, string Media, string Bus, string Model);

	private readonly Dictionary<string, JsonObject> _jobs = new Dictionary<string, JsonObject>();

	private static readonly Regex Pct = new Regex("(\\d{1,3}(?:[.,]\\d)?)\\s*%", RegexOptions.Compiled);

	public async Task<List<Volume>> Volumes()
	{
		Os.RequireWindows("Оптимизация дисков");
		string outp = (await Task.Run(() => Shell.Run("powershell.exe", "-NoProfile -NonInteractive -Command \"$ErrorActionPreference='SilentlyContinue'; [Console]::OutputEncoding=[Text.Encoding]::UTF8; $d=@{}; Get-PhysicalDisk | % { $d[[string]$_.DeviceId]=$_ }; Get-Volume | ? { $_.DriveLetter -and $_.DriveType -eq 'Fixed' -or $_.DriveType -eq 'Removable' } | % { $p = Get-Partition -DriveLetter $_.DriveLetter; $pd = $d[[string]$p.DiskNumber]; [pscustomobject]@{ letter=[string]$_.DriveLetter; label=$_.FileSystemLabel; fs=$_.FileSystem; size=$_.Size; free=$_.SizeRemaining; media=[string]$pd.MediaType; bus=[string]$pd.BusType; model=$pd.FriendlyName } } | ConvertTo-Json -Compress\"", 30000, Encoding.UTF8))).Item2;
		List<Volume> list = new List<Volume>();
		try
		{
			JsonNode n = JsonNode.Parse(outp.Trim());
			foreach (JsonNode x in (n is JsonArray a) ? a : new JsonArray((JsonNode)n))
			{
				if (x is JsonObject o)
				{
					string l = o.Str("letter");
					if (l != null && l.Length == 1)
					{
						List<Volume> list2 = list;
						string letter = l;
						string label = o.Str("label") ?? "";
						string fs = o.Str("fs") ?? "";
						long valueOrDefault = o.Long("size").GetValueOrDefault();
						long valueOrDefault2 = o.Long("free").GetValueOrDefault();
						string text = o.Str("media");
						string media;
						if (text == "SSD")
						{
							media = "ssd";
						}
						else
						{
							media = ((!(text == "HDD")) ? "unknown" : "hdd");
						}
						list2.Add(new Volume(letter, label, fs, valueOrDefault, valueOrDefault2, media, o.Str("bus") ?? "", o.Str("model") ?? ""));
					}
				}
			}
		}
		catch
		{
		}
		if (list.Count == 0)
		{
			list = (from d in Os.Drives()
				where d.IsReady && d.DriveType == DriveType.Fixed
				select new Volume(d.Name.Substring(0, 1), d.VolumeLabel, d.DriveFormat, d.TotalSize, d.TotalFreeSpace, "unknown", "", "")).ToList();
		}
		return list.OrderBy((Volume v) => v.Letter).ToList();
	}

	public object Jobs()
	{
		lock (_jobs)
		{
			return _jobs.Values.Select((JsonObject j) => j.DeepClone()).ToList();
		}
	}

	public string StartJob(string kind, string title, Func<Action<Elevated.Line>, Task<JsonNode?>> run)
	{
		string id = Guid.NewGuid().ToString("N").Substring(0, 10);
		JsonObject job = new JsonObject
		{
			["id"] = id,
			["kind"] = kind,
			["title"] = title,
			["percent"] = null,
			["text"] = "Ожидание подтверждения Windows…",
			["log"] = new JsonArray(),
			["done"] = false,
			["started"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
		};
		lock (_jobs)
		{
			_jobs[id] = job;
		}
		Publish();
		Task.Run(async () =>
		{
			try
			{
				JsonNode res = await run((Elevated.Line line) =>
				{
					lock (_jobs)
					{
						double? percent = line.Percent;
						if (percent.HasValue)
						{
							double valueOrDefault = percent.GetValueOrDefault();
							job["percent"] = valueOrDefault;
						}
						if (!string.IsNullOrWhiteSpace(line.Text))
						{
							job["text"] = line.Text;
							JsonArray jsonArray = (JsonArray)job["log"];
							jsonArray.Add(line.Text);
							while (jsonArray.Count > 200)
							{
								jsonArray.RemoveAt(0);
							}
						}
					}
					Publish();
				});
				lock (_jobs)
				{
					job["result"] = res?.DeepClone();
					job["done"] = true;
					job["percent"] = 100;
				}
			}
			catch (Exception ex)
			{
				lock (_jobs)
				{
					job["error"] = ex.Message;
					job["done"] = true;
				}
			}
			Publish();
		});
		return id;
		void Publish()
		{
			lock (_jobs)
			{
				hub.Publish("maint.job", job.DeepClone());
			}
		}
	}

	private static double? Percent(string line)
	{
		Match m = Pct.Match(line);
		if (!m.Success || !double.TryParse(m.Groups[1].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) || !(v <= 100.0))
		{
			return null;
		}
		return v;
	}

	public static async Task ElevatedDefrag(JsonObject a, ElevatedOut o)
	{
		string letter = (((string?)a["drive"]) ?? "").Trim().ToUpperInvariant();
		if (letter.Length != 1 || letter[0] < 'A' || letter[0] > 'Z')
		{
			throw new Exception("Неверный диск");
		}
		bool analyze = (string?)a["mode"] == "analyze";
		List<string> lines = new List<string>();
		string defrag = Path.Combine(Environment.SystemDirectory, "defrag.exe");
		int code = await ElevatedTasks.RunTool(defrag, letter + ": " + (analyze ? "/A" : "/O") + " /U /V", (string line) =>
		{
			line = line.Trim();
			if (line.Length != 0)
			{
				lines.Add(line);
				double? num = Percent(line);
				if (num.HasValue)
				{
					o.Progress(num.Value, line);
				}
				else
				{
					o.Text(line);
				}
			}
		});
		Match frag = lines.Select((string l) => Regex.Match(l, "(фрагмент|fragment)[^=:]*[=:]\\s*(\\d+)\\s*%", RegexOptions.IgnoreCase)).FirstOrDefault((Match m) => m.Success);
		o.Result(new
		{
			code = code,
			fragmented = ((frag != null) ? new int?(int.Parse(frag.Groups[2].Value)) : ((int?)null)),
			output = lines.TakeLast(60).ToList()
		});
	}

	public static async Task ElevatedSfc(ElevatedOut o)
	{
		List<string> lines = new List<string>();
		int code = await ElevatedTasks.RunTool(Path.Combine(Environment.SystemDirectory, "sfc.exe"), "/scannow", (string line) =>
		{
			line = line.Trim();
			if (line.Length != 0)
			{
				lines.Add(line);
				double? num = Percent(line);
				if (num.HasValue)
				{
					o.Progress(num.Value, line);
				}
				else
				{
					o.Text(line);
				}
			}
		}, Encoding.Unicode);
		string all = string.Join("\n", lines);
		string status;
		if (Regex.IsMatch(all, "не обнаружила нарушений|did not find any integrity violations", RegexOptions.IgnoreCase))
		{
			status = "ok";
		}
		else if (Regex.IsMatch(all, "успешно (их )?восстановила|successfully repaired", RegexOptions.IgnoreCase))
		{
			status = "repaired";
		}
		else if (Regex.IsMatch(all, "не (может|удалось) восстановить|unable to fix", RegexOptions.IgnoreCase))
		{
			status = "broken";
		}
		else
		{
			status = (Regex.IsMatch(all, "ожидает|pending|перезагруз", RegexOptions.IgnoreCase) ? "reboot" : "unknown");
		}
		o.Result(new
		{
			code = code,
			status = status,
			output = lines.TakeLast(40).ToList()
		});
	}

	public static async Task ElevatedDism(JsonObject a, ElevatedOut o)
	{
		string mode = (string?)a["mode"] switch
		{
			"check" => "/CheckHealth", 
			"scan" => "/ScanHealth", 
			"restore" => "/RestoreHealth", 
			"cleanup" => "/StartComponentCleanup", 
			_ => throw new Exception("Неверный режим"), 
		};
		List<string> lines = new List<string>();
		string target = ((mode == "/StartComponentCleanup") ? "/Online /Cleanup-Image /StartComponentCleanup" : ("/Online /Cleanup-Image " + mode));
		int code = await ElevatedTasks.RunTool(Path.Combine(Environment.SystemDirectory, "dism.exe"), target + " /English", (string line) =>
		{
			line = line.Trim();
			if (line.Length != 0)
			{
				lines.Add(line);
				double? num = Percent(line);
				if (num.HasValue)
				{
					o.Progress(num.Value);
				}
				else
				{
					o.Text(line);
				}
			}
		});
		string all = string.Join("\n", lines);
		string status;
		if (Regex.IsMatch(all, "No component store corruption detected", RegexOptions.IgnoreCase))
		{
			status = "ok";
		}
		else if (Regex.IsMatch(all, "restore operation completed successfully", RegexOptions.IgnoreCase))
		{
			status = "repaired";
		}
		else if (Regex.IsMatch(all, "component store is repairable", RegexOptions.IgnoreCase))
		{
			status = "repairable";
		}
		else
		{
			status = ((code == 0) ? "done" : "error");
		}
		o.Result(new
		{
			code = code,
			status = status,
			output = lines.Where((string l) => !Percent(l).HasValue).TakeLast(30).ToList()
		});
	}

	public static bool ProtectionOn()
	{
		try
		{
			using RegistryKey k = Registry.LocalMachine.OpenSubKey("SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\SystemRestore");
			if (k?.GetValue("DisableSR") is int d && d == 1)
			{
				return false;
			}
			return k?.GetValue("RPSessionInterval") is int i && i != 0;
		}
		catch
		{
			return false;
		}
	}

	private static async Task<string> RunPs(string script, ElevatedOut? o = null)
	{
		StringBuilder sb = new StringBuilder();
		string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes("[Console]::OutputEncoding=[Text.Encoding]::UTF8; $ErrorActionPreference='Stop'; " + script));
		int code = await ElevatedTasks.RunTool("powershell.exe", "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + encoded, (string l) =>
		{
			sb.AppendLine(l);
		}, Encoding.UTF8);
		if (code != 0)
		{
			string t = sb.ToString().Trim();
			throw new Exception((t != null && t.Length > 0) ? t.Split('\n')[0] : $"PowerShell: код {code}");
		}
		return sb.ToString();
	}

	public static async Task ElevatedRestoreList(ElevatedOut o)
	{
		string json = await RunPs("Get-ComputerRestorePoint | % { [pscustomobject]@{ seq=$_.SequenceNumber; desc=$_.Description; type=$_.RestorePointType; time=([Management.ManagementDateTimeConverter]::ToDateTime($_.CreationTime)).ToUniversalTime().ToString('o') } } | ConvertTo-Json -Compress");
		JsonNode n = (string.IsNullOrWhiteSpace(json) ? new JsonArray() : JsonNode.Parse(json.Trim()));
		o.Result(new
		{
			points = ((n is JsonArray arr) ? arr : new JsonArray((JsonNode)n)),
			protection = ProtectionOn()
		});
	}

	public static async Task ElevatedRestoreCreate(JsonObject a, ElevatedOut o)
	{
		string desc = Regex.Replace(((string?)a["description"]) ?? "OmniDesk", "[^\\p{L}\\p{N} .,:_()-]", "").Trim();
		if (desc.Length == 0)
		{
			desc = "OmniDesk";
		}
		if (desc.Length > 60)
		{
			desc = desc.Substring(0, 60);
		}
		o.Text("Создаю точку восстановления (может занять минуту)…");
		await RunPs("$k='HKLM:\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\SystemRestore'; $old=(Get-ItemProperty $k -Name SystemRestorePointCreationFrequency -ErrorAction SilentlyContinue).SystemRestorePointCreationFrequency; Set-ItemProperty $k -Name SystemRestorePointCreationFrequency -Value 0 -Type DWord; try { Checkpoint-Computer -Description '" + desc.Replace("'", "") + "' -RestorePointType MODIFY_SETTINGS } finally { if ($null -eq $old) { Remove-ItemProperty $k -Name SystemRestorePointCreationFrequency -ErrorAction SilentlyContinue } else { Set-ItemProperty $k -Name SystemRestorePointCreationFrequency -Value $old } }");
		o.Result(new
		{
			ok = true
		});
	}

	public static async Task ElevatedRestoreEnable(JsonObject a, ElevatedOut o)
	{
		string drive = Environment.GetEnvironmentVariable("SystemDrive") ?? "C:";
		await RunPs($"Enable-ComputerRestore -Drive '{drive}\\'; vssadmin resize shadowstorage /for={drive} /on={drive} /maxsize=8% | Out-Null");
		o.Result(new
		{
			ok = true,
			protection = ProtectionOn()
		});
	}

	public static void OpenRestoreWizard()
	{
		Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "rstrui.exe"))
		{
			UseShellExecute = true
		});
	}
}
