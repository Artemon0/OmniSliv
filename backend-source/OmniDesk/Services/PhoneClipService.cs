using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Http.Generated;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NAudio.CoreAudioApi;
using OmniDesk.Core;
using OmniDesk.Services.Audio;
using OmniDesk.Services.Bots;
using OmniDesk.Services.Recorder;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace OmniDesk.Services;

public sealed class PhoneClipService(AppPaths paths, SettingsService settings, EventHub hub, ClipboardService clip, ShareService share, IServiceProvider sp) : IHostedService
{
	private sealed record Pending(string Key, string Hash, long Expires);

	private sealed class Stream(string deviceId, Channel<string> ch, CancellationTokenSource cts)
	{
		public string DeviceId { get; } = deviceId;

		public Channel<string> Ch { get; } = ch;

		public CancellationTokenSource Cts { get; } = cts;
	}

	private sealed class Fails
	{
		public int Count;

		public long WindowStart;

		public long BlockedUntil;
	}

	private const int DefaultPort = 48081;

	private const int MaxTextChars = 1000000;

	private const long MaxImageBytes = 41943040L;

	private const long MaxPixels = 16000000L;

	private const int MaxPreviewChars = 20000;

	private static readonly TimeSpan PendingLife = TimeSpan.FromMinutes(15L);

	private readonly string _file = Path.Combine(paths.Sub("phoneclip"), "devices.json");

	private readonly object _gate = new object();

	private readonly SemaphoreSlim _lifecycle = new SemaphoreSlim(1, 1);

	private readonly ConcurrentDictionary<Guid, Stream> _streams = new ConcurrentDictionary<Guid, Stream>();

	private readonly ConcurrentDictionary<string, Fails> _fails = new ConcurrentDictionary<string, Fails>();

	private readonly ConcurrentDictionary<string, Queue<long>> _writes = new ConcurrentDictionary<string, Queue<long>>();

	private readonly List<Dictionary<string, object?>> _log = new List<Dictionary<string, object>>();

	private readonly Dictionary<int, byte[]> _icons = new Dictionary<int, byte[]>();

	private List<PhoneDevice> _devices = new List<PhoneDevice>();

	private Pending? _pending;

	private WebApplication? _app;

	private int _port;

	private string? _error;

	private bool? _firewall;

	private long _lastSave;

	private bool _enabled;

	private int _wantPort = 48081;

	private string _ip = "";

	private bool _shareHistory = true;

	private int _historyCount = 20;

	private static long Now()
	{
		return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
	}

	public Task StartAsync(CancellationToken ct)
	{
		Load();
		ApplySettings();
		settings.Changed += (JsonObject snapshot) =>
		{
			bool enabled = _enabled;
			int wantPort = _wantPort;
			bool flag = enabled;
			ApplySettings();
			if (flag != _enabled || (wantPort != _wantPort && _enabled))
			{
				Task.Run((Func<Task?>)Sync);
			}
			else
			{
				Changed();
			}
		};
		clip.Stored += OnStored;
		if (_enabled)
		{
			Task.Run((Func<Task?>)Sync);
		}
		return Task.CompletedTask;
	}

	public async Task StopAsync(CancellationToken ct)
	{
		await _lifecycle.WaitAsync(CancellationToken.None);
		try
		{
			await StopServer();
		}
		finally
		{
			_lifecycle.Release();
		}
		lock (_gate)
		{
			SaveCore();
		}
	}

	private void ApplySettings()
	{
		JsonObject c = settings.At("phoneClip") as JsonObject;
		_enabled = c.Bool("enabled");
		_wantPort = (int)Math.Clamp(c.Long("port") ?? 48081, 1024L, 65535L);
		_ip = c.Str("ip") ?? "";
		_shareHistory = c.Bool("shareHistory", def: true);
		_historyCount = (int)Math.Clamp(c.Long("historyCount") ?? 20, 1L, 100L);
	}

	private async Task Sync()
	{
		await _lifecycle.WaitAsync();
		try
		{
			if (_app != null)
			{
				await StopServer();
			}
			if (_enabled)
			{
				await StartServer();
			}
		}
		catch (Exception ex)
		{
			_error = ex.Message;
			Log.Error("Телефон-буфер: запуск", ex);
		}
		finally
		{
			_lifecycle.Release();
		}
		Changed();
	}

	private async Task StartServer()
	{
		_error = null;
		Exception last = null;
		for (int p = _wantPort; p < _wantPort + 5 && p <= 65535; p++)
		{
			try
			{
				_app = await Launch(p);
				_port = p;
			}
			catch (Exception ex) when (((ex is IOException || ex is SocketException) ? true : false) || ex.InnerException is SocketException)
			{
				last = ex;
				continue;
			}
			break;
		}
		if (_app == null)
		{
			throw new ApiException($"Порты {_wantPort}–{_wantPort + 4} заняты: {last?.Message}");
		}
		if (_port != _wantPort)
		{
			_error = $"Порт {_wantPort} занят — сервер на {_port}. Сопряжённым телефонам нужно отсканировать QR заново.";
		}
		_firewall = await ShareService.HasFirewallRule();
		Log.Info($"Телефон-буфер: сервер на порту {_port}");
	}

	private async Task StopServer()
	{
		WebApplication app = _app;
		_app = null;
		foreach (Stream s in _streams.Values)
		{
			s.Cts.Cancel();
		}
		if (app != null)
		{
			try
			{
				await app.StopAsync(TimeSpan.FromSeconds(3L));
			}
			catch
			{
			}
			try
			{
				await app.DisposeAsync();
			}
			catch
			{
			}
			Log.Info("Телефон-буфер: сервер остановлен");
		}
	}

	private void Load()
	{
		try
		{
			if (File.Exists(_file))
			{
				_devices = JsonSerializer.Deserialize<List<PhoneDevice>>(File.ReadAllText(_file), Json.Options) ?? new List<PhoneDevice>();
			}
		}
		catch (Exception ex)
		{
			Log.Error("Телефон-буфер: devices.json повреждён", ex);
		}
	}

	private void SaveCore()
	{
		_lastSave = Now();
		File.WriteAllText(_file + ".tmp", JsonSerializer.Serialize(_devices, Json.Pretty));
		File.Move(_file + ".tmp", _file, overwrite: true);
	}

	private static string HashKey(string key)
	{
		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
	}

	private static string NewKey()
	{
		return Convert.ToBase64String(RandomNumberGenerator.GetBytes(18)).Replace('+', '-').Replace('/', '_')
			.TrimEnd('=');
	}

	private string? Host()
	{
		List<ShareService.ShareAddress> list = share.Addresses();
		string text = list.FirstOrDefault((ShareService.ShareAddress a) => a.Ip == _ip)?.Ip;
		if (text == null)
		{
			ShareService.ShareAddress? shareAddress = list.FirstOrDefault();
			if ((object)shareAddress == null)
			{
				return null;
			}
			text = shareAddress.Ip;
		}
		return text;
	}

	private string? UrlFor(string key)
	{
		if (_app != null)
		{
			string ip = Host();
			if (ip != null)
			{
				return $"http://{ip}:{_port}/c/{key}/";
			}
		}
		return null;
	}

	public object State()
	{
		lock (_gate)
		{
			if (_pending != null && _pending.Expires < Now())
			{
				_pending = null;
			}
			return new
			{
				enabled = _enabled,
				running = (_app != null),
				port = _port,
				wantPort = _wantPort,
				error = _error,
				ip = ((_app == null) ? null : Host()),
				chosenIp = _ip,
				addresses = share.Addresses(),
				shareHistory = _shareHistory,
				historyCount = _historyCount,
				firewall = _firewall,
				pending = ((_pending == null) ? null : new
				{
					url = UrlFor(_pending.Key),
					expiresAt = _pending.Expires
				}),
				devices = (from d in _devices
					orderby d.LastSeen descending
					select new
					{
						id = d.Id,
						name = d.Name,
						model = d.Model,
						created = d.Created,
						lastSeen = d.LastSeen,
						lastIp = d.LastIp,
						sent = d.Sent,
						received = d.Received,
						online = _streams.Values.Any((Stream s) => s.DeviceId == d.Id)
					}).ToList(),
				log = _log.TakeLast(50).Reverse().ToList()
			};
		}
	}

	private void Changed()
	{
		hub.Publish("phoneclip.state", State());
	}

	private void Event(string kind, Dictionary<string, object?> data)
	{
		data["kind"] = kind;
		data["at"] = Now();
		lock (_gate)
		{
			_log.Add(data);
			if (_log.Count > 200)
			{
				_log.RemoveRange(0, _log.Count - 200);
			}
		}
		hub.Publish("phoneclip.event", data);
	}

	public object Pair()
	{
		if (_app == null)
		{
			throw new ApiException("Сначала включите «Телефон как буфер обмена»");
		}
		if (Host() == null)
		{
			throw new ApiException("Компьютер не подключён к локальной сети");
		}
		string key = NewKey();
		lock (_gate)
		{
			_pending = new Pending(key, HashKey(key), Now() + (long)PendingLife.TotalMilliseconds);
		}
		Changed();
		return State();
	}

	public object CancelPair()
	{
		lock (_gate)
		{
			_pending = null;
		}
		Changed();
		return State();
	}

