using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using OmniDesk.Core;

namespace OmniDesk.Services.Ai;

public sealed class LocalModels(SettingsService settings, EventHub hub, AppPaths paths)
{
	public sealed record CatalogModel(string Id, string Name, string Family, double Params, double SizeGb, bool Tools, string About);

	public sealed record Hardware(double RamGb, double FreeRamGb, string Gpu, double VramGb, int Cores);

	public sealed class Pull
	{
		public string Name { get; set; } = "";

		public string Status { get; set; } = "";

		public long Done { get; set; }

		public long Total { get; set; }

		public string? Error { get; set; }

		public bool Finished { get; set; }
	}

	public sealed record InstallState(bool Finished, string Status, long Done = 0L, long Total = 0L, string? Error = null);

	private struct MemStatus
	{
		public uint Length;

		public uint MemoryLoad;

		public ulong TotalPhys;

		public ulong AvailPhys;

		public ulong TotalPageFile;

		public ulong AvailPageFile;

		public ulong TotalVirtual;

		public ulong AvailVirtual;

		public ulong AvailExtendedVirtual;
	}

	public static readonly List<CatalogModel> Catalog;

	private readonly SemaphoreSlim _starting = new SemaphoreSlim(1, 1);

	private readonly Dictionary<string, string> _imports = new Dictionary<string, string>();

	private readonly Dictionary<string, Pull> _pulls = new Dictionary<string, Pull>();

	private readonly Dictionary<string, CancellationTokenSource> _pullCts = new Dictionary<string, CancellationTokenSource>();

	private const string SetupUrl = "https://ollama.com/download/OllamaSetup.exe";

	private InstallState? _install;

	private string BaseUrl => settings.Str("ai.providers.ollama.baseUrl", "http://127.0.0.1:11434").TrimEnd('/');

	private bool IsLocal
	{
		get
		{
			if (Uri.TryCreate(BaseUrl, UriKind.Absolute, out Uri u))
			{
				if (!u.IsLoopback)
				{
					return u.Host == "localhost";
				}
				return true;
			}
			return false;
		}
	}

	private string? CustomDir
	{
		get
		{
			string d = settings.Str("ai.localModelsDir");
			if (d == null || d.Length <= 0)
			{
				return null;
			}
			return d;
		}
	}

	public static string? Exe()
	{
		List<string> cands = new List<string>
		{
			Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Ollama", "ollama.exe"),
			Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Ollama", "ollama.exe")
		};
		string exe = (OperatingSystem.IsWindows() ? "ollama.exe" : "ollama");
		if (!OperatingSystem.IsWindows())
		{
			cands.AddRange(new _003C_003Ez__ReadOnlyArray<string>(new string[2] { "/usr/local/bin/ollama", "/usr/bin/ollama" }));
		}
		string[] array = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
		foreach (string dir in array)
		{
			cands.Add(Path.Combine(dir.Trim('"'), exe));
		}
		return cands.FirstOrDefault(File.Exists);
	}

	private async Task<bool> Alive(CancellationToken ct)
	{
		try
		{
			using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
			cts.CancelAfter(1500);
			using HttpResponseMessage res = await Http.Client.GetAsync(BaseUrl + "/api/version", cts.Token);
			return res.IsSuccessStatusCode;
		}
		catch (Exception) when (!ct.IsCancellationRequested)
		{
			return false;
		}
	}

	public async Task<bool> EnsureRunning(CancellationToken ct = default(CancellationToken))
	{
		if (await Alive(ct))
		{
			return true;
		}
		if (!IsLocal)
		{
			return false;
		}
		await _starting.WaitAsync(ct);
		try
		{
			if (await Alive(ct))
			{
				return true;
			}
			string exe = Exe();
			if (exe == null)
			{
				return false;
			}
			ProcessStartInfo psi = new ProcessStartInfo(exe, "serve")
			{
				UseShellExecute = false,
				CreateNoWindow = true,
				WorkingDirectory = Path.GetDirectoryName(exe)
			};
			if (Uri.TryCreate(BaseUrl, UriKind.Absolute, out Uri u) && u.Port != 11434)
			{
				psi.Environment["OLLAMA_HOST"] = $"127.0.0.1:{u.Port}";
			}
			psi.Environment["OLLAMA_MODELS"] = ModelsDir();
			Process.Start(psi);
			Log.Info("Ollama: запускаю " + exe + " serve");
			for (int i = 0; i < 40; i++)
			{
				await Task.Delay(500, ct);
				if (await Alive(ct))
				{
					return true;
				}
			}
			return false;
		}
		catch (Exception ex) when (!(ex is OperationCanceledException))
		{
			Log.Error("Ollama: запуск", ex);
			return false;
		}
		finally
		{
			_starting.Release();
		}
	}

