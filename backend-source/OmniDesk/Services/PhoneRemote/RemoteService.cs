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

		public readonly HashSet<string> HeldButtons = new();

		public double Fx;

		public double Fy;

		public double Wx;

		public double Wy;

		public volatile bool Screen;

		// One permit per decoded frame, shared by all screen subscriptions of this client.
		public readonly SemaphoreSlim NextFrame = new(0, 1);

		public void RequestFrame()
		{
			// The single receive loop is the only producer.
			if (NextFrame.CurrentCount == 0) NextFrame.Release();
		}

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
			k.Listen(OmniDesk.Services.PhoneLink.PhoneLinkService.Bind, port);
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
		g.MapGet455("/", (Func<string, HttpContext, IResult>)((string key, HttpContext ctx) => (!ctx.Request.Path.Value.EndsWith('/')) ? Results.Redirect("/r/" + key + "/") : Results.Content(RemotePage.Html, "text/html; charset=utf-8")));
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
			c.Cts.Cancel();
			foreach (string button in c.HeldButtons)
			{
				try { InputSim.MouseButton(button, down: false); }
				catch (Exception error) { Log.Error("Пульт: отпускание кнопки", error); }
			}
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
				InputSim.MoveBy(ix, iy, checkResult: true);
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
				InputSim.MouseButton(btn, down: true, checkResult: true);
				c.HeldButtons.Add(btn);
				break;
			case "up":
				InputSim.MouseButton(btn, down: false, checkResult: true);
				c.HeldButtons.Remove(btn);
				break;
			case "dbl":
				InputSim.MouseButton(btn, down: true, checkResult: true);
				InputSim.MouseButton(btn, down: false, checkResult: true);
				InputSim.MouseButton(btn, down: true, checkResult: true);
				InputSim.MouseButton(btn, down: false, checkResult: true);
				break;
			default:
				InputSim.MouseButton(btn, down: true, checkResult: true);
				InputSim.MouseButton(btn, down: false, checkResult: true);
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
				InputSim.MouseButton(bb, down: true, checkResult: true);
				InputSim.MouseButton(bb, down: false, checkResult: true);
				if (B(m, "dbl") == true)
				{
					InputSim.MouseButton(bb, down: true, checkResult: true);
					InputSim.MouseButton(bb, down: false, checkResult: true);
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
			if (on && (!was || c.ScreenTask == null || c.ScreenTask.IsCompleted))
			{
				if (c.ScreenTask == null || c.ScreenTask.IsCompleted)
					c.ScreenTask = Task.Run(() => ScreenLoop(c));
				c.RequestFrame();
			}
			if (on != was)
			{
				Changed();
			}
			break;
		}
		case "ack":
			if (c.Screen) c.RequestFrame();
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
		IReadOnlyList<RemoteControl.Monitor> list = RemoteControl.CachedMonitors();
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
		try
		{
			while (!ct.IsCancellationRequested && c.Ws.State == WebSocketState.Open)
			{
				// Sleep while hidden. The timeout recovers if a decoder fails to acknowledge.
				await c.NextFrame.WaitAsync(c.Screen ? 1500 : Timeout.Infinite, ct);
				if (!c.Screen || !_allowScreen) continue;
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
				if (!c.Screen || !_allowScreen || ct.IsCancellationRequested) continue;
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
				await SendRaw(c, jpg, WebSocketMessageType.Binary);
				long spent = Environment.TickCount64 - started;
				int interval = c.ScreenW <= 720 ? 40 : c.ScreenW <= 1080 ? 50 : 83;
				if (spent < interval)
				{
					await Task.Delay((int)(interval - spent), ct);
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