	public object Rename(string id, string name)
	{
		name = (name ?? "").Trim();
		int length = name.Length;
		if ((length > 60 || length == 0) ? true : false)
		{
			throw new ApiException("Имя от 1 до 60 символов");
		}
		lock (_gate)
		{
			PhoneDevice d = _devices.FirstOrDefault((PhoneDevice x) => x.Id == id) ?? throw new ApiException("Устройство не найдено", 404);
			d.Name = name;
			SaveCore();
		}
		Changed();
		return State();
	}

	public object Revoke(string id)
	{
		PhoneDevice d;
		lock (_gate)
		{
			d = _devices.FirstOrDefault((PhoneDevice x) => x.Id == id);
			if (d != null)
			{
				_devices.Remove(d);
				SaveCore();
			}
		}
		if (d != null)
		{
			foreach (Stream s in _streams.Values.Where((Stream stream) => stream.DeviceId == id))
			{
				s.Cts.Cancel();
			}
			_writes.TryRemove(id, out Queue<long> _);
			Event("revoked", new Dictionary<string, object> { ["device"] = d.Name });
		}
		Changed();
		return State();
	}

	public async Task<object> AllowFirewall()
	{
		await share.AllowFirewall();
		_firewall = await ShareService.HasFirewallRule();
		Changed();
		return State();
	}

	private static bool IsLan(IPAddress? a)
	{
		if (a == null)
		{
			return false;
		}
		if (a.IsIPv4MappedToIPv6)
		{
			a = a.MapToIPv4();
		}
		if (IPAddress.IsLoopback(a))
		{
			return true;
		}
		if (a.AddressFamily == AddressFamily.InterNetworkV6)
		{
			if (!a.IsIPv6LinkLocal)
			{
				return a.IsIPv6UniqueLocal;
			}
			return true;
		}
		byte[] b = a.GetAddressBytes();
		if (b[0] != 10 && (b[0] != 172 || b[1] < 16 || b[1] > 31) && (b[0] != 192 || b[1] != 168))
		{
			if (b[0] == 169)
			{
				return b[1] == 254;
			}
			return false;
		}
		return true;
	}

	private static string Remote(HttpContext ctx)
	{
		return ctx.Connection.RemoteIpAddress?.MapToIPv4().ToString() ?? "";
	}

	private bool Blocked(string ip)
	{
		if (_fails.TryGetValue(ip, out Fails f))
		{
			return f.BlockedUntil > Now();
		}
		return false;
	}

	private void Fail(string ip)
	{
		long now = Now();
		Fails f = _fails.GetOrAdd(ip, (string _) => new Fails());
		bool blockedNow = false;
		lock (f)
		{
			if (now - f.WindowStart > 60000)
			{
				f.WindowStart = now;
				f.Count = 0;
			}
			if (++f.Count >= 15 && f.BlockedUntil < now)
			{
				f.BlockedUntil = now + 600000;
				blockedNow = true;
			}
		}
		if (blockedNow)
		{
			Log.Info("Телефон-буфер: " + ip + " заблокирован на 10 минут (подбор ключа)");
			Event("blocked", new Dictionary<string, object> { ["from"] = ip });
		}
	}

	private bool AllowWrite(string deviceId, int limit = 40)
	{
		Queue<long> q = _writes.GetOrAdd(deviceId, (string _) => new Queue<long>());
		long now = Now();
		lock (q)
		{
			while (q.Count > 0 && now - q.Peek() > 60000)
			{
				q.Dequeue();
			}
			if (q.Count >= limit)
			{
				return false;
			}
			q.Enqueue(now);
			return true;
		}
	}

