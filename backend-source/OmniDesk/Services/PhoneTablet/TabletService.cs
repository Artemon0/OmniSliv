using System;
using System.CodeDom.Compiler;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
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
using OmniDesk.Services.PhoneRemote;

namespace OmniDesk.Services.PhoneTablet;

public sealed class TabletService(AppPaths paths, SettingsService settings, EventHub hub, ShareService share, VirtualDisplays displays) : IHostedService
{
	private sealed record Pending(string Key, string Hash, long Expires);

	private sealed class Fails
	{
		public int Count;

		public long WindowStart;

		public long BlockedUntil;
	}

	public readonly record struct Area(int X, int Y, int W, int H);

	private sealed class Client(PhoneDevice dev, WebSocket ws, string ip)
	{
		public readonly Guid Id = Guid.NewGuid();

		public readonly SemaphoreSlim SendGate = new SemaphoreSlim(1, 1);

		public readonly CancellationTokenSource Cts = new CancellationTokenSource();

		public bool Mouse;

		public string Target = "mon:-1";

		public Area Rect;

		public string Label = "";

		public long WinHwnd;

		public volatile bool Contact;

		public long LastInput;

		public readonly HashSet<string> Held = new HashSet<string>();

		public string? LastPenError;

		public bool WasDrawing;

		public volatile bool Preview;

		public volatile bool Ack = true;

		public double V0;

		public double V1;

		public double V2 = 1.0;

		public double V3 = 1.0;

		public int PreviewW = 1280;

		public double Quality = 0.6;

		public int Vdd = -1;

		public string? VddDevice;

		public int ScreenW;

		public int ScreenH;

		public PhoneDevice Dev { get; } = dev;

		public WebSocket Ws { get; } = ws;

		public string Ip { get; } = ip;
	}

	public sealed record TabletAction(string Id, string Label, string? Icon, string Keys, bool Hold = false);

	private sealed record Preset(string Id, string Name, string? EraserOn, string? EraserOff, TabletAction[] Actions);

	private readonly record struct Win(long Hwnd, Area Rect, string Title);

	private struct RectI
	{
		public int L;

		public int T;

		public int R;

		public int B;
	}

	private const int DefaultPort = 48086;

	private static readonly TimeSpan PendingLife = TimeSpan.FromMinutes(15L);

	private static readonly TabletAction Undo = A("undo", "Отменить", "↶", "Ctrl+Z");

	private static readonly TabletAction RedoY = A("redo", "Вернуть", "↷", "Ctrl+Y");

	private static readonly TabletAction RedoZ = A("redo", "Вернуть", "↷", "Ctrl+Shift+Z");

	private static readonly TabletAction SizeDown = A("sizeDown", "Кисть меньше", "−", "BracketLeft");

	private static readonly TabletAction SizeUp = A("sizeUp", "Кисть больше", "+", "BracketRight");

	private static readonly TabletAction Hand = A("hand", "Рука (двигать холст)", "✋", "Space", hold: true);

	private static readonly TabletAction Ctrl = A("ctrl", "Ctrl", "Ctrl", "Ctrl", hold: true);

	private static readonly TabletAction Shift = A("shift", "Shift", "⇧", "Shift", hold: true);

	private static readonly TabletAction Alt = A("alt", "Alt", "Alt", "Alt", hold: true);

	private static readonly Preset[] Presets = new Preset[7]
	{
		new Preset("generic", "Любая программа (Windows Ink)", null, null, new TabletAction[6] { Undo, RedoY, Hand, Ctrl, Shift, Alt }),
		new Preset("photoshop", "Adobe Photoshop", "E", "B", new TabletAction[12]
		{
			Undo,
			RedoZ,
			SizeDown,
			SizeUp,
			Hand,
			A("picker", "Пипетка", "\ud83d\udca7", "Alt", hold: true),
			A("zoomIn", "Приблизить", "\ud83d\udd0d+", "Ctrl+Equal"),
			A("zoomOut", "Отдалить", "\ud83d\udd0d−", "Ctrl+Minus"),
			A("fit", "По размеру окна", "⤢", "Ctrl+0"),
			A("rotate", "Поворот холста", "⟳", "R", hold: true),
			Ctrl,
			Shift
		}),
		new Preset("krita", "Krita", "E", "E", new TabletAction[12]
		{
			Undo,
			RedoZ,
			SizeDown,
			SizeUp,
			Hand,
			A("picker", "Пипетка", "\ud83d\udca7", "Ctrl", hold: true),
			A("zoomIn", "Приблизить", "\ud83d\udd0d+", "Equal"),
			A("zoomOut", "Отдалить", "\ud83d\udd0d−", "Minus"),
			A("fit", "Вся страница", "⤢", "2"),
			A("rotate", "Поворот холста", "⟳", "Shift+Space", hold: true),
			A("mirror", "Зеркало", "⇋", "M"),
			Shift
		}),
		new Preset("csp", "Clip Studio Paint", "E", "B", new TabletAction[11]
		{
			Undo,
			RedoY,
			SizeDown,
			SizeUp,
			Hand,
			A("picker", "Пипетка", "\ud83d\udca7", "Alt", hold: true),
			A("zoomIn", "Приблизить", "\ud83d\udd0d+", "Ctrl+Equal"),
			A("zoomOut", "Отдалить", "\ud83d\udd0d−", "Ctrl+Minus"),
			A("fit", "По размеру окна", "⤢", "Ctrl+0"),
			Ctrl,
			Shift
		}),
		new Preset("sai", "PaintTool SAI", null, null, new TabletAction[8]
		{
			Undo,
			RedoY,
			SizeDown,
			SizeUp,
			Hand,
			A("picker", "Пипетка", "\ud83d\udca7", "Alt", hold: true),
			Ctrl,
			Shift
		}),
		new Preset("paintnet", "Paint.NET", "E", "B", new TabletAction[9]
		{
			Undo,
			RedoY,
			SizeDown,
			SizeUp,
			Hand,
			A("zoomIn", "Приблизить", "\ud83d\udd0d+", "Ctrl+Equal"),
			A("zoomOut", "Отдалить", "\ud83d\udd0d−", "Ctrl+Minus"),
			Ctrl,
			Shift
		}),
		new Preset("board", "Доска OmniDesk, браузер, Paint", null, null, new TabletAction[4] { Undo, RedoY, Ctrl, Shift })
	};

	private readonly string _file = Path.Combine(paths.Sub("phonetablet"), "devices.json");

	private readonly object _gate = new object();

	private readonly SemaphoreSlim _lifecycle = new SemaphoreSlim(1, 1);

	private readonly ConcurrentDictionary<Guid, Client> _clients = new ConcurrentDictionary<Guid, Client>();

	private readonly ConcurrentDictionary<string, Fails> _fails = new ConcurrentDictionary<string, Fails>();

	private readonly Dictionary<int, byte[]> _icons = new Dictionary<int, byte[]>();

	private readonly PenInjector _pen = new PenInjector();

	private List<PhoneDevice> _devices = new List<PhoneDevice>();

	private Pending? _pending;

	private WebApplication? _app;

	private Timer? _timer;

	private int _port;

	private string? _error;

	private bool? _firewall;

	private long _lastSave;

	private bool _enabled;

	private int _wantPort = 48086;

	private string _ip = "";

	private string _preset = "generic";

	private bool _allowPreview = true;

	private List<TabletAction> _buttons = new List<TabletAction>();

	private int _tracking;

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

	private Preset Current => Presets.FirstOrDefault((Preset p) => p.Id == _preset) ?? Presets[0];

	private static TabletAction A(string id, string label, string icon, string keys, bool hold = false)
	{
		return new TabletAction(id, label, icon, keys, hold);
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
		_timer = new Timer((object? _) =>
		{
			_ = Track();
		}, null, 1000, 300);
		if (_enabled)
		{
			Task.Run((Func<Task?>)Sync);
		}
		return Task.CompletedTask;
	}

	public async Task StopAsync(CancellationToken ct)
	{
		_timer?.Dispose();
		await _lifecycle.WaitAsync(CancellationToken.None);
		try
		{
			await StopServer();
		}
		finally
		{
			_lifecycle.Release();
		}
		_pen.Dispose();
		displays.Dispose();
		lock (_gate)
		{
			SaveCore();
		}
	}

