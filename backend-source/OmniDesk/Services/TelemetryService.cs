using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Runtime.Intrinsics.X86;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Win32;
using OmniDesk.Core;
using OmniDesk.Services.Ai;
using OmniDesk.Services.Audio;

namespace OmniDesk.Services;

public sealed class TelemetryService(AppPaths paths, SettingsService settings, UsageService usage, DocStore docs, HotkeyService hotkeys, AudioEngine audio, KeyRemapService remaps) : IHostedService, IDisposable
{
	private static readonly HttpClient Client = OmniServer.CreateClient(TimeSpan.FromSeconds(20L));

	private static readonly DateTime Started = DateTime.UtcNow;

	private Timer? _timer;

	private readonly object _gate = new object();

	private string StateFile => Path.Combine(paths.Data, "telemetry-state.json");

	public bool Enabled
	{
		get
		{
			bool on = default;
			return (!(settings.At("telemetry.enabled") is JsonValue v) || !v.TryGetValue<bool>(out on)) | on;
		}
	}

	private string Iid
	{
		get
		{
			if (settings.At("telemetry.id") is JsonValue v && v.TryGetValue<string>(out string s) && s.Length >= 16)
			{
				return s;
			}
			string id = Convert.ToHexString(RandomNumberGenerator.GetBytes(12)).ToLowerInvariant();
			settings.Patch(new JsonObject { ["telemetry"] = new JsonObject { ["id"] = id } });
			return id;
		}
	}

	private static string Today => DateTime.UtcNow.ToString("yyyy-MM-dd");

	public Task StartAsync(CancellationToken ct)
	{
		_timer = new Timer((object? _) =>
		{
			_ = Tick();
		}, null, TimeSpan.FromMinutes(3L), TimeSpan.FromMinutes(30L));
		return Task.CompletedTask;
	}

	public Task StopAsync(CancellationToken ct)
	{
		_timer?.Dispose();
		return Task.CompletedTask;
	}

	public void Dispose()
	{
		_timer?.Dispose();
	}

	private JsonObject State()
	{
		try
		{
			return (JsonNode.Parse(File.ReadAllText(StateFile)) as JsonObject) ?? new JsonObject();
		}
		catch
		{
			return new JsonObject();
		}
	}

	private void Save(JsonObject s)
	{
		try
		{
			File.WriteAllText(StateFile, s.ToJsonString());
		}
		catch
		{
		}
	}

	private async Task Tick()
	{
		_ = 1;
		try
		{
			if (!Enabled)
			{
				return;
			}
			JsonObject st;
			lock (_gate)
			{
				st = State();
			}
			long last = st["lastSent"]?.GetValue<long>() ?? 0;
			string d = st["day"]?.GetValue<string>();
			if (d != null && d != Today)
			{
				await Send(Build(st), CancellationToken.None);
				lock (_gate)
				{
					st = NewDay();
					Save(st);
				}
			}
			else if (DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - last < 21600000 && last > 0)
			{
				return;
			}
			await Send(Build(st), CancellationToken.None);
		}
		catch (Exception ex)
		{
			Log.Info("Статистика не отправлена: " + ex.Message);
		}
	}

	private JsonObject NewDay()
	{
		usage.Save();
		JsonObject mods = (usage.Get()["modules"] as JsonObject) ?? new JsonObject();
		return new JsonObject
		{
			["day"] = Today,
			["base"] = mods.DeepClone(),
			["lastSent"] = 0
		};
	}