	private PhoneDevice? Auth(HttpContext ctx, string key)
	{
		string ip = Remote(ctx);
		int length = key.Length;
		if ((length < 16 || length > 64) ? true : false)
		{
			Fail(ip);
			return null;
		}
		string hash = HashKey(key);
		bool paired = false;
		PhoneDevice d;
		lock (_gate)
		{
			d = _devices.FirstOrDefault((PhoneDevice x) => CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(x.KeyHash), Encoding.ASCII.GetBytes(hash)));
			if (d == null)
			{
				Pending p = _pending;
				if ((object)p != null && p.Expires > Now() && p.Hash == hash)
				{
					string model = ShareService.Device(ctx.Request.Headers.UserAgent.ToString());
					int n = Enumerable.Count(_devices, (PhoneDevice x) => x.Model == model);
					d = new PhoneDevice
					{
						Id = DocStore.NewId(),
						Model = model,
						Name = ((n == 0) ? model : $"{model} {n + 1}"),
						KeyHash = hash,
						Created = Now()
					};
					_devices.Add(d);
					_pending = null;
					paired = true;
				}
			}
			if (d != null)
			{
				d.LastSeen = Now();
				d.LastIp = ip;
				if (paired || Now() - _lastSave > 60000)
				{
					SaveCore();
				}
			}
		}
		if (d == null)
		{
			Fail(ip);
			return null;
		}
		if (paired)
		{
			Event("paired", new Dictionary<string, object>
			{
				["device"] = d.Name,
				["from"] = ip
			});
			hub.Notify("Телефон сопряжён", d.Name + " — теперь можно копировать между телефоном и ПК", "clipboard", "success");
			Changed();
		}
		return d;
	}

	private void Count(PhoneDevice d, bool sent)
	{
		lock (_gate)
		{
			if (sent)
			{
				d.Sent++;
			}
			else
			{
				d.Received++;
			}
		}
	}

	private object Dto(string date, ClipEntry e)
	{
		string id = e.Id;
		string kind = e.Kind;
		long time = e.Time;
		string? app = e.App;
		bool phone = e.Exe == "phone";
		string t = e.Text;
		string? text = ((t != null && t.Length > 20000) ? t.Substring(0, 20000) : e.Text);
		string text2 = e.Text;
		return new
		{
			id = id,
			date = date,
			kind = kind,
			time = time,
			app = app,
			phone = phone,
			text = text,
			cut = (text2 != null && text2.Length > 20000),
			size = e.Size,
			w = e.W,
			h = e.H,
			files = e.Files?.Take(10).Select((string f) =>
			{
				string fileName = Path.GetFileName(f.TrimEnd('\\'));
				return (fileName == null || fileName.Length <= 0) ? f : fileName;
			}).ToList(),
			more = Math.Max(0, (e.Files?.Count ?? 0) - 10)
		};
	}

	private void OnStored(string date, ClipEntry e, bool added)
	{
		if (!_shareHistory || _streams.IsEmpty)
		{
			return;
		}
		string json = JsonSerializer.Serialize(Dto(date, e), Json.Options);
		foreach (Stream s in _streams.Values)
		{
			s.Ch.Writer.TryWrite("event: clip\ndata: " + json + "\n\n");
		}
	}

	private async Task<WebApplication> Launch(int port)
	{
		WebApplicationBuilder b = WebApplication.CreateBuilder(new WebApplicationOptions
		{
			ContentRootPath = AppContext.BaseDirectory,
			ApplicationName = "OmniDesk.PhoneClip"
		});
		b.Logging.ClearProviders();
		b.WebHost.ConfigureKestrel((KestrelServerOptions k) =>
		{
			k.Listen(IPAddress.Any, port);
			k.AddServerHeader = false;
			k.Limits.MaxRequestBodySize = 41944064L;
		});
		WebApplication app = b.Build();
		app.Use(async (HttpContext ctx, Func<Task> next) =>
		{
			string ip = Remote(ctx);
			if (!IsLan(ctx.Connection.RemoteIpAddress))
			{
				ctx.Response.StatusCode = 403;
			}
			else if (Blocked(ip))
			{
				ctx.Response.StatusCode = 429;
				await ctx.Response.WriteAsJsonAsync(new
				{
					error = "Слишком много неверных попыток — подождите 10 минут"
				});
			}
			else
			{
				IHeaderDictionary h = ctx.Response.Headers;
				h["Cache-Control"] = "no-store";
				h["X-Robots-Tag"] = "noindex";
				h["Referrer-Policy"] = "no-referrer";
				h["X-Content-Type-Options"] = "nosniff";
				try
				{
					await next();
				}
				catch (OperationCanceledException)
				{
				}
				catch (Exception ex2) when (!ctx.Response.HasStarted)
				{
					HttpResponse response = ctx.Response;
					int statusCode = ((ex2 is ApiException a) ? a.Status : ((ex2 is Microsoft.AspNetCore.Http.BadHttpRequestException br) ? br.StatusCode : 500));
					response.StatusCode = statusCode;
					if (ctx.Response.StatusCode == 500)
					{
						Log.Error("Телефон-буфер " + ctx.Request.Method, ex2);
					}
					await ctx.Response.WriteAsJsonAsync(new
					{
						error = ex2.Message
					});
				}
			}
		});
		app.MapGet453("/", (Func<IResult>)(() => Results.Content("<!doctype html>\n<html lang=\"ru\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width, initial-scale=1\"><meta name=\"referrer\" content=\"no-referrer\">\n<title>OmniDesk</title>\n<style>body{margin:0;font:16px/1.5 system-ui,-apple-system,\"Segoe UI\",Roboto,sans-serif;background:#0e1016;color:#eef0f6;display:grid;place-items:center;min-height:100vh;padding:24px;box-sizing:border-box;text-align:center}\n.b{max-width:420px}.i{font-size:46px}p{color:#9aa1b2}</style></head>\n<body><div class=\"b\"><div class=\"i\">\ud83d\udd12</div><h2>Телефон не сопряжён</h2><p>Ссылка устарела или устройство отвязали на компьютере. Откройте на ПК OmniDesk → «Буфер обмена» → «Телефон» и отсканируйте новый QR-код.</p></div></body></html>", "text/html; charset=utf-8")));
		RouteGroupBuilder g = app.MapGroup("/c/{key}");
		g.AddEndpointFilter(async (EndpointFilterInvocationContext fc, EndpointFilterDelegate next) =>
		{
			HttpContext ctx = fc.HttpContext;
			PhoneDevice d = Auth(ctx, (string)ctx.Request.RouteValues["key"]);
			if (d == null)
			{
				string value = ctx.Request.Path.Value;
				int num = 3 + ((string)ctx.Request.RouteValues["key"]).Length;
				string rest = value.Substring(num, value.Length - num);
				bool flag = ctx.Request.Method == "GET";
				bool flag2 = flag;
				if (flag2)
				{
					bool flag3 = (((rest != null && rest.Length == 0) || rest == "/") ? true : false);
					flag2 = flag3;
				}
				return flag2 ? Results.Content("<!doctype html>\n<html lang=\"ru\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width, initial-scale=1\"><meta name=\"referrer\" content=\"no-referrer\">\n<title>OmniDesk</title>\n<style>body{margin:0;font:16px/1.5 system-ui,-apple-system,\"Segoe UI\",Roboto,sans-serif;background:#0e1016;color:#eef0f6;display:grid;place-items:center;min-height:100vh;padding:24px;box-sizing:border-box;text-align:center}\n.b{max-width:420px}.i{font-size:46px}p{color:#9aa1b2}</style></head>\n<body><div class=\"b\"><div class=\"i\">\ud83d\udd12</div><h2>Телефон не сопряжён</h2><p>Ссылка устарела или устройство отвязали на компьютере. Откройте на ПК OmniDesk → «Буфер обмена» → «Телефон» и отсканируйте новый QR-код.</p></div></body></html>", "text/html; charset=utf-8", null, 401) : Results.Json(new
				{
					error = "Устройство не сопряжено или отвязано — отсканируйте QR на компьютере заново"
				}, (JsonSerializerOptions?)null, (string?)null, (int?)401);
			}
			ctx.Items["device"] = d;
			return await next(fc);
		});
		g.MapGet455("/", (Func<string, HttpContext, IResult>)((string key, HttpContext ctx) => (!ctx.Request.Path.Value.EndsWith('/')) ? Results.Redirect("/c/" + key + "/") : Results.Content("<!doctype html>\n<html lang=\"ru\">\n<head>\n<meta charset=\"utf-8\">\n<meta name=\"viewport\" content=\"width=device-width, initial-scale=1, viewport-fit=cover\">\n<meta name=\"color-scheme\" content=\"dark light\">\n<meta name=\"referrer\" content=\"no-referrer\">\n<meta name=\"theme-color\" content=\"#0e1016\">\n<meta name=\"apple-mobile-web-app-capable\" content=\"yes\">\n<meta name=\"mobile-web-app-capable\" content=\"yes\">\n<meta name=\"apple-mobile-web-app-status-bar-style\" content=\"black-translucent\">\n<meta name=\"apple-mobile-web-app-title\" content=\"OmniDeck\">\n<link rel=\"manifest\" href=\"manifest.webmanifest\">\n<link rel=\"apple-touch-icon\" href=\"icon-180.png\">\n<link rel=\"icon\" href=\"icon-192.png\">\n<title>OmniDesk — Мобильный пульт и Буфер</title>\n<style>\n  :root { --bg:#0e1016; --panel:#171a23; --panel2:#1f2330; --text:#eef0f6; --dim:#9aa1b2; --accent:#7c5cff; --ok:#22c55e; --err:#ef4444; --warn:#f59e0b; --border:#2a2f3d; }\n  @media (prefers-color-scheme: light) { :root { --bg:#f4f5f9; --panel:#fff; --panel2:#eef0f5; --text:#1b1e27; --dim:#5f6677; --border:#e1e4ec; } }\n  * { box-sizing:border-box; -webkit-tap-highlight-color:transparent; }\n  body { margin:0; font:16px/1.45 system-ui,-apple-system,\"Segoe UI\",Roboto,sans-serif; background:var(--bg); color:var(--text);\n    padding:calc(14px + env(safe-area-inset-top)) 14px calc(40px + env(safe-area-inset-bottom)); }\n  .wrap { max-width:680px; margin:0 auto; display:flex; flex-direction:column; gap:12px; }\n  header { display:flex; align-items:center; gap:12px; margin-bottom:4px; }\n  .logo { width:40px; height:40px; border-radius:12px; flex:none; }\n  h1 { font-size:18px; margin:0; } .sub { color:var(--dim); font-size:13px; display:flex; align-items:center; gap:6px; }\n  .dot { width:8px; height:8px; border-radius:50%; background:var(--dim); flex:none; } .dot.on { background:var(--ok); } .dot.off { background:var(--err); }\n  \n  /* Tabs */\n  .nav-tabs { display:flex; gap:6px; background:var(--panel); border:1px solid var(--border); border-radius:14px; padding:4px; }\n  .nav-tab { flex:1; appearance:none; border:0; background:transparent; color:var(--dim); font:inherit; font-size:14.5px; font-weight:600; padding:10px 8px; border-radius:10px; cursor:pointer; text-align:center; transition:background .15s, color .15s; }\n  .nav-tab.active { background:var(--panel2); color:var(--text); box-shadow:0 1px 3px rgba(0,0,0,0.25); }\n\n  .card { background:var(--panel); border:1px solid var(--border); border-radius:18px; padding:14px; }\n  h2 { font-size:15px; margin:0 0 10px; display:flex; align-items:center; gap:8px; }\n  h2 .grow { flex:1; }\n  textarea { width:100%; min-height:110px; resize:vertical; border-radius:14px; border:1px solid var(--border); background:var(--panel2); color:var(--text); font:inherit; font-size:17px; padding:12px; }\n  textarea:focus { outline:2px solid var(--accent); outline-offset:-1px; }\n  .btn { appearance:none; border:0; border-radius:13px; padding:12px 16px; font:inherit; font-weight:650; cursor:pointer; background:var(--panel2); color:var(--text); text-decoration:none; display:inline-flex; align-items:center; justify-content:center; gap:6px; user-select:none; }\n  .btn:active { transform:scale(0.97); }\n  .btn.pri { background:var(--accent); color:#fff; } .btn.big { padding:16px; font-size:17px; width:100%; }\n  .btn.sm { padding:8px 12px; font-size:14px; border-radius:11px; } .btn:disabled { opacity:.5; }\n  .btn.ok { background:var(--ok); color:#fff; }\n  .row { display:flex; gap:8px; flex-wrap:wrap; align-items:center; } .grow { flex:1; }\n  .mt { margin-top:10px; }\n  .switch { display:flex; align-items:center; gap:10px; font-size:14px; color:var(--dim); cursor:pointer; user-select:none; }\n  .switch input { width:20px; height:20px; accent-color:var(--accent); }\n\n  /* Stream Deck styles */\n  .sys-chips { display:flex; gap:8px; flex-wrap:wrap; font-size:12px; color:var(--dim); }\n  .sys-chip { background:var(--panel); border:1px solid var(--border); padding:5px 12px; border-radius:20px; display:inline-flex; align-items:center; gap:6px; font-weight:600; }\n  .deck-grid { display:grid; grid-template-columns:repeat(2, 1fr); gap:10px; }\n  .deck-btn { appearance:none; border:1px solid var(--border); background:var(--panel); border-radius:16px; padding:14px 10px; color:var(--text); font:inherit; text-align:center; display:flex; flex-direction:column; align-items:center; justify-content:center; gap:5px; cursor:pointer; min-height:86px; user-select:none; transition:transform .1s, border-color .15s, background .15s; }\n  .deck-btn:active { transform:scale(0.96); }\n  .deck-btn.active { border-color:var(--accent); background:rgba(124, 92, 255, 0.15); }\n  .deck-btn.danger-on { border-color:var(--err); background:rgba(239, 68, 68, 0.2); color:#fca5a5; }\n  .deck-btn.rec-on { border-color:var(--err); background:rgba(239, 68, 68, 0.28); animation:pulse-rec 1s infinite; }\n  @keyframes pulse-rec { 0%, 100% { opacity:1; } 50% { opacity:0.6; } }\n  .deck-icon { font-size:26px; line-height:1; }\n  .deck-lbl { font-size:14px; font-weight:650; }\n  .deck-sub { font-size:11.5px; color:var(--dim); }\n\n  .voice-grid { display:grid; grid-template-columns:repeat(3, 1fr); gap:8px; }\n  .voice-card { appearance:none; border:1px solid var(--border); background:var(--panel2); border-radius:13px; padding:10px 4px; color:var(--text); font:inherit; text-align:center; display:flex; flex-direction:column; align-items:center; gap:3px; cursor:pointer; user-select:none; }\n  .voice-card:active { transform:scale(0.95); }\n  .voice-card.active { border-color:var(--accent); background:rgba(124, 92, 255, 0.22); font-weight:700; box-shadow:0 0 10px rgba(124, 92, 255, 0.35); }\n  .v-icon { font-size:20px; }\n  .v-name { font-size:12px; white-space:nowrap; overflow:hidden; text-overflow:ellipsis; width:100%; }\n\n  .player-deck { display:flex; align-items:center; gap:12px; }\n  .player-info { flex:1; min-width:0; }\n  .player-title { font-weight:650; font-size:14px; white-space:nowrap; overflow:hidden; text-overflow:ellipsis; }\n  .player-artist { font-size:12px; color:var(--dim); white-space:nowrap; overflow:hidden; text-overflow:ellipsis; }\n  .player-ctrls { display:flex; gap:6px; flex:none; }\n\n  /* Clipboard list */\n  .clip { border-top:1px solid var(--border); padding:12px 0; display:flex; flex-direction:column; gap:8px; }\n  .clip:first-child { border-top:0; padding-top:2px; }\n  .clip.now { background:var(--panel2); border:1px solid var(--accent); border-radius:14px; padding:12px; margin-bottom:6px; }\n  .clip.fresh { animation:flash 1.2s; }\n  @keyframes flash { 0% { box-shadow:0 0 0 3px var(--accent); } 100% { box-shadow:0 0 0 0 transparent; } }\n  .meta { color:var(--dim); font-size:12.5px; display:flex; flex-wrap:wrap; gap:4px 6px; align-items:center; }\n  .tag { background:var(--panel2); border-radius:6px; padding:1px 6px; font-size:11.5px; }\n  .clip.now .tag { background:var(--panel); }\n  .txt { white-space:pre-wrap; word-break:break-word; font-size:15px; max-height:9.5em; overflow:hidden; position:relative; }\n  .txt.open { max-height:none; }\n  .txt.long:not(.open)::after { content:\"\"; position:absolute; left:0; right:0; bottom:0; height:2.5em; background:linear-gradient(transparent, var(--panel)); }\n  .clip.now .txt.long:not(.open)::after { background:linear-gradient(transparent, var(--panel2)); }\n  .img { max-width:100%; max-height:260px; border-radius:10px; display:block; background:repeating-conic-gradient(#8883 0 25%, transparent 0 50%) 0 0/16px 16px; }\n  .files { font-size:14px; color:var(--dim); }\n  .empty { color:var(--dim); text-align:center; padding:12px 0 4px; font-size:14px; }\n  .hint { color:var(--dim); font-size:13px; }\n  .banner { border-radius:14px; padding:12px; font-size:14px; background:var(--panel2); border:1px solid var(--border); }\n  .banner.err { border-color:var(--err); }\n  .toast { position:fixed; left:50%; bottom:calc(20px + env(safe-area-inset-bottom)); transform:translateX(-50%); background:var(--text); color:var(--bg); padding:11px 16px; border-radius:13px; font-weight:600; opacity:0; transition:opacity .2s; pointer-events:none; max-width:90vw; text-align:center; z-index:99; }\n  .toast.show { opacity:.96; }\n  .bar { height:5px; border-radius:5px; background:var(--panel2); overflow:hidden; margin-top:8px; display:none; } .bar > i { display:block; height:100%; width:0; background:var(--accent); transition:width .2s; }\n  a.lnk { color:var(--dim); font-size:13px; }\n  .hidden { display:none !important; }\n</style>\n</head>\n<body>\n<div class=\"wrap\">\n  <header>\n    <img class=\"logo\" src=\"icon-192.png\" alt=\"\">\n    <div class=\"grow\">\n      <h1 id=\"pc\">OmniDesk</h1>\n      <div class=\"sub\"><span class=\"dot\" id=\"dot\"></span><span id=\"status\">Подключение…</span></div>\n    </div>\n  </header>\n\n  <div class=\"nav-tabs\">\n    <button class=\"nav-tab active\" id=\"btnTabDeck\">\ud83c\udfae Пульт (Stream Deck)</button>\n    <button class=\"nav-tab\" id=\"btnTabClip\">\ud83d\udccb Буфер обмена</button>\n  </div>\n\n  <div class=\"banner err hidden\" id=\"offline\">Компьютер недоступен. Проверьте, что телефон в той же сети Wi-Fi и OmniDesk запущен.</div>\n\n  <!-- ==================== STREAM DECK VIEW ==================== -->\n  <div id=\"deckView\">\n    <div class=\"sys-chips\" style=\"margin-bottom:12px\">\n      <span class=\"sys-chip\">\ud83d\udcbb <span id=\"deckPc\">ПК</span></span>\n      <span class=\"sys-chip\">⚡ CPU: <span id=\"deckCpu\">—%</span></span>\n      <span class=\"sys-chip\">\ud83e\udde0 RAM: <span id=\"deckRam\">—%</span></span>\n    </div>\n\n    <!-- Quick action buttons -->\n    <div class=\"deck-grid\">\n      <button class=\"deck-btn\" id=\"deckMic\">\n        <span class=\"deck-icon\">\ud83c\udf99\ufe0f</span>\n        <span class=\"deck-lbl\" id=\"deckMicLbl\">Микрофон</span>\n        <span class=\"deck-sub\" id=\"deckMicSub\">В эфире</span>\n      </button>\n      <button class=\"deck-btn\" id=\"deckRec\">\n        <span class=\"deck-icon\">\ud83d\udcf9</span>\n        <span class=\"deck-lbl\" id=\"deckRecLbl\">Запись экрана</span>\n        <span class=\"deck-sub\" id=\"deckRecSub\">Остановлена</span>\n      </button>\n      <button class=\"deck-btn\" id=\"deckLock\">\n        <span class=\"deck-icon\">\ud83d\udd12</span>\n        <span class=\"deck-lbl\">Заблокировать ПК</span>\n        <span class=\"deck-sub\">Win + L</span>\n      </button>\n      <button class=\"deck-btn\" id=\"deckAwake\">\n        <span class=\"deck-icon\">☕</span>\n        <span class=\"deck-lbl\">Не спать</span>\n        <span class=\"deck-sub\" id=\"deckAwakeSub\">Обычный</span>\n      </button>\n    </div>\n\n    <!-- Media player -->\n    <div class=\"card\" style=\"margin-top:12px\">\n      <h2><span>\ud83c\udfb5 Плеер</span></h2>\n      <div class=\"player-deck\">\n        <div class=\"player-info\">\n          <div class=\"player-title\" id=\"deckTrack\">Ничего не играет</div>\n          <div class=\"player-artist\" id=\"deckArtist\">Пауза</div>\n        </div>\n        <div class=\"player-ctrls\">\n          <button class=\"btn sm\" id=\"btnPrev\">⏮</button>\n          <button class=\"btn sm pri\" id=\"btnPlay\">⏯</button>\n          <button class=\"btn sm\" id=\"btnNext\">⏭</button>\n        </div>\n      </div>\n      <div class=\"row mt\" style=\"justify-content:space-between\">\n        <button class=\"btn sm\" id=\"btnVolDown\">\ud83d\udd09 -10%</button>\n        <button class=\"btn sm\" id=\"btnVolUp\">\ud83d\udd0a +10%</button>\n      </div>\n    </div>\n\n    <!-- Voice Changer -->\n    <div class=\"card\" style=\"margin-top:12px\">\n      <h2><span class=\"grow\">\ud83c\udf99\ufe0f Голос (Voice Changer)</span><button class=\"btn sm\" id=\"btnVoiceToggle\">Эффекты: Вкл</button></h2>\n      <div class=\"voice-grid\" id=\"deckVoiceGrid\"></div>\n    </div>\n\n    <!-- Soundpad -->\n    <div class=\"card\" style=\"margin-top:12px\">\n      <h2><span class=\"grow\">\ud83d\udce2 Саундпад (Мемы)</span><button class=\"btn sm\" style=\"color:var(--err)\" id=\"btnSoundStop\">⏹ Стоп</button></h2>\n      <div class=\"voice-grid\" id=\"deckSoundsGrid\"></div>\n    </div>\n\n    <!-- Bots -->\n    <div class=\"card hidden\" id=\"deckBotsCard\" style=\"margin-top:12px\">\n      <h2><span>\ud83e\udd16 Боты & Сценарии</span></h2>\n      <div class=\"row\" id=\"deckBotsRow\" style=\"gap:8px\"></div>\n    </div>\n  </div>\n\n  <!-- ==================== CLIPBOARD VIEW ==================== -->\n  <div id=\"clipView\" class=\"hidden\">\n    <div class=\"card\">\n      <h2>\ud83d\udce4 На компьютер</h2>\n      <textarea id=\"txt\" placeholder=\"Вставьте сюда (долгое нажатие → «Вставить») — текст, ссылку, код…\" autocapitalize=\"off\" autocomplete=\"off\" spellcheck=\"false\"></textarea>\n      <button class=\"btn pri big mt\" id=\"send\">Отправить на ПК</button>\n      <div class=\"row mt\">\n        <label class=\"btn sm\">\ud83d\uddbc Картинка / скриншот<input id=\"pick\" type=\"file\" accept=\"image/*\" hidden></label>\n        <button class=\"btn sm\" id=\"clear\">Очистить</button>\n        <span class=\"grow\"></span>\n      </div>\n      <div class=\"bar\" id=\"bar\"><i></i></div>\n      <label class=\"switch mt\"><input type=\"checkbox\" id=\"auto\"> Авто: вставил — сразу на ПК (без кнопки)</label>\n    </div>\n\n    <div class=\"card\" id=\"pcCard\" style=\"margin-top:12px\">\n      <h2><span class=\"grow\">\ud83d\udcbb Буфер компьютера</span><button class=\"btn sm\" id=\"refresh\" title=\"Обновить\">↻</button></h2>\n      <div id=\"clips\"><div class=\"empty\">Загрузка…</div></div>\n    </div>\n  </div>\n\n  <div class=\"card hidden\" id=\"installCard\" style=\"margin-top:12px\">\n    <h2>\ud83d\udccc Чтобы всегда было под рукой</h2>\n    <div class=\"hint\" id=\"installText\"></div>\n  </div>\n\n  <div class=\"row\" style=\"justify-content:space-between; margin-top:8px\">\n    <span class=\"hint\" id=\"dev\"></span>\n    <a href=\"#\" class=\"lnk\" id=\"unpair\">Отвязать это устройство</a>\n  </div>\n</div>\n<div class=\"toast\" id=\"toast\"></div>\n\n<script>\nconst $ = (id) => document.getElementById(id);\nconst esc = (s) => String(s ?? '').replace(/[&<>\"']/g, (c) => ({ '&':'&amp;', '<':'&lt;', '>':'&gt;', '\"':'&quot;', \"'\":'&#39;' }[c]));\nlet toastTimer, items = [], es = null, gone = false, shareHistory = true;\nlet currentTab = localStorage.getItem('omni-tab') || 'deck';\nlet deckState = null, deckPollTimer = null;\n\nfunction vib(ms = 25) { if (navigator.vibrate) try { navigator.vibrate(ms); } catch {} }\n\nfunction toast(t, ms = 1800) {\n  const el = $('toast'); el.textContent = t; el.classList.add('show');\n  clearTimeout(toastTimer); toastTimer = setTimeout(() => el.classList.remove('show'), ms);\n}\nfunction hm(ms) { return new Date(ms).toLocaleTimeString('ru-RU', { hour:'2-digit', minute:'2-digit' }); }\nfunction ago(ms) {\n  const s = (Date.now() - ms) / 1000;\n  if (s < 50) return 'только что';\n  if (s < 3600) return Math.round(s / 60) + ' мин назад';\n  const d = new Date(ms), today = new Date();\n  return d.toDateString() === today.toDateString() ? hm(ms) : d.toLocaleDateString('ru-RU', { day:'numeric', month:'short' }) + ', ' + hm(ms);\n}\nfunction status(text, mode) { $('status').textContent = text; $('dot').className = 'dot ' + (mode || ''); }\nfunction unpaired() {\n  gone = true; es?.close();\n  document.body.innerHTML = '<div style=\"max-width:420px;margin:15vh auto;text-align:center;padding:20px\"><div style=\"font-size:46px\">\ud83d\udd12</div><h2>Устройство отвязано</h2><p style=\"color:var(--dim)\">Чтобы снова подключить пульт к ПК, откройте на компьютере OmniDesk → «Буфер обмена» → «Телефон» и отсканируйте новый QR-код.</p></div>';\n}\nasync function call(url, opts) {\n  let r;\n  try { r = await fetch(url, opts); }\n  catch { $('offline').classList.remove('hidden'); status('Нет связи с ПК', 'off'); throw new Error('Компьютер недоступен'); }\n  $('offline').classList.add('hidden');\n  if (r.status === 401) { unpaired(); throw new Error('Отвязано'); }\n  const j = await r.json().catch(() => ({}));\n  if (!r.ok) throw new Error(j.error || ('Ошибка ' + r.status));\n  return j;\n}\n\n// ---------- Tabs switching ----------\nfunction setTab(tab) {\n  currentTab = tab;\n  try { localStorage.setItem('omni-tab', tab); } catch {}\n  if (tab === 'deck') {\n    $('btnTabDeck').classList.add('active');\n    $('btnTabClip').classList.remove('active');\n    $('deckView').classList.remove('hidden');\n    $('clipView').classList.add('hidden');\n    fetchDeck();\n  } else {\n    $('btnTabClip').classList.add('active');\n    $('btnTabDeck').classList.remove('active');\n    $('clipView').classList.remove('hidden');\n    $('deckView').classList.add('hidden');\n  }\n}\n$('btnTabDeck').addEventListener('click', () => { vib(15); setTab('deck'); });\n$('btnTabClip').addEventListener('click', () => { vib(15); setTab('clip'); });\n\n// ---------- Stream Deck actions ----------\nasync function deckAct(action, val, num, bool) {\n  vib(25);\n  try {\n    await call('api/deck/action', {\n      method: 'POST',\n      headers: { 'Content-Type': 'application/json' },\n      body: JSON.stringify({ action, value: val, num, bool })\n    });\n    fetchDeck();\n  } catch (e) {\n    toast(e.message);\n  }\n}\n\n// Voice icons mapping\nconst V_ICONS = {\n  clean: '✨', female: '\ud83d\udc69', male: '\ud83d\udc68', child: '\ud83d\udc76', anime: '\ud83c\udf38', deep: '\ud83d\udce2', announcer: '\ud83c\udf99\ufe0f',\n  old: '\ud83d\udc74', whisper: '\ud83e\udd2b', chipmunk: '\ud83d\udc3f\ufe0f', cartoon: '\ud83d\udc30', goblin: '\ud83e\uddd9\u200d♂\ufe0f', gnome: '⛏\ufe0f', helium: '\ud83c\udf88',\n  drunk: '\ud83c\udf77', slowmo: '\ud83d\udc0c', demon: '\ud83d\udd25', vader: '⚔\ufe0f', monster: '\ud83d\udc80', giant: '⛰\ufe0f', orc: '\ud83d\udde1\ufe0f',\n  villain: '\ud83d\udc51', vampire: '\ud83e\udddb', ghost: '\ud83d\udc7b', zombie: '\ud83e\udddf', robot: '\ud83e\udd16', vocoder: '⚡', droid: '⚙\ufe0f',\n  cyborg: '\ud83e\uddbf', ai: '✨', retro: '\ud83d\udc7e', alien: '\ud83d\udc7d', god: '☀\ufe0f', astronaut: '\ud83d\ude80', angel: '\ud83e\udeb6',\n  underwater: '\ud83c\udf0a', elf: '\ud83c\udf43', anonymous: '\ud83c\udfad', witness: '\ud83d\udc41\ufe0f', radio: '\ud83d\udcfb', tank: '\ud83d\udee1\ufe0f', phone: '\ud83d\udcde',\n  megaphone: '\ud83d\udce3', vinyl: '\ud83d\udcbf', oldradio: '\ud83d\udcfb', pilot: '✈\ufe0f'\n};\n\nfunction renderDeck(d) {\n  if (!d) return;\n  deckState = d;\n\n  $('deckPc').textContent = d.pc || 'ПК';\n  if (d.system) {\n    $('deckCpu').textContent = Math.round(d.system.cpu || 0) + '%';\n    const ram = d.system.ram;\n    $('deckRam').textContent = ram ? Math.round((ram.used || 0) / (ram.total || 1) * 100) + '%' : '—%';\n  }\n\n  // Mic\n  const micMuted = !!d.voice?.mute;\n  $('deckMic').className = 'deck-btn ' + (micMuted ? 'danger-on' : 'active');\n  $('deckMicLbl').textContent = micMuted ? 'Микрофон заглушен' : 'Микрофон';\n  $('deckMicSub').textContent = micMuted ? 'MUTED' : 'В эфире';\n\n  // Rec\n  const isRec = d.recorder?.status === 'recording';\n  $('deckRec').className = 'deck-btn ' + (isRec ? 'rec-on' : '');\n  $('deckRecLbl').textContent = isRec ? 'ИДЁТ ЗАПИСЬ' : 'Запись экрана';\n  $('deckRecSub').textContent = isRec ? `${d.recorder.elapsed || 0} сек.` : 'Остановлена';\n\n  // Awake\n  const isAwake = !!d.awake?.enabled;\n  $('deckAwake').className = 'deck-btn ' + (isAwake ? 'active' : '');\n  $('deckAwakeSub').textContent = isAwake ? 'Активен (не спит)' : 'Обычный';\n\n  // Media\n  const m = d.media;\n  if (m && (m.title || m.name)) {\n    $('deckTrack').textContent = m.title || m.name || 'Без названия';\n    $('deckArtist').textContent = [m.artist, m.playing ? '▶ Играет' : '⏸ Пауза'].filter(Boolean).join(' · ');\n    $('btnPlay').textContent = m.playing ? '⏸' : '▶';\n  } else {\n    $('deckTrack').textContent = 'Ничего не играет';\n    $('deckArtist').textContent = 'Плеер на паузе';\n    $('btnPlay').textContent = '▶';\n  }\n\n  // Voice Changer\n  const curVoice = d.voice?.current || 'clean';\n  const bypass = !!d.voice?.bypass;\n  $('btnVoiceToggle').textContent = bypass ? 'Эффекты: Выкл' : 'Эффекты: Вкл';\n  $('btnVoiceToggle').style.color = bypass ? 'var(--dim)' : 'var(--accent)';\n\n  const presets = (d.voice?.presets || []).slice(0, 18);\n  $('deckVoiceGrid').innerHTML = presets.map(p => `\n    <button class=\"voice-card ${p.id === curVoice ? 'active' : ''}\" onclick=\"deckAct('voice_preset', '${esc(p.id)}')\">\n      <span class=\"v-icon\">${V_ICONS[p.id] || '\ud83c\udf99\ufe0f'}</span>\n      <span class=\"v-name\">${esc(p.name)}</span>\n    </button>\n  `).join('');\n\n  // Soundpad\n  const sounds = d.sounds || [];\n  if (sounds.length) {\n    $('deckSoundsGrid').innerHTML = sounds.slice(0, 15).map(s => `\n      <button class=\"voice-card\" onclick=\"deckAct('sound_play', '${esc(s.id)}')\">\n        <span class=\"v-icon\">\ud83d\udce2</span>\n        <span class=\"v-name\">${esc(s.name)}</span>\n      </button>\n    `).join('');\n  } else {\n    $('deckSoundsGrid').innerHTML = `\n      <button class=\"voice-card\" onclick=\"deckAct('sound_play', 'airhorn')\"><span class=\"v-icon\">\ud83d\udce3</span><span class=\"v-name\">Airhorn</span></button>\n      <button class=\"voice-card\" onclick=\"deckAct('sound_play', 'applause')\"><span class=\"v-icon\">\ud83d\udc4f</span><span class=\"v-name\">Аплодисменты</span></button>\n      <button class=\"voice-card\" onclick=\"deckAct('sound_play', 'laugh')\"><span class=\"v-icon\">\ud83d\ude02</span><span class=\"v-name\">Смех</span></button>\n      <button class=\"voice-card\" onclick=\"deckAct('sound_play', 'punch')\"><span class=\"v-icon\">\ud83d\udca5</span><span class=\"v-name\">Удар</span></button>\n      <button class=\"voice-card\" onclick=\"deckAct('sound_play', 'fanfare')\"><span class=\"v-icon\">\ud83c\udfba</span><span class=\"v-name\">Фанфары</span></button>\n      <button class=\"voice-card\" onclick=\"deckAct('sound_play', 'bruh')\"><span class=\"v-icon\">\ud83d\uddff</span><span class=\"v-name\">Bruh</span></button>\n    `;\n  }\n\n  // Bots\n  const bots = d.bots || [];\n  if (bots.length) {\n    $('deckBotsCard').classList.remove('hidden');\n    $('deckBotsRow').innerHTML = bots.map(b => `\n      <button class=\"btn sm\" onclick=\"deckAct('bot_run', '${esc(b.id)}')\">\ud83e\udd16 ${esc(b.name)}</button>\n    `).join('');\n  } else {\n    $('deckBotsCard').classList.add('hidden');\n  }\n}\n\nasync function fetchDeck() {\n  if (gone) return;\n  try {\n    const d = await call('api/deck');\n    renderDeck(d);\n  } catch {}\n}\n\n$('deckMic').addEventListener('click', () => deckAct('mic_mute'));\n$('deckRec').addEventListener('click', () => deckAct('record_toggle'));\n$('deckLock').addEventListener('click', () => deckAct('lock_pc'));\n$('deckAwake').addEventListener('click', () => deckAct('awake_toggle'));\n$('btnPrev').addEventListener('click', () => deckAct('media_cmd', 'prev'));\n$('btnPlay').addEventListener('click', () => deckAct('media_cmd', 'toggle'));\n$('btnNext').addEventListener('click', () => deckAct('media_cmd', 'next'));\n$('btnVolDown').addEventListener('click', () => deckAct('media_vol', null, -10));\n$('btnVolUp').addEventListener('click', () => deckAct('media_vol', null, 10));\n$('btnVoiceToggle').addEventListener('click', () => deckAct('voice_toggle'));\n$('btnSoundStop').addEventListener('click', () => deckAct('sound_stop'));\n\n// Auto poll deck every 2s\nclearInterval(deckPollTimer);\ndeckPollTimer = setInterval(() => {\n  if (currentTab === 'deck' && document.visibilityState === 'visible') fetchDeck();\n}, 2000);\n\n// ---------- Clipboard sync logic ----------\nasync function load() {\n  const s = await call('api/state');\n  $('pc').textContent = s.pc;\n  $('dev').textContent = 'Устройство: ' + s.device;\n  document.title = 'OmniDesk — ' + s.pc;\n  shareHistory = s.shareHistory;\n  items = s.items;\n  renderClips();\n  fetchDeck();\n}\n\nfunction connect() {\n  if (gone || (es && es.readyState !== 2)) return;\n  es = new EventSource('events');\n  es.addEventListener('hello', () => { status('На связи', 'on'); $('offline').classList.add('hidden'); });\n  es.addEventListener('clip', (m) => {\n    const e = JSON.parse(m.data);\n    items = [e, ...items.filter((x) => x.id !== e.id)].slice(0, Math.max(items.length, 20));\n    renderClips(e.id);\n    if (!e.phone && navigator.vibrate) vib(30);\n  });\n  es.onerror = () => {\n    status('Переподключение…', 'off');\n    if (es.readyState === 2) setTimeout(() => load().then(connect).catch(() => setTimeout(connect, 5000)), 1500);\n  };\n}\n\nasync function sendText(text, quiet) {\n  if (!text.trim()) { if (!quiet) toast('Сначала вставьте текст'); return; }\n  const b = $('send');\n  b.disabled = true;\n  try {\n    await call('api/text', { method:'POST', headers:{ 'Content-Type':'text/plain;charset=utf-8' }, body:text });\n    b.textContent = '✓ В буфере ПК — Ctrl+V';\n    b.classList.add('ok');\n    toast('Отправлено — на ПК можно вставлять');\n    setTimeout(() => { b.textContent = 'Отправить на ПК'; b.classList.remove('ok'); }, 1800);\n  } catch (e) { toast(e.message, 3000); }\n  finally { b.disabled = false; }\n}\n\nfunction sendImage(file) {\n  if (!file) return;\n  if (!/^image\\//.test(file.type) && !/\\.(jpe?g|png|webp|gif|heic|heif|bmp)$/i.test(file.name || '')) { toast('Это не картинка'); return; }\n  const bar = $('bar'), fill = bar.firstElementChild;\n  bar.style.display = 'block'; fill.style.width = '0';\n  const x = new XMLHttpRequest();\n  x.open('POST', 'api/image');\n  x.upload.onprogress = (e) => { if (e.lengthComputable) fill.style.width = (e.loaded / e.total * 100) + '%'; };\n  x.onload = () => {\n    bar.style.display = 'none';\n    if (x.status === 401) return unpaired();\n    let j = {}; try { j = JSON.parse(x.responseText); } catch {}\n    if (x.status >= 200 && x.status < 300) toast(`Картинка ${j.w}×${j.h} в буфере ПК — Ctrl+V`, 2400);\n    else toast(j.error || ('Ошибка ' + x.status), 3500);\n  };\n  x.onerror = () => { bar.style.display = 'none'; toast('Компьютер недоступен', 3000); };\n  x.send(file);\n}\n\nfunction renderClips(freshId) {\n  const box = $('clips');\n  if (!shareHistory) { box.innerHTML = '<div class=\"empty\">На компьютере выключен показ буфера телефону.</div>'; return; }\n  if (!items.length) { box.innerHTML = '<div class=\"empty\">Скопируйте что-нибудь на ПК (Ctrl+C) — появится здесь сразу.</div>'; return; }\n  box.innerHTML = items.map((e, i) => {\n    let body = '', actions = '';\n    const isNow = i === 0;\n    const fresh = e.id === freshId ? 'fresh' : '';\n    if (e.kind === 'text') {\n      const long = (e.text || '').length > 220 || (e.text || '').split('\\n').length > 5;\n      body = `<div class=\"txt ${long ? 'long' : ''}\">${esc(e.text)}</div>`;\n      actions = `<button class=\"btn sm pri\" onclick=\"copyClip(${i})\">Скопировать</button>`;\n    } else if (e.kind === 'image') {\n      body = `<img class=\"img\" src=\"img/${esc(e.date)}/${esc(e.id)}\" alt=\"Картинка\" loading=\"lazy\">`;\n      actions = `<a class=\"btn sm pri\" href=\"img/${esc(e.date)}/${esc(e.id)}\" download>Скачать</a>`;\n    }\n    return `\n      <div class=\"clip ${isNow ? 'now' : ''} ${fresh}\">\n        <div class=\"meta\">\n          <span class=\"tag\">${e.phone ? '\ud83d\udcf1 С телефона' : '\ud83d\udcbb С компьютера'}</span>\n          <span>${ago(e.time)}</span>\n        </div>\n        ${body}\n        <div class=\"row\">${actions}</div>\n      </div>\n    `;\n  }).join('');\n}\n\nfunction copyClip(idx) {\n  const c = items[idx];\n  if (!c || !c.text) return;\n  vib(20);\n  const ta = document.createElement('textarea');\n  ta.value = c.text; ta.style.cssText = 'position:fixed;opacity:0';\n  document.body.appendChild(ta); ta.select();\n  try { document.execCommand('copy'); toast('Скопировано в буфер телефона'); }\n  catch { toast('Не удалось скопировать'); }\n  ta.remove();\n}\n\nconst auto = $('auto');\ntry { auto.checked = localStorage.getItem('omni-auto') === '1'; } catch {}\nauto.addEventListener('change', () => { try { localStorage.setItem('omni-auto', auto.checked ? '1' : '0'); } catch {} });\n$('send').addEventListener('click', () => sendText($('txt').value));\n$('clear').addEventListener('click', () => { $('txt').value = ''; $('txt').focus(); });\n$('pick').addEventListener('change', (e) => { sendImage(e.target.files[0]); e.target.value = ''; });\n$('refresh').addEventListener('click', () => load().then(() => toast('Обновлено', 900)).catch((e) => toast(e.message)));\n\n$('unpair').addEventListener('click', async (ev) => {\n  ev.preventDefault();\n  if (!confirm('Отвязать этот телефон от компьютера?')) return;\n  await call('api/unpair', { method:'POST' }).catch(() => {});\n  unpaired();\n});\n\ndocument.addEventListener('visibilitychange', () => {\n  if (document.visibilityState === 'visible' && !gone) {\n    load().then(connect).catch(() => {});\n  }\n});\n\nsetTab(currentTab);\nload().then(connect).catch((e) => {\n  if (!gone) { toast(e.message, 3000); setTimeout(() => load().then(connect).catch(() => {}), 4000); }\n});\n</script>\n</body>\n</html>", "text/html; charset=utf-8")));
		g.MapGet455("/manifest.webmanifest", (Func<string, HttpContext, IResult>)((string key, HttpContext ctx) => Results.Text(JsonSerializer.Serialize(new
		{
			name = "OmniDesk — буфер " + Environment.MachineName,
			short_name = "Буфер ПК",
			start_url = "/c/" + key + "/",
			scope = "/c/" + key + "/",
			display = "standalone",
			background_color = "#0e1016",
			theme_color = "#0e1016",
			icons = new[]
			{
				new
				{
					src = "icon-192.png",
					sizes = "192x192",
					type = "image/png"
				},
				new
				{
					src = "icon-512.png",
					sizes = "512x512",
					type = "image/png"
				}
			}
		}), "application/manifest+json")));
		g.MapGet457("/icon-{size:int}.png", (Func<int, IResult>)((int size) => ((size != 180 && size != 192 && size != 512) || 1 == 0) ? Results.NotFound() : Results.Bytes(Icon(size), "image/png")));
		g.MapGet454("/api/state", (Func<HttpContext, IResult>)((HttpContext ctx) =>
		{
			PhoneDevice phoneDevice = Dev(ctx);
			return Results.Json(new
			{
				pc = Environment.MachineName,
				device = phoneDevice.Name,
				shareHistory = _shareHistory,
				items = Items()
			}, Json.Options);
		}));
		g.MapGet453("/api/clips", (Func<IResult>)(() => Results.Json(Items(), Json.Options)));
		g.MapGet458("/img/{date}/{id}", (Func<string, string, HttpContext, IResult>)((string date, string id, HttpContext ctx) =>
		{
			if (!_shareHistory)
			{
				return Results.NotFound();
			}
			Count(Dev(ctx), sent: false);
			return Results.File(clip.ImagePath(date, id), "image/png");
		}));
		g.MapPost459("/api/copied", (Func<HttpContext, IResult>)((HttpContext ctx) =>
		{
			Count(Dev(ctx), sent: false);
			return Results.Ok(new
			{
				ok = true
			});
		}));
		g.MapPost460("/api/text", (Func<HttpContext, Task<IResult>>)(async (HttpContext ctx) =>
		{
			PhoneDevice d = Dev(ctx);
			if (!AllowWrite(d.Id))
			{
				return Results.Json(new
				{
					error = "Слишком часто — подождите минуту"
				}, (JsonSerializerOptions?)null, (string?)null, (int?)429);
			}
			if (ctx.Request.ContentLength > 4000000)
			{
				return Results.Json(new
				{
					error = "Слишком длинный текст"
				}, (JsonSerializerOptions?)null, (string?)null, (int?)413);
			}
			using StreamReader r = new StreamReader(ctx.Request.Body, Encoding.UTF8);
			string text = await r.ReadToEndAsync(ctx.RequestAborted);
			if (text.Length > 1000000)
			{
				text = text.Substring(0, 1000000);
			}
			if (string.IsNullOrWhiteSpace(text))
			{
				return Results.BadRequest(new
				{
					error = "Пустой текст"
				});
			}
			clip.PutText(text, "Телефон · " + d.Name);
			Count(d, sent: true);
			Event("text", new Dictionary<string, object>
			{
				["device"] = d.Name,
				["text"] = ((text.Length > 300) ? (text.Substring(0, 300) + "…") : text),
				["size"] = text.Length
			});
			hub.Notify("С телефона (" + d.Name + ") — в буфере", (text.Length > 120) ? (text.Substring(0, 120) + "…") : text, "clipboard", "success");
			Changed();
			return Results.Ok(new
			{
				ok = true,
				chars = text.Length
			});
		}));
		g.MapPost460("/api/image", (Func<HttpContext, Task<IResult>>)(async (HttpContext ctx) =>
		{
			PhoneDevice d = Dev(ctx);
			if (!AllowWrite(d.Id, 15))
			{
				return Results.Json(new
				{
					error = "Слишком часто — подождите минуту"
				}, (JsonSerializerOptions?)null, (string?)null, (int?)429);
			}
			using MemoryStream ms = new MemoryStream();
			await ctx.Request.Body.CopyToAsync(ms, ctx.RequestAborted);
			if (ms.Length > 41943040)
			{
				return Results.Json(new
				{
					error = "Картинка больше 40 МБ"
				}, (JsonSerializerOptions?)null, (string?)null, (int?)413);
			}
			if (ms.Length < 16)
			{
				return Results.BadRequest(new
				{
					error = "Пустая картинка"
				});
			}
			byte[] bytes = ms.ToArray();
			(byte[], int, int) tuple = await Decode(bytes);
			byte[] bgra = tuple.Item1;
			int w = tuple.Item2;
			int h = tuple.Item3;
			bool isPng = bytes[0] == 137 && bytes[1] == 80 && bytes[2] == 78 && bytes[3] == 71;
			clip.PutImage(bgra, w, h, (isPng && (long)w * (long)h <= 16000000) ? bytes : null, "Телефон · " + d.Name);
			Count(d, sent: true);
			Event("image", new Dictionary<string, object>
			{
				["device"] = d.Name,
				["w"] = w,
				["h"] = h,
				["size"] = bytes.Length
			});
			hub.Notify("Картинка с телефона (" + d.Name + ")", $"{w}×{h} — в буфере обмена, вставляйте Ctrl+V", "clipboard", "success");
			Changed();
			return Results.Ok(new
			{
				ok = true,
				w = w,
				h = h
			});
		}));
		g.MapPost459("/api/unpair", (Func<HttpContext, IResult>)((HttpContext ctx) =>
		{
			Revoke(Dev(ctx).Id);
			return Results.Ok(new
			{
				ok = true
			});
		}));
		g.MapGet461("/events", (Func<HttpContext, Task<IResult>>)((HttpContext ctx) => Events(ctx, Dev(ctx))));
		g.MapGet454("/api/deck", (Func<HttpContext, IResult>)((HttpContext ctx) => Results.Json(GetDeckState(), Json.Options)));
		g.MapPost462("/api/deck/action", (Func<DeckActionBody, HttpContext, Task<IResult>>)(async (DeckActionBody b2, HttpContext ctx) => Results.Json(await HandleDeckAction(b2), Json.Options)));
		await app.StartAsync();
		return app;
		static PhoneDevice Dev(HttpContext ctx)
		{
			return (PhoneDevice)ctx.Items["device"];
		}
	}

	public object GetDeckState()
	{
		AudioEngine audio = sp.GetService<AudioEngine>();
		SoundpadService soundpad = sp.GetService<SoundpadService>();
		MediaSessionService media = sp.GetService<MediaSessionService>();
		ScreenRecorderService rec = sp.GetService<ScreenRecorderService>();
		KeepAwakeService awake = sp.GetService<KeepAwakeService>();
		SystemInfoService sys = sp.GetService<SystemInfoService>();
		BotService bots = sp.GetService<BotService>();
		bool micMuted = false;
		try
		{
			MMDeviceEnumerator en = audio?.Enumerator;
			if (en != null)
			{
				micMuted = en.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Multimedia)?.AudioEndpointVolume?.Mute == true;
			}
		}
		catch
		{
		}
		var presets = VoicePresets.All.Select((VoicePreset p) => new
		{
			id = p.Id,
			name = p.Name,
			cat = p.Category,
			icon = p.Icon
		}).ToList();
		string currentPreset = audio?.Config.Preset ?? "clean";
		bool bypass = audio?.Config.Bypass ?? false;
		var sounds = soundpad?.List().Select((PadSound s) => new
		{
			id = s.Id,
			name = s.Name,
			cat = s.Category,
			duration = s.Duration
		}).Take(30)
			.ToList() ?? [];
		object mediaState = media?.State();
		object recStatus = rec?.Status();
		object sysSample = sys?.Latest ?? sys?.Sample();
		object botList = bots?.Overview();
		MouseState mouseState = sp.GetService<MouseService>()?.GetState();
		return new
		{
			pc = Environment.MachineName,
			voice = new
			{
				current = currentPreset,
				bypass = bypass,
				mute = micMuted,
				presets = presets
			},
			sounds = sounds,
			media = mediaState,
			recorder = recStatus,
			awake = awake?.State(),
			system = sysSample,
			bots = botList,
			mouse = mouseState
		};
	}

	public async Task<object> HandleDeckAction(DeckActionBody b)
	{
		switch ((b.Action ?? "").Trim().ToLowerInvariant())
		{
		case "voice_preset":
			if (!string.IsNullOrEmpty(b.Value))
			{
				sp.GetService<AudioEngine>()?.SaveVoice(new JsonObject { ["preset"] = b.Value });
			}
			return new
			{
				ok = true,
				preset = b.Value
			};
		case "voice_toggle":
		{
			AudioEngine ae = sp.GetService<AudioEngine>();
			if (ae != null)
			{
				bool cur = ae.Config.Bypass;
				ae.SaveVoice(new JsonObject { ["bypass"] = !cur });
			}
			return new
			{
				ok = true
			};
		}
		case "mic_mute":
		{
			AudioEngine audio = sp.GetService<AudioEngine>();
			bool newMute = false;
			try
			{
				MMDeviceEnumerator en = audio?.Enumerator;
				if (en != null)
				{
					MMDevice mic = en.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Multimedia);
					if (mic != null)
					{
						newMute = !mic.AudioEndpointVolume.Mute;
						mic.AudioEndpointVolume.Mute = newMute;
					}
				}
			}
			catch
			{
			}
			return new
			{
				ok = true,
				muted = newMute
			};
		}
		case "sound_play":
			if (!string.IsNullOrEmpty(b.Value))
			{
				sp.GetService<SoundpadService>()?.Play(b.Value);
			}
			return new
			{
				ok = true
			};
		case "sound_stop":
			sp.GetService<AudioEngine>()?.Stop(null);
			return new
			{
				ok = true
			};
		case "media_cmd":
		{
			MediaSessionService med = sp.GetService<MediaSessionService>();
			if (med != null)
			{
				await med.Command(null, b.Value ?? "toggle", b.Num);
			}
			return new
			{
				ok = true
			};
		}
		case "media_vol":
		{
			MediaSessionService m = sp.GetService<MediaSessionService>();
			if (m != null)
			{
				double? num = b.Num;
				m.SetVolume(null, null, num);
			}
			return new
			{
				ok = true
			};
		}
		case "record_toggle":
		{
			ScreenRecorderService rec = sp.GetService<ScreenRecorderService>();
			if (rec != null)
			{
				if (rec.IsRecording)
				{
					rec.Stop();
				}
				else
				{
					rec.Start(new RecordStartBody("display", 0, 0L));
				}
			}
			return new
			{
				ok = true
			};
		}
		case "lock_pc":
			Native.Lock();
			return new
			{
				ok = true
			};
		case "awake_toggle":
		{
			KeepAwakeService aw = sp.GetService<KeepAwakeService>();
			if (aw != null)
			{
				if (aw.Enabled)
				{
					aw.Disable();
				}
				else
				{
					aw.Enable(keepDisplay: true, null);
				}
			}
			return new
			{
				ok = true
			};
		}
		case "bot_run":
			if (!string.IsNullOrEmpty(b.Value))
			{
				BotService bot = sp.GetService<BotService>();
				if (bot != null)
				{
					await bot.RunManual(b.Value, null, null, wait: false);
				}
			}
			return new
			{
				ok = true
			};
		case "mouse_speed":
		{
			MouseService ms = sp.GetService<MouseService>();
			if (ms != null && b.Num.HasValue)
			{
				ms.SetSpeed((int)b.Num.Value);
			}
			return new
			{
				ok = true
			};
		}
		default:
			return new
			{
				ok = false,
				error = "Unknown action"
			};
		}
	}

	private List<object> Items()
	{
		if (!_shareHistory)
		{
			return new List<object>();
		}
		return (from x in clip.Recent(_historyCount)
			select Dto(x.Date, x.Entry)).ToList();
	}

	private async Task<IResult> Events(HttpContext ctx, PhoneDevice d)
	{
		if (Enumerable.Count(_streams.Values, (Stream s) => s.DeviceId == d.Id) >= 4)
		{
			return Results.Json(new
			{
				error = "Слишком много открытых вкладок"
			}, (JsonSerializerOptions?)null, (string?)null, (int?)429);
		}
		ctx.Response.ContentType = "text/event-stream; charset=utf-8";
		ctx.Response.Headers["X-Accel-Buffering"] = "no";
		ctx.Features.Get<IHttpResponseBodyFeature>()?.DisableBuffering();
		Channel<string> ch = Channel.CreateBounded<string>(new BoundedChannelOptions(100)
		{
			FullMode = BoundedChannelFullMode.DropOldest
		});
		using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ctx.RequestAborted);
		Guid id = Guid.NewGuid();
		_streams[id] = new Stream(d.Id, ch, cts);
		Changed();
		CancellationToken ct = cts.Token;
		try
		{
			await ctx.Response.WriteAsync("retry: 3000\nevent: hello\ndata: {}\n\n", ct);
			await ctx.Response.Body.FlushAsync(ct);
			Task<string> read = null;
			while (!ct.IsCancellationRequested)
			{
				if (read == null)
				{
					read = ch.Reader.ReadAsync(ct).AsTask();
				}
				Task done = await Task.WhenAny(read, Task.Delay(20000, ct));
				if (!ct.IsCancellationRequested)
				{
					string msg;
					if (done == read)
					{
						msg = await read;
						read = null;
					}
					else
					{
						msg = ": ping\n\n";
					}
					await ctx.Response.WriteAsync(msg, ct);
					await ctx.Response.Body.FlushAsync(ct);
					continue;
				}
				break;
			}
		}
		catch (OperationCanceledException)
		{
		}
		catch (IOException)
		{
		}
		catch (ChannelClosedException)
		{
		}
		finally
		{
			_streams.TryRemove(id, out Stream _);
			Changed();
		}
		return Results.Empty;
	}

	private static async Task<(byte[] Bgra, int W, int H)> Decode(byte[] bytes)
	{
		_ = 2;
		try
		{
			using InMemoryRandomAccessStream ras = new InMemoryRandomAccessStream();
			await ras.WriteAsync(bytes.AsBuffer());
			ras.Seek(0uL);
			BitmapDecoder dec = await BitmapDecoder.CreateAsync(ras);
			uint pw = dec.PixelWidth;
			uint ph = dec.PixelHeight;
			bool rotated = dec.OrientedPixelWidth != pw;
			BitmapTransform t = new BitmapTransform();
			double scale = Math.Min(1.0, Math.Sqrt(16000000.0 / ((double)pw * (double)ph)));
			if (scale < 1.0)
			{
				t.ScaledWidth = Math.Max(1u, (uint)((double)pw * scale));
				t.ScaledHeight = Math.Max(1u, (uint)((double)ph * scale));
				t.InterpolationMode = BitmapInterpolationMode.Fant;
				uint scaledWidth = t.ScaledWidth;
				uint scaledHeight = t.ScaledHeight;
				ph = scaledHeight;
				pw = scaledWidth;
			}
			byte[] data = (await dec.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Straight, t, ExifOrientationMode.RespectExifOrientation, ColorManagementMode.ColorManageToSRgb)).DetachPixelData();
			int h;
			int w;
			if (!rotated)
			{
				uint num = pw;
				h = (int)ph;
				w = (int)num;
			}
			else
			{
				uint num2 = ph;
				h = (int)pw;
				w = (int)num2;
			}
			if (data.Length != (long)w * (long)h * 4)
			{
				throw new ApiException("Не удалось прочитать картинку");
			}
			return (Bgra: data, W: w, H: h);
		}
		catch (ApiException)
		{
			throw;
		}
		catch (Exception ex2)
		{
			Log.Error("Телефон-буфер: картинка", ex2);
			throw new ApiException("Формат картинки не поддерживается (нужен JPEG, PNG, WebP или GIF)", 415);
		}
	}

	private byte[] Icon(int size)
	{
		lock (_icons)
		{
			if (_icons.TryGetValue(size, out byte[] cached))
			{
				return cached;
			}
			double s = size;
			byte[] px = new byte[size * size * 4];
			for (int y = 0; y < size; y++)
			{
				for (int x = 0; x < size; x++)
				{
					double fx = (double)x + 0.5;
					double fy = (double)y + 0.5;
					double k = (fx + fy) / (2.0 * s);
					double r = 124.0 + -65.0 * k;
					double g = 92.0 + 38.0 * k;
					double b = 255.0 + -9.0 * k;
					Over(Rect(fx, fy, s * 0.26, s * 0.22, s * 0.74, s * 0.82, s * 0.07), 255.0, 255.0, 255.0);
					Over(Rect(fx, fy, s * 0.38, s * 0.15, s * 0.62, s * 0.29, s * 0.04), 42.0, 47.0, 93.0);
					for (int i = 0; i < 3; i++)
					{
						Over(Rect(fx, fy, s * 0.34, s * (0.42 + (double)i * 0.11), s * ((i == 2) ? 0.55 : 0.66), s * (0.42 + (double)i * 0.11) + s * 0.045, s * 0.02), 124.0, 108.0, 232.0);
					}
					int o = (y * size + x) * 4;
					px[o] = (byte)b;
					px[o + 1] = (byte)g;
					px[o + 2] = (byte)r;
					px[o + 3] = byte.MaxValue;
					void Over(double a, double cr, double cg, double cb)
					{
						r += (cr - r) * a;
						g += (cg - g) * a;
						b += (cb - b) * a;
					}
				}
			}
			return _icons[size] = ClipboardService.PngFromBgra(px, size, size);
		}
		static double Rect(double num, double num5, double num2, double num6, double num4, double num7, double num3)
		{
			double cx = Math.Clamp(num, num2 + num3, num4 - num3);
			double cy = Math.Clamp(num5, num6 + num3, num7 - num3);
			double dist = Math.Sqrt((num - cx) * (num - cx) + (num5 - cy) * (num5 - cy)) - num3;
			return Math.Clamp(0.5 - dist, 0.0, 1.0);
		}
	}
}
