using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Generated;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OmniDesk.Core;

namespace OmniDesk.Services.PhoneRemote;

public sealed class RemoteService(AppPaths paths, SettingsService settings, EventHub hub, ShareService share, MediaSessionService media) : IHostedService
{
	private sealed record Pending(string Key, string Hash, long Expires);

	private sealed class Fails
	{
		public int Count;

		public long WindowStart;

		public long BlockedUntil;
	}

	private sealed class Client(PhoneDevice dev, WebSocket ws, string ip)
	{
		public readonly Guid Id = Guid.NewGuid();

		public readonly SemaphoreSlim SendGate = new SemaphoreSlim(1, 1);

		public readonly CancellationTokenSource Cts = new CancellationTokenSource();

		public string LastState = "";

		public double Fx;

		public double Fy;

		public double Wx;

		public double Wy;

		public volatile bool Screen;

		public volatile bool Ack = true;

		public int Monitor = -1;

		public int ScreenW = 1024;

		public double Quality = 0.6;

		public Task? ScreenTask;

		public PhoneDevice Dev { get; } = dev;

		public WebSocket Ws { get; } = ws;

		public string Ip { get; } = ip;
	}

	public sealed record RemoteButton(string Id, string Label, string? Icon, string Kind, string Value);

	private const int DefaultPort = 48085;

	private static readonly TimeSpan PendingLife = TimeSpan.FromMinutes(15L);

	private readonly string _file = Path.Combine(paths.Sub("phoneremote"), "devices.json");

	private readonly object _gate = new object();

	private readonly SemaphoreSlim _lifecycle = new SemaphoreSlim(1, 1);

	private readonly ConcurrentDictionary<Guid, Client> _clients = new ConcurrentDictionary<Guid, Client>();

	private readonly ConcurrentDictionary<string, Fails> _fails = new ConcurrentDictionary<string, Fails>();

	private readonly List<Dictionary<string, object?>> _log = new List<Dictionary<string, object>>();

	private readonly Dictionary<int, byte[]> _icons = new Dictionary<int, byte[]>();

	private List<PhoneDevice> _devices = new List<PhoneDevice>();

	private Pending? _pending;

	private WebApplication? _app;

	private Timer? _stateTimer;

	private int _port;

	private string? _error;

	private bool? _firewall;

	private long _lastSave;

	private long _shutdownAt;

	private bool _enabled;

	private int _wantPort = 48085;

	private string _ip = "";

	private bool _allowInput = true;

	private bool _allowPower = true;

	private bool _allowScreen = true;

	private bool _allowWindows = true;

	private string _slideKeys = "arrows";

	private int _shutdownDelay = 30;

	private List<RemoteButton> _buttons = new List<RemoteButton>();

	private int _pushing;