	private void ApplySettings()
	{
		JsonObject c = settings.At("phoneTablet") as JsonObject;
		_enabled = c.Bool("enabled");
		_wantPort = (int)Math.Clamp(c.Long("port") ?? 48086, 1024L, 65535L);
		_ip = c.Str("ip") ?? "";
		string p = c.Str("preset");
		_preset = ((p != null && Presets.Any((Preset x) => x.Id == p)) ? p : "generic");
		_allowPreview = c.Bool("allowPreview", def: true);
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
				obj = ((jsonNode == null) ? null : jsonNode.Deserialize<List<TabletAction>>(Json.Options)?.Where((TabletAction b) => !string.IsNullOrWhiteSpace(b.Id) && !string.IsNullOrWhiteSpace(b.Keys)).Take(24).ToList());
			}
			if (obj == null)
			{
				obj = new List<TabletAction>();
			}
			_buttons = (List<TabletAction>)obj;
		}
		catch
		{
			_buttons = new List<TabletAction>();
		}
		if (_allowPreview)
		{
			return;
		}
		foreach (Client cl in _clients.Values)
		{
			cl.Preview = false;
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
			Log.Error("Планшет: запуск", ex);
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
			_error = $"Порт {_wantPort} занят — планшет на {_port}. Сопряжённым устройствам нужно отсканировать QR заново.";
		}
		_firewall = await ShareService.HasFirewallRule();
		Log.Info($"Планшет: сервер на порту {_port}");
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
			Log.Info("Планшет: сервер остановлен");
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
			Log.Error("Планшет: devices.json повреждён", ex);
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
				return $"http://{ip}:{_port}/t/{key}/";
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
				preset = _preset,
				presets = Presets.Select((Preset p) => new
				{
					id = p.Id,
					name = p.Name,
					eraserKeys = (p.EraserOn != null),
					actions = p.Actions.Select((TabletAction a) => a.Label)
				}),
				allowPreview = _allowPreview,
				vdd = displays.Status(),
				buttons = _buttons,
				pen = _pen.PenAvailable,
				penError = _pen.PenError,
				penStats = new
				{
					injected = _pen.Injected,
					failed = _pen.Failed,
					lastError = _pen.LastWin32
				},
				pending = ((_pending == null) ? null : new
				{
					url = UrlFor(_pending.Key),
					expiresAt = _pending.Expires
				}),
				devices = _devices.OrderByDescending((PhoneDevice d) => d.LastSeen).Select((PhoneDevice d) =>
				{
					List<Client> list = _clients.Values.Where((Client c) => c.Dev.Id == d.Id).ToList();
					string id = d.Id;
					string name = d.Name;
					string model = d.Model;
					long created = d.Created;
					long lastSeen = d.LastSeen;
					string? lastIp = d.LastIp;
					int sent = d.Sent;
					bool online = list.Count > 0;
					Client? client = list.FirstOrDefault();
					return new
					{
						id = id,
						name = name,
						model = model,
						created = created,
						lastSeen = lastSeen,
						lastIp = lastIp,
						strokes = sent,
						online = online,
						mode = ((client != null && client.Mouse) ? "mouse" : "pen"),
						area = list.FirstOrDefault()?.Label,
						drawing = list.Any((Client c) => Now() - c.LastInput < 1500)
					};
				}).ToList()
			};
		}
	}

	private void Changed()
	{
		hub.Publish("tablet.state", State());
	}

	public object Pair()
	{
		if (_app == null)
		{
			throw new ApiException("Сначала включите планшет");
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
		lock (_gate)
		{
			PhoneDevice d = _devices.FirstOrDefault((PhoneDevice x) => x.Id == id);
			if (d != null)
			{
				_devices.Remove(d);
				SaveCore();
			}
		}
		foreach (Client c in _clients.Values.Where((Client client) => client.Dev.Id == id))
		{
			c.Cts.Cancel();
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
				Log.Info("Планшет: " + ip + " заблокирован на 10 минут (подбор ключа)");
			}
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
			hub.Notify("Планшет сопряжён", d.Name + " теперь рисует на этом компьютере", "tablet", "success");
			Changed();
		}
		return d;
	}

	private async Task<WebApplication> Launch(int port)
	{
		WebApplicationBuilder b = WebApplication.CreateBuilder(new WebApplicationOptions
		{
			ContentRootPath = AppContext.BaseDirectory,
			ApplicationName = "OmniDesk.Tablet"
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
						Log.Error("Планшет " + ctx.Request.Method, ex2);
					}
					await ctx.Response.WriteAsJsonAsync(new
					{
						error = ex2.Message
					});
				}
			}
		});
		app.MapGet453("/", (Func<IResult>)(() => Results.Content("<!doctype html>\n<html lang=\"ru\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width, initial-scale=1\"><meta name=\"referrer\" content=\"no-referrer\">\n<title>Планшет ПК</title>\n<style>body{margin:0;font:16px/1.5 system-ui,-apple-system,\"Segoe UI\",Roboto,sans-serif;background:#0e1016;color:#eef0f6;display:grid;place-items:center;min-height:100vh;padding:24px;box-sizing:border-box;text-align:center}\n.b{max-width:420px}.i{font-size:46px}p{color:#9aa1b2}</style></head>\n<body><div class=\"b\"><div class=\"i\">\ud83d\udd12</div><h2>Планшет не сопряжён</h2><p>Ссылка устарела или устройство отвязали на компьютере. Откройте на ПК OmniDesk → «Графический планшет» и отсканируйте новый QR-код.</p></div></body></html>", "text/html; charset=utf-8")));
		RouteGroupBuilder g = app.MapGroup("/t/{key}");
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
				return flag2 ? Results.Content("<!doctype html>\n<html lang=\"ru\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width, initial-scale=1\"><meta name=\"referrer\" content=\"no-referrer\">\n<title>Планшет ПК</title>\n<style>body{margin:0;font:16px/1.5 system-ui,-apple-system,\"Segoe UI\",Roboto,sans-serif;background:#0e1016;color:#eef0f6;display:grid;place-items:center;min-height:100vh;padding:24px;box-sizing:border-box;text-align:center}\n.b{max-width:420px}.i{font-size:46px}p{color:#9aa1b2}</style></head>\n<body><div class=\"b\"><div class=\"i\">\ud83d\udd12</div><h2>Планшет не сопряжён</h2><p>Ссылка устарела или устройство отвязали на компьютере. Откройте на ПК OmniDesk → «Графический планшет» и отсканируйте новый QR-код.</p></div></body></html>", "text/html; charset=utf-8", null, 401) : Results.Json(new
				{
					error = "Устройство не сопряжено или отвязано"
				}, (JsonSerializerOptions?)null, (string?)null, (int?)401);
			}
			ctx.Items["device"] = d;
			return await next(fc);
		});
		g.MapGet455("/", (Func<string, HttpContext, IResult>)((string key, HttpContext ctx) => (!ctx.Request.Path.Value.EndsWith('/')) ? Results.Redirect("/t/" + key + "/") : Results.Content("<!doctype html>\n<html lang=\"ru\">\n<head>\n<meta charset=\"utf-8\">\n<meta name=\"viewport\" content=\"width=device-width, initial-scale=1, maximum-scale=1, user-scalable=no, viewport-fit=cover\">\n<meta name=\"color-scheme\" content=\"dark\">\n<meta name=\"referrer\" content=\"no-referrer\">\n<meta name=\"theme-color\" content=\"#0e1016\">\n<meta name=\"apple-mobile-web-app-capable\" content=\"yes\">\n<meta name=\"mobile-web-app-capable\" content=\"yes\">\n<meta name=\"apple-mobile-web-app-title\" content=\"Планшет ПК\">\n<link rel=\"manifest\" href=\"manifest.webmanifest\">\n<link rel=\"apple-touch-icon\" href=\"icon-180.png\">\n<title>Планшет ПК</title>\n<style>\n  :root { --bg:#0b0c11; --panel:#171a23; --panel2:#1f2330; --border:#2a2f3d; --text:#eef0f6; --dim:#9aa1b2; --accent:#a855f7; --ok:#22c55e; --err:#ef4444; --warn:#f59e0b; }\n  * { box-sizing:border-box; -webkit-tap-highlight-color:transparent; }\n  html, body { margin:0; height:100%; background:var(--bg); color:var(--text); font:14px/1.35 system-ui,-apple-system,\"Segoe UI\",Roboto,sans-serif; overscroll-behavior:none; overflow:hidden; }\n  body { display:flex; height:100dvh; user-select:none; -webkit-user-select:none; -webkit-touch-callout:none; touch-action:none; }\n  body.right { flex-direction:row-reverse; }\n  [hidden] { display:none !important; }\n  #bar { flex:none; width:58px; background:var(--panel); border-right:1px solid var(--border); display:flex; flex-direction:column; align-items:center; gap:6px;\n         padding:calc(env(safe-area-inset-top) + 6px) 5px calc(env(safe-area-inset-bottom) + 6px); overflow-y:auto; touch-action:pan-y; scrollbar-width:none; }\n  body.right #bar { border-right:0; border-left:1px solid var(--border); }\n  #bar::-webkit-scrollbar { display:none; }\n  .tb { appearance:none; flex:none; width:48px; min-height:44px; border-radius:12px; border:1px solid transparent; background:var(--panel2); color:var(--text);\n        font:inherit; font-size:18px; line-height:1; display:flex; flex-direction:column; align-items:center; justify-content:center; gap:2px; padding:4px 2px; touch-action:manipulation; }\n  .tb small { font-size:9px; color:var(--dim); max-width:46px; overflow:hidden; text-overflow:ellipsis; white-space:nowrap; }\n  .tb:active { transform:scale(.94); background:#2c3244; }\n  .tb.on { background:rgba(168,85,247,.28); border-color:var(--accent); }\n  .tb.on small { color:#e9d5ff; }\n  .tb.txt { font-size:12px; font-weight:700; }\n  .sep { flex:none; width:30px; height:1px; background:var(--border); margin:2px 0; }\n  .st { flex:none; display:flex; flex-direction:column; align-items:center; gap:2px; padding:4px 0 2px; font-size:10px; color:var(--dim); font-variant-numeric:tabular-nums; }\n  .dot { width:10px; height:10px; border-radius:50%; background:var(--err); }\n  .dot.on { background:var(--ok); box-shadow:0 0 8px var(--ok); }\n  #surf { flex:1; min-width:0; position:relative; overflow:hidden; background:#06070a; touch-action:none; cursor:crosshair; }\n  #surf canvas { position:absolute; inset:0; width:100%; height:100%; display:block; }\n  #label { position:absolute; left:50%; top:calc(env(safe-area-inset-top) + 8px); transform:translateX(-50%); background:rgba(23,26,35,.8); border:1px solid var(--border);\n           border-radius:20px; padding:4px 12px; font-size:12px; color:var(--dim); pointer-events:none; max-width:80%; white-space:nowrap; overflow:hidden; text-overflow:ellipsis; transition:opacity .4s; }\n  #zoomTag { position:absolute; right:10px; bottom:calc(env(safe-area-inset-bottom) + 10px); background:rgba(23,26,35,.85); border:1px solid var(--border); border-radius:10px;\n             padding:3px 8px; font-size:12px; color:var(--dim); pointer-events:none; }\n  .toast { position:fixed; left:50%; bottom:calc(env(safe-area-inset-bottom) + 18px); transform:translateX(-50%); background:#262b3b; border:1px solid var(--border); padding:9px 14px;\n           border-radius:12px; font-size:13.5px; max-width:86vw; box-shadow:0 8px 30px rgba(0,0,0,.5); z-index:9; transition:opacity .25s; pointer-events:none; }\n  .toast.err { border-color:rgba(239,68,68,.6); }\n  .sheet { position:fixed; inset:0; background:rgba(0,0,0,.55); display:flex; align-items:center; justify-content:center; z-index:8; padding:12px; }\n  .sheet > div { background:var(--panel); width:min(520px,100%); border-radius:18px; border:1px solid var(--border); padding:16px; display:flex; flex-direction:column; gap:12px; max-height:92dvh; overflow:auto; touch-action:pan-y; }\n  .sheet h2 { margin:0; font-size:17px; }\n  .sheet h3 { margin:4px 0 0; font-size:11.5px; color:var(--dim); text-transform:uppercase; letter-spacing:.05em; }\n  .row { display:flex; gap:8px; align-items:center; }\n  .grow { flex:1; min-width:0; }\n  .seg { display:flex; flex-wrap:wrap; gap:6px; }\n  .btn { appearance:none; border:1px solid var(--border); background:var(--panel2); color:var(--text); font:inherit; font-size:13.5px; border-radius:11px; padding:8px 11px; min-height:40px; touch-action:manipulation; }\n  .btn.on { border-color:var(--accent); background:rgba(168,85,247,.25); }\n  .btn.acc { background:var(--accent); border-color:var(--accent); color:#fff; }\n  .small { font-size:12.5px; color:var(--dim); }\n  input[type=range] { width:100%; accent-color:var(--accent); height:28px; }\n  .sw { position:relative; width:46px; height:28px; flex:none; }\n  .sw input { opacity:0; width:0; height:0; position:absolute; }\n  .sw span { position:absolute; inset:0; border-radius:20px; background:#363c4e; transition:.2s; }\n  .sw span::after { content:\"\"; position:absolute; left:3px; top:3px; width:22px; height:22px; border-radius:50%; background:#fff; transition:.2s; }\n  .sw input:checked + span { background:var(--accent); }\n  .sw input:checked + span::after { transform:translateX(18px); }\n  .off { position:fixed; inset:0; background:rgba(11,12,17,.85); display:grid; place-items:center; z-index:7; text-align:center; padding:24px; }\n  .banner { position:absolute; left:10px; right:10px; top:calc(env(safe-area-inset-top) + 40px); border-radius:12px; padding:9px 12px; background:rgba(245,158,11,.16);\n            border:1px solid rgba(245,158,11,.45); font-size:13px; display:flex; gap:8px; align-items:center; }\n  .help { display:grid; gap:6px; font-size:13px; color:#c9cede; }\n</style>\n</head>\n<body>\n<div id=\"bar\">\n  <div class=\"st\" id=\"stBtn\"><span class=\"dot\" id=\"dot\"></span><span id=\"ping\">—</span></div>\n  <button class=\"tb\" id=\"eraser\" title=\"Ластик\">\ud83e\ude79<small>Ластик</small></button>\n  <button class=\"tb\" id=\"barrel\" title=\"Боковая кнопка пера: правый клик или своё действие программы\">◐<small>Бок. кн.</small></button>\n  <div class=\"sep\"></div>\n  <div id=\"acts\" style=\"display:contents\"></div>\n  <div class=\"sep\"></div>\n  <button class=\"tb\" id=\"clearInk\" title=\"Стереть след на телефоне\" hidden>\ud83e\uddfd<small>След</small></button>\n  <button class=\"tb\" id=\"fit\" title=\"Вся область\">⤢<small>Вся</small></button>\n  <button class=\"tb\" id=\"settings\" title=\"Настройки\">⚙\ufe0f<small>Ещё</small></button>\n</div>\n<div id=\"surf\">\n  <canvas id=\"img\"></canvas>\n  <canvas id=\"ink\"></canvas>\n  <div id=\"label\">Подключение…</div>\n  <div id=\"zoomTag\" hidden></div>\n  <div class=\"banner\" id=\"warn\" hidden><span>⚠\ufe0f</span><span class=\"grow\" id=\"warnText\"></span><button class=\"btn\" id=\"warnX\" style=\"min-height:30px;padding:4px 9px\">✕</button></div>\n</div>\n<div class=\"off\" id=\"offline\" hidden><div><div style=\"font-size:42px\">\ud83d\udce1</div><h2>Нет связи с компьютером</h2><p class=\"small\">Переподключаюсь… Проверьте, что OmniDesk запущен и телефон в той же сети Wi-Fi.</p></div></div>\n\n<script>\n'use strict';\nconst $ = (id) => document.getElementById(id);\nconst base = location.pathname.endsWith('/') ? location.pathname : location.pathname + '/';\nconst store = {\n  get(k, d) { try { const v = localStorage.getItem('omni-tablet-' + k); return v == null ? d : JSON.parse(v); } catch { return d; } },\n  set(k, v) { try { localStorage.setItem('omni-tablet-' + k, JSON.stringify(v)); } catch {} },\n};\nconst cfg = Object.assign({\n  mode: 'pen',          // pen — перо Windows с нажимом; mouse — мышь\n  target: 'mon:-1',     // mon:N, win или new (отдельный экран для телефона)\n  finger: true,         // рисовать пальцем (иначе палец — только жесты)\n  fingerPressure: 'speed', // const | speed\n  curve: 1,             // жёсткость нажима: <1 — мягче, >1 — жёстче\n  smooth: 0.25,\n  preview: true,\n  quality: 0.55,\n  ink: true,\n  side: 'left',\n  haptic: true,\n  help: true,\n}, store.get('cfg', {}));\nconst save = () => store.set('cfg', cfg);\nconst vib = (ms = 8) => { if (cfg.haptic && navigator.vibrate) try { navigator.vibrate(ms); } catch {} };\n\nlet toastTimer = 0;\nfunction toast(msg, err, ms = 2600) {\n  let t = document.querySelector('.toast');\n  if (!t) { t = document.createElement('div'); t.className = 'toast'; document.body.appendChild(t); }\n  t.textContent = msg;\n  t.classList.toggle('err', !!err);\n  t.style.opacity = '1';\n  clearTimeout(toastTimer);\n  toastTimer = setTimeout(() => { t.style.opacity = '0'; }, ms);\n}\n\n// ================= связь =================\nlet ws = null, hello = null, retry = 0, wasOpen = false;\nfunction send(o) {\n  if (ws && ws.readyState === 1) { ws.send(JSON.stringify(o)); return true; }\n  return false;\n}\nfunction connect() {\n  ws = new WebSocket((location.protocol === 'https:' ? 'wss://' : 'ws://') + location.host + base + 'ws');\n  ws.binaryType = 'blob';\n  ws.onopen = () => { retry = 0; wasOpen = true; setConn(true); ping(); sendCfg(); };\n  ws.onmessage = (e) => {\n    if (typeof e.data !== 'string') return onFrame(e.data);\n    let m; try { m = JSON.parse(e.data); } catch { return; }\n    onMsg(m);\n  };\n  ws.onclose = () => {\n    ws = null;\n    setConn(false);\n    checkGone();\n    setTimeout(connect, Math.min(5000, 400 * 2 ** retry++));\n  };\n}\nasync function checkGone() {\n  try {\n    const r = await fetch(base + 'manifest.webmanifest', { cache: 'no-store' });\n    if (r.status === 401) location.reload();\n  } catch {}\n}\nfunction setConn(on) {\n  $('dot').classList.toggle('on', on);\n  $('offline').hidden = on || !wasOpen;\n  if (!on) $('ping').textContent = '—';\n}\nfunction ping() { send({ t: 'ping', n: performance.now() }); }\nsetInterval(ping, 3000);\n// размер экрана телефона в пикселях — под него подбирается разрешение «нового экрана»\nfunction screenPx() {\n  const d = devicePixelRatio || 1, a = Math.round(screen.width * d), b = Math.round(screen.height * d);\n  const land = innerWidth > innerHeight;\n  return land ? [Math.max(a, b), Math.min(a, b)] : [Math.min(a, b), Math.max(a, b)];\n}\nconst sendCfg = () => { const [sw, sh] = screenPx(); send({ t: 'cfg', mode: cfg.mode, target: cfg.target, sw, sh }); };\n\nfunction onMsg(m) {\n  switch (m.t) {\n    case 'hello': hello = m; buildBar(); previewBlocked = !m.preview; frames.length = 0; dirty = true; pushView(true); break;\n    case 'target': onTarget(m); break;\n    case 'frame': pendingFrame = m; break;\n    case 'warn': showWarn(m.msg); break;\n    case 'err': toast(m.msg, true); break;\n    case 'pong': $('ping').textContent = Math.round(performance.now() - m.n) + ' мс'; break;\n  }\n}\n\nfunction showWarn(msg) { $('warnText').textContent = msg; $('warn').hidden = false; }\n$('warnX').onclick = () => { $('warn').hidden = true; };\n\n// ================= панель =================\nconst held = new Set();\nlet eraserOn = false, barrelOn = false;\nfunction tb(icon, label, title, onClick) {\n  const b = document.createElement('button');\n  b.className = 'tb' + (/^[A-Za-z]{2,}$/.test(String(icon)) ? ' txt' : '');\n  b.title = title || label;\n  b.innerHTML = '';\n  b.append(document.createTextNode(icon || '•'));\n  const s = document.createElement('small'); s.textContent = label; b.append(s);\n  b.onclick = onClick;\n  return b;\n}\nconst SHORT = { undo: 'Отмена', redo: 'Вернуть', sizeDown: 'Кисть −', sizeUp: 'Кисть +', hand: 'Рука', picker: 'Пипетка', zoomIn: 'Ближе', zoomOut: 'Дальше', fit: 'Окно', rotate: 'Поворот', mirror: 'Зеркало', ctrl: 'Ctrl', shift: 'Shift', alt: 'Alt' };\nfunction buildBar() {\n  const box = $('acts');\n  box.replaceChildren();\n  held.clear();\n  for (const a of [...(hello.actions || []), ...(hello.buttons || [])]) {\n    const b = tb(a.icon || '▫\ufe0f', SHORT[a.id] || a.label, a.label + (a.hold ? ' — нажмите, чтобы держать; ещё раз — отпустить' : ''), () => {\n      vib();\n      if (a.hold) {\n        const on = !held.has(a.id);\n        if (on) held.add(a.id); else held.delete(a.id);\n        b.classList.toggle('on', on);\n        send({ t: 'act', id: a.id, down: on });\n      } else send({ t: 'act', id: a.id });\n    });\n    b.dataset.id = a.id;\n    box.append(b);\n  }\n  $('eraser').title = hello.preset?.eraserKeys ? `Ластик (клавиша инструмента в «${hello.preset.name}»)` : 'Ластик (обратный конец пера Windows Ink)';\n}\nfunction releaseHeld() {\n  for (const id of held) send({ t: 'act', id, down: false });\n  held.clear();\n  document.querySelectorAll('#acts .tb.on').forEach((b) => b.classList.remove('on'));\n}\n$('eraser').onclick = () => {\n  eraserOn = !eraserOn;\n  $('eraser').classList.toggle('on', eraserOn);\n  vib();\n  if (hello?.preset?.eraserKeys) send({ t: 'eraser', on: eraserOn });\n  else if (cfg.mode === 'mouse') toast('В режиме мыши ластик работает только через клавишу программы — выберите программу на ПК');\n};\n$('barrel').onclick = () => { barrelOn = !barrelOn; $('barrel').classList.toggle('on', barrelOn); vib(); if (barrelOn) toast('Следующие штрихи — боковой кнопкой пера (в режиме мыши — правой кнопкой)'); };\n$('fit').onclick = () => { view.z = 1; view.cx = view.cy = 0.5; changedView(); vib(); };\n$('clearInk').onclick = () => { inkCtx.clearRect(0, 0, ink.width, ink.height); };\n$('settings').onclick = openSheet;\n$('stBtn').onclick = openSheet;\nfunction applySide() { document.body.classList.toggle('right', cfg.side === 'right'); setTimeout(resize, 0); }\napplySide();\n\n// ================= геометрия =================\n// Область на ПК (монитор/окно) tw×th вписана в холст; view — приближение и центр в долях области.\nconst surf = $('surf'), img = $('img'), ink = $('ink');\nconst imgCtx = img.getContext('2d'), inkCtx = ink.getContext('2d');\nlet SW = 1, SH = 1, dpr = 1, tw = 1920, th = 1080, targetKind = '';\nconst view = { z: 1, cx: 0.5, cy: 0.5 };\nfunction k() { return Math.min(SW / tw, SH / th) * view.z; } // css-пикселей на пиксель области\nfunction clampView() {\n  view.z = Math.min(12, Math.max(1, view.z));\n  const kk = k();\n  const hw = SW / (2 * kk * tw), hh = SH / (2 * kk * th);\n  view.cx = hw >= 0.5 ? 0.5 : Math.min(1 - hw, Math.max(hw, view.cx));\n  view.cy = hh >= 0.5 ? 0.5 : Math.min(1 - hh, Math.max(hh, view.cy));\n}\nconst toU = (sx) => view.cx + (sx - SW / 2) / (k() * tw);\nconst toV = (sy) => view.cy + (sy - SH / 2) / (k() * th);\nconst toSX = (u) => SW / 2 + (u - view.cx) * tw * k();\nconst toSY = (v) => SH / 2 + (v - view.cy) * th * k();\nfunction resize() {\n  const r = surf.getBoundingClientRect();\n  SW = Math.max(1, r.width); SH = Math.max(1, r.height); dpr = Math.min(3, devicePixelRatio || 1);\n  for (const c of [img, ink]) { c.width = Math.round(SW * dpr); c.height = Math.round(SH * dpr); }\n  imgCtx.setTransform(dpr, 0, 0, dpr, 0, 0);\n  inkCtx.setTransform(dpr, 0, 0, dpr, 0, 0);\n  clampView();\n  dirty = true;\n  pushView();\n  rotateHint();\n}\naddEventListener('resize', resize);\n// широкий экран ПК на телефоне «стоя» получается узкой полоской — подсказываем один раз за сеанс\nlet rotateShown = false;\nfunction rotateHint() {\n  if (rotateShown || tw <= th || SH < SW * 1.2) return;\n  rotateShown = true;\n  toast('Поверните устройство горизонтально — область рисования станет больше', false, 4000);\n}\nfunction onTarget(m) {\n  const kindChanged = m.kind !== targetKind || Math.abs(m.w / m.h - tw / th) > 0.01;\n  tw = m.w; th = m.h; targetKind = m.kind;\n  if (kindChanged) { view.z = 1; view.cx = view.cy = 0.5; frames.length = 0; inkCtx.clearRect(0, 0, SW, SH); }\n  rotateHint();\n  $('label').textContent = `${m.label} · ${m.w}×${m.h} · ${m.mode === 'mouse' ? 'мышь' : 'перо'}`;\n  flashLabel();\n  clampView();\n  dirty = true;\n  pushView(true);\n}\nlet labelTimer = 0;\nfunction flashLabel() { const l = $('label'); l.style.opacity = '1'; clearTimeout(labelTimer); labelTimer = setTimeout(() => { l.style.opacity = '0'; }, 2500); }\nfunction changedView() {\n  clampView();\n  dirty = true;\n  const z = $('zoomTag');\n  z.hidden = view.z <= 1.01;\n  z.textContent = '×' + view.z.toFixed(1);\n  inkCtx.clearRect(0, 0, SW, SH); // след нарисован в старом масштабе\n  pushView();\n}\n\n// ================= предпросмотр экрана =================\nlet pendingFrame = null, viewTimer = 0, lastView = '', previewBlocked = false;\nconst frames = []; // последние кадры {bmp, x0,y0,x1,y1}\nlet cursor = null, dirty = true;\nfunction visibleRect() {\n  const kk = k();\n  return { x0: Math.max(0, toU(0)), y0: Math.max(0, toV(0)), x1: Math.min(1, toU(SW)), y1: Math.min(1, toV(SH)), w: Math.round(Math.min(SW, tw * kk) * dpr) };\n}\nfunction pushView(force) {\n  clearTimeout(viewTimer);\n  viewTimer = setTimeout(() => {\n    const on = cfg.preview && !previewBlocked && document.visibilityState === 'visible';\n    const r = visibleRect();\n    const f = (n) => +n.toFixed(5);\n    const msg = { t: 'view', on, x0: f(r.x0), y0: f(r.y0), x1: f(r.x1), y1: f(r.y1), w: Math.min(2400, Math.max(320, r.w)), q: cfg.quality };\n    const key = JSON.stringify(msg);\n    if (!force && key === lastView) return;\n    lastView = key;\n    send(msg);\n    $('clearInk').hidden = on;\n  }, force ? 0 : 90);\n}\ndocument.addEventListener('visibilitychange', () => { if (document.visibilityState !== 'visible') releaseHeld(); pushView(true); });\nasync function onFrame(blob) {\n  const meta = pendingFrame; pendingFrame = null;\n  if (!meta) return;\n  try {\n    const bmp = await createImageBitmap(blob);\n    frames.push({ bmp, ...meta });\n    while (frames.length > 3) frames.shift().bmp.close?.();\n    cursor = meta.cx != null ? { u: meta.cx, v: meta.cy } : null;\n    dirty = true;\n  } catch {}\n  send({ t: 'ack' });\n}\nfunction render() {\n  requestAnimationFrame(render);\n  // след пера гаснет, если поверх идёт настоящая картинка с ПК\n  if (cfg.preview && !previewBlocked && cfg.ink && !drawing) {\n    inkCtx.save(); inkCtx.globalCompositeOperation = 'destination-out'; inkCtx.fillStyle = 'rgba(0,0,0,0.06)'; inkCtx.fillRect(0, 0, SW, SH); inkCtx.restore();\n  }\n  if (!dirty) return;\n  dirty = false;\n  const c = imgCtx;\n  c.clearRect(0, 0, SW, SH);\n  const ax = toSX(0), ay = toSY(0), aw = tw * k(), ah = th * k();\n  c.fillStyle = '#12141b';\n  c.fillRect(ax, ay, aw, ah);\n  if (cfg.preview && !previewBlocked) {\n    for (const f of frames) c.drawImage(f.bmp, toSX(f.x0), toSY(f.y0), (f.x1 - f.x0) * tw * k(), (f.y1 - f.y0) * th * k());\n  } else {\n    // без картинки — сетка, чтобы чувствовать масштаб\n    c.strokeStyle = 'rgba(255,255,255,0.05)';\n    c.lineWidth = 1;\n    const step = Math.max(24, aw / 16);\n    c.beginPath();\n    for (let x = ax; x <= ax + aw; x += step) { c.moveTo(x, ay); c.lineTo(x, ay + ah); }\n    for (let y = ay; y <= ay + ah; y += step) { c.moveTo(ax, y); c.lineTo(ax + aw, y); }\n    c.stroke();\n  }\n  c.strokeStyle = 'rgba(168,85,247,0.55)';\n  c.lineWidth = 1.5;\n  c.strokeRect(ax, ay, aw, ah);\n  if (cursor && !drawing && cfg.preview) {\n    c.beginPath(); c.arc(toSX(cursor.u), toSY(cursor.v), 5, 0, Math.PI * 2);\n    c.fillStyle = 'rgba(168,85,247,.85)'; c.fill(); c.lineWidth = 1.5; c.strokeStyle = '#fff'; c.stroke();\n  }\n}\nrequestAnimationFrame(render);\n\n// ================= ввод =================\n// Перо (и мышь для проверки) рисует всегда. Пальцы: один — рисует (если разрешено), два — масштаб и сдвиг,\n// касание двумя — «Отменить», тремя — «Вернуть». Пока перо касается экрана, пальцы игнорируются (ладонь).\nconst HOVER = 0, DOWN = 1, MOVE = 2, UP = 3, LEAVE = 4;\nlet drawing = null;     // { id, type, sm:{x,y}, lastT, last:{x,y} }\nlet penNear = false, lastPenT = 0; // перо рядом/касается — пальцы не рисуют\nconst penClose = () => penNear && performance.now() - lastPenT < 700;\nlet queue = [];\nconst touches = new Map(); // id → {x,y,sx,sy,t}\nlet gesture = null;     // { d0, z0, u0, v0, mx0, my0, moved, t, n }\nlet pendingFinger = null; // палец «ждёт»: вдруг сейчас коснётся второй\nlet flushTimer = 0;\n\nfunction flush() {\n  if (!queue.length) return;\n  send({ t: 'p', e: queue });\n  queue = [];\n}\nfunction curve(p) { return Math.pow(Math.min(1, Math.max(0, p)), cfg.curve); }\nfunction flags(e) {\n  let f = 0;\n  if ((eraserOn && !hello?.preset?.eraserKeys) || (e && e.pointerType === 'pen' && (e.buttons & 32))) f |= 1;\n  if (barrelOn || (e && e.pointerType === 'pen' && (e.buttons & 2))) f |= 2;\n  return f;\n}\nfunction local(e) { const r = surf.getBoundingClientRect(); return { x: e.clientX - r.left, y: e.clientY - r.top }; }\nfunction pressureOf(e, speed) {\n  if (e.pointerType === 'pen') return curve(e.pressure || 0.01);\n  if (e.pointerType === 'touch' && cfg.fingerPressure === 'speed') return curve(Math.max(0.25, Math.min(1, 1.05 - speed / 2600)));\n  return curve(0.6);\n}\nfunction point(kind, e, pt, speed) {\n  const u = toU(pt.x), v = toV(pt.y);\n  const p = kind === DOWN || kind === MOVE ? pressureOf(e, speed || 0) : 0;\n  const tx = e.pointerType === 'pen' ? Math.round(e.tiltX || 0) : 0;\n  const ty = e.pointerType === 'pen' ? Math.round(e.tiltY || 0) : 0;\n  queue.push([kind, +u.toFixed(5), +v.toFixed(5), +p.toFixed(3), tx, ty, flags(e)]);\n  return p;\n}\nfunction inkLine(a, b, p) {\n  if (!cfg.ink) return;\n  inkCtx.strokeStyle = (flags() & 1) ? 'rgba(255,255,255,.55)' : 'rgba(216,180,254,.95)';\n  inkCtx.lineCap = 'round';\n  inkCtx.lineWidth = 0.8 + p * 3.2;\n  inkCtx.beginPath(); inkCtx.moveTo(a.x, a.y); inkCtx.lineTo(b.x, b.y); inkCtx.stroke();\n}\n\nfunction startStroke(e, pt) {\n  drawing = { id: e.pointerId, type: e.pointerType, sm: { ...pt }, last: { ...pt }, lastT: e.timeStamp };\n  const p = point(DOWN, e, pt, 0);\n  inkLine(pt, { x: pt.x + 0.1, y: pt.y }, p);\n  flush();\n  dirty = true;\n}\nfunction moveStroke(e) {\n  const list = e.getCoalescedEvents ? e.getCoalescedEvents() : [];\n  for (const ce of list.length ? list : [e]) {\n    const raw = local(ce);\n    const a = 1 - cfg.smooth;\n    const sm = { x: drawing.sm.x + (raw.x - drawing.sm.x) * a, y: drawing.sm.y + (raw.y - drawing.sm.y) * a };\n    const dt = Math.max(1, ce.timeStamp - drawing.lastT);\n    const speed = Math.hypot(sm.x - drawing.last.x, sm.y - drawing.last.y) / dt * 1000;\n    // скорость пальца скачет от кадра к кадру — нажим из неё сглаживаем\n    drawing.speed = drawing.speed == null ? speed : drawing.speed * 0.75 + speed * 0.25;\n    const p = point(MOVE, ce.pointerType ? ce : e, sm, drawing.speed);\n    inkLine(drawing.last, sm, p);\n    drawing.sm = sm; drawing.last = sm; drawing.lastT = ce.timeStamp;\n  }\n  flush();\n}\nfunction endStroke(e, cancel) {\n  if (!drawing) return;\n  point(UP, e, drawing.last, 0);\n  if (drawing.type !== 'pen' || cancel) point(LEAVE, e, drawing.last, 0);\n  drawing = null;\n  flush();\n  dirty = true;\n}\n\nsurf.addEventListener('pointerdown', (e) => {\n  e.preventDefault();\n  if (e.pointerType === 'pen') lastPenT = performance.now();\n  try { surf.setPointerCapture(e.pointerId); } catch {}\n  const pt = local(e);\n  if (e.pointerType === 'touch') {\n    touches.set(e.pointerId, { x: pt.x, y: pt.y, sx: pt.x, sy: pt.y, t: e.timeStamp });\n    if (penClose() || drawing?.type === 'pen') return; // ладонь\n    if (touches.size >= 2) {\n      // второй палец: это жест — отменяем ожидающий или только что начатый пальцевый штрих\n      if (pendingFinger) { pendingFinger = null; clearTimeout(flushTimer); }\n      if (drawing?.type === 'touch') endStroke(e, true);\n      startGesture(gesture);\n      return;\n    }\n    if (!cfg.finger) { startGesture(); return; }\n    // ждём ~70 мс: если коснётся второй палец — это жест, точка не нарисуется\n    pendingFinger = { e, pt, moves: [] };\n    clearTimeout(flushTimer);\n    flushTimer = setTimeout(startPendingFinger, 70);\n    return;\n  }\n  if (e.pointerType === 'pen') penNear = true;\n  if (drawing) endStroke(e);\n  startStroke(e, pt);\n}, { passive: false });\n\nfunction startPendingFinger() {\n  const pf = pendingFinger;\n  pendingFinger = null;\n  if (!pf || touches.size !== 1) return;\n  startStroke(pf.e, pf.pt);\n  for (const m of pf.moves) moveStroke(m);\n}\n\nsurf.addEventListener('pointermove', (e) => {\n  if (e.pointerType === 'pen') lastPenT = performance.now();\n  if (e.pointerType === 'touch') {\n    const t = touches.get(e.pointerId);\n    if (t) { const pt = local(e); t.x = pt.x; t.y = pt.y; }\n    if (gesture) { moveGesture(); return; }\n    if (pendingFinger && pendingFinger.e.pointerId === e.pointerId) {\n      pendingFinger.moves.push(e);\n      const pt = local(e);\n      if (Math.hypot(pt.x - pendingFinger.pt.x, pt.y - pendingFinger.pt.y) > 6) { clearTimeout(flushTimer); startPendingFinger(); }\n      return;\n    }\n    if (drawing && drawing.id === e.pointerId) moveStroke(e);\n    return;\n  }\n  if (drawing && drawing.id === e.pointerId) { moveStroke(e); return; }\n  // перо над экраном без касания — курсор следует (hover)\n  if (e.pointerType === 'pen' || (e.pointerType === 'mouse' && !e.buttons)) {\n    if (e.pointerType === 'pen') penNear = true;\n    point(HOVER, e, local(e), 0);\n    flush();\n  }\n});\n\nfunction upLike(e) {\n  if (e.pointerType === 'touch') {\n    touches.delete(e.pointerId);\n    if (pendingFinger && pendingFinger.e.pointerId === e.pointerId) {\n      // короткое касание одним пальцем — точка\n      clearTimeout(flushTimer); startPendingFinger();\n    }\n    if (drawing && drawing.id === e.pointerId) endStroke(e);\n    if (gesture) endGesture();\n    return;\n  }\n  if (drawing && drawing.id === e.pointerId) endStroke(e, e.type === 'pointercancel');\n}\nsurf.addEventListener('pointerup', upLike);\nsurf.addEventListener('pointercancel', upLike);\nsurf.addEventListener('pointerleave', (e) => {\n  if (e.pointerType === 'touch' || drawing) return;\n  if (e.pointerType === 'pen') penNear = false;\n  point(LEAVE, e, local(e), 0);\n  flush();\n});\nsurf.addEventListener('pointerout', (e) => { if (e.pointerType === 'pen' && !drawing) penNear = false; });\nsurf.addEventListener('contextmenu', (e) => e.preventDefault());\n\n// ---------- жесты ----------\nfunction center() {\n  let x = 0, y = 0;\n  for (const t of touches.values()) { x += t.x; y += t.y; }\n  return { x: x / touches.size, y: y / touches.size };\n}\nfunction spread() {\n  const a = [...touches.values()];\n  return a.length < 2 ? 0 : Math.hypot(a[0].x - a[1].x, a[0].y - a[1].y);\n}\nfunction startGesture(prev) {\n  const c = center();\n  // палец отпустили или добавили — жест продолжается: помним, сколько пальцев было и как далеко двигали\n  gesture = { d0: spread(), z0: view.z, u0: toU(c.x), v0: toV(c.y), moved: prev?.moved || 0, t: prev?.t || performance.now(), n: Math.max(prev?.n || 0, touches.size) };\n}\nfunction moveGesture() {\n  if (!touches.size) return;\n  gesture.n = Math.max(gesture.n, touches.size);\n  const c = center();\n  if (touches.size >= 2 && gesture.d0 > 10) view.z = gesture.z0 * (spread() / gesture.d0);\n  else if (touches.size >= 2) { gesture.d0 = spread(); gesture.z0 = view.z; }\n  clampView();\n  // точка области под пальцами остаётся под пальцами\n  view.cx = gesture.u0 - (c.x - SW / 2) / (k() * tw);\n  view.cy = gesture.v0 - (c.y - SH / 2) / (k() * th);\n  let moved = 0;\n  for (const t of touches.values()) moved = Math.max(moved, Math.hypot(t.x - t.sx, t.y - t.sy));\n  gesture.moved = Math.max(gesture.moved, moved);\n  changedView();\n}\nfunction endGesture() {\n  if (touches.size) { startGesture(gesture); return; }\n  const g = gesture;\n  gesture = null;\n  if (!g || g.moved > 14 || performance.now() - g.t > 350) return;\n  const id = g.n >= 3 ? 'redo' : g.n === 2 ? 'undo' : null;\n  if (id && hello?.actions?.some((a) => a.id === id)) {\n    send({ t: 'act', id });\n    vib(14);\n    toast(id === 'undo' ? '↶ Отменено' : '↷ Возвращено', false, 900);\n  }\n}\n\n// ================= настройки =================\nfunction sw(checked, on) {\n  const l = document.createElement('label'); l.className = 'sw';\n  const i = document.createElement('input'); i.type = 'checkbox'; i.checked = checked; i.onchange = () => on(i.checked);\n  l.append(i, document.createElement('span'));\n  return l;\n}\nfunction seg(items, cur, on) {\n  const d = document.createElement('div'); d.className = 'seg';\n  for (const [v, label] of items) {\n    const b = document.createElement('button'); b.className = 'btn' + (v === cur ? ' on' : ''); b.textContent = label;\n    b.onclick = () => { d.querySelectorAll('.btn').forEach((x) => x.classList.remove('on')); b.classList.add('on'); on(v); };\n    d.append(b);\n  }\n  return d;\n}\nfunction el(tag, attrs, ...kids) {\n  const e = document.createElement(tag);\n  for (const [k2, v] of Object.entries(attrs || {})) if (k2 === 'class') e.className = v; else if (k2 === 'style') e.style.cssText = v; else e.setAttribute(k2, v);\n  for (const c of kids) if (c != null) e.append(c);\n  return e;\n}\nfunction rangeRow(label, min, max, step, val, fmt, on) {\n  const out = el('span', { class: 'small' }, fmt(val));\n  const r = el('input', { type: 'range', min, max, step });\n  r.value = val;\n  r.oninput = () => { out.textContent = fmt(+r.value); on(+r.value); };\n  return el('div', null, el('div', { class: 'row' }, el('span', { class: 'grow' }, label), out), r);\n}\nfunction swRow(label, hint, val, on) {\n  return el('div', { class: 'row' }, el('div', { class: 'grow' }, el('div', null, label), hint ? el('div', { class: 'small' }, hint) : null), sw(val, on));\n}\nfunction openSheet() {\n  const full = el('button', { class: 'btn' }, '⛶ На весь экран');\n  const help = el('button', { class: 'btn' }, '❓ Подсказки');\n  const mons = hello?.monitors || [];\n  const targets = [...(mons.length > 1 ? mons.map((m) => ['mon:' + m.index, `${m.name}${m.primary ? ' (основной)' : ''}`]) : [['mon:-1', 'Весь экран']]), ['win', 'Активное окно'], ['new', '\ud83d\udcf1 Новый экран']];\n  const pickTarget = (v) => {\n    if (v === 'new' && hello && hello.vdd !== 'ready') {\n      toast(hello.vdd === 'broken' ? 'Драйвер второго экрана установлен, но не запущен — перезагрузите компьютер' : 'Сначала установите драйвер второго экрана в OmniDesk на ПК: «Графический планшет» → «Телефон как второй экран»', true, 5000);\n      openSheet();\n      return;\n    }\n    // свой экран удобнее мышью: касание — щелчок, палец — курсор\n    if (v === 'new' && cfg.target !== 'new') { cfg.mode = 'mouse'; cfg.preview = true; }\n    cfg.target = v; save(); sendCfg();\n    if (v === 'new') toast('Телефон станет ещё одним монитором — расположение можно поменять в «Параметры → Дисплей»', false, 4500);\n  };\n  const box = el('div', null,\n    el('div', { class: 'row' }, el('h2', { class: 'grow' }, 'Планшет'), el('span', { class: 'small' }, hello ? `${hello.pc} · ${hello.preset?.name || ''}` : '')),\n    el('h3', null, 'Где рисовать'),\n    seg(targets, cfg.target === 'mon:-1' && mons.length > 1 ? 'mon:' + (mons.find((m) => m.primary) || mons[0]).index : cfg.target, (v) => { close(); pickTarget(v); }),\n    el('div', { class: 'small' }, 'Окно — область подстраивается под активную программу. Новый экран — телефон становится ещё одним монитором (рабочий стол расширяется на него). Приблизить часть — двумя пальцами.'),\n    el('h3', null, 'Как передавать'),\n    seg([['pen', '✒\ufe0f Перо Windows (с нажимом)'], ['mouse', '\ud83d\uddb1 Мышь']], cfg.mode, (v) => { cfg.mode = v; save(); sendCfg(); }),\n    hello && hello.pen === false ? el('div', { class: 'small', style: 'color:#fcd34d' }, 'Перо в этой Windows недоступно — работает мышь.') : null,\n    el('h3', null, 'Пальцы'),\n    swRow('Рисовать пальцем', 'Выключите, если рисуете стилусом: тогда палец только двигает и приближает', cfg.finger, (v) => { cfg.finger = v; save(); }),\n    el('div', { class: 'row' }, el('span', { class: 'grow' }, 'Нажим пальцем'), seg([['speed', 'По скорости'], ['const', 'Постоянный']], cfg.fingerPressure, (v) => { cfg.fingerPressure = v; save(); })),\n    el('h3', null, 'Линия'),\n    rangeRow('Жёсткость нажима', 0.4, 2.5, 0.05, cfg.curve, (v) => (v < 0.9 ? 'мягче' : v > 1.1 ? 'жёстче' : 'как есть') + ` (${v.toFixed(2)})`, (v) => { cfg.curve = v; save(); }),\n    rangeRow('Сглаживание', 0, 0.85, 0.05, cfg.smooth, (v) => (v === 0 ? 'выкл' : Math.round(v * 100) + '%'), (v) => { cfg.smooth = v; save(); }),\n    el('h3', null, 'Экран'),\n    hello && !hello.preview ? el('div', { class: 'small', style: 'color:#fcd34d' }, 'Показ экрана выключен на компьютере.') : null,\n    swRow('Показывать экран ПК', 'Видно, что под пером. Без него — сетка и ваш след', cfg.preview, (v) => { cfg.preview = v; save(); frames.length = 0; dirty = true; pushView(true); }),\n    rangeRow('Качество картинки', 0.3, 0.85, 0.05, cfg.quality, (v) => Math.round(v * 100) + '%', (v) => { cfg.quality = v; save(); pushView(true); }),\n    swRow('След пера на телефоне', 'Линия появляется сразу, пока картинка с ПК догоняет', cfg.ink, (v) => { cfg.ink = v; save(); if (!v) inkCtx.clearRect(0, 0, SW, SH); }),\n    el('h3', null, 'Удобство'),\n    el('div', { class: 'row' }, el('span', { class: 'grow' }, 'Панель'), seg([['left', 'Слева'], ['right', 'Справа']], cfg.side, (v) => { cfg.side = v; save(); applySide(); })),\n    swRow('Вибрация', null, cfg.haptic, (v) => { cfg.haptic = v; save(); }),\n    el('div', { class: 'seg' }, full, help),\n    el('button', { class: 'btn acc' }, 'Готово'));\n  full.onclick = () => { (document.documentElement.requestFullscreen?.() || Promise.resolve()).catch(() => toast('Браузер не разрешил полный экран — добавьте страницу на главный экран')); };\n  help.onclick = () => { close(); showHelp(); };\n  const sheet = el('div', { class: 'sheet' }, box);\n  const close = () => sheet.remove();\n  box.lastChild.onclick = close;\n  sheet.onclick = (e) => { if (e.target === sheet) close(); };\n  document.body.append(sheet);\n}\nfunction showHelp() {\n  const box = el('div', null, el('h2', null, 'Как рисовать'),\n    el('div', { class: 'help' },\n      el('div', null, '✒\ufe0f Стилус — с нажимом и наклоном; кнопка стилуса и обратный конец работают как у настоящего планшета.'),\n      el('div', null, '☝\ufe0f Один палец — рисует (можно выключить). Два пальца — приблизить и сдвинуть. ⤢ — вернуть всю область.'),\n      el('div', null, '✌\ufe0f Касание двумя пальцами — «Отменить», тремя — «Вернуть».'),\n      el('div', null, '✋ Кнопки «Рука», «Пипетка», Ctrl, Shift — нажмите, чтобы держать, ещё раз — отпустить.'),\n      el('div', null, '\ud83d\udda5 Программу (Photoshop, Krita…) выбирают на ПК — от неё зависят кнопки панели.'),\n      el('div', null, '\ud83d\udccc Добавьте страницу на главный экран — откроется без адресной строки, на весь экран.')),\n    el('button', { class: 'btn acc' }, 'Понятно'));\n  const sheet = el('div', { class: 'sheet' }, box);\n  box.lastChild.onclick = () => { sheet.remove(); cfg.help = false; save(); };\n  document.body.append(sheet);\n}\n\nresize();\nconnect();\nif (cfg.help) setTimeout(showHelp, 400);\n</script>\n</body>\n</html>", "text/html; charset=utf-8")));
		g.MapGet474("/manifest.webmanifest", (Func<string, IResult>)((string key) => Results.Text(JsonSerializer.Serialize(new
		{
			name = "Планшет " + Environment.MachineName,
			short_name = "Планшет ПК",
			start_url = "/t/" + key + "/",
			scope = "/t/" + key + "/",
			display = "fullscreen",
			orientation = "any",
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
		if (Enumerable.Count(_clients.Values, (Client client) => client.Dev.Id == d.Id) >= 3)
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
		_clients[c.Id] = c;
		Resolve(c);
		Changed();
		byte[] buf = new byte[32768];
		try
		{
			try
			{
				await Hello(c);
				await SendTarget(c);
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
						if (ms.Length > 262144)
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
							Log.Error("Планшет: команда", ex2);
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
			c.Preview = false;
			_clients.TryRemove(c.Id, out Client _);
			Release(c);
			DropScreen(c);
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
			lock (_gate)
			{
				SaveCore();
			}
			Changed();
		}
		return Results.Empty;
	}

	private void DropScreen(Client c)
	{
		if (c.Vdd >= 0)
		{
			try
			{
				displays.Remove(c.Vdd);
			}
			catch (Exception ex)
			{
				Log.Error("Планшет: убрать монитор", ex);
			}
			c.Vdd = -1;
			c.VddDevice = null;
		}
	}

	public async Task<object> InstallDisplayDriver()
	{
		await displays.Install();
		await HelloAll();
		Changed();
		return State();
	}

	private void Release(Client c)
	{
		if (c.Contact)
		{
			_pen.Post(new PenInjector.Sample(PenInjector.Kind.Leave, c.Rect.X, c.Rect.Y, 0.0, 0, 0, Eraser: false, Barrel: false, c.Mouse));
		}
		c.Contact = false;
		lock (c.Held)
		{
			foreach (string id in c.Held)
			{
				TabletAction a = FindAction(id);
				if ((object)a != null)
				{
					KeysUp(a.Keys);
				}
			}
			c.Held.Clear();
		}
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

	private Task Hello(Client c)
	{
		Preset p = Current;
		return Send(c, new
		{
			t = "hello",
			pc = Environment.MachineName,
			device = c.Dev.Name,
			preset = new
			{
				id = p.Id,
				name = p.Name,
				eraserKeys = (p.EraserOn != null)
			},
			actions = p.Actions.Select((TabletAction a) => new
			{
				id = a.Id,
				label = a.Label,
				icon = a.Icon,
				hold = a.Hold
			}),
			buttons = _buttons.Select((TabletAction b) => new
			{
				id = "u:" + b.Id,
				label = b.Label,
				icon = b.Icon,
				hold = b.Hold
			}),
			preview = _allowPreview,
			pen = _pen.PenAvailable,
			vdd = displays.Status(),
			monitors = from m in RemoteControl.Monitors()
				select new
				{
					index = m.Index,
					name = m.Name,
					w = m.W,
					h = m.H,
					primary = m.Primary
				}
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

	private TabletAction? FindAction(string id)
	{
		if (!id.StartsWith("u:"))
		{
			return Current.Actions.FirstOrDefault((TabletAction a) => a.Id == id);
		}
		return _buttons.FirstOrDefault((TabletAction b) =>
		{
			string id2 = b.Id;
			string text = id;
			return id2 == text.Substring(2, text.Length - 2);
		});
	}

	private static void Tap(string keys)
	{
		RemoteControl.Combo(keys);
	}

	private static void KeysDown(string keys)
	{
		int[] array = InputSim.ParseCombo(keys);
		foreach (int vk in array)
		{
			InputSim.Key(vk, down: true);
		}
	}

	private static void KeysUp(string keys)
	{
		int[] vks = InputSim.ParseCombo(keys);
		for (int i = vks.Length - 1; i >= 0; i--)
		{
			InputSim.Key(vks[i], down: false);
		}
	}

	private async Task Handle(Client c, JsonObject m)
	{
		switch (S(m, "t") ?? "")
		{
		case "ping":
			await Send(c, new
			{
				t = "pong",
				n = D(m, "n")
			});
			break;
		case "p":
		{
			if (!(m["e"] is JsonArray arr))
			{
				break;
			}
			Area r = c.Rect;
			if (r.W <= 0 || r.H <= 0)
			{
				break;
			}
			foreach (JsonNode node in arr.Take(400))
			{
				if (!(node is JsonArray { Count: >=3 } e))
				{
					continue;
				}
				PenInjector.Kind kind = (PenInjector.Kind)Math.Clamp(Num(e, 0), 0.0, 4.0);
				double x = Math.Clamp(Num(e, 1), 0.0, 1.0);
				double y = Math.Clamp(Num(e, 2), 0.0, 1.0);
				double pr = Math.Clamp(Num(e, 3), 0.0, 1.0);
				int flags = (int)Num(e, 6);
				int px = r.X + (int)Math.Round(x * (double)(r.W - 1));
				int py = r.Y + (int)Math.Round(y * (double)(r.H - 1));
				_pen.Post(new PenInjector.Sample(kind, px, py, pr, (int)Num(e, 4), (int)Num(e, 5), (flags & 1) != 0, (flags & 2) != 0, c.Mouse));
				bool flag;
				switch (kind)
				{
				case PenInjector.Kind.Down:
					c.Contact = true;
					lock (_gate)
					{
						c.Dev.Sent++;
					}
					continue;
				case PenInjector.Kind.Hover:
				case PenInjector.Kind.Up:
				case PenInjector.Kind.Leave:
					flag = true;
					break;
				default:
					flag = false;
					break;
				}
				if (flag)
				{
					c.Contact = false;
				}
			}
			c.LastInput = Now();
			break;
		}
		case "act":
		{
			string id = S(m, "id") ?? "";
			TabletAction a = FindAction(id) ?? throw new ApiException("Этой кнопки больше нет — обновите страницу");
			if (a.Hold)
			{
				bool? flag2 = B(m, "down");
				if (flag2.HasValue)
				{
					bool down = flag2 == true;
					lock (c.Held)
					{
						if (down && c.Held.Add(id))
						{
							KeysDown(a.Keys);
						}
						else if (!down && c.Held.Remove(id))
						{
							KeysUp(a.Keys);
						}
						break;
					}
				}
			}
			Tap(a.Keys);
			break;
		}
		case "eraser":
		{
			Preset p = Current;
			if (p.EraserOn != null)
			{
				Tap((B(m, "on") == true) ? p.EraserOn : p.EraserOff);
			}
			break;
		}
		case "cfg":
		{
			string mode = S(m, "mode");
			if (mode != null)
			{
				c.Mouse = mode == "mouse";
			}
			double? num = D(m, "sw");
			if (num.HasValue)
			{
				double sw = num.GetValueOrDefault();
				num = D(m, "sh");
				if (num.HasValue)
				{
					double sh = num.GetValueOrDefault();
					c.ScreenW = (int)Math.Clamp(sw, 0.0, 8192.0);
					c.ScreenH = (int)Math.Clamp(sh, 0.0, 8192.0);
				}
			}
			string target = S(m, "target");
			switch (target)
			{
			default:
				if (!target.StartsWith("mon:"))
				{
					break;
				}
				goto case "win";
			case "win":
			case "new":
				c.Target = target;
				break;
			case null:
				break;
			}
			if (c.Contact)
			{
				Release(c);
			}
			if (c.Target == "new" && c.VddDevice == null)
			{
				try
				{
					VirtualDisplays.Display d = await displays.Add(c.ScreenW, c.ScreenH);
					c.Vdd = d.Index;
					c.VddDevice = d.Device;
				}
				catch (ApiException ex)
				{
					c.Target = "mon:-1";
					Resolve(c);
					await SendTarget(c);
					await Send(c, new
					{
						t = "err",
						msg = ex.Message
					});
					break;
				}
			}
			else if (c.Target != "new")
			{
				DropScreen(c);
			}
			Resolve(c);
			await SendTarget(c);
			Changed();
			break;
		}
		case "view":
		{
			bool on = B(m, "on") == true && _allowPreview;
			c.V0 = Math.Clamp(D(m, "x0").GetValueOrDefault(), 0.0, 1.0);
			c.V1 = Math.Clamp(D(m, "y0").GetValueOrDefault(), 0.0, 1.0);
			c.V2 = Math.Clamp(D(m, "x1") ?? 1.0, c.V0 + 0.001, 1.0);
			c.V3 = Math.Clamp(D(m, "y1") ?? 1.0, c.V1 + 0.001, 1.0);
			double? num = D(m, "w");
			if (num.HasValue)
			{
				double w = num.GetValueOrDefault();
				c.PreviewW = (int)Math.Clamp(w, 240.0, 2400.0);
			}
			num = D(m, "q");
			if (num.HasValue)
			{
				double q = num.GetValueOrDefault();
				c.Quality = Math.Clamp(q, 0.2, 0.9);
			}
			bool was = c.Preview;
			c.Preview = on;
			c.Ack = true;
			if (on && !was)
			{
				Task.Run(() => PreviewLoop(c));
			}
			break;
		}
		case "ack":
			c.Ack = true;
			break;
		default:
			throw new ApiException("Неизвестная команда");
		}
	}

	private static double Num(JsonArray a, int i)
	{
		if (i >= a.Count || !(a[i] is JsonValue v) || !v.TryGetValue<double>(out var d) || !double.IsFinite(d))
		{
			return 0.0;
		}
		return d;
	}

	private bool Resolve(Client c)
	{
		long hwnd = 0L;
		Area rect;
		string label;
		if (c.Target == "new" && c.VddDevice != null)
		{
			(int, int, int, int)? tuple = VirtualDisplays.Rect(c.VddDevice);
			if (tuple.HasValue)
			{
				(int, int, int, int) vr = tuple.GetValueOrDefault();
				rect = new Area(vr.Item1, vr.Item2, vr.Item3, vr.Item4);
				label = "Экран телефона";
				goto IL_0123;
			}
		}
		if (c.Target == "win")
		{
			Win? w = ForegroundWindow();
			if (!w.HasValue)
			{
				if (c.Rect.W > 0 && c.WinHwnd != 0L)
				{
					return false;
				}
				(rect, label) = Monitor(-1);
			}
			else
			{
				rect = w.Value.Rect;
				label = w.Value.Title;
				hwnd = w.Value.Hwnd;
			}
		}
		else
		{
			int idx = (int.TryParse(c.Target.AsSpan(4), out var i) ? i : (-1));
			(rect, label) = Monitor(idx);
		}
		goto IL_0123;
		IL_0123:
		if (rect == c.Rect && label == c.Label)
		{
			return false;
		}
		c.Rect = rect;
		c.Label = label;
		c.WinHwnd = hwnd;
		return true;
	}

	private static (Area Rect, string Label) Monitor(int index)
	{
		List<RemoteControl.Monitor> list = RemoteControl.Monitors();
		if (list.Count == 0)
		{
			return (Rect: new Area(0, 0, 1920, 1080), Label: "Экран");
		}
		RemoteControl.Monitor m = ((index >= 0 && index < list.Count) ? list[index] : (list.FirstOrDefault((RemoteControl.Monitor o) => o.Primary) ?? list[0]));
		return (Rect: new Area(m.X, m.Y, m.W, m.H), Label: (list.Count > 1) ? m.Name : "Весь экран");
	}

	private Task SendTarget(Client c)
	{
		return Send(c, new
		{
			t = "target",
			kind = c.Target,
			w = c.Rect.W,
			h = c.Rect.H,
			label = c.Label,
			mode = (c.Mouse ? "mouse" : "pen")
		});
	}

	private async Task Track()
	{
		if (_clients.IsEmpty || Interlocked.Exchange(ref _tracking, 1) == 1)
		{
			return;
		}
		try
		{
			string err = _pen.PenError;
			bool drawingChanged = false;
			foreach (Client c in _clients.Values)
			{
				if (!c.Contact && Now() - c.LastInput > 250 && Resolve(c))
				{
					await SendTarget(c);
				}
				bool drawing = Now() - c.LastInput < 1500;
				if (drawing != c.WasDrawing)
				{
					c.WasDrawing = drawing;
					drawingChanged = true;
				}
				if (err != c.LastPenError)
				{
					c.LastPenError = err;
					if (err != null)
					{
						await Send(c, new
						{
							t = "warn",
							msg = err
						});
					}
					drawingChanged = true;
				}
			}
			if (drawingChanged)
			{
				Changed();
			}
		}
		catch (Exception ex)
		{
			Log.Error("Планшет: слежение за областью", ex);
		}
		finally
		{
			Volatile.Write(ref _tracking, 0);
		}
	}

	private async Task PreviewLoop(Client c)
	{
		CancellationToken ct = c.Cts.Token;
		long waitSince = 0L;
		try
		{
			while (c.Preview && !ct.IsCancellationRequested && c.Ws.State == WebSocketState.Open && _allowPreview)
			{
				if (!c.Ack && Environment.TickCount64 - waitSince < 2000)
				{
					await Task.Delay(10, ct);
					continue;
				}
				long started = Environment.TickCount64;
				Area r = c.Rect;
				double v0 = c.V0;
				double v1 = c.V1;
				double v2 = c.V2;
				double v3 = c.V3;
				int x = r.X + (int)Math.Floor(v0 * (double)r.W);
				int y = r.Y + (int)Math.Floor(v1 * (double)r.H);
				int w = Math.Max(8, (int)Math.Ceiling((v2 - v0) * (double)r.W));
				int h = Math.Max(8, (int)Math.Ceiling((v3 - v1) * (double)r.H));
				w = Math.Min(w, r.X + r.W - x);
				h = Math.Min(h, r.Y + r.H - y);
				if (w < 8 || h < 8)
				{
					await Task.Delay(200, ct);
					continue;
				}
				byte[] jpg;
				try
				{
					jpg = await RemoteControl.Frame(new RemoteControl.Monitor(0, "", x, y, w, h, Primary: false), c.PreviewW, c.Quality);
				}
				catch (Exception ex)
				{
					Log.Error("Планшет: снимок экрана", ex);
					await Task.Delay(1000, ct);
					continue;
				}
				(int X, int Y) tuple = RemoteControl.CursorPos();
				int cx = tuple.X;
				int cy = tuple.Y;
				bool inside = cx >= r.X && cx < r.X + r.W && cy >= r.Y && cy < r.Y + r.H;
				await Send(c, new
				{
					t = "frame",
					x0 = (double)(x - r.X) / (double)r.W,
					y0 = (double)(y - r.Y) / (double)r.H,
					x1 = (double)(x + w - r.X) / (double)r.W,
					y1 = (double)(y + h - r.Y) / (double)r.H,
					rw = r.W,
					rh = r.H,
					cx = (inside ? new double?((double)(cx - r.X) / (double)r.W) : ((double?)null)),
					cy = (inside ? new double?((double)(cy - r.Y) / (double)r.H) : ((double?)null))
				});
				c.Ack = false;
				waitSince = Environment.TickCount64;
				await SendRaw(c, jpg, WebSocketMessageType.Binary);
				long spent = Environment.TickCount64 - started;
				int period = ((c.Target == "new") ? 33 : 66);
				if (spent < period)
				{
					await Task.Delay((int)(period - spent), ct);
				}
			}
		}
		catch (OperationCanceledException)
		{
		}
		catch (Exception ex3)
		{
			Log.Error("Планшет: предпросмотр", ex3);
		}
	}

	private static Win? ForegroundWindow()
	{
		nint h = GetForegroundWindow();
		if (h == 0 || IsIconic(h))
		{
			return null;
		}
		StringBuilder cls = new StringBuilder(64);
		GetClassNameW(h, cls, 64);
		bool flag;
		switch (cls.ToString())
		{
		case "Progman":
		case "WorkerW":
		case "Shell_TrayWnd":
		case "Shell_SecondaryTrayWnd":
		case "Windows.UI.Core.CoreWindow":
		case "XamlExplorerHostIslandWindow":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (flag)
		{
			return null;
		}
		if (DwmGetWindowAttribute(h, 9, out var r, Marshal.SizeOf<RectI>()) != 0)
		{
			return null;
		}
		if (r.R - r.L < 50 || r.B - r.T < 50)
		{
			return null;
		}
		StringBuilder title = new StringBuilder(256);
		GetWindowTextW(h, title, 256);
		string t = title.ToString().Trim();
		long hwnd = h;
		Area rect = new Area(r.L, r.T, r.R - r.L, r.B - r.T);
		string title2;
		if (t.Length != 0)
		{
			title2 = ((t.Length > 60) ? (t.Substring(0, 60) + "…") : t);
		}
		else
		{
			title2 = "Активное окно";
		}
		return new Win(hwnd, rect, title2);
	}

	[DllImport("user32.dll", ExactSpelling = true)]
	private static extern nint GetForegroundWindow();

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static bool IsIconic(nint hwnd)
	{
		int __retVal_native = __PInvoke(hwnd);
		return __retVal_native != 0;
		[DllImport("user32.dll", EntryPoint = "IsIconic", ExactSpelling = true)]
		static extern int __PInvoke(nint __hwnd_native);
	}

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern int GetClassNameW(nint hwnd, StringBuilder name, int max);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern int GetWindowTextW(nint hwnd, StringBuilder text, int max);

	[DllImport("dwmapi.dll")]
	private static extern int DwmGetWindowAttribute(nint hwnd, int attr, out RectI value, int size);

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
					double r = 168.0 + 68.0 * k;
					double g = 85.0 + -13.0 * k;
					double b = 247.0 + -94.0 * k;
					Over(Rect(fx, fy, s * 0.16, s * 0.22, s * 0.84, s * 0.78, s * 0.07), 255.0, 255.0, 255.0);
					Over(Rect(fx, fy, s * 0.21, s * 0.27, s * 0.79, s * 0.73, s * 0.04), 43.0, 29.0, 74.0);
					Over(Seg(fx, fy, s * 0.3, s * 0.62, s * 0.52, s * 0.44, s * 0.025), 244.0, 114.0, 182.0);
					Over(Seg(fx, fy, s * 0.52, s * 0.44, s * 0.64, s * 0.52, s * 0.025), 244.0, 114.0, 182.0);
					Over(Seg(fx, fy, s * 0.62, s * 0.64, s * 0.86, s * 0.16, s * 0.045), 255.0, 255.0, 255.0);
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
			return Math.Clamp(0.5 - (Math.Sqrt((num - cx) * (num - cx) + (num5 - cy) * (num5 - cy)) - num3), 0.0, 1.0);
		}
		static double Seg(double num, double num2, double ax, double ay, double bx, double by, double num3)
		{
			double dx = bx - ax;
			double dy = by - ay;
			double t = Math.Clamp(((num - ax) * dx + (num2 - ay) * dy) / (dx * dx + dy * dy), 0.0, 1.0);
			double qx = ax + t * dx - num;
			double qy = ay + t * dy - num2;
			return Math.Clamp(0.5 - (Math.Sqrt(qx * qx + qy * qy) - num3), 0.0, 1.0);
		}
	}
}
