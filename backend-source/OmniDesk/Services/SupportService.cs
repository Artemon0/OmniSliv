using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics.X86;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using NAudio.CoreAudioApi;
using OmniDesk.Core;
using OmniDesk.Services.Ai;
using OmniDesk.Services.Audio;

namespace OmniDesk.Services;

public sealed class SupportService(AppPaths paths, LicenseService license, HotkeyService hotkeys, AudioEngine audio, DocStore docs)
{
	public sealed record Check(string Id, string Group, string Title, string Status, string Value, string? Hint = null, string? Module = null, string? FixLabel = null);

	public sealed record Attachment(string Name, string Data);

	public sealed record ReportBody(string? Category, string? Title, string? Text, string? Contact, bool IncludeLogs = true, bool IncludeDiag = true, List<Attachment>? Attachments = null);

	private static readonly HttpClient Net = new HttpClient(new SocketsHttpHandler
	{
		ConnectTimeout = TimeSpan.FromSeconds(6L)
	})
	{
		Timeout = TimeSpan.FromSeconds(10L)
	};

	private static readonly HttpClient Server = OmniServer.CreateClient(TimeSpan.FromSeconds(10L));

	private static readonly HttpClient Upload = OmniServer.CreateClient(TimeSpan.FromMinutes(5L));

	private const string MyReports = "my-reports";

	private string LogFile => Path.Combine(paths.Sub("logs"), "backend.log");