	public int GatewayPort
	{
		get
		{
			if (_app != null)
			{
				return _port;
			}
			return 0;
		}
	}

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
				HelloAll();
			}
		};
		_stateTimer = new Timer((object? state) =>
		{
			PushState();
		}, null, 1000, 700);
		if (_enabled)
		{
			Task.Run((Func<Task?>)Sync);
		}
		return Task.CompletedTask;
	}

	public async Task StopAsync(CancellationToken ct)
	{
		_stateTimer?.Dispose();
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
		JsonObject c = settings.At("phoneRemote") as JsonObject;
		_enabled = c.Bool("enabled");
		_wantPort = (int)Math.Clamp(c.Long("port") ?? 48085, 1024L, 65535L);
		_ip = c.Str("ip") ?? "";
		_allowInput = c.Bool("allowInput", def: true);
		_allowPower = c.Bool("allowPower", def: true);
		_allowScreen = c.Bool("allowScreen", def: true);
		_allowWindows = c.Bool("allowWindows", def: true);
		string text = c.Str("slideKeys");
		bool flag = ((text == "pages" || text == "space") ? true : false);
		_slideKeys = (flag ? c.Str("slideKeys") : "arrows");
		_shutdownDelay = (int)Math.Clamp(c.Long("shutdownDelay") ?? 30, 0L, 600L);
		try
		{
			object obj;
			if (c == null)
			{
				obj = null;
			}
			else
			{
				JsonNode? jsonNode = c["buttons"];
				obj = ((jsonNode == null) ? null : jsonNode.Deserialize<List<RemoteButton>>(Json.Options)?.Where((RemoteButton b) => !string.IsNullOrWhiteSpace(b.Id)).Take(48).ToList());
			}
			if (obj == null)
			{
				obj = new List<RemoteButton>();
			}
			_buttons = (List<RemoteButton>)obj;
		}
		catch
		{
			_buttons = new List<RemoteButton>();
		}
		if (_allowScreen)
		{
			return;
		}
		foreach (Client cl in _clients.Values)
		{
			cl.Screen = false;
		}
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
			Log.Error("Пульт: запуск", ex);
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
			_error = $"Порт {_wantPort} занят — пульт на {_port}. Сопряжённым телефонам нужно отсканировать QR заново.";
		}
		_firewall = await ShareService.HasFirewallRule();
		Log.Info($"Пульт: сервер на порту {_port}");
	}

	private async Task StopServer()
	{
		WebApplication app = _app;
		_app = null;
		foreach (Client c in _clients.Values)
		{
			c.Cts.Cancel();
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
			Log.Info("Пульт: сервер остановлен");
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
			Log.Error("Пульт: devices.json повреждён", ex);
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
				return $"http://{ip}:{_port}/r/{key}/";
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
				firewall = _firewall,
				allowInput = _allowInput,
				allowPower = _allowPower,
				allowScreen = _allowScreen,
				allowWindows = _allowWindows,
				slideKeys = _slideKeys,
				shutdownDelay = _shutdownDelay,
				buttons = _buttons,
				shutdownAt = ((_shutdownAt > Now()) ? _shutdownAt : 0),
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
						actions = d.Sent,
						online = _clients.Values.Any((Client c) => c.Dev.Id == d.Id),
						screen = _clients.Values.Any((Client c) => c.Dev.Id == d.Id && c.Screen)
					}).ToList(),
				log = _log.TakeLast(50).Reverse().ToList()
			};
		}
	}

	private void Changed()
	{
		hub.Publish("remote.state", State());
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
		hub.Publish("remote.event", data);
	}

	public object Pair()
	{
		if (_app == null)
		{
			throw new ApiException("Сначала включите пульт");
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
			foreach (Client c in _clients.Values.Where((Client client) => client.Dev.Id == id))
			{
				c.Cts.Cancel();
			}
			Event("revoked", new Dictionary<string, object> { ["device"] = d.Name });
		}
		Changed();
		return State();
	}

	public object DisconnectAll()
	{
		foreach (Client c in _clients.Values)
		{
			c.Cts.Cancel();
		}
		return State();
	}

	public async Task<object> AllowFirewall()
	{
		await share.AllowFirewall();
		_firewall = await ShareService.HasFirewallRule();
		Changed();
		return State();
	}

	public object CancelShutdown()
	{
		RemoteControl.CancelShutdown();
		_shutdownAt = 0L;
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
			Log.Info("Пульт: " + ip + " заблокирован на 10 минут (подбор ключа)");
			Event("blocked", new Dictionary<string, object> { ["from"] = ip });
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
			hub.Notify("Пульт сопряжён", d.Name + " теперь управляет этим компьютером", "remote", "success");
			Changed();
		}
		return d;
	}

	private async Task<WebApplication> Launch(int port)
	{
		WebApplicationBuilder b = WebApplication.CreateBuilder(new WebApplicationOptions
		{
			ContentRootPath = AppContext.BaseDirectory,
			ApplicationName = "OmniDesk.Remote"
		});
		b.Logging.ClearProviders();
		b.WebHost.ConfigureKestrel((KestrelServerOptions k) =>
		{
			k.Listen(IPAddress.Any, port);
			k.AddServerHeader = false;
			k.Limits.MaxRequestBodySize = 65536L;
		});
		WebApplication app = b.Build();
		app.UseWebSockets(new WebSocketOptions
		{
			KeepAliveInterval = TimeSpan.FromSeconds(15L)
		});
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
						Log.Error("Пульт " + ctx.Request.Method, ex2);
					}
					await ctx.Response.WriteAsJsonAsync(new
					{
						error = ex2.Message
					});
				}
			}
		});
		app.MapGet453("/", (Func<IResult>)(() => Results.Content("<!doctype html>\n<html lang=\"ru\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width, initial-scale=1\"><meta name=\"referrer\" content=\"no-referrer\">\n<title>Пульт ПК</title>\n<style>body{margin:0;font:16px/1.5 system-ui,-apple-system,\"Segoe UI\",Roboto,sans-serif;background:#0e1016;color:#eef0f6;display:grid;place-items:center;min-height:100vh;padding:24px;box-sizing:border-box;text-align:center}\n.b{max-width:420px}.i{font-size:46px}p{color:#9aa1b2}</style></head>\n<body><div class=\"b\"><div class=\"i\">\ud83d\udd12</div><h2>Пульт не сопряжён</h2><p>Ссылка устарела или телефон отвязали на компьютере. Откройте на ПК OmniDesk → «Пульт с телефона» и отсканируйте новый QR-код.</p></div></body></html>", "text/html; charset=utf-8")));
		RouteGroupBuilder g = app.MapGroup("/r/{key}");
		g.AddEndpointFilter(async (EndpointFilterInvocationContext fc, EndpointFilterDelegate next) =>
		{
			HttpContext ctx = fc.HttpContext;
			string key = (string)ctx.Request.RouteValues["key"];
			PhoneDevice d = Auth(ctx, key);
			if (d == null)
			{
				string value = ctx.Request.Path.Value;
				int num = 3 + key.Length;
				string rest = value.Substring(num, value.Length - num);
				bool flag = ctx.Request.Method == "GET";
				bool flag2 = flag;
				if (flag2)
				{
					bool flag3 = (((rest != null && rest.Length == 0) || rest == "/") ? true : false);
					flag2 = flag3;
				}
				return flag2 ? Results.Content("<!doctype html>\n<html lang=\"ru\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width, initial-scale=1\"><meta name=\"referrer\" content=\"no-referrer\">\n<title>Пульт ПК</title>\n<style>body{margin:0;font:16px/1.5 system-ui,-apple-system,\"Segoe UI\",Roboto,sans-serif;background:#0e1016;color:#eef0f6;display:grid;place-items:center;min-height:100vh;padding:24px;box-sizing:border-box;text-align:center}\n.b{max-width:420px}.i{font-size:46px}p{color:#9aa1b2}</style></head>\n<body><div class=\"b\"><div class=\"i\">\ud83d\udd12</div><h2>Пульт не сопряжён</h2><p>Ссылка устарела или телефон отвязали на компьютере. Откройте на ПК OmniDesk → «Пульт с телефона» и отсканируйте новый QR-код.</p></div></body></html>", "text/html; charset=utf-8", null, 401) : Results.Json(new
				{
					error = "Устройство не сопряжено или отвязано"
				}, (JsonSerializerOptions?)null, (string?)null, (int?)401);
			}
			ctx.Items["device"] = d;
			return await next(fc);
		});
		g.MapGet455("/", (Func<string, HttpContext, IResult>)((string key, HttpContext ctx) => (!ctx.Request.Path.Value.EndsWith('/')) ? Results.Redirect("/r/" + key + "/") : Results.Content("<!doctype html>\n<html lang=\"ru\">\n<head>\n<meta charset=\"utf-8\">\n<meta name=\"viewport\" content=\"width=device-width, initial-scale=1, maximum-scale=1, user-scalable=no, viewport-fit=cover\">\n<meta name=\"color-scheme\" content=\"dark\">\n<meta name=\"referrer\" content=\"no-referrer\">\n<meta name=\"theme-color\" content=\"#0e1016\">\n<meta name=\"apple-mobile-web-app-capable\" content=\"yes\">\n<meta name=\"mobile-web-app-capable\" content=\"yes\">\n<meta name=\"apple-mobile-web-app-title\" content=\"Пульт ПК\">\n<link rel=\"manifest\" href=\"manifest.webmanifest\">\n<link rel=\"apple-touch-icon\" href=\"icon-180.png\">\n<title>Пульт ПК</title>\n<style>\n  :root { --bg:#0e1016; --panel:#171a23; --panel2:#1f2330; --border:#2a2f3d; --text:#eef0f6; --dim:#9aa1b2; --accent:#7c5cff; --ok:#22c55e; --err:#ef4444; --warn:#f59e0b; }\n  * { box-sizing:border-box; -webkit-tap-highlight-color:transparent; }\n  html, body { margin:0; height:100%; background:var(--bg); color:var(--text); font:15px/1.4 system-ui,-apple-system,\"Segoe UI\",Roboto,sans-serif; overscroll-behavior:none; }\n  body { display:flex; flex-direction:column; height:100dvh; user-select:none; -webkit-user-select:none; -webkit-touch-callout:none; }\n  header { display:flex; align-items:center; gap:8px; padding:calc(env(safe-area-inset-top) + 8px) 14px 6px; }\n  header b { flex:1; min-width:0; overflow:hidden; text-overflow:ellipsis; white-space:nowrap; font-size:15px; }\n  .dot { width:9px; height:9px; border-radius:50%; background:var(--err); flex:none; }\n  .dot.on { background:var(--ok); box-shadow:0 0 8px var(--ok); }\n  .ping { font-size:12px; color:var(--dim); font-variant-numeric:tabular-nums; }\n  .hbtn { appearance:none; border:0; background:none; color:var(--dim); font-size:20px; padding:2px 4px; }\n  main { flex:1; min-height:0; position:relative; }\n  .view { position:absolute; inset:0; display:none; flex-direction:column; gap:10px; padding:4px 12px 10px; overflow-y:auto; }\n  .view.on { display:flex; }\n  nav { display:flex; border-top:1px solid var(--border); background:var(--panel); padding-bottom:env(safe-area-inset-bottom); }\n  nav button { flex:1; appearance:none; border:0; background:none; color:var(--dim); font:inherit; font-size:11px; padding:7px 2px 8px; display:flex; flex-direction:column; align-items:center; gap:1px; }\n  nav button .i { font-size:21px; line-height:1.15; opacity:.6; }\n  nav button.on { color:var(--text); }\n  nav button.on .i { opacity:1; }\n  [hidden] { display:none !important; }\n  .btn { appearance:none; border:1px solid var(--border); background:var(--panel2); color:var(--text); font:inherit; font-size:14px; border-radius:12px; padding:8px 10px; min-height:44px; display:inline-flex; align-items:center; justify-content:center; gap:6px; touch-action:manipulation; text-align:center; }\n  .btn:active, .btn.press { background:#2c3244; transform:scale(.97); }\n  .btn.acc { background:var(--accent); border-color:var(--accent); color:#fff; }\n  .btn.on { border-color:var(--accent); background:rgba(124,92,255,.25); }\n  .btn.danger { color:#fca5a5; border-color:rgba(239,68,68,.45); }\n  .btn.sm { min-height:36px; padding:6px 9px; font-size:13px; border-radius:10px; }\n  .btn .e { font-size:18px; line-height:1; }\n  .row { display:flex; gap:8px; align-items:center; }\n  .grow { flex:1; min-width:0; }\n  .grid { display:grid; gap:8px; }\n  .g2 { grid-template-columns:repeat(2,1fr); } .g3 { grid-template-columns:repeat(3,1fr); } .g4 { grid-template-columns:repeat(4,1fr); } .g5 { grid-template-columns:repeat(5,1fr); }\n  .card { background:var(--panel); border:1px solid var(--border); border-radius:16px; padding:12px; }\n  h3 { margin:0 0 8px; font-size:12px; color:var(--dim); font-weight:650; text-transform:uppercase; letter-spacing:.05em; }\n  .small { font-size:12.5px; color:var(--dim); }\n  .ell { overflow:hidden; text-overflow:ellipsis; white-space:nowrap; }\n  input[type=range] { width:100%; accent-color:var(--accent); height:28px; }\n  input[type=text], textarea { width:100%; background:var(--panel2); color:var(--text); border:1px solid var(--border); border-radius:12px; padding:10px 12px; font:inherit; font-size:16px; }\n\n  /* тачпад */\n  .pad { flex:1; min-height:180px; border-radius:18px; background:radial-gradient(circle at 50% 35%, #1d2232, #13161f 70%); border:1px solid var(--border); position:relative; touch-action:none; overflow:hidden; }\n  .pad.drag { border-color:var(--accent); box-shadow:inset 0 0 0 1px var(--accent); }\n  .pad .hint { position:absolute; left:12px; right:50px; bottom:10px; text-align:center; font-size:11.5px; color:#555c70; pointer-events:none; line-height:1.5; }\n  .strip { position:absolute; right:0; top:0; bottom:0; width:42px; border-left:1px dashed #2f3546; display:flex; flex-direction:column; align-items:center; justify-content:center; color:#4b5263; font-size:15px; gap:6px; touch-action:none; }\n  .tp { position:absolute; width:46px; height:46px; margin:-23px 0 0 -23px; border-radius:50%; background:rgba(124,92,255,.22); border:1px solid rgba(124,92,255,.5); pointer-events:none; }\n  .mbtns { display:grid; grid-template-columns:2fr 1fr 2fr; gap:8px; }\n  .mbtns .btn { min-height:52px; touch-action:none; }\n  .kb { display:flex; flex-direction:column; gap:8px; }\n  .kb .keys { display:grid; grid-template-columns:repeat(6,1fr); gap:6px; }\n  .kb .keys .btn { min-height:40px; padding:4px; font-size:13px; }\n  #kbInput { position:absolute; opacity:0; height:1px; width:1px; left:-100px; top:0; }\n  .kbtype { border:1px dashed var(--border); border-radius:12px; padding:10px; color:var(--dim); text-align:center; font-size:13px; }\n  .kbtype.on { border-color:var(--accent); color:var(--text); }\n\n  /* плеер */\n  .cover { width:min(100%, 300px, 36vh); aspect-ratio:1; margin:4px auto 0; border-radius:18px; background:#1a1e2a center/cover no-repeat; display:grid; place-items:center; font-size:64px; color:#39405a; box-shadow:0 12px 40px rgba(0,0,0,.45); }\n  .ptitle { font-size:18px; font-weight:700; text-align:center; }\n  .partist { font-size:14px; color:var(--dim); text-align:center; }\n  .ptime { display:flex; justify-content:space-between; font-size:12px; color:var(--dim); font-variant-numeric:tabular-nums; margin-top:-4px; }\n  .pctl { display:flex; align-items:center; justify-content:center; gap:14px; }\n  .pctl .btn { border-radius:50%; width:58px; height:58px; font-size:22px; padding:0; }\n  .pctl .btn.big { width:76px; height:76px; font-size:30px; background:var(--accent); border-color:var(--accent); }\n  .vrow { display:flex; align-items:center; gap:10px; }\n  .vrow .btn { width:44px; padding:0; flex:none; }\n  .vrow .n { width:34px; text-align:right; font-size:13px; color:var(--dim); font-variant-numeric:tabular-nums; }\n  .app { display:flex; align-items:center; gap:8px; padding:4px 0; }\n  .app .nm { width:96px; font-size:13px; }\n  .app .btn { width:38px; min-height:34px; padding:0; flex:none; }\n\n  /* слайды */\n  .snext { flex:1; min-height:170px; font-size:26px; font-weight:700; border-radius:22px; flex-direction:column; }\n  .snext .e { font-size:54px; }\n  .sprev { min-height:86px; font-size:18px; border-radius:18px; }\n  .timer { font-size:42px; font-weight:750; text-align:center; font-variant-numeric:tabular-nums; letter-spacing:.02em; }\n  .clock { font-size:13px; color:var(--dim); text-align:center; }\n\n  /* экран */\n  .scr { position:relative; border-radius:12px; overflow:hidden; background:#000; border:1px solid var(--border); touch-action:none; min-height:120px; display:grid; place-items:center; }\n  .scr img { width:100%; display:block; pointer-events:none; }\n  .scr .cur { position:absolute; width:14px; height:14px; margin:-7px 0 0 -7px; border-radius:50%; border:2px solid #fff; background:rgba(124,92,255,.8); box-shadow:0 0 0 1px #000; pointer-events:none; }\n  .scr .empty { position:absolute; color:var(--dim); font-size:13px; }\n  .scr .layer { position:absolute; inset:0; touch-action:none; }\n  .scr:fullscreen { border:0; border-radius:0; display:flex; align-items:center; }\n\n  /* ПК */\n  .win { display:flex; align-items:center; gap:8px; padding:7px 0; border-top:1px solid var(--border); }\n  .win:first-child { border-top:0; }\n  .win .t { flex:1; min-width:0; }\n  .win .t b { display:block; font-size:14px; font-weight:600; }\n  .win .t span { font-size:12px; color:var(--dim); }\n  .win.act .t b { color:#c4b5fd; }\n  .win .btn { width:38px; min-height:36px; padding:0; flex:none; }\n  .banner { border-radius:12px; padding:10px 12px; background:rgba(245,158,11,.14); border:1px solid rgba(245,158,11,.4); font-size:13.5px; display:flex; gap:8px; align-items:center; }\n\n  .toast { position:fixed; left:50%; bottom:calc(env(safe-area-inset-bottom) + 76px); transform:translateX(-50%); background:#262b3b; border:1px solid var(--border); padding:9px 14px; border-radius:12px; font-size:13.5px; max-width:90vw; box-shadow:0 8px 30px rgba(0,0,0,.5); z-index:9; transition:opacity .25s; }\n  .toast.err { border-color:rgba(239,68,68,.6); }\n  .sheet { position:fixed; inset:0; background:rgba(0,0,0,.55); display:flex; align-items:flex-end; z-index:8; }\n  .sheet > div { background:var(--panel); width:100%; border-radius:20px 20px 0 0; padding:16px 16px calc(env(safe-area-inset-bottom) + 16px); display:flex; flex-direction:column; gap:10px; max-height:85vh; overflow:auto; }\n  .set { display:flex; align-items:center; gap:10px; }\n  .set label { flex:1; }\n  .off { position:fixed; inset:0; background:rgba(14,16,22,.82); display:grid; place-items:center; z-index:7; text-align:center; padding:24px; }\n</style>\n</head>\n<body>\n<header>\n  <span class=\"dot\" id=\"dot\"></span>\n  <b id=\"pcName\">Пульт ПК</b>\n  <span class=\"ping\" id=\"ping\"></span>\n  <button class=\"hbtn\" id=\"btnSettings\" aria-label=\"Настройки\">⚙\ufe0f</button>\n</header>\n<main>\n  <!-- ======== тачпад и клавиатура ======== -->\n  <section class=\"view\" id=\"v-pad\">\n    <div class=\"pad\" id=\"pad\">\n      <div class=\"strip\" id=\"strip\"><span>▲</span><span>⇅</span><span>▼</span></div>\n      <div class=\"hint\">Касание — клик · два пальца — прокрутка и правый клик<br>двойное касание с удержанием — перетащить</div>\n    </div>\n    <div class=\"mbtns\">\n      <button class=\"btn\" id=\"mbL\">Левая</button>\n      <button class=\"btn\" id=\"mbM\">⦿</button>\n      <button class=\"btn\" id=\"mbR\">Правая</button>\n    </div>\n    <div class=\"row\">\n      <button class=\"btn grow\" id=\"btnKb\"><span class=\"e\">⌨\ufe0f</span> Клавиатура</button>\n      <button class=\"btn\" id=\"btnKeys\">Клавиши</button>\n    </div>\n    <div class=\"kb card\" id=\"kbPanel\" hidden>\n      <div class=\"kbtype\" id=\"kbType\">Нажмите сюда и печатайте — буквы сразу появляются на ПК</div>\n      <div class=\"row\">\n        <input type=\"text\" id=\"lineInp\" placeholder=\"Или напишите строку целиком…\" autocomplete=\"off\" enterkeyhint=\"send\">\n        <button class=\"btn acc\" id=\"lineSend\">➤</button>\n      </div>\n    </div>\n    <div class=\"kb card\" id=\"keysPanel\" hidden>\n      <div class=\"keys\" id=\"modKeys\"></div>\n      <div class=\"keys\" id=\"navKeys\"></div>\n      <div class=\"keys\" id=\"comboKeys\"></div>\n      <div class=\"keys\" id=\"fKeys\"></div>\n    </div>\n    <textarea id=\"kbInput\" autocomplete=\"off\" autocorrect=\"off\" autocapitalize=\"off\" spellcheck=\"false\"></textarea>\n  </section>\n\n  <!-- ======== плеер и громкость ======== -->\n  <section class=\"view\" id=\"v-media\">\n    <div class=\"cover\" id=\"cover\">♪</div>\n    <div>\n      <div class=\"ptitle ell\" id=\"pTitle\">Ничего не играет</div>\n      <div class=\"partist ell\" id=\"pArtist\">Запустите музыку или видео на ПК</div>\n    </div>\n    <input type=\"range\" id=\"pSeek\" min=\"0\" max=\"100\" value=\"0\" step=\"1\">\n    <div class=\"ptime\"><span id=\"pPos\">0:00</span><span id=\"pApp\"></span><span id=\"pDur\">0:00</span></div>\n    <div class=\"pctl\">\n      <button class=\"btn\" id=\"pBack\" title=\"−10 с\">⟲</button>\n      <button class=\"btn\" id=\"pPrev\">⏮</button>\n      <button class=\"btn big\" id=\"pPlay\">▶</button>\n      <button class=\"btn\" id=\"pNext\">⏭</button>\n      <button class=\"btn\" id=\"pFwd\" title=\"+10 с\">⟳</button>\n    </div>\n    <div class=\"card\">\n      <h3>Громкость компьютера</h3>\n      <div class=\"vrow\">\n        <button class=\"btn\" id=\"vMute\">\ud83d\udd0a</button>\n        <input type=\"range\" id=\"vMaster\" min=\"0\" max=\"100\" value=\"50\">\n        <span class=\"n\" id=\"vNum\">—</span>\n      </div>\n      <div class=\"grid g4\" style=\"margin-top:8px\">\n        <button class=\"btn sm\" data-vd=\"-10\">−10</button>\n        <button class=\"btn sm\" data-vd=\"-2\">−2</button>\n        <button class=\"btn sm\" data-vd=\"2\">+2</button>\n        <button class=\"btn sm\" data-vd=\"10\">+10</button>\n      </div>\n    </div>\n    <div class=\"card\" id=\"appsCard\" hidden>\n      <h3>Приложения</h3>\n      <div id=\"apps\"></div>\n    </div>\n  </section>\n\n  <!-- ======== слайды ======== -->\n  <section class=\"view\" id=\"v-slides\">\n    <div class=\"row\">\n      <div class=\"grow\">\n        <div class=\"timer\" id=\"sTimer\">00:00</div>\n        <div class=\"clock\" id=\"sClock\"></div>\n      </div>\n      <div class=\"col\" style=\"display:flex;flex-direction:column;gap:6px\">\n        <button class=\"btn sm\" id=\"sTimerGo\">▶ Таймер</button>\n        <button class=\"btn sm\" id=\"sTimerReset\">Сброс</button>\n      </div>\n    </div>\n    <button class=\"btn snext acc\" id=\"sNext\"><span class=\"e\">→</span>Вперёд</button>\n    <button class=\"btn sprev\" id=\"sPrev\">← Назад</button>\n    <div class=\"grid g3\">\n      <button class=\"btn sm\" data-s=\"start\">▶ С начала</button>\n      <button class=\"btn sm\" data-s=\"here\">▶ С текущего</button>\n      <button class=\"btn sm\" data-s=\"end\">■ Завершить</button>\n      <button class=\"btn sm\" data-s=\"black\">⬛ Чёрный</button>\n      <button class=\"btn sm\" data-s=\"white\">⬜ Белый</button>\n      <button class=\"btn sm\" data-s=\"laser\">\ud83d\udd34 Указка</button>\n    </div>\n    <div class=\"small\" style=\"text-align:center\">PowerPoint, Google Презентации, Keynote в браузере, PDF. Свайп влево/вправо по большой кнопке тоже листает. «Указка» — лазер PowerPoint (Ctrl+L), водите им на вкладке «Мышь».</div>\n  </section>\n\n  <!-- ======== экран ======== -->\n  <section class=\"view\" id=\"v-screen\">\n    <div class=\"row\">\n      <select id=\"scrMon\" class=\"btn sm grow\"></select>\n      <select id=\"scrQ\" class=\"btn sm\">\n        <option value=\"640\">Быстро</option>\n        <option value=\"1024\" selected>Обычно</option>\n        <option value=\"1600\">Чётко</option>\n      </select>\n      <button class=\"btn sm\" id=\"scrFull\">⛶</button>\n    </div>\n    <div class=\"scr\" id=\"scr\">\n      <img id=\"scrImg\" alt=\"\">\n      <div class=\"cur\" id=\"scrCur\" hidden></div>\n      <div class=\"empty\" id=\"scrEmpty\">Подключение к экрану…</div>\n      <div class=\"layer\" id=\"scrClick\"></div>\n      <div class=\"layer\" id=\"scrPad\" hidden></div>\n    </div>\n    <div class=\"row\">\n      <button class=\"btn sm on grow\" id=\"scrModeClick\">\ud83d\udc46 Касание = клик</button>\n      <button class=\"btn sm grow\" id=\"scrModePad\">\ud83d\uddb1 Как тачпад</button>\n    </div>\n    <div class=\"small\">Касание — клик в это место, удержание — правый клик, провести пальцем — перетащить, два пальца — прокрутка. Поверните телефон боком, чтобы экран был крупнее.</div>\n  </section>\n\n  <!-- ======== ПК ======== -->\n  <section class=\"view\" id=\"v-pc\">\n    <div class=\"banner\" id=\"sdBanner\" hidden><span class=\"grow\" id=\"sdText\"></span><button class=\"btn sm\" id=\"sdCancel\">Отменить</button></div>\n    <div class=\"card\" id=\"btnsCard\" hidden>\n      <h3>Мои кнопки</h3>\n      <div class=\"grid g3\" id=\"myBtns\"></div>\n    </div>\n    <div class=\"card\" id=\"quickCard\">\n      <h3>Быстро</h3>\n      <div class=\"grid g3\" id=\"quick\"></div>\n    </div>\n    <div class=\"card\" id=\"winCard\">\n      <div class=\"row\"><h3 class=\"grow\" style=\"margin:0\">Окна</h3><button class=\"btn sm\" id=\"winRefresh\">⟳</button></div>\n      <div id=\"wins\" style=\"margin-top:6px\"></div>\n    </div>\n    <div class=\"card\" id=\"powerCard\">\n      <h3>Питание</h3>\n      <div class=\"grid g3\">\n        <button class=\"btn sm\" data-p=\"lock\">\ud83d\udd12 Блокировка</button>\n        <button class=\"btn sm\" data-p=\"monitor\">\ud83c\udf19 Экран выкл.</button>\n        <button class=\"btn sm\" data-p=\"sleep\">\ud83d\udca4 Сон</button>\n        <button class=\"btn sm danger\" data-p=\"restart\">\ud83d\udd04 Перезагрузка</button>\n        <button class=\"btn sm danger\" data-p=\"shutdown\">⏻ Выключить</button>\n        <button class=\"btn sm\" data-p=\"cancel\">✋ Отмена</button>\n      </div>\n    </div>\n  </section>\n</main>\n<nav id=\"nav\">\n  <button data-v=\"pad\" class=\"on\"><span class=\"i\">\ud83d\uddb1\ufe0f</span>Мышь</button>\n  <button data-v=\"media\"><span class=\"i\">\ud83c\udfb5</span>Плеер</button>\n  <button data-v=\"slides\"><span class=\"i\">\ud83d\udcca</span>Слайды</button>\n  <button data-v=\"screen\"><span class=\"i\">\ud83d\udda5\ufe0f</span>Экран</button>\n  <button data-v=\"pc\"><span class=\"i\">⚡</span>ПК</button>\n</nav>\n<div class=\"off\" id=\"offline\" hidden><div><div style=\"font-size:40px\">\ud83d\udce1</div><h3 style=\"font-size:16px;color:var(--text);text-transform:none;letter-spacing:0\">Нет связи с компьютером</h3><div class=\"small\">Переподключение… Телефон и ПК должны быть в одной сети, OmniDesk — запущен.</div></div></div>\n\n<script>\n'use strict';\nconst $ = (id) => document.getElementById(id);\nconst base = location.pathname.replace(/[^/]*$/, '');\nconst store = {\n  get(k, d) { try { const v = localStorage.getItem('omni-remote-' + k); return v == null ? d : JSON.parse(v); } catch { return d; } },\n  set(k, v) { try { localStorage.setItem('omni-remote-' + k, JSON.stringify(v)); } catch {} },\n};\nconst cfg = Object.assign({ sens: 1.6, accel: 1.3, scroll: 1, natural: true, haptic: true, tap: true }, store.get('cfg', {}));\nconst vib = (ms = 8) => { if (cfg.haptic && navigator.vibrate) try { navigator.vibrate(ms); } catch {} };\nconst esc = (s) => String(s ?? '').replace(/[&<>\"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '\"': '&quot;', \"'\": '&#39;' }[c]));\n\nlet toastTimer = 0;\nfunction toast(msg, err) {\n  let t = document.querySelector('.toast');\n  if (!t) { t = document.createElement('div'); t.className = 'toast'; document.body.appendChild(t); }\n  t.textContent = msg;\n  t.classList.toggle('err', !!err);\n  t.style.opacity = '1';\n  clearTimeout(toastTimer);\n  toastTimer = setTimeout(() => { t.style.opacity = '0'; }, 2600);\n}\n\n// ================= связь =================\nlet ws = null, hello = null, retry = 0, clockOffset = 0, wasOpen = false;\nfunction send(o) {\n  if (ws && ws.readyState === 1) { ws.send(JSON.stringify(o)); return true; }\n  return false;\n}\nfunction connect() {\n  ws = new WebSocket((location.protocol === 'https:' ? 'wss://' : 'ws://') + location.host + base + 'ws');\n  ws.binaryType = 'blob';\n  ws.onopen = () => { retry = 0; wasOpen = true; setConn(true); ping(); if (current === 'screen') screenSub(true); };\n  ws.onmessage = (e) => {\n    if (typeof e.data !== 'string') return onFrame(e.data);\n    let m; try { m = JSON.parse(e.data); } catch { return; }\n    onMsg(m);\n  };\n  ws.onclose = () => {\n    ws = null;\n    setConn(false);\n    checkGone();\n    setTimeout(connect, Math.min(5000, 400 * 2 ** retry++));\n  };\n}\nasync function checkGone() {\n  try {\n    const r = await fetch(base + 'manifest.webmanifest', { cache: 'no-store' });\n    if (r.status === 401) location.reload();\n  } catch {}\n}\nfunction setConn(on) {\n  $('dot').classList.toggle('on', on);\n  $('offline').hidden = on || !wasOpen;\n  if (!on) $('ping').textContent = '';\n}\nfunction ping() { send({ t: 'ping', n: performance.now() }); }\nsetInterval(ping, 3000);\n\nfunction onMsg(m) {\n  switch (m.t) {\n    case 'hello': applyHello(m); break;\n    case 'state': renderState(m); break;\n    case 'windows': renderWindows(m.list); break;\n    case 'frame': pendingFrame = m; break;\n    case 'toast': toast(m.msg); break;\n    case 'err': toast(m.msg, true); break;\n    case 'pong': {\n      const now = performance.now();\n      const rtt = now - m.n;\n      $('ping').textContent = Math.round(rtt) + ' мс';\n      if (m.now) clockOffset = m.now + rtt / 2 - Date.now(); // часы ПК относительно телефона — для позиции трека\n      break;\n    }\n  }\n}\n\nfunction applyHello(m) {\n  hello = m;\n  $('pcName').textContent = m.pc || 'Пульт ПК';\n  document.title = 'Пульт · ' + (m.pc || 'ПК');\n  const p = m.perms || {};\n  navBtn('pad').hidden = !p.input;\n  navBtn('slides').hidden = !p.input;\n  navBtn('screen').hidden = !p.screen;\n  $('winCard').hidden = !p.windows;\n  $('powerCard').hidden = !p.power;\n  $('quickCard').hidden = !p.input;\n  if (navBtn(current).hidden) setView('media');\n  // свои кнопки\n  const bs = m.buttons || [];\n  $('btnsCard').hidden = !bs.length;\n  $('myBtns').innerHTML = bs.map((b) => `<button class=\"btn sm\" data-b=\"${esc(b.id)}\">${b.icon ? `<span class=\"e\">${esc(b.icon)}</span>` : ''}${esc(b.label)}</button>`).join('');\n  // мониторы\n  const mons = m.monitors || [];\n  const sel = $('scrMon');\n  const keep = sel.value;\n  sel.innerHTML = '<option value=\"-1\">Где курсор</option>' + mons.map((x) => `<option value=\"${x.index}\">${esc(x.name)} · ${x.w}×${x.h}${x.primary ? ' (основной)' : ''}</option>`).join('');\n  sel.value = [...sel.options].some((o) => o.value === keep) ? keep : '-1';\n  if (current === 'pc') send({ t: 'windows' });\n}\n\n// ================= вкладки =================\nlet current = store.get('view', 'pad');\nconst navBtn = (v) => document.querySelector(`nav button[data-v=\"${v}\"]`);\nfunction setView(v) {\n  if (!navBtn(v)) v = 'pad';\n  const prev = current;\n  current = v;\n  store.set('view', v);\n  document.querySelectorAll('nav button').forEach((b) => b.classList.toggle('on', b.dataset.v === v));\n  document.querySelectorAll('.view').forEach((s) => s.classList.toggle('on', s.id === 'v-' + v));\n  if (prev === 'screen' && v !== 'screen') screenSub(false);\n  if (v === 'screen') screenSub(true);\n  if (v === 'pc') send({ t: 'windows' });\n  if (v === 'slides') wake();\n}\n$('nav').addEventListener('click', (e) => { const b = e.target.closest('button'); if (b) { vib(5); setView(b.dataset.v); } });\ndocument.addEventListener('visibilitychange', () => {\n  if (current === 'screen') screenSub(!document.hidden);\n  if (!document.hidden && !ws) connect();\n});\n\nlet wakeLock = null;\nasync function wake() {\n  try { if (navigator.wakeLock && !wakeLock) { wakeLock = await navigator.wakeLock.request('screen'); wakeLock.addEventListener('release', () => { wakeLock = null; }); } } catch {}\n}\n\n// ================= тачпад =================\nfunction attachPad(el, opts = {}) {\n  const pts = new Map();\n  let moved = false, maxPts = 0, downAt = 0, lastTapAt = 0, dragging = false, longTimer = 0, longFired = false, lastMoveT = 0;\n  let ax = 0, ay = 0, awx = 0, awy = 0, raf = 0;\n  const flush = () => {\n    raf = 0;\n    if (ax || ay) { send({ t: 'm', x: +ax.toFixed(2), y: +ay.toFixed(2) }); ax = ay = 0; }\n    if (awx || awy) { send({ t: 'w', x: +awx.toFixed(1), y: +awy.toFixed(1) }); awx = awy = 0; }\n  };\n  const queue = () => { if (!raf) raf = requestAnimationFrame(flush); };\n  const dots = new Map();\n  const showDot = (id, x, y) => {\n    if (opts.noDots) return;\n    let d = dots.get(id);\n    if (!d) { d = document.createElement('div'); d.className = 'tp'; el.appendChild(d); dots.set(id, d); }\n    const r = el.getBoundingClientRect();\n    d.style.left = (x - r.left) + 'px';\n    d.style.top = (y - r.top) + 'px';\n  };\n  const hideDot = (id) => { const d = dots.get(id); if (d) { d.remove(); dots.delete(id); } };\n\n  el.addEventListener('pointerdown', (e) => {\n    if (e.target.closest('.strip')) return;\n    e.preventDefault();\n    try { el.setPointerCapture(e.pointerId); } catch {}\n    pts.set(e.pointerId, { x: e.clientX, y: e.clientY, sx: e.clientX, sy: e.clientY });\n    showDot(e.pointerId, e.clientX, e.clientY);\n    if (pts.size === 1) {\n      moved = false; longFired = false; maxPts = 1;\n      downAt = lastMoveT = performance.now();\n      if (cfg.tap && downAt - lastTapAt < 300) {\n        dragging = true;\n        send({ t: 'b', b: 'left', a: 'down' });\n        el.classList.add('drag');\n        vib(12);\n      }\n      clearTimeout(longTimer);\n      longTimer = setTimeout(() => {\n        if (!moved && pts.size === 1 && !dragging) { longFired = true; send({ t: 'b', b: 'right' }); vib(25); }\n      }, 650);\n    } else {\n      maxPts = Math.max(maxPts, pts.size);\n      clearTimeout(longTimer);\n    }\n  });\n  el.addEventListener('pointermove', (e) => {\n    const p = pts.get(e.pointerId);\n    if (!p) return;\n    const dx = e.clientX - p.x, dy = e.clientY - p.y;\n    p.x = e.clientX; p.y = e.clientY;\n    showDot(e.pointerId, e.clientX, e.clientY);\n    if (!moved && Math.hypot(p.x - p.sx, p.y - p.sy) > 7) { moved = true; clearTimeout(longTimer); }\n    if (!moved) return;\n    if (pts.size === 1 && maxPts === 1) {\n      const now = performance.now();\n      const dt = Math.max(1, now - lastMoveT);\n      lastMoveT = now;\n      const v = Math.hypot(dx, dy) / dt;\n      const g = cfg.sens * (1 + cfg.accel * Math.min(v, 3));\n      ax += dx * g; ay += dy * g;\n      queue();\n    } else if (pts.size >= 2) {\n      const k = cfg.scroll * (cfg.natural ? -1 : 1) / pts.size;\n      awx += dx * k; awy += dy * k;\n      queue();\n    }\n  });\n  const end = (e) => {\n    if (!pts.has(e.pointerId)) return;\n    pts.delete(e.pointerId);\n    hideDot(e.pointerId);\n    if (pts.size > 0) return;\n    clearTimeout(longTimer);\n    flush();\n    const dur = performance.now() - downAt;\n    if (dragging) {\n      dragging = false;\n      el.classList.remove('drag');\n      send({ t: 'b', b: 'left', a: 'up' });\n      lastTapAt = 0;\n    } else if (cfg.tap && !moved && !longFired && dur < 320) {\n      if (maxPts === 1) { send({ t: 'b', b: 'left' }); lastTapAt = performance.now(); vib(6); }\n      else if (maxPts === 2) { send({ t: 'b', b: 'right' }); vib(14); lastTapAt = 0; }\n      else { send({ t: 'b', b: 'middle' }); vib(14); lastTapAt = 0; }\n    }\n    maxPts = 0;\n  };\n  el.addEventListener('pointerup', end);\n  el.addEventListener('pointercancel', end);\n}\nattachPad($('pad'));\n\n// полоса прокрутки у правого края\n(() => {\n  const s = $('strip');\n  let last = null, acc = 0, raf = 0;\n  s.addEventListener('pointerdown', (e) => { e.preventDefault(); e.stopPropagation(); try { s.setPointerCapture(e.pointerId); } catch {} last = e.clientY; vib(5); });\n  s.addEventListener('pointermove', (e) => {\n    if (last == null) return;\n    acc += (e.clientY - last) * cfg.scroll * (cfg.natural ? -1.5 : 1.5);\n    last = e.clientY;\n    if (!raf) raf = requestAnimationFrame(() => { raf = 0; if (acc) send({ t: 'w', x: 0, y: +acc.toFixed(1) }); acc = 0; });\n  });\n  const up = () => { last = null; };\n  s.addEventListener('pointerup', up);\n  s.addEventListener('pointercancel', up);\n})();\n\n// кнопки мыши: удержание = зажатая кнопка\nfunction holdButton(el, button) {\n  el.addEventListener('pointerdown', (e) => { e.preventDefault(); try { el.setPointerCapture(e.pointerId); } catch {} el.classList.add('press'); send({ t: 'b', b: button, a: 'down' }); vib(8); });\n  const up = () => { if (!el.classList.contains('press')) return; el.classList.remove('press'); send({ t: 'b', b: button, a: 'up' }); };\n  el.addEventListener('pointerup', up);\n  el.addEventListener('pointercancel', up);\n  el.addEventListener('contextmenu', (e) => e.preventDefault());\n}\nholdButton($('mbL'), 'left');\nholdButton($('mbM'), 'middle');\nholdButton($('mbR'), 'right');\n\n// ================= клавиатура =================\nconst mods = new Set();\nconst MODS = [['Ctrl', 'Ctrl'], ['Alt', 'Alt'], ['Shift', 'Shift'], ['Win', '⊞ Win'], ['Esc', 'Esc'], ['Tab', 'Tab']];\nconst NAV = [['Backspace', '⌫'], ['Enter', '⏎'], ['Up', '↑'], ['Delete', 'Del'], ['Home', 'Home'], ['End', 'End'],\n  ['Left', '←'], ['Down', '↓'], ['Right', '→'], ['PageUp', 'PgUp'], ['PageDown', 'PgDn'], ['Space', 'Пробел']];\nconst COMBOS = [['Ctrl+C', 'Копир.'], ['Ctrl+V', 'Встав.'], ['Ctrl+X', 'Выраз.'], ['Ctrl+Z', 'Отмена'], ['Ctrl+A', 'Всё'], ['Ctrl+S', 'Сохр.'],\n  ['Alt+Tab', 'Alt+Tab'], ['Alt+F4', 'Alt+F4'], ['Win+D', 'Рабочий стол'], ['Ctrl+T', 'Нов. вкладка'], ['Ctrl+W', 'Закр. вкладку'], ['Win+Shift+S', 'Скриншот']];\nconst FKEYS = ['F1', 'F2', 'F3', 'F4', 'F5', 'F6', 'F7', 'F8', 'F9', 'F10', 'F11', 'F12'].map((f) => [f, f]);\nconst keyBtns = (list, cls) => list.map(([k, l]) => `<button class=\"btn ${cls || ''}\" data-k=\"${esc(k)}\">${esc(l)}</button>`).join('');\n$('modKeys').innerHTML = keyBtns(MODS);\n$('navKeys').innerHTML = keyBtns(NAV);\n$('comboKeys').innerHTML = keyBtns(COMBOS);\n$('fKeys').innerHTML = keyBtns(FKEYS);\nfunction renderMods() {\n  document.querySelectorAll('#modKeys [data-k]').forEach((b) => b.classList.toggle('on', mods.has(b.dataset.k)));\n}\nfunction pressKey(k) {\n  if (['Ctrl', 'Alt', 'Shift', 'Win'].includes(k)) {\n    mods.has(k) ? mods.delete(k) : mods.add(k);\n    renderMods();\n    vib(6);\n    return;\n  }\n  const combo = k.includes('+') ? k : [...mods, k].join('+');\n  send({ t: 'k', k: combo });\n  mods.clear();\n  renderMods();\n  vib(7);\n}\ndocument.querySelectorAll('.keys').forEach((el) => el.addEventListener('click', (e) => {\n  const b = e.target.closest('[data-k]');\n  if (b) pressKey(b.dataset.k);\n}));\n$('btnKeys').addEventListener('click', () => { const p = $('keysPanel'); p.hidden = !p.hidden; $('btnKeys').classList.toggle('on', !p.hidden); });\n$('btnKb').addEventListener('click', () => {\n  const p = $('kbPanel');\n  p.hidden = !p.hidden;\n  $('btnKb').classList.toggle('on', !p.hidden);\n  if (!p.hidden) focusTyping();\n  else ta.blur();\n});\n\n// Живой ввод: прячем textarea, сравниваем её текст с прошлым и шлём разницу (стёртое — Backspace, новое — символы).\n// Это работает и с подсказками/автозаменой клавиатур телефона. В начале — два невидимых символа, чтобы Backspace\n// на «пустом» поле тоже давал событие.\nconst SENT = '\u200b\u200b';\nconst ta = $('kbInput');\nlet prevVal = SENT, composing = false;\nta.value = SENT;\nconst RU = 'йцукенгшщзфывапролдячсмить';\nconst EN = 'QWERTYUIOPASDFGHJKLZXCVBNM'; // те же физические клавиши: Ctrl + «с» = Ctrl+C\nfunction letterKey(ch) {\n  if (/^[a-z0-9]$/i.test(ch)) return ch.toUpperCase();\n  const i = RU.indexOf(ch.toLowerCase());\n  return i >= 0 ? EN[i] : null;\n}\nfunction focusTyping() {\n  ta.value = SENT; prevVal = SENT;\n  ta.focus();\n  ta.setSelectionRange(ta.value.length, ta.value.length);\n  $('kbType').classList.add('on');\n  $('kbType').textContent = 'Печатайте — текст идёт на ПК';\n}\n$('kbType').addEventListener('click', focusTyping);\nta.addEventListener('blur', () => { $('kbType').classList.remove('on'); $('kbType').textContent = 'Нажмите сюда и печатайте — буквы сразу появляются на ПК'; });\nta.addEventListener('compositionstart', () => { composing = true; });\nta.addEventListener('compositionend', () => { composing = false; setTimeout(syncTyping, 0); });\nta.addEventListener('input', syncTyping);\nta.addEventListener('keydown', (e) => {\n  // физические клавиши и некоторые клавиатуры шлют keydown со стрелками и Esc — пересылаем их\n  const map = { ArrowLeft: 'Left', ArrowRight: 'Right', ArrowUp: 'Up', ArrowDown: 'Down', Escape: 'Esc', Tab: 'Tab' };\n  if (map[e.key]) { e.preventDefault(); pressKey(map[e.key]); }\n});\nfunction syncTyping() {\n  const v = ta.value;\n  let i = 0;\n  while (i < v.length && i < prevVal.length && v[i] === prevVal[i]) i++;\n  const removed = prevVal.length - i;\n  const added = v.slice(i).replace(/\u200b/g, '');\n  if (removed > 0) send({ t: 'bs', n: removed });\n  if (added) {\n    const lk = mods.size && [...added].length === 1 ? letterKey(added) : null;\n    if (lk) pressKey(lk);\n    else { send({ t: 'txt', s: added }); if (mods.size) { mods.clear(); renderMods(); } }\n  }\n  prevVal = v;\n  if (!composing && (!v.startsWith(SENT) || v.length > 80 || /\\n/.test(v))) {\n    ta.value = SENT; prevVal = SENT;\n  }\n  try { ta.setSelectionRange(ta.value.length, ta.value.length); } catch {}\n}\nfunction sendLine() {\n  const inp = $('lineInp');\n  if (!inp.value) { send({ t: 'k', k: 'Enter' }); return; }\n  send({ t: 'txt', s: inp.value });\n  inp.value = '';\n  vib(10);\n}\n$('lineSend').addEventListener('click', sendLine);\n$('lineInp').addEventListener('keydown', (e) => { if (e.key === 'Enter') { e.preventDefault(); sendLine(); } });\n\n// ================= плеер и громкость =================\nlet st = null, lastThumb = null, seeking = false, volDrag = false;\nconst fmt = (s) => { s = Math.max(0, Math.floor(s || 0)); const h = Math.floor(s / 3600), m = Math.floor(s / 60) % 60, x = s % 60; return (h ? h + ':' + String(m).padStart(2, '0') : m) + ':' + String(x).padStart(2, '0'); };\nfunction renderState(s) {\n  st = s;\n  const p = s.player;\n  $('pTitle').textContent = p?.title || (p ? 'Без названия' : 'Ничего не играет');\n  $('pArtist').textContent = p ? (p.artist || p.app || '') : 'Запустите музыку или видео на ПК';\n  $('pApp').textContent = p?.app || '';\n  $('pPlay').textContent = p?.playing ? '⏸' : '▶';\n  $('pSeek').disabled = !p?.canSeek;\n  const cover = $('cover');\n  const thumbKey = p?.thumb ? p.id + '|' + p.thumb : null;\n  if (thumbKey !== lastThumb) {\n    lastThumb = thumbKey;\n    cover.style.backgroundImage = thumbKey ? `url(\"${base}thumb?id=${encodeURIComponent(p.id)}&v=${encodeURIComponent(p.thumb)}\")` : '';\n    cover.textContent = thumbKey ? '' : '♪';\n  }\n  tickPos();\n  // громкость\n  const v = s.vol;\n  if (v && !volDrag) { $('vMaster').value = v.v; }\n  $('vNum').textContent = v ? (v.muted ? '\ud83d\udd07' : v.v) : '—';\n  $('vMute').textContent = v?.muted ? '\ud83d\udd07' : '\ud83d\udd0a';\n  $('vMute').classList.toggle('on', !!v?.muted);\n  renderApps(s.apps || []);\n  // выключение\n  const sd = s.shutdownAt;\n  $('sdBanner').hidden = !sd;\n  if (sd) $('sdText').textContent = 'Компьютер скоро выключится';\n}\nfunction tickPos() {\n  const p = st?.player;\n  if (!p) { $('pPos').textContent = '0:00'; $('pDur').textContent = '0:00'; if (!seeking) $('pSeek').value = 0; return; }\n  const pos = Math.max(0, Math.min(p.duration || Infinity, p.position + (p.playing ? (Date.now() + clockOffset - p.positionAt) / 1000 * (p.rate || 1) : 0)));\n  $('pPos').textContent = fmt(pos);\n  $('pDur').textContent = fmt(p.duration);\n  if (!seeking) { $('pSeek').max = Math.max(1, Math.round(p.duration || 1)); $('pSeek').value = Math.round(pos); }\n}\nsetInterval(() => { if (current === 'media') tickPos(); }, 500);\n$('pSeek').addEventListener('input', () => { seeking = true; $('pPos').textContent = fmt(+$('pSeek').value); });\n$('pSeek').addEventListener('change', () => { seeking = false; send({ t: 'media', c: 'seek', v: +$('pSeek').value }); });\nconst media = (c, v) => { send({ t: 'media', c, v }); vib(8); };\n$('pPlay').addEventListener('click', () => media('toggle'));\n$('pPrev').addEventListener('click', () => media('prev'));\n$('pNext').addEventListener('click', () => media('next'));\n$('pBack').addEventListener('click', () => media('seekBy', -10));\n$('pFwd').addEventListener('click', () => media('seekBy', 10));\n$('vMute').addEventListener('click', () => { send({ t: 'vol', mute: 'toggle' }); vib(8); });\ndocument.querySelectorAll('[data-vd]').forEach((b) => b.addEventListener('click', () => { send({ t: 'vol', d: +b.dataset.vd }); vib(6); }));\nfunction throttle(fn, ms) { let t = 0, last = null; return (...a) => { last = a; if (!t) t = setTimeout(() => { t = 0; fn(...last); }, ms); }; }\nconst sendMaster = throttle((v) => send({ t: 'vol', v }), 70);\n$('vMaster').addEventListener('input', () => { volDrag = true; $('vNum').textContent = $('vMaster').value; sendMaster(+$('vMaster').value); });\n$('vMaster').addEventListener('change', () => { setTimeout(() => { volDrag = false; }, 400); });\nlet appDrag = null;\nconst sendApp = throttle((exe, v) => send({ t: 'appvol', exe, v }), 80);\nfunction renderApps(apps) {\n  $('appsCard').hidden = !apps.length;\n  if (appDrag) return;\n  $('apps').innerHTML = apps.map((a) => `<div class=\"app\"><span class=\"nm ell\">${esc(a.name)}</span>\n    <input type=\"range\" min=\"0\" max=\"100\" value=\"${a.v}\" data-exe=\"${esc(a.exe)}\">\n    <button class=\"btn\" data-mexe=\"${esc(a.exe)}\">${a.muted ? '\ud83d\udd07' : '\ud83d\udd0a'}</button></div>`).join('');\n}\n$('apps').addEventListener('input', (e) => { const r = e.target.closest('[data-exe]'); if (r) { appDrag = r.dataset.exe; sendApp(r.dataset.exe, +r.value); } });\n$('apps').addEventListener('change', () => { setTimeout(() => { appDrag = null; }, 400); });\n$('apps').addEventListener('click', (e) => { const b = e.target.closest('[data-mexe]'); if (b) { send({ t: 'appvol', exe: b.dataset.mexe, mute: 'toggle' }); vib(8); } });\n\n// ================= слайды =================\nconst slide = (c) => { send({ t: 'slide', c }); vib(c === 'next' ? 14 : 10); };\n$('sNext').addEventListener('click', () => { if (!swiped) slide('next'); });\n$('sPrev').addEventListener('click', () => slide('prev'));\ndocument.querySelectorAll('[data-s]').forEach((b) => b.addEventListener('click', () => slide(b.dataset.s)));\nlet swiped = false;\n(() => {\n  const el = $('sNext');\n  let sx = null;\n  el.addEventListener('pointerdown', (e) => { sx = e.clientX; swiped = false; });\n  el.addEventListener('pointerup', (e) => {\n    if (sx == null) return;\n    const dx = e.clientX - sx;\n    sx = null;\n    if (Math.abs(dx) > 50) { swiped = true; slide(dx < 0 ? 'next' : 'prev'); setTimeout(() => { swiped = false; }, 50); }\n  });\n})();\nlet tStart = 0, tAcc = 0, tRun = false;\nfunction tick() {\n  const ms = tAcc + (tRun ? Date.now() - tStart : 0);\n  const s = Math.floor(ms / 1000);\n  $('sTimer').textContent = (s >= 3600 ? Math.floor(s / 3600) + ':' : '') + String(Math.floor(s / 60) % 60).padStart(2, '0') + ':' + String(s % 60).padStart(2, '0');\n  $('sClock').textContent = 'Сейчас ' + new Date().toLocaleTimeString('ru-RU', { hour: '2-digit', minute: '2-digit' });\n}\nsetInterval(tick, 500);\ntick();\n$('sTimerGo').addEventListener('click', () => {\n  if (tRun) { tAcc += Date.now() - tStart; tRun = false; } else { tStart = Date.now(); tRun = true; }\n  $('sTimerGo').textContent = tRun ? '⏸ Пауза' : '▶ Таймер';\n  tick();\n});\n$('sTimerReset').addEventListener('click', () => { tAcc = 0; tStart = Date.now(); tick(); });\n\n// ================= экран =================\nlet pendingFrame = null, frameUrl = null, screenOn = false, scrMode = 'click', curFrame = null;\nfunction screenSub(on) {\n  if (on && !hello?.perms?.screen) return;\n  screenOn = on;\n  send({ t: 'screen', on, mon: +$('scrMon').value, w: Math.min(+$('scrQ').value, Math.round(screen.width * (devicePixelRatio || 1) * 1.2)), q: +$('scrQ').value >= 1600 ? 0.75 : 0.6 });\n}\n$('scrMon').addEventListener('change', () => screenSub(true));\n$('scrQ').addEventListener('change', () => { store.set('scrQ', $('scrQ').value); screenSub(true); });\n$('scrQ').value = store.get('scrQ', '1024');\nfunction onFrame(blob) {\n  const hdr = pendingFrame;\n  pendingFrame = null;\n  if (!screenOn) { send({ t: 'ack' }); return; }\n  const url = URL.createObjectURL(blob);\n  const img = $('scrImg');\n  img.onload = () => {\n    if (frameUrl) URL.revokeObjectURL(frameUrl);\n    frameUrl = url;\n    $('scrEmpty').hidden = true;\n    send({ t: 'ack' });\n  };\n  img.onerror = () => { URL.revokeObjectURL(url); send({ t: 'ack' }); };\n  img.src = url;\n  curFrame = hdr;\n  const cur = $('scrCur');\n  if (hdr && hdr.cx != null) { cur.hidden = false; cur.style.left = (hdr.cx * 100) + '%'; cur.style.top = (hdr.cy * 100) + '%'; }\n  else cur.hidden = true;\n}\n$('scrFull').addEventListener('click', () => {\n  const el = $('scr');\n  if (document.fullscreenElement) document.exitFullscreen?.();\n  else (el.requestFullscreen || el.webkitRequestFullscreen)?.call(el);\n});\nfunction setScrMode(m) {\n  scrMode = m;\n  $('scrModeClick').classList.toggle('on', m === 'click');\n  $('scrModePad').classList.toggle('on', m === 'pad');\n  $('scrClick').hidden = m !== 'click';\n  $('scrPad').hidden = m !== 'pad';\n  store.set('scrMode', m);\n}\n$('scrModeClick').addEventListener('click', () => setScrMode('click'));\n$('scrModePad').addEventListener('click', () => setScrMode('pad'));\nsetScrMode(store.get('scrMode', 'click'));\nattachPad($('scrPad'), { noDots: true });\n// режим «касание = клик»: точка экрана под пальцем\n(() => {\n  const el = $('scrClick');\n  const pts = new Map();\n  let downAt = 0, moved = false, longTimer = 0, longFired = false, dragging = false, multi = false, lastAt = 0, awy = 0, awx = 0, raf = 0;\n  const frac = (e) => {\n    const r = $('scrImg').getBoundingClientRect();\n    return { x: Math.min(1, Math.max(0, (e.clientX - r.left) / r.width)), y: Math.min(1, Math.max(0, (e.clientY - r.top) / r.height)) };\n  };\n  el.addEventListener('pointerdown', (e) => {\n    e.preventDefault();\n    try { el.setPointerCapture(e.pointerId); } catch {}\n    pts.set(e.pointerId, { x: e.clientX, y: e.clientY, sx: e.clientX, sy: e.clientY });\n    if (pts.size === 1) {\n      downAt = performance.now(); moved = false; longFired = false; dragging = false; multi = false;\n      clearTimeout(longTimer);\n      const f = frac(e);\n      longTimer = setTimeout(() => { if (!moved && pts.size === 1) { longFired = true; send({ t: 'at', x: f.x, y: f.y, b: 'right' }); vib(25); } }, 550);\n    } else { multi = true; clearTimeout(longTimer); }\n  });\n  el.addEventListener('pointermove', (e) => {\n    const p = pts.get(e.pointerId);\n    if (!p) return;\n    const dx = e.clientX - p.x, dy = e.clientY - p.y;\n    p.x = e.clientX; p.y = e.clientY;\n    if (!moved && Math.hypot(p.x - p.sx, p.y - p.sy) > 10) { moved = true; clearTimeout(longTimer); }\n    if (!moved) return;\n    if (multi) {\n      const k = cfg.scroll * (cfg.natural ? -1 : 1) / Math.max(1, pts.size) * 1.5;\n      awx += dx * k; awy += dy * k;\n      if (!raf) raf = requestAnimationFrame(() => { raf = 0; send({ t: 'w', x: +awx.toFixed(1), y: +awy.toFixed(1) }); awx = awy = 0; });\n      return;\n    }\n    const now = performance.now();\n    if (!dragging && !longFired) {\n      const s = { clientX: p.sx, clientY: p.sy };\n      const f = frac(s);\n      send({ t: 'at', x: f.x, y: f.y });\n      send({ t: 'b', b: 'left', a: 'down' });\n      dragging = true;\n      vib(10);\n    }\n    if (dragging && now - lastAt > 16) { lastAt = now; const f = frac(e); send({ t: 'at', x: f.x, y: f.y }); }\n  });\n  const end = (e) => {\n    if (!pts.has(e.pointerId)) return;\n    pts.delete(e.pointerId);\n    if (pts.size > 0) return;\n    clearTimeout(longTimer);\n    if (dragging) { const f = frac(e); send({ t: 'at', x: f.x, y: f.y }); send({ t: 'b', b: 'left', a: 'up' }); dragging = false; return; }\n    if (!moved && !longFired && !multi && performance.now() - downAt < 400) { const f = frac(e); send({ t: 'at', x: f.x, y: f.y, b: 'left' }); vib(6); }\n  };\n  el.addEventListener('pointerup', end);\n  el.addEventListener('pointercancel', end);\n})();\n\n// ================= ПК =================\nconst QUICK = [['Win+D', '\ud83d\udda5', 'Рабочий стол'], ['Win+Tab', '\ud83d\uddc2', 'Все окна'], ['Alt+Tab', '⇄', 'Alt+Tab'],\n  ['Ctrl+Shift+Esc', '\ud83d\udcc8', 'Диспетчер задач'], ['Win+E', '\ud83d\udcc1', 'Проводник'], ['Win+Shift+S', '✂\ufe0f', 'Скриншот'],\n  ['Win', '⊞', 'Пуск'], ['Alt+F4', '✖', 'Закрыть окно'], ['Win+Up', '⬆', 'Развернуть']];\n$('quick').innerHTML = QUICK.map(([k, e, l]) => `<button class=\"btn sm\" data-k=\"${esc(k)}\"><span class=\"e\">${e}</span>${esc(l)}</button>`).join('');\n$('quick').addEventListener('click', (e) => { const b = e.target.closest('[data-k]'); if (b) { send({ t: 'k', k: b.dataset.k }); vib(8); if (current === 'pc') setTimeout(() => send({ t: 'windows' }), 500); } });\n$('myBtns').addEventListener('click', (e) => { const b = e.target.closest('[data-b]'); if (b) { send({ t: 'btn', id: b.dataset.b }); vib(10); } });\n$('winRefresh').addEventListener('click', () => { send({ t: 'windows' }); vib(5); });\nfunction renderWindows(list) {\n  $('wins').innerHTML = list.length ? list.map((w) => `<div class=\"win${w.active ? ' act' : ''}\" data-h=\"${w.h}\">\n    <div class=\"t\" data-c=\"activate\"><b class=\"ell\">${esc(w.title)}</b><span>${esc(w.app || w.exe)}${w.min ? ' · свёрнуто' : ''}${w.active ? ' · активно' : ''}</span></div>\n    <button class=\"btn\" data-c=\"min\" title=\"Свернуть\">▁</button>\n    <button class=\"btn\" data-c=\"max\" title=\"Развернуть\">▢</button>\n    <button class=\"btn danger\" data-c=\"close\" title=\"Закрыть\">✕</button></div>`).join('') : '<div class=\"small\">Открытых окон нет</div>';\n}\n$('wins').addEventListener('click', (e) => {\n  const c = e.target.closest('[data-c]');\n  const w = e.target.closest('[data-h]');\n  if (!c || !w) return;\n  if (c.dataset.c === 'close' && !confirm('Закрыть это окно? Несохранённое программа спросит сама.')) return;\n  send({ t: 'win', c: c.dataset.c, h: +w.dataset.h });\n  vib(8);\n});\ndocument.querySelectorAll('[data-p]').forEach((b) => b.addEventListener('click', () => {\n  const c = b.dataset.p;\n  const delay = hello?.shutdownDelay ?? 30;\n  if (c === 'shutdown' && !confirm(`Выключить компьютер? Через ${delay} с — успеете отменить.`)) return;\n  if (c === 'restart' && !confirm(`Перезагрузить компьютер? Через ${delay} с — успеете отменить.`)) return;\n  if (c === 'sleep' && !confirm('Отправить компьютер в сон? Разбудить его с телефона не получится.')) return;\n  send({ t: 'power', c });\n  vib(15);\n}));\n$('sdCancel').addEventListener('click', () => send({ t: 'power', c: 'cancel' }));\n\n// ================= настройки =================\n$('btnSettings').addEventListener('click', () => {\n  const sh = document.createElement('div');\n  sh.className = 'sheet';\n  sh.innerHTML = `<div>\n    <b style=\"font-size:17px\">Настройки пульта</b>\n    <div class=\"set\"><label>Скорость курсора</label><span id=\"sSensN\" class=\"small\"></span></div>\n    <input type=\"range\" id=\"sSens\" min=\"0.5\" max=\"4\" step=\"0.1\" value=\"${cfg.sens}\">\n    <div class=\"set\"><label>Ускорение (быстрый жест — дальше)</label><span id=\"sAccN\" class=\"small\"></span></div>\n    <input type=\"range\" id=\"sAcc\" min=\"0\" max=\"3\" step=\"0.1\" value=\"${cfg.accel}\">\n    <div class=\"set\"><label>Скорость прокрутки</label><span id=\"sScrN\" class=\"small\"></span></div>\n    <input type=\"range\" id=\"sScr\" min=\"0.3\" max=\"3\" step=\"0.1\" value=\"${cfg.scroll}\">\n    <div class=\"set\"><label>Естественная прокрутка (как на телефоне)</label><input type=\"checkbox\" id=\"sNat\" ${cfg.natural ? 'checked' : ''}></div>\n    <div class=\"set\"><label>Касание — это клик</label><input type=\"checkbox\" id=\"sTap\" ${cfg.tap ? 'checked' : ''}></div>\n    <div class=\"set\"><label>Вибрация при нажатиях</label><input type=\"checkbox\" id=\"sHap\" ${cfg.haptic ? 'checked' : ''}></div>\n    <div class=\"small\">Телефон: ${esc(hello?.device || '')}. Добавьте страницу на главный экран (меню браузера → «На главный экран») — пульт будет открываться как приложение.</div>\n    <button class=\"btn acc\" id=\"sClose\">Готово</button></div>`;\n  document.body.appendChild(sh);\n  const upd = () => {\n    cfg.sens = +sh.querySelector('#sSens').value; cfg.accel = +sh.querySelector('#sAcc').value; cfg.scroll = +sh.querySelector('#sScr').value;\n    cfg.natural = sh.querySelector('#sNat').checked; cfg.tap = sh.querySelector('#sTap').checked; cfg.haptic = sh.querySelector('#sHap').checked;\n    sh.querySelector('#sSensN').textContent = cfg.sens.toFixed(1); sh.querySelector('#sAccN').textContent = cfg.accel.toFixed(1); sh.querySelector('#sScrN').textContent = cfg.scroll.toFixed(1);\n    store.set('cfg', cfg);\n  };\n  sh.addEventListener('input', upd);\n  upd();\n  const close = () => sh.remove();\n  sh.querySelector('#sClose').addEventListener('click', close);\n  sh.addEventListener('click', (e) => { if (e.target === sh) close(); });\n});\n\ndocument.addEventListener('contextmenu', (e) => e.preventDefault());\nsetView(current);\nconnect();\n</script>\n</body>\n</html>", "text/html; charset=utf-8")));
		g.MapGet474("/manifest.webmanifest", (Func<string, IResult>)((string key) => Results.Text(JsonSerializer.Serialize(new
		{
			name = "Пульт " + Environment.MachineName,
			short_name = "Пульт ПК",
			start_url = "/r/" + key + "/",
			scope = "/r/" + key + "/",
			display = "standalone",
			orientation = "portrait",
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
		g.MapGet475("/thumb", (Func<string, IResult>)((string id) =>
		{
			(byte[], string)? tuple = media.Thumb(id);
			if (!tuple.HasValue)
			{
				return Results.NotFound();
			}
			(byte[], string) valueOrDefault = tuple.GetValueOrDefault();
			return Results.Bytes(valueOrDefault.Item1, valueOrDefault.Item2);
		}));
		g.MapGet461("/ws", (Func<HttpContext, Task<IResult>>)((HttpContext ctx) => Socket(ctx, Dev(ctx))));
		await app.StartAsync();
		return app;
		static PhoneDevice Dev(HttpContext ctx)
		{
			return (PhoneDevice)ctx.Items["device"];
		}
	}

	private async Task<IResult> Socket(HttpContext ctx, PhoneDevice d)
	{
		if (!ctx.WebSockets.IsWebSocketRequest)
		{
			return Results.BadRequest(new
			{
				error = "Нужен WebSocket"
			});
		}
		if (Enumerable.Count(_clients.Values, (Client client) => client.Dev.Id == d.Id) >= 4)
		{
			return Results.Json(new
			{
				error = "Слишком много открытых вкладок"
			}, (JsonSerializerOptions?)null, (string?)null, (int?)429);
		}
		using WebSocket ws = await ctx.WebSockets.AcceptWebSocketAsync();
		Client c = new Client(d, ws, Remote(ctx));
		using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(c.Cts.Token, ctx.RequestAborted);
		CancellationToken ct = linked.Token;
		bool first = !_clients.Values.Any((Client x) => x.Dev.Id == d.Id);
		_clients[c.Id] = c;
		if (first)
		{
			Event("connected", new Dictionary<string, object>
			{
				["device"] = d.Name,
				["from"] = c.Ip
			});
		}
		Changed();
		byte[] buf = new byte[16384];
		try
		{
			try
			{
				await Hello(c);
				await PushStateTo(c, force: true);
				while (!ct.IsCancellationRequested && ws.State == WebSocketState.Open)
				{
					using MemoryStream ms = new MemoryStream();
					WebSocketReceiveResult r;
					do
					{
						r = await ws.ReceiveAsync(buf, ct);
						if (r.MessageType == WebSocketMessageType.Close)
						{
							break;
						}
						ms.Write(buf, 0, r.Count);
						if (ms.Length > 65536)
						{
							throw new IOException("Слишком большое сообщение");
						}
					}
					while (!r.EndOfMessage);
					if (r.MessageType == WebSocketMessageType.Close)
					{
						break;
					}
					if (r.MessageType != WebSocketMessageType.Text)
					{
						continue;
					}
					JsonObject msg;
					try
					{
						msg = JsonNode.Parse(ms.ToArray()) as JsonObject;
					}
					catch
					{
						continue;
					}
					if (msg != null)
					{
						try
						{
							await Handle(c, msg);
						}
						catch (ApiException ex)
						{
							await Send(c, new
							{
								t = "err",
								msg = ex.Message
							});
						}
						catch (Exception ex2)
						{
							Log.Error("Пульт: команда", ex2);
							await Send(c, new
							{
								t = "err",
								msg = ex2.Message
							});
						}
					}
					continue;
				}
			}
			catch (OperationCanceledException)
			{
			}
			catch (WebSocketException)
			{
			}
			catch (IOException)
			{
			}
		}
		finally
		{
			c.Screen = false;
			_clients.TryRemove(c.Id, out Client _);
			if (ws.State == WebSocketState.Open)
			{
				try
				{
					await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "bye", CancellationToken.None);
				}
				catch
				{
				}
			}
			if (!_clients.Values.Any((Client x) => x.Dev.Id == d.Id))
			{
				Event("disconnected", new Dictionary<string, object> { ["device"] = d.Name });
			}
			lock (_gate)
			{
				SaveCore();
			}
			Changed();
		}
		return Results.Empty;
	}

	private static async Task SendRaw(Client c, ReadOnlyMemory<byte> data, WebSocketMessageType type)
	{
		if (c.Ws.State != WebSocketState.Open || !(await c.SendGate.WaitAsync(3000)))
		{
			return;
		}
		try
		{
			await c.Ws.SendAsync(data, type, endOfMessage: true, c.Cts.Token);
		}
		catch
		{
			c.Cts.Cancel();
		}
		finally
		{
			c.SendGate.Release();
		}
	}

	private static Task Send(Client c, object msg)
	{
		return SendRaw(c, JsonSerializer.SerializeToUtf8Bytes(msg, Json.Options), WebSocketMessageType.Text);
	}

	private object Perms()
	{
		return new
		{
			input = _allowInput,
			power = _allowPower,
			screen = _allowScreen,
			windows = _allowWindows
		};
	}

	private Task Hello(Client c)
	{
		return Send(c, new
		{
			t = "hello",
			pc = Environment.MachineName,
			device = c.Dev.Name,
			perms = Perms(),
			slideKeys = _slideKeys,
			shutdownDelay = _shutdownDelay,
			buttons = _buttons.Select((RemoteButton b) => new
			{
				id = b.Id,
				label = b.Label,
				icon = b.Icon,
				kind = b.Kind
			}),
			monitors = (_allowScreen ? (from m in RemoteControl.Monitors()
				select new
				{
					index = m.Index,
					name = m.Name,
					w = m.W,
					h = m.H,
					primary = m.Primary
				}) : null)
		});
	}

	private async Task HelloAll()
	{
		foreach (Client c in _clients.Values)
		{
			try
			{
				await Hello(c);
			}
			catch
			{
			}
		}
	}

	private void Need(bool allowed, string what)
	{
		if (!allowed)
		{
			throw new ApiException("На компьютере выключено: " + what);
		}
	}

	private static string? S(JsonObject m, string k)
	{
		if (!(m[k] is JsonValue v) || !v.TryGetValue<string>(out string s))
		{
			return null;
		}
		return s;
	}

	private static double? D(JsonObject m, string k)
	{
		if (!(m[k] is JsonValue v) || !v.TryGetValue<double>(out var d) || !double.IsFinite(d))
		{
			return null;
		}
		return d;
	}

	private static bool? B(JsonObject m, string k)
	{
		if (!(m[k] is JsonValue v) || !v.TryGetValue<bool>(out var b))
		{
			return null;
		}
		return b;
	}

	private async Task Handle(Client c, JsonObject m)
	{
		string t = S(m, "t") ?? "";
		switch (t)
		{
		case "ping":
			await Send(c, new
			{
				t = "pong",
				n = D(m, "n"),
				now = Now()
			});
			break;
		case "m":
		{
			Need(_allowInput, "мышь и клавиатура");
			c.Fx += Math.Clamp(D(m, "x").GetValueOrDefault(), -2000.0, 2000.0);
			c.Fy += Math.Clamp(D(m, "y").GetValueOrDefault(), -2000.0, 2000.0);
			int ix = (int)Math.Truncate(c.Fx);
			int iy = (int)Math.Truncate(c.Fy);
			c.Fx -= ix;
			c.Fy -= iy;
			if (ix != 0 || iy != 0)
			{
				InputSim.MoveBy(ix, iy);
			}
			break;
		}
		case "w":
		{
			Need(_allowInput, "мышь и клавиатура");
			c.Wy += Math.Clamp(D(m, "y").GetValueOrDefault(), -5000.0, 5000.0) * 3.0;
			c.Wx += Math.Clamp(D(m, "x").GetValueOrDefault(), -5000.0, 5000.0) * 3.0;
			int wy = (int)Math.Truncate(c.Wy);
			int wx = (int)Math.Truncate(c.Wx);
			c.Wy -= wy;
			c.Wx -= wx;
			if (wy != 0)
			{
				InputSim.Wheel(-wy, horizontal: false);
			}
			if (wx != 0)
			{
				InputSim.Wheel(wx, horizontal: true);
			}
			break;
		}
		case "b":
		{
			Need(_allowInput, "мышь и клавиатура");
			string text = S(m, "b");
			bool flag = ((text == "right" || text == "middle") ? true : false);
			string btn = (flag ? S(m, "b") : "left");
			switch (S(m, "a"))
			{
			case "down":
				InputSim.MouseButton(btn, down: true);
				break;
			case "up":
				InputSim.MouseButton(btn, down: false);
				break;
			case "dbl":
				InputSim.MouseButton(btn, down: true);
				InputSim.MouseButton(btn, down: false);
				InputSim.MouseButton(btn, down: true);
				InputSim.MouseButton(btn, down: false);
				break;
			default:
				InputSim.MouseButton(btn, down: true);
				InputSim.MouseButton(btn, down: false);
				break;
			}
			Count(c);
			break;
		}
		case "at":
		{
			Need(_allowInput, "мышь и клавиатура");
			RemoteControl.Monitor mon = MonitorOf(c);
			double x = Math.Clamp(D(m, "x") ?? 0.5, 0.0, 1.0);
			double y = Math.Clamp(D(m, "y") ?? 0.5, 0.0, 1.0);
			RemoteControl.CursorTo(mon.X + (int)Math.Round(x * (double)(mon.W - 1)), mon.Y + (int)Math.Round(y * (double)(mon.H - 1)));
			string b2 = S(m, "b");
			bool flag;
			string bb;
			switch (b2)
			{
			case "right":
			case "middle":
				flag = true;
				goto IL_07f3;
			default:
				flag = false;
				goto IL_07f3;
			case null:
				break;
				IL_07f3:
				bb = (flag ? b2 : "left");
				InputSim.MouseButton(bb, down: true);
				InputSim.MouseButton(bb, down: false);
				if (B(m, "dbl") == true)
				{
					InputSim.MouseButton(bb, down: true);
					InputSim.MouseButton(bb, down: false);
				}
				break;
			}
			Count(c);
			break;
		}
		case "k":
			Need(_allowInput, "мышь и клавиатура");
			RemoteControl.Combo(S(m, "k") ?? throw new ApiException("Не задана клавиша"));
			Count(c);
			break;
		case "txt":
		{
			Need(_allowInput, "мышь и клавиатура");
			string s = S(m, "s") ?? "";
			if (s.Length > 4000)
			{
				s = s.Substring(0, 4000);
			}
			RemoteControl.Text(s);
			Count(c);
			break;
		}
		case "bs":
			Need(_allowInput, "мышь и клавиатура");
			RemoteControl.Backspace((int)(D(m, "n") ?? 1.0));
			break;
		case "slide":
		{
			Need(_allowInput, "мышь и клавиатура");
			string slideKeys = _slideKeys;
			var (next, prev) = ((slideKeys == "pages") ? ("PageDown", "PageUp") : ((!(slideKeys == "space")) ? ("Right", "Left") : ("Space", "Backspace")));
			RemoteControl.Combo(S(m, "c") switch
			{
				"next" => next, 
				"prev" => prev, 
				"start" => "F5", 
				"here" => "Shift+F5", 
				"end" => "Esc", 
				"black" => "B", 
				"white" => "W", 
				"laser" => "Ctrl+L", 
				"pen" => "Ctrl+P", 
				"arrow" => "Ctrl+A", 
				"first" => "Home", 
				"last" => "End", 
				_ => throw new ApiException("Неизвестная команда слайдов"), 
			});
			Count(c);
			break;
		}
		case "media":
		{
			string cmd = S(m, "c") ?? "toggle";
			bool flag;
			switch (cmd)
			{
			case "seekBy":
			case "toggle":
			case "next":
			case "prev":
			case "play":
			case "seek":
			case "stop":
			case "pause":
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (!flag)
			{
				throw new ApiException("Неизвестная команда плеера");
			}
			if (!(await media.Command(S(m, "id"), cmd, D(m, "v"))))
			{
				throw new ApiException("Сейчас ничего не играет");
			}
			Count(c);
			await Task.Delay(250);
			await PushStateTo(c, force: false);
			break;
		}
		case "vol":
		{
			(float, bool) cur = CoreAudio.Master() ?? throw new ApiException("Нет устройства вывода звука");
			double? num = D(m, "v");
			float? num3;
			if (num.HasValue)
			{
				double vv2 = num.GetValueOrDefault();
				num3 = (float)(Math.Clamp(vv2, 0.0, 100.0) / 100.0);
			}
			else
			{
				num = D(m, "d");
				if (num.HasValue)
				{
					double dd = num.GetValueOrDefault();
					num3 = Math.Clamp(cur.Item1 + (float)(dd / 100.0), 0f, 1f);
				}
				else
				{
					num3 = null;
				}
			}
			float? v2 = num3;
			bool? mute2 = ((S(m, "mute") == "toggle") ? new bool?(!cur.Item2) : B(m, "mute"));
			if (!mute2.HasValue && v2 > 0f && cur.Item2 && D(m, "d") > 0.0)
			{
				mute2 = false;
			}
			CoreAudio.SetMaster(v2, mute2);
			await PushStateTo(c, force: false);
			break;
		}
		case "appvol":
		{
			string exe = S(m, "exe") ?? throw new ApiException("Не указано приложение");
			List<CoreAudio.Session> sessions = (from session in CoreAudio.Sessions()
				where string.Equals(session.Exe, exe, StringComparison.OrdinalIgnoreCase)
				select session).ToList();
			if (sessions.Count == 0)
			{
				throw new ApiException("Приложение больше не играет звук");
			}
			double? num = D(m, "v");
			float? num2;
			if (num.HasValue)
			{
				double vv = num.GetValueOrDefault();
				num2 = (float)(Math.Clamp(vv, 0.0, 100.0) / 100.0);
			}
			else
			{
				num2 = null;
			}
			float? v = num2;
			bool? mute = ((S(m, "mute") == "toggle") ? new bool?(!sessions.All((CoreAudio.Session session) => session.Muted)) : B(m, "mute"));
			CoreAudio.Apply((CoreAudio.Session session) => string.Equals(session.Exe, exe, StringComparison.OrdinalIgnoreCase), v, mute);
			await PushStateTo(c, force: false);
			break;
		}
		case "windows":
			Need(_allowWindows, "окна");
			await Send(c, new
			{
				t = "windows",
				list = RemoteControl.Windows()
			});
			break;
		case "win":
		{
			Need(_allowWindows, "окна");
			long h = (long)D(m, "h").GetValueOrDefault();
			if (h == 0L)
			{
				throw new ApiException("Не указано окно");
			}
			RemoteControl.WindowCmd(h, S(m, "c") ?? "activate");
			Count(c);
			await Task.Delay(200);
			await Send(c, new
			{
				t = "windows",
				list = RemoteControl.Windows()
			});
			break;
		}
		case "power":
		{
			Need(_allowPower, "питание");
			string cmd2 = S(m, "c") ?? "";
			string label;
			switch (cmd2)
			{
			case "lock":
				Native.Lock();
				label = "Компьютер заблокирован";
				break;
			case "monitor":
				RemoteControl.MonitorOff();
				label = "Экран выключен";
				break;
			case "sleep":
				RemoteControl.Sleep();
				label = "Спящий режим";
				break;
			case "shutdown":
			case "restart":
				RemoteControl.Shutdown(cmd2 == "restart", _shutdownDelay);
				_shutdownAt = Now() + (long)_shutdownDelay * 1000L;
				label = ((cmd2 == "restart") ? $"Перезагрузка через {_shutdownDelay} с" : $"Выключение через {_shutdownDelay} с");
				hub.Notify(label, "Команда с телефона «" + c.Dev.Name + "». Отменить можно в модуле «Пульт с телефона» или командой shutdown /a", "remote", "warning");
				break;
			case "cancel":
				RemoteControl.CancelShutdown();
				_shutdownAt = 0L;
				label = "Выключение отменено";
				break;
			default:
				throw new ApiException("Неизвестная команда питания");
			}
			Event("power", new Dictionary<string, object>
			{
				["device"] = c.Dev.Name,
				["text"] = label
			});
			await Send(c, new
			{
				t = "toast",
				msg = label
			});
			Changed();
			break;
		}
		case "btn":
		{
			RemoteButton b3 = _buttons.FirstOrDefault((RemoteButton remoteButton) => remoteButton.Id == S(m, "id")) ?? throw new ApiException("Кнопку удалили на компьютере");
			switch (b3.Kind)
			{
			case "keys":
				Need(_allowInput, "мышь и клавиатура");
				RemoteControl.Combo(b3.Value);
				break;
			case "text":
				Need(_allowInput, "мышь и клавиатура");
				RemoteControl.Text(b3.Value);
				break;
			case "open":
				RemoteControl.Open(b3.Value);
				break;
			default:
				throw new ApiException("Неизвестный тип кнопки");
			}
			Count(c);
			Event("button", new Dictionary<string, object>
			{
				["device"] = c.Dev.Name,
				["text"] = b3.Label
			});
			break;
		}
		case "screen":
		{
			bool on = B(m, "on") == true;
			if (on)
			{
				Need(_allowScreen, "просмотр экрана");
			}
			double? num = D(m, "mon");
			if (num.HasValue)
			{
				double mi = num.GetValueOrDefault();
				c.Monitor = (int)mi;
			}
			num = D(m, "w");
			if (num.HasValue)
			{
				double w = num.GetValueOrDefault();
				c.ScreenW = (int)Math.Clamp(w, 320.0, 1920.0);
			}
			num = D(m, "q");
			if (num.HasValue)
			{
				double q = num.GetValueOrDefault();
				c.Quality = Math.Clamp(q, 0.2, 0.9);
			}
			bool was = c.Screen;
			c.Screen = on;
			c.Ack = true;
			if (on && !was)
			{
				c.ScreenTask = Task.Run(() => ScreenLoop(c));
			}
			if (on != was)
			{
				Changed();
			}
			break;
		}
		case "ack":
			c.Ack = true;
			break;
		default:
			throw new ApiException("Неизвестная команда: " + t);
		}
	}

	private void Count(Client c)
	{
		lock (_gate)
		{
			c.Dev.Sent++;
		}
	}

	private RemoteControl.Monitor MonitorOf(Client c)
	{
		List<RemoteControl.Monitor> list = RemoteControl.Monitors();
		if (list.Count == 0)
		{
			throw new ApiException("Не найден монитор");
		}
		if (c.Monitor >= 0 && c.Monitor < list.Count)
		{
			return list[c.Monitor];
		}
		var (x, y) = RemoteControl.CursorPos();
		return list.FirstOrDefault((RemoteControl.Monitor o) => x >= o.X && x < o.X + o.W && y >= o.Y && y < o.Y + o.H) ?? list.FirstOrDefault((RemoteControl.Monitor o) => o.Primary) ?? list[0];
	}

	private async Task ScreenLoop(Client c)
	{
		CancellationToken ct = c.Cts.Token;
		long waitSince = 0L;
		try
		{
			while (c.Screen && !ct.IsCancellationRequested && c.Ws.State == WebSocketState.Open && _allowScreen)
			{
				if (!c.Ack && Environment.TickCount64 - waitSince < 3000)
				{
					await Task.Delay(15, ct);
					continue;
				}
				long started = Environment.TickCount64;
				RemoteControl.Monitor mon = MonitorOf(c);
				byte[] jpg;
				try
				{
					jpg = await RemoteControl.Frame(mon, c.ScreenW, c.Quality);
				}
				catch (Exception ex)
				{
					Log.Error("Пульт: снимок экрана", ex);
					await Task.Delay(1000, ct);
					continue;
				}
				(int X, int Y) tuple = RemoteControl.CursorPos();
				int cx = tuple.X;
				int cy = tuple.Y;
				bool inside = cx >= mon.X && cx < mon.X + mon.W && cy >= mon.Y && cy < mon.Y + mon.H;
				await Send(c, new
				{
					t = "frame",
					mon = mon.Index,
					w = mon.W,
					h = mon.H,
					cx = (inside ? new double?((double)(cx - mon.X) / (double)mon.W) : ((double?)null)),
					cy = (inside ? new double?((double)(cy - mon.Y) / (double)mon.H) : ((double?)null))
				});
				c.Ack = false;
				waitSince = Environment.TickCount64;
				await SendRaw(c, jpg, WebSocketMessageType.Binary);
				long spent = Environment.TickCount64 - started;
				if (spent < 100)
				{
					await Task.Delay((int)(100 - spent), ct);
				}
			}
		}
		catch (OperationCanceledException)
		{
		}
		catch (Exception ex3)
		{
			Log.Error("Пульт: экран", ex3);
		}
	}

	private object Snapshot()
	{
		object player = null;
		try
		{
			if (JsonSerializer.SerializeToNode(media.State(), Json.Options) is JsonObject st && st["sources"] is JsonArray srcs)
			{
				string target = st["target"]?.GetValue<string>();
				if (srcs.FirstOrDefault((JsonNode jsonNode) => jsonNode?["id"]?.GetValue<string>() == target) is JsonObject s)
				{
					player = new
					{
						id = s["id"]?.GetValue<string>(),
						app = s["name"]?.GetValue<string>(),
						title = s["title"]?.GetValue<string>(),
						artist = s["artist"]?.GetValue<string>(),
						playing = (s["playing"]?.GetValue<bool>() ?? false),
						position = (s["position"]?.GetValue<double>() ?? 0.0),
						duration = (s["duration"]?.GetValue<double>() ?? 0.0),
						positionAt = (s["positionAt"]?.GetValue<long>() ?? 0),
						rate = (s["rate"]?.GetValue<double>() ?? 1.0),
						canSeek = (s["canSeek"]?.GetValue<bool>() ?? false),
						canNext = (s["canNext"]?.GetValue<bool>() ?? false),
						canPrev = (s["canPrev"]?.GetValue<bool>() ?? false),
						thumb = s["thumb"]?.GetValue<string>()
					};
				}
			}
		}
		catch (Exception ex)
		{
			Log.Error("Пульт: состояние плеера", ex);
		}
		(float, bool)? master = CoreAudio.Master();
		int own = Environment.ProcessId;
		var apps = (from gr in (from session in CoreAudio.Sessions()
				where session.Exe.Length > 0 && session.Pid != own
				select session).GroupBy((CoreAudio.Session session) => session.Exe, StringComparer.OrdinalIgnoreCase)
			select new
			{
				exe = gr.Key,
				name = MediaSessionService.FriendlyName(gr.Key),
				v = (int)Math.Round(gr.Max((CoreAudio.Session session) => session.Volume) * 100f),
				muted = gr.All((CoreAudio.Session session) => session.Muted),
				active = gr.Any((CoreAudio.Session session) => session.Active)
			} into a
			orderby a.active descending, a.name
			select a).Take(14).ToList();
		return new
		{
			t = "state",
			player = player,
			vol = ((!master.HasValue) ? null : new
			{
				v = (int)Math.Round(master.Value.Item1 * 100f),
				muted = master.Value.Item2
			}),
			apps = apps,
			shutdownAt = ((_shutdownAt > Now()) ? _shutdownAt : 0)
		};
	}

	private async Task PushState()
	{
		if (_clients.IsEmpty || Interlocked.Exchange(ref _pushing, 1) == 1)
		{
			return;
		}
		try
		{
			string json = JsonSerializer.Serialize(Snapshot(), Json.Options);
			byte[] bytes = Encoding.UTF8.GetBytes(json);
			foreach (Client c in _clients.Values)
			{
				if (!(c.LastState == json))
				{
					c.LastState = json;
					await SendRaw(c, bytes, WebSocketMessageType.Text);
				}
			}
		}
		catch (Exception ex)
		{
			Log.Error("Пульт: рассылка состояния", ex);
		}
		finally
		{
			Interlocked.Exchange(ref _pushing, 0);
		}
	}

	private async Task PushStateTo(Client c, bool force)
	{
		string json = JsonSerializer.Serialize(Snapshot(), Json.Options);
		if (force || !(c.LastState == json))
		{
			c.LastState = json;
			await SendRaw(c, Encoding.UTF8.GetBytes(json), WebSocketMessageType.Text);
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
					double r = 34.0 + -20.0 * k;
					double g = 197.0 + -32.0 * k;
					double b = 94.0 + 139.0 * k;
					Over(Rect(fx, fy, s * 0.3, s * 0.14, s * 0.7, s * 0.86, s * 0.09), 255.0, 255.0, 255.0);
					Over(Circle(fx, fy, s * 0.5, s * 0.36, s * 0.12), 15.0, 118.0, 110.0);
					Over(Circle(fx, fy, s * 0.5, s * 0.36, s * 0.05), 255.0, 255.0, 255.0);
					Over(Rect(fx, fy, s * 0.38, s * 0.58, s * 0.62, s * 0.63, s * 0.02), 15.0, 118.0, 110.0);
					Over(Rect(fx, fy, s * 0.38, s * 0.69, s * 0.62, s * 0.74, s * 0.02), 15.0, 118.0, 110.0);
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
		static double Circle(double num, double num2, double cx, double cy, double num3)
		{
			return Math.Clamp(0.5 - (Math.Sqrt((num - cx) * (num - cx) + (num2 - cy) * (num2 - cy)) - num3), 0.0, 1.0);
		}
		static double Rect(double num, double num5, double num2, double num6, double num4, double num7, double num3)
		{
			double cx = Math.Clamp(num, num2 + num3, num4 - num3);
			double cy = Math.Clamp(num5, num6 + num3, num7 - num3);
			return Math.Clamp(0.5 - (Math.Sqrt((num - cx) * (num - cx) + (num5 - cy) * (num5 - cy)) - num3), 0.0, 1.0);
		}
	}
}