	private async Task Send(JsonObject payload, CancellationToken ct)
	{
		using HttpResponseMessage res = await Client.PostAsJsonAsync(OmniServer.Url + "/api/v1/telemetry", payload, ct);
		if (!res.IsSuccessStatusCode)
		{
			throw new HttpRequestException($"сервер ответил {(int)res.StatusCode}");
		}
		lock (_gate)
		{
			JsonObject st = State();
			if (st["day"] == null)
			{
				st = NewDay();
			}
			st["lastSent"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
			Save(st);
		}
	}

	public JsonObject Build(JsonObject? st = null)
	{
		if (st == null)
		{
			st = State();
		}
		if (st["day"] == null)
		{
			st = NewDay();
			lock (_gate)
			{
				Save(st);
			}
		}
		string day = st["day"].GetValue<string>();
		JsonObject baseMods = (st["base"] as JsonObject) ?? new JsonObject();
		JsonObject now = (usage.Get()["modules"] as JsonObject) ?? new JsonObject();
		JsonObject mods = new JsonObject();
		foreach (var (id, v) in now)
		{
			int opens = (v?["opens"]?.GetValue<int>()).GetValueOrDefault() - (baseMods[id]?["opens"]?.GetValue<int>()).GetValueOrDefault();
			long ms = (v?["ms"]?.GetValue<long>()).GetValueOrDefault() - (baseMods[id]?["ms"]?.GetValue<long>()).GetValueOrDefault();
			if (opens > 0 || ms > 0)
			{
				mods[id] = new JsonObject
				{
					["opens"] = Math.Max(0, opens),
					["ms"] = Math.Max(0L, ms)
				};
			}
		}
		(string Vendor, long Vram) tuple = Gpu();
		string gpuVendor = tuple.Vendor;
		long vram = tuple.Vram;
		TimeSpan sinceMidnight = DateTime.UtcNow - DateTime.UtcNow.Date;
		TimeSpan up = DateTime.UtcNow - Started;
		return new JsonObject
		{
			["iid"] = Iid,
			["day"] = day,
			["v"] = LicenseService.AppVersion,
			["os"] = OsName(),
			["country"] = RegionService.CountryCode,
			["lang"] = CultureInfo.CurrentUICulture.Name,
			["hw"] = new JsonObject
			{
				["cpuVendor"] = CpuVendor(),
				["threads"] = Environment.ProcessorCount,
				["avx2"] = Avx2.IsSupported,
				["ramGb"] = (long)Math.Round((double)Native.Memory().TotalPhys / 1073741824.0),
				["gpuVendor"] = gpuVendor,
				["vramGb"] = vram
			},
			["modules"] = mods,
			["startupMs"] = LastStartupMs(),
			["errors"] = ErrorsToday(),
			["uptimeMin"] = (long)Math.Min(up.TotalMinutes, sinceMidnight.TotalMinutes),
			["features"] = Features()
		};
	}

	private JsonObject Features()
	{
		JsonObject f = new JsonObject();
		Try("vbcable", () => audio.Cable().InputId != null);
		Try("ollama", () => LocalModels.Exe() != null);
		Try("whisperGpu", () => LiveTranslate.Engine == "gpu");
		Try("liveTranslate", () => Directory.Exists(Path.Combine(paths.Sub("models"), "whisper")) && Directory.EnumerateFiles(Path.Combine(paths.Sub("models"), "whisper"), "*.bin").Any());
		Try("phoneLinked", () => docs.List("phone-link-devices").Count);
		Try("cloudAuto", () =>
		{
			bool value = default;
			return (settings.At("cloud.auto") is JsonValue jsonValue && jsonValue.TryGetValue<bool>(out value)) & value;
		});
		Try("remaps", () => Enumerable.Count(remaps.List(), (KeyRemapRule r) => r.Enabled));
		Try("hookActive", () => hotkeys.Active);
		Try("customTheme", () => settings.At("look.wallpaper") != null || (settings.At("accent") is JsonValue jsonValue && jsonValue.GetValue<string>() != "#7c5cff"));
		Try("proxy", () => Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Internet Settings")?.GetValue("ProxyEnable") is int num && num == 1);
		return f;
		void Try(string k, Func<JsonNode?> v)
		{
			try
			{
				f[k] = v();
			}
			catch
			{
			}
		}
	}

	private static string OsName()
	{
		try
		{
			using RegistryKey k = Registry.LocalMachine.OpenSubKey("SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion");
			int build = (int.TryParse(k?.GetValue("CurrentBuildNumber") as string, out var b) ? b : 0);
			return $"{((build >= 22000) ? "Windows 11" : "Windows 10")} {k?.GetValue("DisplayVersion")}".Trim();
		}
		catch
		{
			return "Windows";
		}
	}

	private static string CpuVendor()
	{
		try
		{
			using RegistryKey k = Registry.LocalMachine.OpenSubKey("HARDWARE\\DESCRIPTION\\System\\CentralProcessor\\0");
			string v = (k?.GetValue("VendorIdentifier") as string) ?? "";
			string result;
			if (v.Contains("Intel", StringComparison.OrdinalIgnoreCase))
			{
				result = "Intel";
			}
			else if (v.Contains("AMD", StringComparison.OrdinalIgnoreCase))
			{
				result = "AMD";
			}
			else
			{
				result = ((v.Length > 0) ? "другой" : "—");
			}
			return result;
		}
		catch
		{
			return "—";
		}
	}

	private static (string Vendor, long Vram) Gpu()
	{
		string best = "нет";
		long bestVram = 0L;
		try
		{
			using RegistryKey cls = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Class\\{4d36e968-e325-11ce-bfc1-08002be10318}");
			string[] array = cls?.GetSubKeyNames() ?? Array.Empty<string>();
			foreach (string n in array)
			{
				try
				{
					using RegistryKey s = cls.OpenSubKey(n);
					if (s?.GetValue("DriverDesc") is string g && !g.Contains("Virtual", StringComparison.OrdinalIgnoreCase) && !g.Contains("Basic", StringComparison.OrdinalIgnoreCase))
					{
						long vram;
						if (s.GetValue("HardwareInformation.qwMemorySize") is long q)
						{
							vram = q;
						}
						else
						{
							vram = ((s.GetValue("HardwareInformation.MemorySize") is byte[] mb && mb.Length >= 4) ? BitConverter.ToUInt32(mb, 0) : 0);
						}
						string vendor;
						if (g.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase))
						{
							vendor = "NVIDIA";
						}
						else if (g.Contains("AMD", StringComparison.OrdinalIgnoreCase) || g.Contains("Radeon", StringComparison.OrdinalIgnoreCase))
						{
							vendor = "AMD";
						}
						else
						{
							vendor = (g.Contains("Intel", StringComparison.OrdinalIgnoreCase) ? "Intel" : "другая");
						}
						if (vram >= bestVram)
						{
							best = vendor;
							bestVram = vram;
						}
					}
				}
				catch
				{
				}
			}
		}
		catch
		{
		}
		return (Vendor: best, Vram: (long)Math.Round((double)bestVram / 1073741824.0));
	}

	private long LastStartupMs()
	{
		try
		{
			string f = Path.Combine(paths.Sub("logs"), "startup.log");
			string line = (File.Exists(f) ? File.ReadLines(f).LastOrDefault((string l) => l.Contains("окно показано") || l.Contains("запуск в трей")) : null);
			MatchCollection m = ((line == null) ? null : Regex.Matches(line, "\\+(\\d+) мс"));
			long result;
			if (m == null || m.Count <= 0)
			{
				result = 0L;
			}
			else
			{
				result = long.Parse(m[m.Count - 1].Groups[1].Value);
			}
			return result;
		}
		catch
		{
			return 0L;
		}
	}

	private int ErrorsToday()
	{
		try
		{
			string f = Path.Combine(paths.Sub("logs"), "backend.log");
			if (!File.Exists(f))
			{
				return 0;
			}
			using FileStream fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
			if (fs.Length > 4194304)
			{
				fs.Seek(-4194304L, SeekOrigin.End);
			}
			using StreamReader r = new StreamReader(fs);
			string today = DateTime.Now.ToString("yyyy-MM-dd");
			int n = 0;
			while (true)
			{
				string line = r.ReadLine();
				if (line == null)
				{
					break;
				}
				if (line.StartsWith(today) && line.Contains("[ERROR]"))
				{
					n++;
				}
			}
			return n;
		}
		catch
		{
			return 0;
		}
	}

	public object Info()
	{
		return new
		{
			enabled = Enabled,
			lastSent = State()["lastSent"]?.GetValue<long>(),
			preview = Build()
		};
	}

	public object SetEnabled(bool on)
	{
		settings.Patch(new JsonObject { ["telemetry"] = new JsonObject { ["enabled"] = on } });
		Log.Info("Анонимная статистика: " + (on ? "включена" : "выключена"));
		return Info();
	}
}