	public async Task<object> Diag(CancellationToken ct)
	{
		List<Check> list = new List<Check>();
		Task<List<Check>> netTask = NetChecks(ct);
		try
		{
			using RegistryKey k = Registry.LocalMachine.OpenSubKey("SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion");
			int build = (int.TryParse(k?.GetValue("CurrentBuildNumber") as string, out var b) ? b : 0);
			string name = $"{((build >= 22000) ? "Windows 11" : "Windows 10")} {k?.GetValue("DisplayVersion")} (сборка {build})";
			list.Add((build >= 19041) ? new Check("windows", "Компьютер", "Windows", "ok", name) : new Check("windows", "Компьютер", "Windows", "warn", name, "Часть модулей (живой перевод, вебка с телефона, HDR) рассчитана на Windows 10 2004 и новее — обновите Windows."));
		}
		catch
		{
		}
		string cpu = "";
		try
		{
			using RegistryKey k2 = Registry.LocalMachine.OpenSubKey("HARDWARE\\DESCRIPTION\\System\\CentralProcessor\\0");
			cpu = ((k2?.GetValue("ProcessorNameString") as string) ?? "").Trim();
		}
		catch
		{
		}
		cpu = Regex.Replace(cpu, "\\s+", " ");
		bool avx2 = Avx2.IsSupported;
		bool avx3 = Avx.IsSupported;
		list.Add(avx2 ? new Check("cpu", "Компьютер", "Процессор", "ok", $"{cpu}, {Environment.ProcessorCount} потоков, AVX2 есть") : new Check("cpu", "Компьютер", "Процессор", "warn", $"{cpu}, {Environment.ProcessorCount} потоков, {(avx3 ? "AVX есть, AVX2 нет" : "без AVX")}", "Старый набор инструкций: распознавание речи и локальные нейросети считаются на видеокарте (если подходит) или заметно медленнее."));
		try
		{
			Native.MemoryStatusEx m = Native.Memory();
			double total = (double)m.TotalPhys / 1073741824.0;
			uint load = m.MemoryLoad;
			string st;
			if (total < 6.0)
			{
				st = "warn";
			}
			else
			{
				st = ((load > 90) ? "warn" : "ok");
			}
			List<Check> list2 = list;
			string status = st;
			string value = $"{total:0.#} ГБ, занято {load}%";
			string? hint;
			if (total < 6.0)
			{
				hint = "Меньше 6 ГБ: тяжёлые модули (нейросети, запись экрана) будут тормозить.";
			}
			else
			{
				hint = ((load > 90) ? "Память почти кончилась — закройте лишние программы (видно в «Компьютер → Процессы»)." : null);
			}
			list2.Add(new Check("ram", "Компьютер", "Оперативная память", status, value, hint, (load > 90) ? "system" : null, (load > 90) ? "Открыть «Компьютер»" : null));
		}
		catch
		{
		}
		try
		{
			List<string> gpus = Gpus();
			list.Add((gpus.Count > 0) ? new Check("gpu", "Компьютер", "Видеокарта", "ok", string.Join(", ", gpus)) : new Check("gpu", "Компьютер", "Видеокарта", "warn", "не найдена", "Без видеокарты нейросети и распознавание речи работают только на процессоре."));
		}
		catch
		{
		}
		try
		{
			DriveInfo sys = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory));
			double free = (double)sys.AvailableFreeSpace / 1073741824.0;
			List<Check> list3 = list;
			string title = "Место на диске " + sys.Name.TrimEnd('\\');
			string status2;
			if (free < 2.0)
			{
				status2 = "fail";
			}
			else
			{
				status2 = ((free < 10.0) ? "warn" : "ok");
			}
			list3.Add(new Check("disk", "Компьютер", title, status2, $"свободно {free:0.#} ГБ из {sys.TotalSize / 1073741824} ГБ", (free < 10.0) ? "Мало места: обновления, модели и записи экрана могут не сохраниться. «Обслуживание ПК» и «Рентген дисков» помогут освободить." : null, (free < 10.0) ? "space" : null, (free < 10.0) ? "Открыть «Рентген дисков»" : null));
			string dataRoot = Path.GetPathRoot(paths.Data);
			if (!string.Equals(dataRoot, sys.Name, StringComparison.OrdinalIgnoreCase))
			{
				DriveInfo d = new DriveInfo(dataRoot);
				double f2 = (double)d.AvailableFreeSpace / 1073741824.0;
				List<Check> list4 = list;
				string title2 = "Место на диске данных " + d.Name.TrimEnd('\\');
				string status3;
				if (f2 < 2.0)
				{
					status3 = "fail";
				}
				else
				{
					status3 = ((f2 < 5.0) ? "warn" : "ok");
				}
				list4.Add(new Check("disk-data", "Компьютер", title2, status3, $"свободно {f2:0.#} ГБ"));
			}
		}
		catch
		{
		}
		list.Add(hotkeys.Active ? new Check("hotkeys", "OmniSliv", "Горячие клавиши", "ok", "перехват клавиатуры работает") : new Check("hotkeys", "OmniSliv", "Горячие клавиши", "fail", "перехват клавиатуры не установлен", "Глобальные сочетания не будут срабатывать. Перезапустите OmniSliv; если не помогло — антивирус мог заблокировать перехват клавиш.", "settings", "Открыть «Настройки»"));
		var (errors, last) = RecentErrors();
		list.Add(new Check("errors", "OmniSliv", "Ошибки за сутки", (errors > 30) ? "warn" : "ok", (errors == 0) ? "нет" : ($"{errors}" + ((last != null) ? (" · последняя: " + last) : "")), (errors > 30) ? "Много ошибок — пришлите обращение («Сообщить о проблеме»), журнал приложится сам." : null));
		var (ms, line) = LastStartup();
		if (ms > 0)
		{
			list.Add(new Check("startup", "OmniSliv", "Время запуска", (ms > 20000) ? "warn" : "ok", $"{(double)ms / 1000.0:0.#} с", (ms > 20000) ? ("Запуск долгий (" + line + "). Пришлите обращение — по журналу видно, что тормозит.") : null));
		}
		try
		{
			long size = 0L;
			foreach (string f3 in Directory.EnumerateFiles(paths.Data, "*", SearchOption.AllDirectories))
			{
				try
				{
					size += new FileInfo(f3).Length;
				}
				catch
				{
				}
			}
			list.Add(new Check("data", "OmniSliv", "Папка данных", "info", $"{paths.Data} · {(double)size / 1048576.0:0} МБ"));
		}
		catch
		{
		}
		try
		{
			list.Add((audio.Cable().InputId != null) ? new Check("vbcable", "Звук", "VB-CABLE (виртуальный микрофон)", "ok", "установлен") : new Check("vbcable", "Звук", "VB-CABLE (виртуальный микрофон)", "info", "не установлен", "Нужен для войсченджера и живого перевода в Discord/Zoom. Ставится одной кнопкой в «Аудио-студии».", "audio", "Открыть «Аудио-студию»"));
			MMDevice mic = audio.Enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Communications);
			string micName = AudioEngine.NameOf(mic);
			list.Add(micName.Contains("CABLE", StringComparison.OrdinalIgnoreCase) ? new Check("mic", "Звук", "Микрофон по умолчанию", "warn", micName, "Основной микрофон Windows — виртуальный кабель: собеседники услышат вас эхом. Исправляется в «Аудио-студии → Войсченджер».", "audio", "Открыть «Аудио-студию»") : new Check("mic", "Звук", "Микрофон по умолчанию", "ok", micName));
		}
		catch (Exception ex)
		{
			list.Add(new Check("audio", "Звук", "Звуковые устройства", "warn", "не удалось проверить: " + ex.Message));
		}
		string ollama = LocalModels.Exe();
		list.Add((ollama != null) ? new Check("ollama", "Нейросети", "Ollama (локальные нейросети)", "ok", "установлена") : new Check("ollama", "Нейросети", "Ollama (локальные нейросети)", "info", "не установлена", "Нужна для ИИ без интернета — ставится в «Локальных нейросетях».", "localai", "Открыть «Локальные нейросети»"));
		string eng = LiveTranslate.Engine;
		if (eng != null)
		{
			list.Add(new Check("whisper", "Нейросети", "Распознавание речи (Whisper)", (eng == "gpu") ? "ok" : "warn", (eng == "gpu") ? "на видеокарте" : "на процессоре (медленнее)"));
		}
		List<Check> list5 = list;
		list5.AddRange(await netTask);
		string[] order = new string[5] { "Компьютер", "OmniSliv", "Сеть", "Звук", "Нейросети" };
		List<Check> sorted = list.OrderBy((Check c) => Array.IndexOf(order, c.Group)).ToList();
		return new
		{
			at = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
			checks = sorted,
			summary = new
			{
				ok = Enumerable.Count(sorted, (Check c) => c.Status == "ok"),
				warn = Enumerable.Count(sorted, (Check c) => c.Status == "warn"),
				fail = Enumerable.Count(sorted, (Check c) => c.Status == "fail")
			}
		};
	}

	private async Task<List<Check>> NetChecks(CancellationToken ct)
	{
		List<Check> res = new List<Check>();
		Task<(bool, long, string)> inet = Probe(Net, "https://www.cloudflare.com/cdn-cgi/trace");
		Task<(bool, long, string?)> ya = Probe(Net, "https://ya.ru");
		var (iok, ims, ierr) = await inet;
		var (yok, yms, _) = await ya;
		res.Add((iok | yok) ? new Check("internet", "Сеть", "Интернет", "ok", $"есть · {(iok ? ims : yms)} мс") : new Check("internet", "Сеть", "Интернет", "fail", "нет связи" + ((ierr != null) ? (" (" + ierr + ")") : ""), "Проверьте подключение. Погода, переводчик и загрузки без интернета не работают.", "network", "Открыть «Сеть»"));
		try
		{
			using RegistryKey k = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Internet Settings");
			bool on = k?.GetValue("ProxyEnable") is int pe && pe == 1;
			res.Add(new Check("proxy", "Сеть", "Прокси Windows", "info", on ? $"включён: {k?.GetValue("ProxyServer")}" : "выключен", on ? "OmniSliv использует этот прокси для доступа к сети, в том числе для скачивания моделей." : null));
		}
		catch
		{
		}
		res.Add(new Check("region", "Сеть", "Страна (по провайдеру)", "info", RegionService.CountryCode, "Определяет магазины, валюту и цены. Поменять — «Настройки → Регион».", "settings", "Открыть «Настройки»"));
		return res;
		async Task<(bool, long, string?)> Probe(HttpClient c, string url)
		{
			Stopwatch sw = Stopwatch.StartNew();
			try
			{
				using HttpResponseMessage r = await c.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
				return (r.StatusCode < HttpStatusCode.InternalServerError, sw.ElapsedMilliseconds, null);
			}
			catch (Exception ex)
			{
				return (false, sw.ElapsedMilliseconds, (ex is TaskCanceledException) ? "нет ответа" : (ex.InnerException?.Message ?? ex.Message));
			}
		}
	}

	private static List<string> Gpus()
	{
		List<string> res = new List<string>();
		using RegistryKey cls = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Class\\{4d36e968-e325-11ce-bfc1-08002be10318}");
		string[] array = cls?.GetSubKeyNames() ?? Array.Empty<string>();
		foreach (string n in array)
		{
			try
			{
				using RegistryKey s = cls.OpenSubKey(n);
				object obj = s?.GetValue("DriverDesc");
				string g = obj as string;
				if (g != null && !g.Contains("Virtual", StringComparison.OrdinalIgnoreCase) && !g.Contains("Basic", StringComparison.OrdinalIgnoreCase) && !res.Any((string x) => x.StartsWith(g)))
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
					res.Add((vram > 0) ? $"{g} ({(double)vram / 1073741824.0:0.#} ГБ)" : g);
				}
			}
			catch
			{
			}
		}
		return res;
	}

	private (int, string?) RecentErrors()
	{
		try
		{
			DateTime since = DateTime.Now.AddDays(-1.0);
			int n = 0;
			string last = null;
			string[] array = ReadTail(LogFile, 4194304).Split('\n');
			foreach (string line in array)
			{
				if (line.Contains("[ERROR]") && line.Length >= 19 && DateTime.TryParse(line.Substring(0, 19), out var at) && !(at < since))
				{
					n++;
					last = ((line.Length > 140) ? (line.Substring(0, 140) + "…") : line.Trim());
				}
			}
			return (n, last);
		}
		catch
		{
			return (0, null);
		}
	}

	private (long, string) LastStartup()
	{
		try
		{
			string f = Path.Combine(paths.Sub("logs"), "startup.log");
			if (!File.Exists(f))
			{
				return (0L, "");
			}
			string line = File.ReadLines(f).LastOrDefault((string l) => l.Contains("окно показано") || l.Contains("запуск в трей"));
			if (line == null)
			{
				return (0L, "");
			}
			MatchCollection m = Regex.Matches(line, "\\+(\\d+) мс");
			(long, string) result;
			if (m.Count != 0)
			{
				long item = long.Parse(m[m.Count - 1].Groups[1].Value);
				string text = line;
				int num = line.IndexOf(' ') + 1;
				result = (item, text.Substring(num, text.Length - num));
			}
			else
			{
				result = (0L, "");
			}
			return result;
		}
		catch
		{
			return (0L, "");
		}
	}

	private static string ReadTail(string file, int max)
	{
		if (!File.Exists(file))
		{
			return "";
		}
		using FileStream fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
		if (fs.Length > max)
		{
			fs.Seek(-max, SeekOrigin.End);
		}
		using StreamReader r = new StreamReader(fs, Encoding.UTF8);
		return r.ReadToEnd();
	}

	public async Task<object> Send(ReportBody b, CancellationToken ct)
	{
		string text = (b.Text ?? "").Trim();
		if (text.Length < 5)
		{
			throw new ApiException("Опишите проблему хотя бы парой слов");
		}
		if (text.Length > 20000)
		{
			text = text.Substring(0, 20000);
		}
		List<Attachment> atts = b.Attachments ?? new List<Attachment>();
		if (atts.Count > 10)
		{
			throw new ApiException("Не больше 10 вложений");
		}
		byte[] zipBytes = await BuildZip(b with
		{
			Text = text
		}, ct);
		if ((long)zipBytes.Length > 30408704L)
		{
			throw new ApiException("Вложения слишком большие (больше 29 МБ) — уберите часть снимков или файлов");
		}
		string id = null;
		string error = null;
		try
		{
			using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, OmniServer.Url + "/api/v1/reports")
			{
				Content = new ByteArrayContent(zipBytes)
			};
			req.Content.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
			string key = license.StoredKey;
			if (key != null)
			{
				req.Headers.TryAddWithoutValidation("X-Omni-Key", key);
				req.Headers.TryAddWithoutValidation("X-Omni-Device", license.DeviceId);
			}
			using HttpResponseMessage res = await Upload.SendAsync(req, ct);
			JsonObject j = JsonNode.Parse(await res.Content.ReadAsStringAsync(ct)) as JsonObject;
			if (res.IsSuccessStatusCode)
			{
				id = j?["id"]?.GetValue<string>();
			}
			else
			{
				error = j?["error"]?.GetValue<string>() ?? $"сервер ответил {(int)res.StatusCode}";
			}
		}
		catch (Exception ex) when ((ex is HttpRequestException || ex is TaskCanceledException) ? true : false)
		{
			error = "нет связи с сервером OmniDesk";
		}
		if (id != null)
		{
			docs.Put("my-reports", new JsonObject
			{
				["id"] = id,
				["title"] = b.Title ?? Short(text),
				["category"] = b.Category,
				["created"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
			}, id);
			Log.Info("Обращение отправлено: " + id);
			return new
			{
				ok = true,
				id = id
			};
		}
		string dir = Path.Combine(Native.Downloads(), "OmniSliv");
		Directory.CreateDirectory(dir);
		string file = Path.Combine(dir, $"OmniDesk-обращение-{DateTime.Now:yyyy-MM-dd-HHmm}.zip");
		await File.WriteAllBytesAsync(file, zipBytes, ct);
		Log.Info("Обращение не отправлено (" + error + ") — сохранено: " + file);
		return new
		{
			ok = false,
			error = error,
			saved = file
		};
	}

	private static string Short(string s)
	{
		string line = s.Split('\n')[0].Trim();
		if (line.Length <= 80)
		{
			return line;
		}
		return line.Substring(0, 80) + "…";
	}

	private async Task<byte[]> BuildZip(ReportBody b, CancellationToken ct)
	{
		using MemoryStream mem = new MemoryStream();
		ZipArchive zip = new ZipArchive(mem, ZipArchiveMode.Create, leaveOpen: true);
		try
		{
			JsonObject meta = new JsonObject
			{
				["category"] = b.Category ?? "bug",
				["title"] = (string.IsNullOrWhiteSpace(b.Title) ? Short(b.Text ?? "") : b.Title.Trim()),
				["text"] = b.Text,
				["contact"] = (string.IsNullOrWhiteSpace(b.Contact) ? null : b.Contact.Trim()),
				["version"] = LicenseService.AppVersion,
				["device"] = Environment.MachineName,
				["os"] = Environment.OSVersion.VersionString,
				["created"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
			};
			Add("report.json", JsonSerializer.SerializeToUtf8Bytes(meta, new JsonSerializerOptions
			{
				WriteIndented = true
			}));
			int n = 0;
			foreach (Attachment a in b.Attachments ?? new List<Attachment>())
			{
				int comma = a.Data.IndexOf(',');
				byte[] bytes;
				try
				{
					string s;
					if (comma < 0)
					{
						s = a.Data;
					}
					else
					{
						string data = a.Data;
						int num = comma + 1;
						s = data.Substring(num, data.Length - num);
					}
					bytes = Convert.FromBase64String(s);
				}
				catch
				{
					continue;
				}
				if (bytes.Length > 15728640)
				{
					throw new ApiException("Файл «" + a.Name + "» больше 15 МБ");
				}
				string safe = string.Concat((a.Name ?? "file").Where((char c) => !Path.GetInvalidFileNameChars().Contains(c)));
				DefaultInterpolatedStringHandler defaultInterpolatedStringHandler = new DefaultInterpolatedStringHandler(13, 2);
				defaultInterpolatedStringHandler.AppendLiteral("attachments/");
				defaultInterpolatedStringHandler.AppendFormatted(++n, "00");
				defaultInterpolatedStringHandler.AppendLiteral("-");
				string value;
				if (safe.Length <= 60)
				{
					value = safe;
				}
				else
				{
					int num = safe.Length;
					int num2 = num - 60;
					value = safe.Substring(num2, num - num2);
				}
				defaultInterpolatedStringHandler.AppendFormatted(value);
				Add(defaultInterpolatedStringHandler.ToStringAndClear(), bytes);
			}
			if (b.IncludeLogs)
			{
				Add("logs/backend.log", Encoding.UTF8.GetBytes(ReadTail(LogFile, 3145728)));
				string st = Path.Combine(paths.Sub("logs"), "startup.log");
				if (File.Exists(st))
				{
					Add("logs/startup.log", Encoding.UTF8.GetBytes(ReadTail(st, 262144)));
				}
			}
			if (b.IncludeDiag)
			{
				try
				{
					Add("diag.json", JsonSerializer.SerializeToUtf8Bytes(await Diag(ct), new JsonSerializerOptions
					{
						WriteIndented = true,
						Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
					}));
				}
				catch (Exception ex)
				{
					Add("diag-error.txt", Encoding.UTF8.GetBytes(ex.ToString()));
				}
			}
		}
		finally
		{
			if (zip != null)
			{
				((IDisposable)zip).Dispose();
			}
		}
		return mem.ToArray();
		void Add(string name, byte[] array)
		{
			ZipArchiveEntry e = zip.CreateEntry(name, CompressionLevel.Optimal);
			using Stream s2 = e.Open();
			s2.Write(array);
		}
	}

	public async Task<object> Mine(CancellationToken ct)
	{
		List<JsonObject> list = (from node in docs.List("my-reports")
			orderby node.Long("created").GetValueOrDefault() descending
			select node).Take(50).ToList();
		if (list.Count > 0)
		{
			try
			{
				string ids = string.Join(',', list.Select((JsonObject node) => node.Str("id")));
				foreach (JsonObject s in ((JsonNode.Parse(await Server.GetStringAsync(OmniServer.Url + "/api/v1/reports/status?ids=" + Uri.EscapeDataString(ids), ct)) is JsonArray arr) ? arr.OfType<JsonObject>() : null) ?? Array.Empty<JsonObject>())
				{
					JsonObject d = list.FirstOrDefault((JsonObject node) => node.Str("id") == s.Str("id"));
					if (d != null)
					{
						d["status"] = s["status"]?.DeepClone();
						d["reply"] = s["reply"]?.DeepClone();
						d["repliedAt"] = s["repliedAt"]?.DeepClone();
					}
				}
			}
			catch
			{
			}
		}
		return list;
	}
}