	public async Task<List<(string Name, long Size)>> Installed(CancellationToken ct = default(CancellationToken))
	{
		if (await EnsureRunning(ct))
		{
			try
			{
				JsonNode? jsonNode = (await Http.GetJson(BaseUrl + "/api/tags", ct))["models"];
				return ((jsonNode != null) ? (from m in jsonNode.AsArray().OfType<JsonObject>()
					select (m.Str("name") ?? "", m.Long("size").GetValueOrDefault()) into m
					where m.Item1.Length > 0
					select m).ToList() : null) ?? new List<(string, long)>();
			}
			catch (Exception ex) when (!(ex is OperationCanceledException))
			{
				Log.Info("Ollama: список моделей: " + ex.Message);
			}
		}
		return FromDisk();
	}

	private string ModelsDir()
	{
		string c = CustomDir;
		if (c != null && IsOllamaStore(c))
		{
			return c;
		}
		string env = Environment.GetEnvironmentVariable("OLLAMA_MODELS") ?? Environment.GetEnvironmentVariable("OLLAMA_MODELS", EnvironmentVariableTarget.User) ?? Environment.GetEnvironmentVariable("OLLAMA_MODELS", EnvironmentVariableTarget.Machine);
		if (string.IsNullOrWhiteSpace(env))
		{
			return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".ollama", "models");
		}
		return env;
	}

	private List<(string, long)> FromDisk()
	{
		List<(string, long)> res = new List<(string, long)>();
		string root = Path.Combine(ModelsDir(), "manifests");
		if (!Directory.Exists(root))
		{
			return res;
		}
		foreach (string f in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
		{
			string[] parts = Path.GetRelativePath(root, f).Split(Path.DirectorySeparatorChar);
			if (parts.Length < 4)
			{
				continue;
			}
			string obj = parts[0];
			string text = string.Join('/', parts[1..^2]);
			string tag = parts[^1];
			string ns = text;
			string reg = obj;
			string model = parts[^2];
			string name;
			if (reg == "registry.ollama.ai")
			{
				name = ((ns == "library") ? (model + ":" + tag) : $"{ns}/{model}:{tag}");
			}
			else
			{
				name = $"{reg}/{ns}/{model}:{tag}";
			}
			long size = 0L;
			try
			{
				JsonArray obj2 = JsonNode.Parse(File.ReadAllText(f))?["layers"] as JsonArray;
				size = ((obj2 != null) ? obj2.Sum((JsonNode l) => l.Long("size").GetValueOrDefault()) : 0);
			}
			catch
			{
			}
			res.Add((name, size));
		}
		return res;
	}

	public async Task<string?> ResolveModel(string? wanted, CancellationToken ct)
	{
		List<(string, long)> list = await Installed(ct);
		if (list.Count == 0)
		{
			return wanted;
		}
		if (!string.IsNullOrWhiteSpace(wanted))
		{
			string w = wanted.Trim();
			(string, long) hit = list.FirstOrDefault(((string Name, long Size) m) => m.Name.Equals(w, StringComparison.OrdinalIgnoreCase) || m.Name.Equals(w + ":latest", StringComparison.OrdinalIgnoreCase));
			if (hit.Item1 != null)
			{
				return hit.Item1;
			}
		}
		Hardware hw = Machine();
		List<(string, long)> fast = list.Where(((string Name, long Size) m) => Rate((double)m.Size / 1073741824.0, hw).Level == "fast").OrderByDescending(((string Name, long Size) m) => m.Size).ToList();
		string pick = ((fast.Count > 0) ? fast[0].Item1 : list.OrderBy(((string Name, long Size) m) => m.Size).First().Item1);
		if (settings.Str("ai.providers.ollama.model") != pick)
		{
			settings.Patch(new JsonObject { ["ai"] = new JsonObject { ["providers"] = new JsonObject { ["ollama"] = new JsonObject { ["model"] = pick } } } });
			Log.Info($"Ollama: модели «{wanted}» нет, выбрана скачанная «{pick}»");
		}
		return pick;
	}

	private static bool IsOllamaStore(string dir)
	{
		if (Directory.Exists(Path.Combine(dir, "manifests")))
		{
			return Directory.Exists(Path.Combine(dir, "blobs"));
		}
		return false;
	}

	private static List<(string Path, long Size)> Gguf(string dir)
	{
		try
		{
			return (from f in Directory.EnumerateFiles(dir, "*.gguf", new EnumerationOptions
				{
					RecurseSubdirectories = true,
					MaxRecursionDepth = 4,
					IgnoreInaccessible = true
				})
				where !Path.GetFileName(f).StartsWith("mmproj", StringComparison.OrdinalIgnoreCase)
				select (f: f, Length: new FileInfo(f).Length) into x
				where x.Length > 50000000
				orderby x.f
				select x).Take(100).ToList();
		}
		catch
		{
			return new List<(string, long)>();
		}
	}

	public async Task<object> SetModelsDir(string? dir, CancellationToken ct)
	{
		dir = (string.IsNullOrWhiteSpace(dir) ? null : Path.GetFullPath(dir.Trim().Trim('"')));
		if (dir != null && !Directory.Exists(dir))
		{
			throw new ApiException("Папка не найдена");
		}
		if (dir != null && !IsOllamaStore(dir) && IsOllamaStore(Path.Combine(dir, "models")))
		{
			dir = Path.Combine(dir, "models");
		}
		string prev = CustomDir;
		bool wasStore = prev != null && IsOllamaStore(prev);
		settings.Patch(new JsonObject { ["ai"] = new JsonObject { ["localModelsDir"] = dir ?? "" } });
		if ((dir != null && IsOllamaStore(dir)) || ((dir == null) & wasStore))
		{
			Environment.SetEnvironmentVariable("OLLAMA_MODELS", dir, EnvironmentVariableTarget.User);
			Environment.SetEnvironmentVariable("OLLAMA_MODELS", dir);
			await RestartOllama(ct);
			Log.Info("Ollama: папка моделей — " + (dir ?? "стандартная"));
		}
		hub.Publish("localai.changed", new { });
		return await State(ct);
	}

	private async Task RestartOllama(CancellationToken ct)
	{
		if (!IsLocal)
		{
			return;
		}
		string[] array = new string[2] { "ollama app", "ollama" };
		foreach (string name in array)
		{
			Process[] processesByName = Process.GetProcessesByName(name);
			foreach (Process p in processesByName)
			{
				try
				{
					p.Kill(entireProcessTree: true);
					p.WaitForExit(5000);
				}
				catch
				{
				}
				finally
				{
					p.Dispose();
				}
			}
		}
		await Task.Delay(800, ct);
		await EnsureRunning(ct);
	}

	public object Import(string path)
	{
		if (!File.Exists(path) || !path.EndsWith(".gguf", StringComparison.OrdinalIgnoreCase))
		{
			throw new ApiException("Файл модели не найден");
		}
		string exe = Exe() ?? throw new ApiException("Ollama не установлена");
		string name = Regex.Replace(Path.GetFileNameWithoutExtension(path).ToLowerInvariant(), "[^a-z0-9._-]+", "-").Trim(new char[2] { '-', '.' });
		if (name.Length == 0)
		{
			name = "model";
		}
		if (name.Length > 60)
		{
			name = name.Substring(0, 60);
		}
		lock (_imports)
		{
			if (_imports.TryGetValue(path, out string st) && st == "importing")
			{
				return new
				{
					ok = true
				};
			}
			_imports[path] = "importing";
		}
		hub.Publish("localai.changed", new { });
		Task.Run(async () =>
		{
			string mf = Path.Combine(Path.GetTempPath(), $"omnidesk-modelfile-{Guid.NewGuid():N}");
			try
			{
				if (!(await EnsureRunning()))
				{
					throw new ApiException("Ollama не запускается");
				}
				await File.WriteAllTextAsync(mf, "FROM \"" + path + "\"\n");
				ProcessStartInfo psi = new ProcessStartInfo(exe, $"create {name} -f \"{mf}\"")
				{
					UseShellExecute = false,
					CreateNoWindow = true,
					RedirectStandardOutput = true,
					RedirectStandardError = true
				};
				using Process p = Process.Start(psi);
				Task<string> err = p.StandardError.ReadToEndAsync();
				await p.StandardOutput.ReadToEndAsync();
				await p.WaitForExitAsync();
				if (p.ExitCode != 0)
				{
					throw new ApiException(Http.Trim(await err));
				}
				lock (_imports)
				{
					_imports[path] = "done:" + name;
				}
				Log.Info("Ollama: импортирована модель " + name + " из " + path);
			}
			catch (Exception ex)
			{
				lock (_imports)
				{
					_imports[path] = "error:" + ex.Message;
				}
				Log.Info("Ollama: импорт " + path + ": " + ex.Message);
			}
			finally
			{
				try
				{
					File.Delete(mf);
				}
				catch
				{
				}
			}
			hub.Publish("localai.changed", new { });
		});
		return new
		{
			ok = true,
			name = name
		};
	}

	private object FolderInfo()
	{
		string dir = CustomDir;
		List<(string, long)> gguf = ((dir != null && !IsOllamaStore(dir)) ? Gguf(dir) : new List<(string, long)>());
		lock (_imports)
		{
			string dir2 = dir;
			string defaultDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".ollama", "models");
			string active = ModelsDir();
			string kind;
			if (dir == null)
			{
				kind = "default";
			}
			else if (IsOllamaStore(dir))
			{
				kind = "ollama";
			}
			else
			{
				kind = ((gguf.Count > 0) ? "gguf" : "empty");
			}
			return new
			{
				dir = dir2,
				defaultDir = defaultDir,
				active = active,
				kind = kind,
				gguf = gguf.Select(((string Path, long Size) g) => new
				{
					path = g.Path,
					name = Path.GetFileName(g.Path),
					size = g.Size,
					state = _imports.GetValueOrDefault(g.Path)
				})
			};
		}
	}

	public static Hardware Machine()
	{
		Native.MemoryStatusEx ms = Native.Memory();
		var (gpu, vram) = BestGpu();
		return new Hardware(Math.Round((double)ms.TotalPhys / 1073741824.0, 1), Math.Round((double)ms.AvailPhys / 1073741824.0, 1), gpu, Math.Round((double)vram / 1073741824.0, 1), Environment.ProcessorCount);
	}

	public static (string Level, string Text) Rate(double sizeGb, Hardware hw)
	{
		double need = sizeGb * 1.2 + 0.8;
		if (hw.VramGb >= need)
		{
			return (Level: "fast", Text: "Пойдёт быстро — поместится в видеопамять");
		}
		if (hw.VramGb + hw.RamGb * 0.5 >= need)
		{
			return (Level: "slow", Text: (hw.VramGb >= 2.0) ? "Часть модели будет на процессоре — ответы медленнее, компьютер может подлагивать" : "Без подходящей видеокарты — на процессоре: медленно, возможны лаги в играх и программах");
		}
		return (Level: "heavy", Text: $"Слишком тяжёлая для этого ПК: нужно ~{Math.Ceiling(need)} ГБ памяти — будет очень медленно и всё зависнет");
	}

	public async Task<object> State(CancellationToken ct)
	{
		Hardware hw = Machine();
		string exe = Exe();
		bool flag = exe != null;
		bool flag2 = flag;
		if (flag2)
		{
			flag2 = await EnsureRunning(ct);
		}
		bool running = flag2;
		List<(string, long)> list = ((exe == null && IsLocal) ? new List<(string, long)>() : (await Installed(ct)));
		List<(string, long)> installed = list;
		HashSet<string> names = installed.Select(((string Name, long Size) m) => m.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
		lock (_pulls)
		{
			return new
			{
				ollama = new
				{
					installed = (exe != null || !IsLocal),
					running = running,
					path = exe,
					baseUrl = BaseUrl
				},
				hardware = hw,
				current = settings.Str("ai.providers.ollama.model"),
				installedModels = installed.Select(((string Name, long Size) m) =>
				{
					CatalogModel catalogModel = Catalog.FirstOrDefault((CatalogModel c) => c.Id.Equals(m.Name, StringComparison.OrdinalIgnoreCase));
					(string, string) tuple = Rate((double)m.Size / 1073741824.0, hw);
					return new
					{
						name = m.Name,
						size = m.Size,
						title = catalogModel?.Name,
						tools = (catalogModel?.Tools ?? GuessTools(m.Name)),
						level = tuple.Item1,
						rating = tuple.Item2
					};
				}),
				catalog = Catalog.Select((CatalogModel c) =>
				{
					(string, string) tuple = Rate(c.SizeGb, hw);
					return new
					{
						Id = c.Id,
						Name = c.Name,
						Family = c.Family,
						Params = c.Params,
						SizeGb = c.SizeGb,
						Tools = c.Tools,
						About = c.About,
						installed = names.Contains(c.Id),
						level = tuple.Item1,
						rating = tuple.Item2
					};
				}),
				pulls = _pulls.Values.ToList(),
				folder = FolderInfo(),
				installing = _install
			};
		}
	}

	private static bool GuessTools(string name)
	{
		return new string[11]
		{
			"qwen2.5", "qwen3", "llama3.1", "llama3.2", "llama3.3", "mistral", "mistral-nemo", "command-r", "hermes", "firefunction",
			"granite3"
		}.Any((string f) => name.StartsWith(f, StringComparison.OrdinalIgnoreCase));
	}

	public object StartPull(string name)
	{
		name = name.Trim();
		if (name.Length == 0 || name.Length > 200 || name.Any((char ch) => char.IsWhiteSpace(ch) || ch == '"'))
		{
			throw new ApiException("Неверное имя модели");
		}
		lock (_pulls)
		{
			if (_pulls.TryGetValue(name, out Pull cur) && !cur.Finished)
			{
				return cur;
			}
			Pull p = new Pull
			{
				Name = name,
				Status = "Подготовка…"
			};
			_pulls[name] = p;
			CancellationTokenSource cts = new CancellationTokenSource();
			_pullCts[name] = cts;
			Task.Run(() => RunPull(p, cts.Token));
			return p;
		}
	}

	public object CancelPull(string name)
	{
		lock (_pulls)
		{
			if (_pullCts.TryGetValue(name, out CancellationTokenSource c))
			{
				c.Cancel();
			}
		}
		return new
		{
			ok = true
		};
	}

	private async Task RunPull(Pull p, CancellationToken ct)
	{
		_ = 6;
		try
		{
			if (!(await EnsureRunning(ct)))
			{
				throw new ApiException((Exe() == null) ? "Ollama не установлена" : "Ollama не запускается");
			}
			if (IsLocal && OllamaRegistry.Parse(p.Name).HasValue)
			{
				await PullOwn(p, ct);
				return;
			}
			using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, BaseUrl + "/api/pull")
			{
				Content = new StringContent(JsonSerializer.Serialize(new
				{
					model = p.Name,
					stream = true
				}), Encoding.UTF8, "application/json")
			};
			using HttpResponseMessage res = await Http.Streaming.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
			if (!res.IsSuccessStatusCode)
			{
				object arg = (int)res.StatusCode;
				throw new ApiException($"Ollama ответила {arg}: {Http.Trim(await res.Content.ReadAsStringAsync(ct))}");
			}
			await using Stream s = await res.Content.ReadAsStreamAsync(ct);
			using StreamReader r = new StreamReader(s);
			long last = 0L;
			Dictionary<string, (long Done, long Total)> parts = new Dictionary<string, (long, long)>();
			while (true)
			{
				string line = await r.ReadLineAsync(ct);
				if (line == null)
				{
					break;
				}
				if (string.IsNullOrWhiteSpace(line))
				{
					continue;
				}
				JsonNode j = JsonNode.Parse(line);
				string err = j.Str("error");
				if (err != null)
				{
					throw new ApiException((err.Contains("not found") || err.Contains("file does not exist")) ? "Такой модели нет в библиотеке Ollama" : err);
				}
				string status = j.Str("status") ?? "";
				Pull pull = p;
				string status2;
				if (status.StartsWith("pulling"))
				{
					status2 = "Скачиваю…";
				}
				else if (status == "verifying sha256 digest")
				{
					status2 = "Проверяю контрольную сумму…";
				}
				else
				{
					status2 = ((status == "success") ? "Готово" : status);
				}
				pull.Status = status2;
				long? num = j.Long("total");
				if (num.HasValue)
				{
					long t = num.GetValueOrDefault();
					if (t > 0)
					{
						parts[j.Str("digest") ?? status] = (j.Long("completed").GetValueOrDefault(), t);
						p.Total = parts.Values.Sum(((long Done, long Total) x) => x.Total);
						p.Done = parts.Values.Sum(((long Done, long Total) x) => Math.Min(x.Done, x.Total));
					}
				}
				if (Environment.TickCount64 - last > 500)
				{
					last = Environment.TickCount64;
					hub.Publish("localai.pull", p);
				}
			}
			p.Finished = true;
			p.Status = "Готово";
			Log.Info("Ollama: скачана модель " + p.Name);
		}
		catch (OperationCanceledException)
		{
			p.Finished = true;
			p.Error = "Остановлено — при повторном скачивании продолжится с того же места";
		}
		catch (Exception ex2)
		{
			p.Finished = true;
			p.Error = ((ex2 is ApiException) ? ex2.Message : ("Не удалось скачать: " + ex2.Message));
		}
		hub.Publish("localai.pull", p);
		hub.Publish("localai.changed", new { });
	}

	private async Task PullOwn(Pull p, CancellationToken ct)
	{
		OllamaRegistry.Progress prog = new OllamaRegistry.Progress();
		using PeriodicTimer tick = new PeriodicTimer(TimeSpan.FromMilliseconds(500L));
		Task work = new OllamaRegistry().Pull(p.Name, ModelsDir(), prog, ct);
		while (!work.IsCompleted)
		{
			await Task.WhenAny(work, tick.WaitForNextTickAsync(ct).AsTask());
			p.Done = Interlocked.Read(in prog.Done);
			p.Total = prog.Total;
			p.Status = prog.Status;
			hub.Publish("localai.pull", p);
		}
		await work;
		p.Done = p.Total;
		p.Finished = true;
		p.Status = "Готово";
		Log.Info("Ollama: скачана модель " + p.Name + ((prog.Via != null) ? (" (" + prog.Via + ")") : ""));
		hub.Publish("localai.pull", p);
		hub.Publish("localai.changed", new { });
	}

	public async Task<object> Delete(string name, CancellationToken ct)
	{
		if (!(await EnsureRunning(ct)))
		{
			throw new ApiException("Ollama не запущена");
		}
		using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Delete, BaseUrl + "/api/delete")
		{
			Content = new StringContent(JsonSerializer.Serialize(new
			{
				model = name
			}), Encoding.UTF8, "application/json")
		};
		using HttpResponseMessage res = await Http.Client.SendAsync(req, ct);
		if (!res.IsSuccessStatusCode)
		{
			throw new ApiException("Не удалось удалить: " + Http.Trim(await res.Content.ReadAsStringAsync(ct)));
		}
		lock (_pulls)
		{
			_pulls.Remove(name);
		}
		hub.Publish("localai.changed", new { });
		return new
		{
			ok = true
		};
	}

	public object InstallOllama()
	{
		lock (_pulls)
		{
			InstallState cur = _install;
			if ((object)cur != null && !cur.Finished)
			{
				return cur;
			}
			_install = new InstallState(Finished: false, "Скачиваю Ollama…", 0L, 0L);
		}
		Task.Run(async () =>
		{
			_ = 8;
			try
			{
				string dir = Path.Combine(paths.Sub("tools"), "ollama");
				Directory.CreateDirectory(dir);
				string file = Path.Combine(dir, "OllamaSetup.exe");
				using (HttpResponseMessage res = await Http.Streaming.GetAsync("https://ollama.com/download/OllamaSetup.exe", HttpCompletionOption.ResponseHeadersRead))
				{
					res.EnsureSuccessStatusCode();
					long total = res.Content.Headers.ContentLength.GetValueOrDefault();
					await using Stream src = await res.Content.ReadAsStreamAsync();
					await using FileStream dst = File.Create(file);
					byte[] buf = new byte[1048576];
					long got = 0L;
					long last = 0L;
					while (true)
					{
						int num;
						int n = (num = await src.ReadAsync(buf));
						if (num <= 0)
						{
							break;
						}
						await dst.WriteAsync(buf.AsMemory(0, n));
						got += n;
						if (Environment.TickCount64 - last > 500)
						{
							last = Environment.TickCount64;
							Set(new InstallState(Finished: false, "Скачиваю Ollama…", got, total));
						}
					}
				}
				if (!Authenticode.SignedBy(file, "CN=Ollama Inc."))
				{
					File.Delete(file);
					throw new ApiException("У установщика нет подписи Ollama Inc. — установка отменена");
				}
				Set(new InstallState(Finished: false, "Устанавливаю Ollama…", 0L, 0L));
				using (Process p = Process.Start(new ProcessStartInfo(file, "/VERYSILENT /NORESTART /SUPPRESSMSGBOXES")
				{
					UseShellExecute = false
				}))
				{
					await p.WaitForExitAsync();
				}
				for (int n = 0; n < 20; n++)
				{
					if (Exe() != null)
					{
						break;
					}
					await Task.Delay(500);
				}
				if (Exe() == null)
				{
					throw new ApiException("Ollama не установилась");
				}
				await EnsureRunning();
				Set(new InstallState(Finished: true, "Ollama установлена", 0L, 0L));
				hub.Publish("localai.changed", new { });
			}
			catch (Exception ex)
			{
				Set(new InstallState(Finished: true, "", 0L, 0L, (ex is ApiException) ? ex.Message : ("Не удалось установить Ollama: " + ex.Message)));
			}
		});
		lock (_pulls)
		{
			return _install;
		}
		void Set(InstallState o)
		{
			lock (_pulls)
			{
				_install = o;
			}
			hub.Publish("localai.install", o);
		}
	}

	[DllImport("kernel32.dll")]
	private static extern bool GlobalMemoryStatusEx(ref MemStatus m);

	[DllImport("dxgi.dll")]
	private static extern int CreateDXGIFactory1(ref Guid iid, out nint factory);

	private static (string Name, long Vram) LinuxGpu()
	{
		if (!Os.Has("nvidia-smi"))
		{
			return (Name: "", Vram: 0L);
		}
		var (code, outp) = Os.Run("nvidia-smi", new _003C_003Ez__ReadOnlyArray<string>(new string[2] { "--query-gpu=name,memory.total", "--format=csv,noheader,nounits" }), 4000);
		if (code != 0)
		{
			return (Name: "", Vram: 0L);
		}
		(string, long) best = ("", 0L);
		string[] array = outp.Split('\n', StringSplitOptions.RemoveEmptyEntries);
		foreach (string line in array)
		{
			string[] p = line.Split(',');
			if (p.Length >= 2 && long.TryParse(p[1].Trim(), out var mib) && mib * 1048576 > best.Item2)
			{
				best = (p[0].Trim(), mib * 1048576);
			}
		}
		return best;
	}

	private unsafe static (string Name, long Vram) BestGpu()
	{
		(string, long) best = ("", 0L);
		if (!OperatingSystem.IsWindows())
		{
			return LinuxGpu();
		}
		Guid iid = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");
		if (CreateDXGIFactory1(ref iid, out var factory) != 0)
		{
			return best;
		}
		nint* fvt = *(nint**)factory;
		delegate* unmanaged[Stdcall]<nint, uint, nint*, int> enumAdapters1 = (delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)fvt[12];
		try
		{
			nint adapter = default;
			for (uint i = 0u; i < 8 && enumAdapters1(factory, i, &adapter) == 0; i++)
			{
				nint* avt = *(nint**)adapter;
				delegate* unmanaged[Stdcall]<nint, byte*, int> getDesc1 = (delegate* unmanaged[Stdcall]<nint, byte*, int>)avt[10];
				byte* desc = stackalloc byte[320];
				if (getDesc1(adapter, desc) == 0)
				{
					string name = new string((char*)desc).TrimEnd('\0');
					long vram = ((long*)desc)[34];
					uint flags = ((uint*)desc)[76];
					if ((flags & 2) == 0 && vram > best.Item2)
					{
						best = (name, vram);
					}
				}
				((delegate* unmanaged[Stdcall]<nint, uint>)avt[2])(adapter);
			}
		}
		finally
		{
			((delegate* unmanaged[Stdcall]<nint, uint>)fvt[2])(factory);
		}
		return best;
	}

	static LocalModels()
	{
		int num = 16;
		List<CatalogModel> list = new List<CatalogModel>(num);
		CollectionsMarshal.SetCount(list, num);
		Span<CatalogModel> span = CollectionsMarshal.AsSpan(list);
		int num2 = 0;
		span[num2] = new CatalogModel("qwen2.5:0.5b", "Qwen 2.5 · 0.5B", "Qwen", 0.5, 0.4, Tools: true, "Крошечная: мгновенно на любом ПК, но отвечает просто.");
		num2++;
		span[num2] = new CatalogModel("qwen2.5:1.5b", "Qwen 2.5 · 1.5B", "Qwen", 1.5, 1.0, Tools: true, "Лёгкая, для слабых ноутбуков. Понимает русский.");
		num2++;
		span[num2] = new CatalogModel("llama3.2:3b", "Llama 3.2 · 3B", "Llama", 3.0, 2.0, Tools: true, "Быстрая модель Meta для простых задач и команд.");
		num2++;
		span[num2] = new CatalogModel("qwen3:4b", "Qwen 3 · 4B", "Qwen", 4.0, 2.6, Tools: true, "Хороший баланс скорости и ума, умеет пользоваться инструментами.");
		num2++;
		span[num2] = new CatalogModel("gemma3:4b", "Gemma 3 · 4B", "Gemma", 4.0, 3.3, Tools: false, "Модель Google, понимает картинки. Без инструментов.");
		num2++;
		span[num2] = new CatalogModel("qwen2.5:7b", "Qwen 2.5 · 7B", "Qwen", 7.0, 4.7, Tools: true, "Отличный русский, уверенно управляет инструментами.");
		num2++;
		span[num2] = new CatalogModel("llama3.1:8b", "Llama 3.1 · 8B", "Llama", 8.0, 4.9, Tools: true, "Популярная универсальная модель Meta.");
		num2++;
		span[num2] = new CatalogModel("qwen3:8b", "Qwen 3 · 8B", "Qwen", 8.0, 5.2, Tools: true, "Сильная универсальная модель с режимом размышлений.");
		num2++;
		span[num2] = new CatalogModel("mistral:7b", "Mistral · 7B", "Mistral", 7.0, 4.1, Tools: true, "Быстрая европейская модель.");
		num2++;
		span[num2] = new CatalogModel("deepseek-r1:8b", "DeepSeek R1 · 8B", "DeepSeek", 8.0, 5.2, Tools: false, "Рассуждает перед ответом: математика, логика. Без инструментов.");
		num2++;
		span[num2] = new CatalogModel("qwen2.5-coder:7b", "Qwen 2.5 Coder · 7B", "Qwen", 7.0, 4.7, Tools: true, "Для программирования.");
		num2++;
		span[num2] = new CatalogModel("gemma3:12b", "Gemma 3 · 12B", "Gemma", 12.0, 8.1, Tools: false, "Умнее, нужна видеокарта от 10 ГБ.");
		num2++;
		span[num2] = new CatalogModel("qwen3:14b", "Qwen 3 · 14B", "Qwen", 14.0, 9.3, Tools: true, "Очень сильная, нужна видеокарта от 12 ГБ.");
		num2++;
		span[num2] = new CatalogModel("phi4:14b", "Phi-4 · 14B", "Phi", 14.0, 9.1, Tools: false, "Модель Microsoft: рассуждения и математика.");
		num2++;
		span[num2] = new CatalogModel("gemma3:27b", "Gemma 3 · 27B", "Gemma", 27.0, 17.0, Tools: false, "Тяжёлая: видеокарта 24 ГБ.");
		num2++;
		span[num2] = new CatalogModel("qwen3:32b", "Qwen 3 · 32B", "Qwen", 32.0, 20.0, Tools: true, "Почти уровень облачных моделей, видеокарта 24 ГБ.");
		Catalog = list;
	}
}
