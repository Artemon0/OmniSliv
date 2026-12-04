using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class YandexMusicBridge
{
	public sealed record ConnectResult(bool Ok, bool Already = false, string? Error = null);

	public const int Port = 9233;

	public const string Flag = "--remote-debugging-port=9233";

	private const string ProcName = "Яндекс Музыка";

	private static readonly HttpClient Http = new HttpClient
	{
		Timeout = TimeSpan.FromSeconds(1.5)
	};

	private readonly SemaphoreSlim _lock = new SemaphoreSlim(1, 1);

	private ClientWebSocket? _ws;

	private int _seq;

	private long _retryAt;

	private const string Find = "const i = document.querySelector('input[aria-label=\"Управление громкостью\"]') || document.querySelector('[class*=\"ChangeVolume_root\"] input[type=range]');\r\nconst b = i && (i.closest('[class*=\"ChangeVolume_root\"]') || i.parentElement)?.querySelector('button');\r\nconst isMuted = () => /включить звук|unmute/i.test(b?.getAttribute('aria-label') || '') || (!!i && +i.value === 0);";

	private const string GetJs = "(() => {const i = document.querySelector('input[aria-label=\"Управление громкостью\"]') || document.querySelector('[class*=\"ChangeVolume_root\"] input[type=range]');\r\nconst b = i && (i.closest('[class*=\"ChangeVolume_root\"]') || i.parentElement)?.querySelector('button');\r\nconst isMuted = () => /включить звук|unmute/i.test(b?.getAttribute('aria-label') || '') || (!!i && +i.value === 0);if (!i) return null;\r\nlet v = +i.value;\r\nconst m = isMuted();\r\nif (m) { try { v = JSON.parse(localStorage.ymPlayerPrevVolume).value; } catch { } }\r\nreturn { v, m };\r\n})()";

	private const string SetJs = "((vol, mute) => {const i = document.querySelector('input[aria-label=\"Управление громкостью\"]') || document.querySelector('[class*=\"ChangeVolume_root\"] input[type=range]');\r\nconst b = i && (i.closest('[class*=\"ChangeVolume_root\"]') || i.parentElement)?.querySelector('button');\r\nconst isMuted = () => /включить звук|unmute/i.test(b?.getAttribute('aria-label') || '') || (!!i && +i.value === 0);if (!i) return false;\r\nif (vol != null) {\r\n  Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value').set.call(i, String(vol));\r\n  i.dispatchEvent(new Event('input', { bubbles: true }));\r\n  i.dispatchEvent(new Event('change', { bubbles: true }));\r\n}\r\nif (mute != null && b && isMuted() !== mute) b.click();\r\nreturn true;\r\n})";

	private int _autoPid;

	private bool _autoFailed;

	private int _connecting;

	public static bool Is(string app)
	{
		string a = app.ToLowerInvariant();
		if (!a.Contains("yandex.music") && !a.Contains("yandexmusic") && !a.Contains("ru.yandex.desktop.music"))
		{
			return a.Contains("яндекс музыка");
		}
		return true;
	}

	public static bool Running()
	{
		Process[] ps = Process.GetProcessesByName("Яндекс Музыка");
		Process[] array = ps;
		foreach (Process p in array)
		{
			p.Dispose();
		}
		return ps.Length != 0;
	}

	public async Task<(int Volume, bool Muted)?> Get()
	{
		JsonElement? r = await Eval("(() => {const i = document.querySelector('input[aria-label=\"Управление громкостью\"]') || document.querySelector('[class*=\"ChangeVolume_root\"] input[type=range]');\r\nconst b = i && (i.closest('[class*=\"ChangeVolume_root\"]') || i.parentElement)?.querySelector('button');\r\nconst isMuted = () => /включить звук|unmute/i.test(b?.getAttribute('aria-label') || '') || (!!i && +i.value === 0);if (!i) return null;\r\nlet v = +i.value;\r\nconst m = isMuted();\r\nif (m) { try { v = JSON.parse(localStorage.ymPlayerPrevVolume).value; } catch { } }\r\nreturn { v, m };\r\n})()");
		if (r.HasValue)
		{
			JsonElement o = r.GetValueOrDefault();
			if (o.ValueKind == JsonValueKind.Object)
			{
				double v = ((o.TryGetProperty("v", out var vv) && vv.ValueKind == JsonValueKind.Number) ? vv.GetDouble() : 0.0);
				bool m = o.TryGetProperty("m", out var mm) && mm.ValueKind == JsonValueKind.True;
				return ((int)Math.Round(Math.Clamp(v, 0.0, 1.0) * 100.0), m);
			}
		}
		return null;
	}

	public async Task<bool> Set(int? volume, bool? mute)
	{
		string text;
		if (volume.HasValue)
		{
			int v = volume.GetValueOrDefault();
			text = ((double)Math.Clamp(v, 0, 100) / 100.0).ToString(CultureInfo.InvariantCulture);
		}
		else
		{
			text = "null";
		}
		string obj = text;
		string text2;
		if (mute.HasValue)
		{
			text2 = ((mute == true) ? "true" : "false");
		}
		else
		{
			text2 = "null";
		}
		string args = obj + ", " + text2;
		JsonElement? r = await Eval($"({"((vol, mute) => {const i = document.querySelector('input[aria-label=\"Управление громкостью\"]') || document.querySelector('[class*=\"ChangeVolume_root\"] input[type=range]');\r\nconst b = i && (i.closest('[class*=\"ChangeVolume_root\"]') || i.parentElement)?.querySelector('button');\r\nconst isMuted = () => /включить звук|unmute/i.test(b?.getAttribute('aria-label') || '') || (!!i && +i.value === 0);if (!i) return false;\r\nif (vol != null) {\r\n  Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value').set.call(i, String(vol));\r\n  i.dispatchEvent(new Event('input', { bubbles: true }));\r\n  i.dispatchEvent(new Event('change', { bubbles: true }));\r\n}\r\nif (mute != null && b && isMuted() !== mute) b.click();\r\nreturn true;\r\n})"})({args})");
		return r.HasValue && r.GetValueOrDefault().ValueKind == JsonValueKind.True;
	}

	private async Task<JsonElement?> Eval(string expr)
	{
		if (Environment.TickCount64 < Interlocked.Read(in _retryAt))
		{
			return null;
		}
		if (!(await _lock.WaitAsync(2000)))
		{
			return null;
		}
		try
		{
			for (int attempt = 0; attempt < 2; attempt++)
			{
				try
				{
					ClientWebSocket ws = _ws;
					ClientWebSocket clientWebSocket = ((ws == null || ws.State != WebSocketState.Open) ? (await Open()) : _ws);
					ClientWebSocket ws2 = clientWebSocket;
					if (ws2 == null)
					{
						Backoff();
						return null;
					}
					int id = ++_seq;
					string msg = JsonSerializer.Serialize(new
					{
						id = id,
						method = "Runtime.evaluate",
						@params = new
						{
							expression = expr,
							returnByValue = true,
							userGesture = true
						}
					});
					using CancellationTokenSource cts = new CancellationTokenSource(1500);
					await ws2.SendAsync(Encoding.UTF8.GetBytes(msg), WebSocketMessageType.Text, endOfMessage: true, cts.Token);
					byte[] buf = new byte[65536];
					while (true)
					{
						using MemoryStream ms = new MemoryStream();
						WebSocketReceiveResult res;
						do
						{
							res = await ws2.ReceiveAsync(buf, cts.Token);
							if (res.MessageType == WebSocketMessageType.Close)
							{
								throw new WebSocketException("closed");
							}
							ms.Write(buf, 0, res.Count);
						}
						while (!res.EndOfMessage);
						using JsonDocument doc = JsonDocument.Parse(ms.ToArray());
						if (!doc.RootElement.TryGetProperty("id", out var rid) || rid.GetInt32() != id)
						{
							continue;
						}
						if (doc.RootElement.TryGetProperty("result", out var result) && result.TryGetProperty("result", out var val) && val.TryGetProperty("value", out var value))
						{
							return value.Clone();
						}
						return null;
					}
				}
				catch
				{
					Drop();
				}
			}
			Backoff();
			return null;
		}
		finally
		{
			_lock.Release();
		}
	}

	private void Backoff()
	{
		Interlocked.Exchange(ref _retryAt, Environment.TickCount64 + 4000);
	}

	private void Drop()
	{
		try
		{
			_ws?.Abort();
			_ws?.Dispose();
		}
		catch
		{
		}
		_ws = null;
	}

	private async Task<ClientWebSocket?> Open()
	{
		Drop();
		string json;
		try
		{
			json = await Http.GetStringAsync($"http://127.0.0.1:{9233}/json/list");
		}
		catch
		{
			return null;
		}
		using JsonDocument doc = JsonDocument.Parse(json);
		string url = null;
		foreach (JsonElement t in doc.RootElement.EnumerateArray())
		{
			if (t.GetProperty("type").GetString() == "page" && (t.GetProperty("url").GetString() ?? "").StartsWith("music-application://"))
			{
				url = t.GetProperty("webSocketDebuggerUrl").GetString();
				break;
			}
		}
		if (url == null)
		{
			return null;
		}
		ClientWebSocket ws = new ClientWebSocket();
		using CancellationTokenSource cts = new CancellationTokenSource(1500);
		await ws.ConnectAsync(new Uri(url), cts.Token);
		_ws = ws;
		return ws;
	}

	private static string? ExePath()
	{
		Process[] processesByName = Process.GetProcessesByName("Яндекс Музыка");
		foreach (Process p in processesByName)
		{
			using (p)
			{
				try
				{
					string f = p.MainModule?.FileName;
					if (f != null)
					{
						return f;
					}
				}
				catch
				{
				}
			}
		}
		string def = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "YandexMusic", "Яндекс Музыка.exe");
		if (!File.Exists(def))
		{
			return null;
		}
		return def;
	}

	public static async Task<bool> PortUp()
	{
		try
		{
			using HttpResponseMessage r = await Http.GetAsync($"http://127.0.0.1:{9233}/json/version");
			return r.IsSuccessStatusCode;
		}
		catch
		{
			return false;
		}
	}

	private static (int Pid, TimeSpan Age)? MainProcess()
	{
		(int, DateTime)? best = null;
		Process[] processesByName = Process.GetProcessesByName("Яндекс Музыка");
		foreach (Process p in processesByName)
		{
			using (p)
			{
				try
				{
					if (!best.HasValue || p.StartTime < best.Value.Item2)
					{
						best = (p.Id, p.StartTime);
					}
				}
				catch
				{
				}
			}
		}
		if (best.HasValue)
		{
			(int, DateTime) b = best.GetValueOrDefault();
			return (b.Item1, DateTime.Now - b.Item2);
		}
		return null;
	}

	public async Task AutoConnect(bool playing)
	{
		if (playing || _autoFailed || Volatile.Read(in _connecting) == 1)
		{
			return;
		}
		(int, TimeSpan)? tuple = MainProcess();
		if (!tuple.HasValue)
		{
			return;
		}
		(int, TimeSpan) main = tuple.GetValueOrDefault();
		if (main.Item1 == _autoPid || main.Item2 < TimeSpan.FromSeconds(6L) || main.Item2 > TimeSpan.FromSeconds(90L))
		{
			return;
		}
		(_autoPid, _) = main;
		if (!(await PortUp()))
		{
			Log.Info("Яндекс Музыка запущена без отладочного порта — перезапуск с портом для управления громкостью");
			if (!(await Connect()).Ok)
			{
				_autoFailed = true;
			}
		}
	}

	public async Task<ConnectResult> Connect()
	{
		if (Interlocked.Exchange(ref _connecting, 1) == 1)
		{
			return new ConnectResult(Ok: false, Already: false, "Уже перезапускается");
		}
		try
		{
			if (await PortUp())
			{
				return new ConnectResult(Ok: true, Already: true);
			}
			string exe = ExePath() ?? throw new ApiException("Яндекс Музыка не найдена", 404);
			Process[] processesByName = Process.GetProcessesByName("Яндекс Музыка");
			foreach (Process p in processesByName)
			{
				using (p)
				{
					try
					{
						p.Kill(entireProcessTree: true);
					}
					catch
					{
					}
				}
			}
			for (int j = 0; j < 30; j++)
			{
				if (!Running())
				{
					break;
				}
				await Task.Delay(200);
			}
			Process.Start(new ProcessStartInfo("cmd.exe", "/c start \"\" \"" + exe + "\" --remote-debugging-port=9233")
			{
				CreateNoWindow = true,
				UseShellExecute = false,
				WorkingDirectory = Path.GetDirectoryName(exe)
			})?.Dispose();
			for (int j = 0; j < 60; j++)
			{
				await Task.Delay(500);
				if (await PortUp())
				{
					(int, TimeSpan)? tuple = MainProcess();
					if (tuple.HasValue)
					{
						(_autoPid, _) = tuple.GetValueOrDefault();
					}
					Interlocked.Exchange(ref _retryAt, 0L);
					return new ConnectResult(Ok: true);
				}
			}
			return new ConnectResult(Ok: false, Already: false, "Яндекс Музыка запустилась, но порт не ответил");
		}
		finally
		{
			Interlocked.Exchange(ref _connecting, 0);
		}
	}
}
