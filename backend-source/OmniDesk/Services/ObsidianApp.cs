using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class ObsidianApp(AppPaths paths, EventHub hub)
{
	private const string Releases = "https://api.github.com/repos/obsidianmd/obsidian-releases/releases/latest";

	private static readonly string[] Signers = new string[2] { "Dynalist", "Obsidian" };

	private string _state = "idle";

	private int _progress;

	private string? _error;

	private string? _note;

	private long _done;

	private long _total;

	private const string DownloadPrefix = "https://github.com/obsidianmd/obsidian-releases/releases/download/";

	public static string? ExePath()
	{
		string local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Obsidian", "Obsidian.exe");
		if (File.Exists(local))
		{
			return local;
		}
		try
		{
			string exe = ((Registry.CurrentUser.OpenSubKey("Software\\Classes\\obsidian\\shell\\open\\command")?.GetValue("") as string) ?? (Registry.ClassesRoot.OpenSubKey("obsidian\\shell\\open\\command")?.GetValue("") as string))?.Trim().Split('"', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
			if (exe != null && File.Exists(exe))
			{
				return exe;
			}
		}
		catch
		{
		}
		return null;
	}

	public object State()
	{
		return new
		{
			installed = (ExePath() != null),
			state = _state,
			progress = _progress,
			error = _error,
			done = _done,
			total = _total,
			note = _note
		};
	}

	private void Set(string state, int progress = 0, string? error = null)
	{
		_state = state;
		_progress = progress;
		_error = error;
		hub.Publish("obsidian.app", State());
	}

	public object Open(string vault, string? rel)
	{
		if (ExePath() == null)
		{
			return new
			{
				opened = false,
				installed = false
			};
		}
		vault = Path.GetFullPath(vault).TrimEnd('\\');
		if (!Directory.Exists(vault))
		{
			throw new ApiException("Папка хранилища не найдена", 404);
		}
		Register(vault);
		string target = vault;
		if (!string.IsNullOrEmpty(rel))
		{
			string full = Path.GetFullPath(Path.Combine(vault, rel.Replace('/', '\\')));
			if (full.StartsWith(vault + "\\", StringComparison.OrdinalIgnoreCase) && File.Exists(full))
			{
				target = full;
			}
		}
		Process.Start(new ProcessStartInfo("obsidian://open?path=" + Uri.EscapeDataString(target))
		{
			UseShellExecute = true
		});
		return new
		{
			opened = true,
			installed = true
		};
	}

	private static void Register(string vault)
	{
		try
		{
			string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "obsidian");
			string file = Path.Combine(dir, "obsidian.json");
			JsonObject cfg = (File.Exists(file) ? ((JsonNode.Parse(File.ReadAllText(file)) as JsonObject) ?? new JsonObject()) : new JsonObject());
			JsonObject vaults = (cfg["vaults"] as JsonObject) ?? new JsonObject();
			if (!vaults.Any((KeyValuePair<string, JsonNode> kv) => string.Equals(Path.GetFullPath(kv.Value?.Str("path") ?? "").TrimEnd('\\'), vault, StringComparison.OrdinalIgnoreCase)))
			{
				vaults[Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).ToLowerInvariant()] = new JsonObject
				{
					["path"] = vault,
					["ts"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
				};
				cfg["vaults"] = vaults;
				Directory.CreateDirectory(dir);
				File.WriteAllText(file, cfg.ToJsonString());
			}
		}
		catch (Exception ex)
		{
			Log.Info("Obsidian: не удалось добавить хранилище в список: " + ex.Message);
		}
	}

	public object Install()
	{
		string state = _state;
		if ((state == "downloading" || state == "installing") ? true : false)
		{
			return State();
		}
		if (ExePath() != null)
		{
			return State();
		}
		Set("downloading");
		Task.Run(async () =>
		{
			string dir = Path.Combine(paths.Sub("tools"), "obsidian-setup");
			try
			{
				var (url, name, tag) = await Latest();
				Directory.CreateDirectory(dir);
				string file = Path.Combine(dir, name);
				string part = file + ".part";
				int attempt = 1;
				bool flag = default;
				while (true)
				{
					try
					{
						await Download(url, part);
					}
					catch (Exception ex) when (((Func<bool>)delegate
					{
						// Could not convert BlockContainer to single expression
						flag = attempt < 6;
						if (flag)
						{
							flag = ((ex is HttpRequestException || ex is IOException || ex is TaskCanceledException) ? true : false);
						}
						return flag;
					}).Invoke())
					{
						Log.Info($"Obsidian: загрузка прервалась ({ex.Message}), попытка {attempt + 1}");
						_note = $"связь прервалась — пробую ещё раз ({attempt + 1}/6)";
						Set("downloading", _progress);
						await Task.Delay(TimeSpan.FromSeconds(2 * attempt));
						goto IL_02ee;
					}
					break;
					IL_02ee:
					attempt++;
				}
				_note = null;
				File.Move(part, file, overwrite: true);
				if (!Authenticode.SignedBy(file, Signers))
				{
					File.Delete(file);
					throw new ApiException("Установщик Obsidian не прошёл проверку подписи — не запускаю");
				}
				Set("installing");
				using Process proc = Process.Start(new ProcessStartInfo(file)
				{
					UseShellExecute = true,
					WorkingDirectory = dir
				});
				if (proc != null)
				{
					await proc.WaitForExitAsync();
				}
				Log.Info("Obsidian: установлен " + tag);
				try
				{
					File.Delete(file);
				}
				catch
				{
				}
				Set("idle");
			}
			catch (Exception ex2)
			{
				Log.Error("Obsidian: установка", ex2);
				_note = null;
				string error;
				if (ex2 is ApiException)
				{
					error = ex2.Message;
				}
				else
				{
					bool flag2 = ((ex2 is HttpRequestException || ex2 is IOException || ex2 is TaskCanceledException) ? true : false);
					error = (flag2 ? "Не удалось скачать Obsidian: обрывается связь с GitHub. Проверьте интернет (или VPN) и нажмите «Установить» ещё раз — загрузка продолжится с того же места." : ("Не удалось установить Obsidian: " + ex2.Message));
				}
				Set("error", 0, error);
			}
		});
		return State();
	}

	private static async Task<(string Url, string Name, string Tag)> Latest()
	{
		for (int attempt = 1; attempt <= 3; attempt++)
		{
			try
			{
				JsonNode rel = await Http.GetJson("https://api.github.com/repos/obsidianmd/obsidian-releases/releases/latest", CancellationToken.None);
				JsonObject asset = ((rel["assets"] as JsonArray) ?? new JsonArray()).OfType<JsonObject>().FirstOrDefault((JsonObject a) => (a.Str("name") ?? "").EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && !(a.Str("name") ?? "").Contains("arm", StringComparison.OrdinalIgnoreCase)) ?? throw new ApiException("В релизе Obsidian нет установщика для Windows");
				string url = asset.Str("browser_download_url") ?? "";
				if (!url.StartsWith("https://github.com/obsidianmd/obsidian-releases/releases/download/"))
				{
					throw new ApiException("Неожиданный адрес установщика Obsidian");
				}
				return (Url: url, Name: Path.GetFileName(asset.Str("name")), Tag: rel.Str("tag_name") ?? "");
			}
			catch (ApiException)
			{
				throw;
			}
			catch (Exception ex2)
			{
				Log.Info("Obsidian: API GitHub: " + ex2.Message);
				await Task.Delay(1500 * attempt);
			}
		}
		using HttpClientHandler handler = new HttpClientHandler
		{
			AllowAutoRedirect = false
		};
		using HttpClient client = new HttpClient(handler)
		{
			Timeout = TimeSpan.FromSeconds(30L)
		};
		client.DefaultRequestHeaders.UserAgent.ParseAdd("OmniDesk");
		using HttpResponseMessage res = await client.GetAsync("https://github.com/obsidianmd/obsidian-releases/releases/latest");
		string loc = res.Headers.Location?.ToString() ?? "";
		string tag = loc.Split('/').LastOrDefault() ?? "";
		if (!Regex.IsMatch(tag, "^v\\d+(\\.\\d+)+$"))
		{
			throw new ApiException("Не удалось узнать последнюю версию Obsidian — GitHub недоступен");
		}
		string text = tag;
		string ver = text.Substring(1, text.Length - 1);
		return (Url: $"{"https://github.com/obsidianmd/obsidian-releases/releases/download/"}{tag}/Obsidian-{ver}.exe", Name: "Obsidian-" + ver + ".exe", Tag: tag);
	}

	private async Task Download(string url, string part)
	{
		long have = (File.Exists(part) ? new FileInfo(part).Length : 0);
		using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, url);
		if (have > 0)
		{
			req.Headers.Range = new RangeHeaderValue(have, null);
		}
		using HttpResponseMessage res = await Http.Streaming.SendAsync(req, HttpCompletionOption.ResponseHeadersRead);
		if (have > 0 && res.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable)
		{
			return;
		}
		res.EnsureSuccessStatusCode();
		if (res.StatusCode != HttpStatusCode.PartialContent)
		{
			have = 0L;
		}
		long total = (_total = have + res.Content.Headers.ContentLength.GetValueOrDefault());
		await using Stream src = await res.Content.ReadAsStreamAsync();
		await using FileStream dst = new FileStream(part, (have > 0) ? FileMode.Append : FileMode.Create, FileAccess.Write);
		byte[] buf = new byte[65536];
		long got = have;
		long lastPub = 0L;
		while (true)
		{
			using CancellationTokenSource idle = new CancellationTokenSource(TimeSpan.FromSeconds(30L));
			int n = await src.ReadAsync(buf, idle.Token);
			if (n <= 0)
			{
				break;
			}
			await dst.WriteAsync(buf.AsMemory(0, n));
			got = (_done = got + n);
			if (Environment.TickCount64 - lastPub > 400)
			{
				lastPub = Environment.TickCount64;
				Set("downloading", (int)((total > 0) ? (got * 100 / total) : 0));
			}
			continue;
		}
		if (total > 0 && got < total)
		{
			throw new IOException("Файл скачан не до конца");
		}
	}
}
