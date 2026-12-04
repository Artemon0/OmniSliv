using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Generated;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OmniDesk.Core;

namespace OmniDesk.Services.PhoneCam;

public sealed class PhoneCamService(AppPaths paths, SettingsService settings, SecretStore secrets, EventHub hub, ShareService share) : IHostedService
{
	private sealed class Phone(WebSocket ws, string device, string ip)
	{
		public WebSocket Ws { get; } = ws;

		public string Device { get; } = device;

		public string Ip { get; } = ip;

		public long Since { get; } = Now();

		public SemaphoreSlim SendLock { get; } = new SemaphoreSlim(1, 1);

		public CancellationTokenSource Cts { get; } = new CancellationTokenSource();

		public JsonObject Info { get; set; } = new JsonObject();

		public async Task Send(string text)
		{
			if (Ws.State != WebSocketState.Open)
			{
				return;
			}
			await SendLock.WaitAsync();
			try
			{
				await Ws.SendAsync(Encoding.UTF8.GetBytes(text), WebSocketMessageType.Text, endOfMessage: true, CancellationToken.None);
			}
			catch
			{
			}
			finally
			{
				SendLock.Release();
			}
		}

		public Task SendJson(object o)
		{
			return Send(JsonSerializer.Serialize(o, Json.Options));
		}
	}

	private sealed record Frame(byte[] Data, long Seq, int Width, int Height, long At);

	private sealed class Fails
	{
		public int Count;

		public long WindowStart;

		public long BlockedUntil;
	}

	public sealed record ConfigBody(bool? Enabled = null, int? Port = null, string? Ip = null, string? Fit = null, bool? Vcam = null, string? Name = null);

	private const int DefaultHttpPort = 48090;

	private const int MaxFrameBytes = 6291456;

	private const string KeySecret = "phonecam.key";

	private readonly object _gate = new object();

	private readonly SemaphoreSlim _lifecycle = new SemaphoreSlim(1, 1);

	private readonly VirtualCamera _vcam = new VirtualCamera();

	private readonly FrameConverter _converter = new FrameConverter();

	private readonly Channel<Frame> _toCamera = Channel.CreateBounded<Frame>(new BoundedChannelOptions(1)
	{
		FullMode = BoundedChannelFullMode.DropOldest,
		SingleReader = true
	});

	private readonly ConcurrentDictionary<string, Fails> _fails = new ConcurrentDictionary<string, Fails>();

	private LocalCa? _ca;

	private WebApplication? _app;

	private Phone? _phone;

	private Frame? _frame;

	private TaskCompletionSource _frameSignal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

	private Timer? _timer;

	private CancellationTokenSource _cts = new CancellationTokenSource();

	private string? _error;

	private bool? _firewall;

	private int _httpPort;

	private int _httpsPort;

	private string _key = "";

	private string? _vcamState;

	private VirtualCamera.Consumer _consumer;

	private int _previewers;

	private bool _enabled;

	private int _wantPort = 48090;

	private string _ip = "";

	private bool _cover;

	private bool _vcamOn = true;

	private string _name = "OmniDesk Phone Cam";

	private bool _torch;

	private double _zoom;

	private long _frames;

	private long _bytes;

	private long _secFrames;

	private long _secBytes;

	private long _converted;

	private long _dropped;

	private double _fps;

	private double _kbps;

	private double _encodeMs;

	private double _rttMs;

	private double _decodeMs;

	private double _phoneFps;

	private long _statsAt = Now();

	private string _vcamName = "";

	public int GatewayPort
	{
		get
		{
			if (_app != null)
			{
				return _httpPort;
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
		_ca = new LocalCa(paths.Sub("phonecam"));
		_key = secrets.Get("phonecam.key") ?? "";
		if (_key.Length < 16)
		{
			_key = NewKey();
			secrets.Set("phonecam.key", _key);
		}
		ApplySettings();
		settings.Changed += (JsonObject snapshot) =>
		{
			bool enabled = _enabled;
			int wantPort = _wantPort;
			bool vcamOn = _vcamOn;
			string name = _name;
			bool flag = vcamOn;
			int num = wantPort;
			bool flag2 = enabled;
			ApplySettings();
			if (flag2 != _enabled || (num != _wantPort && _enabled))
			{
				Task.Run((Func<Task?>)Sync);
			}
			else if (flag != _vcamOn || name != _name)
			{
				Task.Run((Action)SyncCamera);
			}
		};
		VirtualCamera.CleanupStale();
		_vcamState = VirtualCamera.InstallState();
		Task.Run((Func<Task?>)CameraLoop);
		_timer = new Timer((object? _) =>
		{
			Tick();
		}, null, 1000, 1000);
		if (_enabled)
		{
			Task.Run((Func<Task?>)Sync);
		}
		return Task.CompletedTask;
	}

	public async Task StopAsync(CancellationToken ct)
	{
		_timer?.Dispose();
		_cts.Cancel();
		await _lifecycle.WaitAsync(CancellationToken.None);
		try
		{
			await StopServer();
		}
		finally
		{
			_lifecycle.Release();
		}
		_vcam.Dispose();
	}

	private void ApplySettings()
	{
		JsonObject c = settings.At("phoneCam") as JsonObject;
		_enabled = c.Bool("enabled");
		_wantPort = (int)Math.Clamp(c.Long("port") ?? 48090, 1024L, 65000L);
		_ip = c.Str("ip") ?? "";
		_cover = c.Str("fit") == "cover";
		_vcamOn = c.Bool("vcam", def: true);
		string name = (c.Str("name") ?? "").Trim();
		int length = name.Length;
		_name = ((length > 0 && length <= 60) ? name : "OmniDesk Phone Cam");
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
			Log.Error("Вебка с телефона: запуск", ex);
		}
		finally
		{
			_lifecycle.Release();
		}
		SyncCamera();
	}

	private void SyncCamera()
	{
		_vcamState = VirtualCamera.InstallState();
		bool want = _enabled && _vcamOn && _vcamState == "ready";
		if (want && _vcam.Active && _vcamName != _name)
		{
			_vcam.Stop();
		}
		if (want && !_vcam.Active)
		{
			_vcam.Start(_name);
			_vcamName = _name;
		}
		else if (!want && _vcam.Active)
		{
			_vcam.Stop();
		}
		Changed();
	}

	private async Task StartServer()
	{
		_error = null;
		List<string> ips = (from a in share.Addresses()
			select a.Ip).ToList();
		X509Certificate2 cert = _ca.Server(ips);
		Exception last = null;
		for (int p = _wantPort; p < _wantPort + 10 && p < 65535; p += 2)
		{
			try
			{
				_app = await Launch(p, p + 1, cert);
				_httpPort = p;
				_httpsPort = p + 1;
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
			throw new ApiException($"Порты {_wantPort}–{_wantPort + 9} заняты: {last?.Message}");
		}
		if (_httpPort != _wantPort)
		{
			_error = $"Порт {_wantPort} занят — сервер на {_httpPort}. Отсканируйте QR заново.";
		}
		_firewall = await ShareService.HasFirewallRule();
		Log.Info($"Вебка с телефона: сервер http:{_httpPort} https:{_httpsPort}");
	}

	private async Task StopServer()
	{
		WebApplication app = _app;
		_app = null;
		_phone?.Cts.Cancel();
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
			Log.Info("Вебка с телефона: сервер остановлен");
		}
	}

	private static string NewKey()
	{
		return Convert.ToBase64String(RandomNumberGenerator.GetBytes(16)).Replace('+', '-').Replace('/', '_')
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

	private JsonObject PhoneSettings()
	{
		JsonObject p = settings.At("phoneCam.phone") as JsonObject;
		int res = (int)(p.Long("res") ?? 720);
		int fps = (int)(p.Long("fps") ?? 30);
		double quality = 0.7;
		if (p?["quality"] is JsonValue qv && qv.TryGetValue<double>(out var q))
		{
			quality = q;
		}
		JsonObject jsonObject = new JsonObject();
		jsonObject["facing"] = ((p.Str("facing") == "user") ? "user" : "environment");
		jsonObject["deviceId"] = p.Str("deviceId") ?? "";
		JsonObject jsonObject2 = jsonObject;
		bool flag;
		switch (res)
		{
		case 360:
		case 480:
		case 720:
		case 1080:
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		jsonObject2["res"] = (flag ? res : 720);
		JsonObject jsonObject3 = jsonObject;
		bool flag2;
		switch (fps)
		{
		case 10:
		case 15:
		case 20:
		case 24:
		case 30:
			flag2 = true;
			break;
		default:
			flag2 = false;
			break;
		}
		jsonObject3["fps"] = (flag2 ? fps : 30);
		jsonObject["quality"] = Math.Round(Math.Clamp(quality, 0.3, 0.95), 2);
		jsonObject["mirror"] = p.Bool("mirror");
		jsonObject["torch"] = _torch;
		jsonObject["zoom"] = _zoom;
		return jsonObject;
	}

	public object State()
	{
		string host = Host();
		Phone ph = _phone;
		return new
		{
			enabled = _enabled,
			running = (_app != null),
			error = _error,
			httpPort = _httpPort,
			httpsPort = _httpsPort,
			wantPort = _wantPort,
			ip = ((_app == null) ? null : host),
			chosenIp = _ip,
			addresses = share.Addresses(),
			firewall = _firewall,
			url = ((_app == null || host == null) ? null : $"http://{host}:{_httpPort}/c/{_key}/"),
			secureUrl = ((_app == null || host == null) ? null : $"https://{host}:{_httpsPort}/c/{_key}/"),
			caUrl = ((_app == null || host == null) ? null : $"http://{host}:{_httpPort}/ca.crt"),
			fingerprint = _ca?.Fingerprint,
			fit = (_cover ? "cover" : "contain"),
			phone = ((ph == null) ? null : new
			{
				device = ph.Device,
				ip = ph.Ip,
				since = ph.Since,
				info = ph.Info
			}),
			settings = PhoneSettings(),
			vcam = new
			{
				enabled = _vcamOn,
				name = _name,
				state = _vcamState,
				active = _vcam.Active,
				error = _vcam.Error,
				consumer = _consumer.Active,
				width = _consumer.Width,
				height = _consumer.Height,
				fps = _consumer.Fps,
				status = _consumer.Status,
				dir = VirtualCamera.InstallDir,
				mode = VirtualCamera.Mode
			},
			stats = Stats()
		};
	}

	private object Stats()
	{
		return new
		{
			fps = Math.Round(_fps, 1),
			kbps = Math.Round(_kbps),
			encodeMs = Math.Round(_encodeMs),
			rttMs = Math.Round(_rttMs),
			decodeMs = Math.Round(_decodeMs, 1),
			latencyMs = ((_phone == null) ? 0.0 : Math.Round(_encodeMs + _rttMs / 2.0 + _decodeMs)),
			phoneFps = Math.Round(_phoneFps, 1),
			frames = _frames,
			converted = _converted,
			dropped = _dropped,
			width = (_frame?.Width ?? 0),
			height = (_frame?.Height ?? 0),
			consumer = _consumer.Active
		};
	}

	private void Changed()
	{
		hub.Publish("phonecam.state", State());
	}

	private void Tick()
	{
		try
		{
			long now = Now();
			double dt = (double)Math.Max(1L, now - _statsAt) / 1000.0;
			_statsAt = now;
			_fps = (double)Interlocked.Exchange(ref _secFrames, 0L) / dt;
			_kbps = (double)(Interlocked.Exchange(ref _secBytes, 0L) * 8) / 1000.0 / dt;
			VirtualCamera.Consumer prev = _consumer;
			_consumer = ((_enabled || _vcam.Active) ? _vcam.Poll() : default(VirtualCamera.Consumer));
			if (prev.Active != _consumer.Active || prev.Width != _consumer.Width || prev.Height != _consumer.Height || prev.Status != _consumer.Status)
			{
				Changed();
				_phone?.SendJson(new
				{
					t = "watch",
					active = _consumer.Active,
					width = _consumer.Width,
					height = _consumer.Height
				});
			}
			if (_phone != null || _consumer.Active)
			{
				hub.Publish("phonecam.stats", Stats());
			}
		}
		catch (Exception ex)
		{
			Log.Error("Вебка с телефона: таймер", ex);
		}
	}

	public object Configure(ConfigBody b)
	{
		JsonObject o = new JsonObject();
		bool? enabled = b.Enabled;
		if (enabled.HasValue)
		{
			bool en = enabled == true;
			o["enabled"] = en;
		}
		int? port = b.Port;
		if (port.HasValue)
		{
			int port2 = port.GetValueOrDefault();
			o["port"] = Math.Clamp(port2, 1024, 65000);
		}
		if (b.Ip != null)
		{
			o["ip"] = b.Ip;
		}
		string fit = b.Fit;
		if ((fit == "cover" || fit == "contain") ? true : false)
		{
			o["fit"] = b.Fit;
		}
		enabled = b.Vcam;
		if (enabled.HasValue)
		{
			bool v = enabled == true;
			o["vcam"] = v;
		}
		if (b.Name != null)
		{
			string n = b.Name.Trim();
			int length = n.Length;
			if ((length > 60 || length == 0) ? true : false)
			{
				throw new ApiException("Имя камеры — от 1 до 60 символов");
			}
			o["name"] = n;
		}
		settings.Patch(new JsonObject { ["phoneCam"] = o });
		ApplySettings();
		return State();
	}

	public object SetPhone(JsonObject patch)
	{
		JsonObject save = new JsonObject();
		string facing = default;
		int r = default;
		int f = default;
		foreach (var (k, v) in patch)
		{
			switch (k)
			{
			case "facing":
			{
				bool flag = v is JsonValue fcv && fcv.TryGetValue<string>(out facing);
				bool flag2 = flag;
				if (flag2)
				{
					bool flag3 = ((facing == "user" || facing == "environment") ? true : false);
					flag2 = flag3;
				}
				if (flag2)
				{
					save["facing"] = facing;
					save["deviceId"] = "";
				}
				break;
			}
			case "deviceId":
			{
				if (v is JsonValue dv && dv.TryGetValue<string>(out string id) && id.Length <= 300)
				{
					save["deviceId"] = id;
				}
				break;
			}
			case "res":
			{
				bool flag4 = v is JsonValue rv && rv.TryGetValue<int>(out r);
				bool flag5 = flag4;
				if (flag5)
				{
					bool flag3;
					switch (r)
					{
					case 360:
					case 480:
					case 720:
					case 1080:
						flag3 = true;
						break;
					default:
						flag3 = false;
						break;
					}
					flag5 = flag3;
				}
				if (flag5)
				{
					save["res"] = r;
				}
				break;
			}
			case "fps":
			{
				bool flag6 = v is JsonValue fv && fv.TryGetValue<int>(out f);
				bool flag7 = flag6;
				if (flag7)
				{
					bool flag3;
					switch (f)
					{
					case 10:
					case 15:
					case 20:
					case 24:
					case 30:
						flag3 = true;
						break;
					default:
						flag3 = false;
						break;
					}
					flag7 = flag3;
				}
				if (flag7)
				{
					save["fps"] = f;
				}
				break;
			}
			case "quality":
			{
				if (v is JsonValue qv && qv.TryGetValue<double>(out var q))
				{
					save["quality"] = Math.Round(Math.Clamp(q, 0.3, 0.95), 2);
				}
				break;
			}
			case "mirror":
			{
				if (v is JsonValue mv && mv.TryGetValue<bool>(out var m))
				{
					save["mirror"] = m;
				}
				break;
			}
			case "torch":
			{
				if (v is JsonValue tv && tv.TryGetValue<bool>(out var t))
				{
					_torch = t;
				}
				break;
			}
			case "zoom":
			{
				if (v is JsonValue zv && zv.TryGetValue<double>(out var z))
				{
					_zoom = Math.Clamp(z, 0.0, 100.0);
				}
				break;
			}
			}
		}
		if (save.Count > 0)
		{
			settings.Patch(new JsonObject { ["phoneCam"] = new JsonObject { ["phone"] = save } });
		}
		_phone?.SendJson(new
		{
			t = "set",
			settings = PhoneSettings()
		});
		Changed();
		return State();
	}

	public object ResetLink()
	{
		_key = NewKey();
		secrets.Set("phonecam.key", _key);
		_phone?.Cts.Cancel();
		Changed();
		return State();
	}

	public async Task<object> InstallCamera()
	{
		await VirtualCamera.Install();
		SyncCamera();
		return State();
	}

	public async Task<object> UninstallCamera()
	{
		_vcam.Stop();
		await VirtualCamera.Uninstall();
		SyncCamera();
		return State();
	}

	public async Task<object> AllowFirewall()
	{
		await share.AllowFirewall();
		_firewall = await ShareService.HasFirewallRule();
		Changed();
		return State();
	}

	public async Task Preview(HttpContext ctx)
	{
		CancellationToken ct = ctx.RequestAborted;
		ctx.Response.ContentType = "multipart/x-mixed-replace; boundary=omniframe";
		ctx.Response.Headers.CacheControl = "no-store";
		Interlocked.Increment(ref _previewers);
		long sent = -1L;
		try
		{
			await ctx.Response.Body.FlushAsync(ct);
			while (!ct.IsCancellationRequested)
			{
				Task signal = _frameSignal.Task;
				Frame f = _frame;
				if (f == null || f.Seq == sent)
				{
					await Task.WhenAny(signal, Task.Delay(2000, ct));
					continue;
				}
				sent = f.Seq;
				byte[] head = Encoding.ASCII.GetBytes($"--omniframe\r\nContent-Type: image/jpeg\r\nContent-Length: {f.Data.Length}\r\n\r\n");
				await ctx.Response.Body.WriteAsync(head, ct);
				await ctx.Response.Body.WriteAsync(f.Data, ct);
				await ctx.Response.Body.WriteAsync("\r\n"u8.ToArray(), ct);
				await ctx.Response.Body.FlushAsync(ct);
				await Task.Delay(25, ct);
			}
		}
		catch (OperationCanceledException)
		{
		}
		catch (IOException)
		{
		}
		finally
		{
			Interlocked.Decrement(ref _previewers);
		}
	}

	public byte[]? Snapshot()
	{
		return _frame?.Data;
	}

	private async Task CameraLoop()
	{
		CancellationToken ct = _cts.Token;
		Stopwatch sw = new Stopwatch();
		try
		{
			await foreach (Frame f in _toCamera.Reader.ReadAllAsync(ct))
			{
				VirtualCamera.Consumer c = _consumer;
				if (!c.Active || c.Width < 2 || c.Height < 2)
				{
					continue;
				}
				try
				{
					sw.Restart();
					ReadOnlyMemory<byte> nv12 = await _converter.Convert(f.Data, f.Data.Length, c.Width, c.Height, _cover);
					if (_vcam.Write(nv12.Span, c.Width, c.Height))
					{
						Interlocked.Increment(ref _converted);
					}
					double ms = sw.Elapsed.TotalMilliseconds;
					_decodeMs = ((_decodeMs == 0.0) ? ms : (_decodeMs * 0.9 + ms * 0.1));
				}
				catch (Exception ex) when (!(ex is OperationCanceledException))
				{
					Interlocked.Increment(ref _dropped);
					if (_dropped % 100 == 1)
					{
						Log.Info("Вебка с телефона: кадр не разобран: " + ex.Message);
					}
				}
			}
		}
		catch (OperationCanceledException)
		{
		}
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
		if (b[0] != 10 && (b[0] != 172 || b[1] < 16 || b[1] > 31) && (b[0] != 192 || b[1] != 168) && (b[0] != 169 || b[1] != 254))
		{
			if (b[0] == 100 && b[1] >= 64)
			{
				return b[1] <= 127;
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
				Log.Info("Вебка с телефона: " + ip + " заблокирован на 10 минут (подбор ключа)");
			}
		}
	}

	private bool KeyOk(string key)
	{
		if (key.Length == _key.Length)
		{
			return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(key), Encoding.ASCII.GetBytes(_key));
		}
		return false;
	}

	private async Task<WebApplication> Launch(int httpPort, int httpsPort, X509Certificate2 cert)
	{
		WebApplicationBuilder b = WebApplication.CreateBuilder(new WebApplicationOptions
		{
			ContentRootPath = AppContext.BaseDirectory,
			ApplicationName = "OmniDesk.PhoneCam"
		});
		b.Logging.ClearProviders();
		b.WebHost.ConfigureKestrel((KestrelServerOptions k) =>
		{
			k.Listen(IPAddress.Any, httpPort);
			k.Listen(IPAddress.Any, httpsPort, (ListenOptions lo) =>
			{
				lo.UseHttps(cert);
			});
			k.AddServerHeader = false;
			k.Limits.MaxRequestBodySize = 65536L;
		});
		WebApplication app = b.Build();
		app.UseWebSockets(new WebSocketOptions
		{
			KeepAliveInterval = TimeSpan.FromSeconds(10L)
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
				await ctx.Response.WriteAsync("Too many attempts");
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
				catch (WebSocketException)
				{
				}
				catch (Exception ex3) when (!ctx.Response.HasStarted)
				{
					ctx.Response.StatusCode = ((ex3 is ApiException a) ? a.Status : 500);
					if (ctx.Response.StatusCode == 500)
					{
						Log.Error($"Вебка с телефона {ctx.Request.Method} {ctx.Request.Path}", ex3);
					}
					await ctx.Response.WriteAsJsonAsync(new
					{
						error = ex3.Message
					});
				}
			}
		});
		app.MapGet453("/", (Func<IResult>)(() => Results.Content("<!doctype html>\n<html lang=\"ru\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width, initial-scale=1\"><meta name=\"referrer\" content=\"no-referrer\">\n<title>OmniDesk</title>\n<style>body{margin:0;font:16px/1.5 system-ui,-apple-system,\"Segoe UI\",Roboto,sans-serif;background:#0e1016;color:#eef0f6;display:grid;place-items:center;min-height:100vh;padding:24px;box-sizing:border-box;text-align:center}\n.b{max-width:420px}.i{font-size:46px}p{color:#9aa1b2}</style></head>\n<body><div class=\"b\"><div class=\"i\">\ud83d\udcf7</div><h2>Ссылка устарела</h2><p>Откройте на компьютере OmniDesk → «Вебка с телефона» и отсканируйте QR-код заново.</p></div></body></html>", "text/html; charset=utf-8")));
		app.MapGet454("/ping", (Func<HttpContext, IResult>)((HttpContext ctx) =>
		{
			ctx.Response.Headers["Access-Control-Allow-Origin"] = "*";
			return Results.Text("ok");
		}));
		app.MapGet453("/ca.crt", (Func<IResult>)(() => Results.File(_ca.RootDer, "application/x-x509-ca-cert", "OmniDesk-CA.crt")));
		app.MapGet455("/c/{key}", (Func<string, HttpContext, IResult>)((string key, HttpContext ctx) =>
		{
			if (!KeyOk(key))
			{
				Fail(Remote(ctx));
				return Results.Content("<!doctype html>\n<html lang=\"ru\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width, initial-scale=1\"><meta name=\"referrer\" content=\"no-referrer\">\n<title>OmniDesk</title>\n<style>body{margin:0;font:16px/1.5 system-ui,-apple-system,\"Segoe UI\",Roboto,sans-serif;background:#0e1016;color:#eef0f6;display:grid;place-items:center;min-height:100vh;padding:24px;box-sizing:border-box;text-align:center}\n.b{max-width:420px}.i{font-size:46px}p{color:#9aa1b2}</style></head>\n<body><div class=\"b\"><div class=\"i\">\ud83d\udcf7</div><h2>Ссылка устарела</h2><p>Откройте на компьютере OmniDesk → «Вебка с телефона» и отсканируйте QR-код заново.</p></div></body></html>", "text/html; charset=utf-8", null, 401);
			}
			if (!ctx.Request.Path.Value.EndsWith('/'))
			{
				return Results.Redirect("/c/" + key + "/");
			}
			string content = "<!doctype html>\n<html lang=\"ru\">\n<head>\n<meta charset=\"utf-8\">\n<meta name=\"viewport\" content=\"width=device-width, initial-scale=1, viewport-fit=cover\">\n<meta name=\"color-scheme\" content=\"dark\">\n<meta name=\"referrer\" content=\"no-referrer\">\n<meta name=\"theme-color\" content=\"#000000\">\n<meta name=\"apple-mobile-web-app-capable\" content=\"yes\">\n<meta name=\"mobile-web-app-capable\" content=\"yes\">\n<meta name=\"apple-mobile-web-app-status-bar-style\" content=\"black-translucent\">\n<title>OmniDesk — вебка</title>\n<style>\n  :root { --bg:#0e1016; --panel:#171a23; --panel2:#232838; --text:#eef0f6; --dim:#9aa1b2; --accent:#7c5cff; --ok:#22c55e; --err:#ef4444; --warn:#f59e0b; --border:#2a2f3d; }\n  * { box-sizing:border-box; -webkit-tap-highlight-color:transparent; }\n  html, body { margin:0; height:100%; }\n  body { font:16px/1.45 system-ui,-apple-system,\"Segoe UI\",Roboto,sans-serif; background:var(--bg); color:var(--text); }\n  [hidden] { display:none !important; }\n  .btn { appearance:none; border:0; border-radius:14px; padding:13px 16px; font:inherit; font-weight:650; cursor:pointer; background:var(--panel2); color:var(--text);\n    text-decoration:none; display:inline-flex; align-items:center; justify-content:center; gap:8px; user-select:none; }\n  .btn:active { transform:scale(.97); }\n  .btn.pri { background:var(--accent); color:#fff; } .btn.big { width:100%; padding:17px; font-size:17px; }\n  svg { width:22px; height:22px; fill:none; stroke:currentColor; stroke-width:2; stroke-linecap:round; stroke-linejoin:round; flex:none; }\n\n  /* ---- инструкция (HTTP) ---- */\n  #guide { max-width:560px; margin:0 auto; padding:calc(18px + env(safe-area-inset-top)) 16px calc(32px + env(safe-area-inset-bottom)); display:flex; flex-direction:column; gap:12px; }\n  header { display:flex; align-items:center; gap:12px; }\n  .logo { width:42px; height:42px; border-radius:13px; background:linear-gradient(135deg,#7c5cff,#3ab0ff); display:grid; place-items:center; color:#fff; }\n  h1 { font-size:19px; margin:0; } .sub { color:var(--dim); font-size:13.5px; }\n  .card { background:var(--panel); border:1px solid var(--border); border-radius:18px; padding:16px; }\n  .card h2 { font-size:16px; margin:0 0 8px; }\n  .card p { margin:6px 0; color:var(--dim); font-size:14.5px; }\n  .card b { color:var(--text); }\n  ol { margin:8px 0 0; padding-left:22px; color:var(--dim); font-size:14.5px; } ol li { margin:5px 0; }\n  .probe { display:flex; align-items:center; gap:10px; color:var(--dim); font-size:14.5px; }\n  .spin { width:18px; height:18px; border:2.5px solid var(--border); border-top-color:var(--accent); border-radius:50%; animation:sp 1s linear infinite; flex:none; }\n  @keyframes sp { to { transform:rotate(360deg); } }\n  .mono { font-family:ui-monospace,Menlo,Consolas,monospace; font-size:13px; word-break:break-all; color:var(--text); }\n  details summary { cursor:pointer; font-weight:650; list-style:none; display:flex; align-items:center; gap:8px; }\n  details summary::-webkit-details-marker { display:none; }\n  details[open] summary .chev { transform:rotate(90deg); } .chev { transition:transform .15s; }\n\n  /* ---- камера (HTTPS) ---- */\n  #cam { position:fixed; inset:0; background:#000; overflow:hidden; }\n  #video { position:absolute; inset:0; width:100%; height:100%; object-fit:contain; background:#000; }\n  #video.mirror { transform:scaleX(-1); }\n  .top { position:absolute; left:0; right:0; top:0; padding:calc(10px + env(safe-area-inset-top)) 12px 26px; display:flex; align-items:center; gap:8px;\n    background:linear-gradient(to bottom, rgba(0,0,0,.65), transparent); }\n  .pill { display:inline-flex; align-items:center; gap:7px; background:rgba(20,22,30,.72); backdrop-filter:blur(10px); -webkit-backdrop-filter:blur(10px);\n    border-radius:999px; padding:7px 12px; font-size:13.5px; font-weight:600; max-width:100%; white-space:nowrap; overflow:hidden; text-overflow:ellipsis; }\n  .dot { width:9px; height:9px; border-radius:50%; background:var(--dim); flex:none; }\n  .dot.on { background:var(--ok); box-shadow:0 0 0 3px rgba(34,197,94,.25); } .dot.wait { background:var(--warn); } .dot.off { background:var(--err); }\n  .dot.live { background:#ff3b30; animation:pulse 1.6s ease-in-out infinite; }\n  @keyframes pulse { 50% { box-shadow:0 0 0 5px rgba(255,59,48,.25); } }\n  .grow { flex:1; min-width:0; }\n  .bottom { position:absolute; left:0; right:0; bottom:0; padding:30px 14px calc(16px + env(safe-area-inset-bottom));\n    background:linear-gradient(to top, rgba(0,0,0,.7), transparent); display:flex; justify-content:center; align-items:center; gap:14px; }\n  .rb { width:56px; height:56px; border-radius:50%; border:0; background:rgba(30,33,44,.78); backdrop-filter:blur(10px); -webkit-backdrop-filter:blur(10px);\n    color:#fff; display:grid; place-items:center; cursor:pointer; padding:0; }\n  .rb:active { transform:scale(.93); } .rb.on { background:#fff; color:#111; } .rb.big { width:70px; height:70px; }\n  .rb.big.live { background:#ff3b30; } .rb:disabled { opacity:.35; }\n  .rb svg { width:25px; height:25px; }\n  .msg { position:absolute; left:50%; top:50%; transform:translate(-50%,-50%); width:min(88vw,420px); text-align:center; background:rgba(20,22,30,.9);\n    border:1px solid var(--border); border-radius:18px; padding:18px; }\n  .msg h2 { margin:0 0 6px; font-size:17px; } .msg p { margin:0 0 12px; color:var(--dim); font-size:14.5px; }\n  .toast { position:absolute; left:50%; top:calc(64px + env(safe-area-inset-top)); transform:translateX(-50%); background:rgba(20,22,30,.9); border-radius:12px;\n    padding:8px 14px; font-size:14px; opacity:0; transition:opacity .2s; pointer-events:none; white-space:nowrap; }\n  .toast.show { opacity:1; }\n  .sheet { position:absolute; left:0; right:0; bottom:0; background:var(--panel); border-radius:22px 22px 0 0; border-top:1px solid var(--border);\n    padding:10px 16px calc(18px + env(safe-area-inset-bottom)); max-height:78vh; overflow:auto; transform:translateY(105%); transition:transform .22s ease; }\n  .sheet.open { transform:none; }\n  .grab { width:40px; height:5px; border-radius:3px; background:var(--border); margin:0 auto 12px; }\n  .row { display:flex; align-items:center; gap:10px; padding:10px 0; border-bottom:1px solid var(--border); }\n  .row:last-child { border-bottom:0; } .row label { flex:1; font-size:15px; } .row .hint { color:var(--dim); font-size:12.5px; }\n  .seg { display:flex; background:var(--panel2); border-radius:11px; padding:3px; gap:2px; }\n  .seg button { appearance:none; border:0; background:transparent; color:var(--dim); font:inherit; font-size:14px; font-weight:600; padding:7px 10px; border-radius:9px; }\n  .seg button.on { background:var(--accent); color:#fff; }\n  select { appearance:none; background:var(--panel2); color:var(--text); border:1px solid var(--border); border-radius:11px; padding:9px 12px; font:inherit; font-size:14.5px; max-width:58vw; }\n  input[type=range] { width:46%; accent-color:var(--accent); }\n  .sw { position:relative; width:50px; height:30px; flex:none; } .sw input { opacity:0; width:0; height:0; position:absolute; }\n  .sw span { position:absolute; inset:0; background:var(--panel2); border-radius:999px; transition:background .15s; }\n  .sw span::after { content:\"\"; position:absolute; left:3px; top:3px; width:24px; height:24px; border-radius:50%; background:#fff; transition:transform .15s; }\n  .sw input:checked + span { background:var(--accent); } .sw input:checked + span::after { transform:translateX(20px); }\n  .stats { color:var(--dim); font-size:13px; margin-top:8px; line-height:1.6; }\n</style>\n</head>\n<body>\n<svg style=\"display:none\" xmlns=\"http://www.w3.org/2000/svg\">\n  <symbol id=\"i-cam\" viewBox=\"0 0 24 24\"><path d=\"M14.5 4h-5L7 7H4a2 2 0 0 0-2 2v9a2 2 0 0 0 2 2h16a2 2 0 0 0 2-2V9a2 2 0 0 0-2-2h-3l-2.5-3z\"/><circle cx=\"12\" cy=\"13\" r=\"3\"/></symbol>\n  <symbol id=\"i-flip\" viewBox=\"0 0 24 24\"><path d=\"M11 19H4a2 2 0 0 1-2-2V7a2 2 0 0 1 2-2h5\"/><path d=\"M13 5h7a2 2 0 0 1 2 2v10a2 2 0 0 1-2 2h-5\"/><circle cx=\"12\" cy=\"12\" r=\"3\"/><path d=\"m18 22-3-3 3-3\"/><path d=\"m6 2 3 3-3 3\"/></symbol>\n  <symbol id=\"i-torch\" viewBox=\"0 0 24 24\"><path d=\"M18 6c0 2-2 2-2 4v10a2 2 0 0 1-2 2h-4a2 2 0 0 1-2-2V10c0-2-2-2-2-4V2h12z\"/><line x1=\"6\" x2=\"18\" y1=\"6\" y2=\"6\"/><line x1=\"12\" x2=\"12\" y1=\"12\" y2=\"12\"/></symbol>\n  <symbol id=\"i-mirror\" viewBox=\"0 0 24 24\"><path d=\"m3 7 5 5-5 5V7\"/><path d=\"m21 7-5 5 5 5V7\"/><path d=\"M12 20v2\"/><path d=\"M12 14v2\"/><path d=\"M12 8v2\"/><path d=\"M12 2v2\"/></symbol>\n  <symbol id=\"i-gear\" viewBox=\"0 0 24 24\"><path d=\"M12.22 2h-.44a2 2 0 0 0-2 2v.18a2 2 0 0 1-1 1.73l-.43.25a2 2 0 0 1-2 0l-.15-.08a2 2 0 0 0-2.73.73l-.22.38a2 2 0 0 0 .73 2.73l.15.1a2 2 0 0 1 1 1.72v.51a2 2 0 0 1-1 1.74l-.15.09a2 2 0 0 0-.73 2.73l.22.38a2 2 0 0 0 2.73.73l.15-.08a2 2 0 0 1 2 0l.43.25a2 2 0 0 1 1 1.73V20a2 2 0 0 0 2 2h.44a2 2 0 0 0 2-2v-.18a2 2 0 0 1 1-1.73l.43-.25a2 2 0 0 1 2 0l.15.08a2 2 0 0 0 2.73-.73l.22-.39a2 2 0 0 0-.73-2.73l-.15-.08a2 2 0 0 1-1-1.74v-.5a2 2 0 0 1 1-1.74l.15-.09a2 2 0 0 0 .73-2.73l-.22-.38a2 2 0 0 0-2.73-.73l-.15.08a2 2 0 0 1-2 0l-.43-.25a2 2 0 0 1-1-1.73V4a2 2 0 0 0-2-2z\"/><circle cx=\"12\" cy=\"12\" r=\"3\"/></symbol>\n  <symbol id=\"i-pause\" viewBox=\"0 0 24 24\"><rect x=\"6\" y=\"5\" width=\"4\" height=\"14\" rx=\"1\"/><rect x=\"14\" y=\"5\" width=\"4\" height=\"14\" rx=\"1\"/></symbol>\n  <symbol id=\"i-play\" viewBox=\"0 0 24 24\"><polygon points=\"7 4 20 12 7 20 7 4\"/></symbol>\n  <symbol id=\"i-lock\" viewBox=\"0 0 24 24\"><rect width=\"18\" height=\"11\" x=\"3\" y=\"11\" rx=\"2\"/><path d=\"M7 11V7a5 5 0 0 1 10 0v4\"/></symbol>\n  <symbol id=\"i-chev\" viewBox=\"0 0 24 24\"><path d=\"m9 18 6-6-6-6\"/></symbol>\n</svg>\n\n<!-- ================= Инструкция (обычный HTTP) ================= -->\n<div id=\"guide\" hidden>\n  <header>\n    <div class=\"logo\"><svg><use href=\"#i-cam\"/></svg></div>\n    <div><h1>Вебка с телефона</h1><div class=\"sub\">Компьютер: {{PC}} · OmniDesk</div></div>\n  </header>\n  <div class=\"card\" id=\"probeCard\"><div class=\"probe\"><div class=\"spin\"></div>Проверяю защищённое соединение…</div></div>\n  <div class=\"card\" id=\"stepCard\" hidden>\n    <h2>Откройте камеру</h2>\n    <p>Браузер даёт камеру только защищённым страницам, поэтому дальше страница откроется по <b>https</b> с сертификатом вашего компьютера.</p>\n    <p id=\"warnText\"></p>\n    <ol id=\"steps\"></ol>\n    <a class=\"btn pri big\" id=\"goSecure\" style=\"margin-top:12px\"><svg><use href=\"#i-cam\"/></svg>Открыть камеру</a>\n  </div>\n  <div class=\"card\">\n    <details id=\"caBox\">\n      <summary><svg class=\"chev\"><use href=\"#i-chev\"/></svg>Чтобы предупреждение больше не появлялось</summary>\n      <p>Установите сертификат OmniDesk — тогда браузер будет доверять этому компьютеру и сразу открывать камеру.</p>\n      <ol id=\"caSteps\"></ol>\n      <a class=\"btn big\" href=\"/ca.crt\" style=\"margin-top:10px\"><svg><use href=\"#i-lock\"/></svg>Скачать сертификат</a>\n      <p style=\"margin-top:10px\">Отпечаток (сверьте с OmniDesk на ПК): <span class=\"mono\">{{FP}}</span></p>\n    </details>\n  </div>\n  <p class=\"sub\" style=\"text-align:center\">Телефон и компьютер должны быть в одной сети Wi-Fi. Видео не выходит за пределы вашей сети.</p>\n</div>\n\n<!-- ================= Камера (HTTPS) ================= -->\n<div id=\"cam\" hidden>\n  <video id=\"video\" playsinline autoplay muted></video>\n  <div class=\"top\">\n    <span class=\"pill grow\"><span class=\"dot wait\" id=\"dot\"></span><span id=\"status\">Подключение…</span></span>\n    <span class=\"pill\" id=\"statPill\" hidden></span>\n  </div>\n  <div class=\"toast\" id=\"toast\"></div>\n  <div class=\"msg\" id=\"msg\" hidden><h2 id=\"msgTitle\"></h2><p id=\"msgText\"></p><button class=\"btn pri\" id=\"msgBtn\">Повторить</button></div>\n  <div class=\"bottom\">\n    <button class=\"rb\" id=\"bMirror\" title=\"Зеркально\"><svg><use href=\"#i-mirror\"/></svg></button>\n    <button class=\"rb\" id=\"bTorch\" title=\"Фонарик\" disabled><svg><use href=\"#i-torch\"/></svg></button>\n    <button class=\"rb big live\" id=\"bPause\" title=\"Пауза\"><svg><use href=\"#i-pause\"/></svg></button>\n    <button class=\"rb\" id=\"bFlip\" title=\"Другая камера\"><svg><use href=\"#i-flip\"/></svg></button>\n    <button class=\"rb\" id=\"bSet\" title=\"Настройки\"><svg><use href=\"#i-gear\"/></svg></button>\n  </div>\n  <div class=\"sheet\" id=\"sheet\">\n    <div class=\"grab\"></div>\n    <div class=\"row\"><label>Камера</label><select id=\"sCam\"></select></div>\n    <div class=\"row\"><label>Качество видео</label><div class=\"seg\" id=\"sRes\"><button data-v=\"480\">480p</button><button data-v=\"720\">720p</button><button data-v=\"1080\">1080p</button></div></div>\n    <div class=\"row\"><label>Кадров в секунду</label><div class=\"seg\" id=\"sFps\"><button data-v=\"15\">15</button><button data-v=\"24\">24</button><button data-v=\"30\">30</button></div></div>\n    <div class=\"row\"><label>Сжатие<div class=\"hint\">меньше — плавнее по слабому Wi-Fi</div></label><input type=\"range\" id=\"sQ\" min=\"0.4\" max=\"0.95\" step=\"0.05\"></div>\n    <div class=\"row\" id=\"zoomRow\" hidden><label>Зум</label><input type=\"range\" id=\"sZoom\"></div>\n    <div class=\"row\"><label>Зеркально<div class=\"hint\">отражение по горизонтали</div></label><span class=\"sw\"><input type=\"checkbox\" id=\"sMirror\"><span></span></span></div>\n    <div class=\"row\" id=\"torchRow\" hidden><label>Фонарик</label><span class=\"sw\"><input type=\"checkbox\" id=\"sTorch\"><span></span></span></div>\n    <div class=\"row\"><label>Экран не гаснет<div class=\"hint\" id=\"wakeHint\"></div></label></div>\n    <div class=\"stats\" id=\"stats\"></div>\n  </div>\n</div>\n\n<script>\n'use strict';\nconst $ = (id) => document.getElementById(id);\nconst HTTPS_PORT = '{{HTTPS_PORT}}';\nconst ua = navigator.userAgent;\nconst IOS = /iPhone|iPad|iPod/.test(ua) || (navigator.platform === 'MacIntel' && navigator.maxTouchPoints > 1);\nconst ANDROID = /Android/.test(ua);\nconst base = location.pathname.endsWith('/') ? location.pathname : location.pathname + '/';\n\n// ?demo — вместо камеры анимированная картинка (проверить связь с компьютера без телефона)\nconst DEMO = new URLSearchParams(location.search).has('demo');\n\n// ===================== HTTP: инструкция =====================\n// localhost — тоже защищённый контекст (проверка прямо на компьютере)\nif (!window.isSecureContext) {\n  $('guide').hidden = false;\n  const secure = `https://${location.hostname}:${HTTPS_PORT}${base}`;\n  $('goSecure').href = secure;\n  const li = (arr) => arr.map((t) => `<li>${t}</li>`).join('');\n  if (IOS) {\n    $('warnText').innerHTML = 'Safari покажет «<b>Это подключение не защищено</b>» — это нормально: сертификат выдал ваш компьютер, а не интернет-центр.';\n    $('steps').innerHTML = li(['Нажмите «Открыть камеру».', 'Нажмите <b>«Подробнее»</b> → <b>«посетить этот веб-сайт»</b> → ещё раз <b>«Посетить веб-сайт»</b>.', 'Разрешите доступ к камере.']);\n    $('caSteps').innerHTML = li(['Нажмите «Скачать сертификат» → «Разрешить».', 'Откройте <b>Настройки</b> → <b>«Профиль загружен»</b> → <b>«Установить»</b>.', '<b>Настройки → Основные → Об этом устройстве → Доверие сертификатам</b> — включите «OmniDesk Local CA».']);\n  } else {\n    $('warnText').innerHTML = 'Браузер покажет «<b>Подключение не защищено</b>» — это нормально: сертификат выдал ваш компьютер, а не интернет-центр.';\n    $('steps').innerHTML = li(['Нажмите «Открыть камеру».', 'Нажмите <b>«Дополнительные»</b> (или «Подробнее») → <b>«Перейти на сайт … (небезопасно)»</b>.', 'Разрешите доступ к камере.']);\n    $('caSteps').innerHTML = li(ANDROID\n      ? ['Нажмите «Скачать сертификат».', 'Откройте <b>Настройки → Безопасность → Шифрование и учётные данные → Установить сертификат → Сертификат ЦС</b> (на разных телефонах путь чуть отличается — поищите в настройках «сертификат ЦС»).', 'Выберите скачанный файл <b>OmniDesk-CA.crt</b>.']\n      : ['Скачайте сертификат и добавьте его в доверенные корневые центры системы или браузера.']);\n  }\n  // уже доверяет нашему сертификату — сразу на камеру\n  const ctl = new AbortController();\n  setTimeout(() => ctl.abort(), 3500);\n  fetch(`https://${location.hostname}:${HTTPS_PORT}/ping`, { signal: ctl.signal, cache: 'no-store' })\n    .then((r) => { if (r.ok) location.replace(secure); else throw 0; })\n    .catch(() => { $('probeCard').hidden = true; $('stepCard').hidden = false; });\n} else {\n  startCamera();\n}\n\n// ===================== HTTPS: камера =====================\nfunction startCamera() {\n  $('cam').hidden = false;\n  const video = $('video');\n  let settings = { facing: 'environment', deviceId: '', res: 720, fps: 30, quality: 0.7, mirror: false, torch: false, zoom: 0 };\n  let stream = null, track = null, caps = {};\n  let ws = null, wsOk = false, replaced = false, retry = 0;\n  let paused = false, seq = 0, rtt = 0;\n  const inflight = new Map();\n  let lastSent = 0, sentFrames = 0, sentBytes = 0, fpsOut = 0, kbpsOut = 0, encMs = 0;\n  let watch = { active: false };\n  let pcName = '{{PC}}';\n  let camStarting = null;\n\n  function toast(t) { const el = $('toast'); el.textContent = t; el.classList.add('show'); clearTimeout(toast.t); toast.t = setTimeout(() => el.classList.remove('show'), 1800); }\n  function message(title, text, btn, fn) {\n    $('msg').hidden = !title;\n    if (!title) return;\n    $('msgTitle').textContent = title; $('msgText').textContent = text || '';\n    $('msgBtn').textContent = btn || 'Повторить';\n    $('msgBtn').onclick = fn || (() => location.reload());\n  }\n  function status() {\n    const dot = $('dot');\n    if (replaced) { dot.className = 'dot off'; $('status').textContent = 'Камера открыта на другом устройстве'; return; }\n    if (!wsOk) { dot.className = 'dot wait'; $('status').textContent = 'Подключение к ' + pcName + '…'; return; }\n    if (paused) { dot.className = 'dot wait'; $('status').textContent = 'Пауза · ' + pcName; return; }\n    dot.className = watch.active ? 'dot live' : 'dot on';\n    $('status').textContent = (watch.active ? 'В эфире · ' : 'Подключено · ') + pcName;\n  }\n\n  // ---------- камера ----------\n  async function openCamera() {\n    if (camStarting) return camStarting;\n    camStarting = (async () => {\n      try {\n        if (stream) { stream.getTracks().forEach((t) => t.stop()); stream = null; track = null; }\n        const h = +settings.res, w = Math.round(h * 16 / 9);\n        const v = { width: { ideal: w }, height: { ideal: h }, frameRate: { ideal: +settings.fps } };\n        if (settings.deviceId) v.deviceId = { exact: settings.deviceId }; else v.facingMode = { ideal: settings.facing };\n        try { stream = DEMO ? demoStream() : await navigator.mediaDevices.getUserMedia({ video: v, audio: false }); }\n        catch (e) {\n          // выбранной камеры больше нет (другой телефон/браузер) — берём по направлению\n          if (!(e.name === 'OverconstrainedError' && settings.deviceId)) throw e;\n          settings.deviceId = ''; delete v.deviceId; v.facingMode = { ideal: settings.facing };\n          stream = await navigator.mediaDevices.getUserMedia({ video: v, audio: false });\n        }\n        track = stream.getVideoTracks()[0];\n        video.srcObject = stream;\n        await video.play().catch(() => {});\n        track.addEventListener('ended', () => { if (!document.hidden) setTimeout(openCamera, 400); });\n        caps = track.getCapabilities ? track.getCapabilities() : {};\n        $('bTorch').disabled = !caps.torch; $('torchRow').hidden = !caps.torch;\n        if (caps.zoom) {\n          const z = $('sZoom'); z.min = caps.zoom.min; z.max = caps.zoom.max; z.step = caps.zoom.step || 0.1;\n          z.value = settings.zoom || track.getSettings().zoom || caps.zoom.min; $('zoomRow').hidden = false;\n        } else $('zoomRow').hidden = true;\n        await applyTrackOptions();\n        message(null);\n        await listCameras();\n        sendInfo();\n      } catch (e) {\n        const n = e && e.name;\n        if (n === 'NotAllowedError') message('Нет доступа к камере', IOS ? 'Разрешите камеру: «аА» в адресной строке → Настройки веб-сайта → Камера → Разрешить, и обновите страницу.' : 'Разрешите камеру: значок слева от адреса → Разрешения → Камера, и обновите страницу.');\n        else if (n === 'NotReadableError') message('Камера занята', 'Закройте другие приложения, которые используют камеру, и нажмите «Повторить».', 'Повторить', () => { message(null); openCamera(); });\n        else if (n === 'NotFoundError') message('Камера не найдена', 'Браузер не видит камер на этом устройстве.');\n        else message('Не удалось включить камеру', (e && e.message) || String(e), 'Повторить', () => { message(null); openCamera(); });\n      } finally { camStarting = null; }\n    })();\n    return camStarting;\n  }\n\n  function demoStream() {\n    const c = document.createElement('canvas');\n    const portrait = settings.facing === 'user';\n    c.width = portrait ? 720 : 1280; c.height = portrait ? 1280 : 720;\n    const g = c.getContext('2d');\n    const t0 = performance.now();\n    (function draw() {\n      const t = (performance.now() - t0) / 1000;\n      g.fillStyle = `hsl(${(t * 40) % 360} 60% 22%)`; g.fillRect(0, 0, c.width, c.height);\n      g.fillStyle = '#7c5cff'; g.beginPath(); g.arc(c.width / 2 + Math.sin(t * 2) * c.width / 3, c.height / 2, 80, 0, 7); g.fill();\n      g.fillStyle = '#fff'; g.font = 'bold 64px system-ui'; g.fillText((portrait ? 'FRONT ' : 'BACK ') + t.toFixed(1), 40, 100);\n      setTimeout(draw, 1000 / 30);\n    })();\n    return c.captureStream(30);\n  }\n\n  async function applyTrackOptions() {\n    if (!track || !track.applyConstraints) return;\n    const adv = {};\n    if (caps.torch) adv.torch = !!settings.torch;\n    if (caps.zoom && settings.zoom) adv.zoom = Math.min(caps.zoom.max, Math.max(caps.zoom.min, +settings.zoom));\n    if (Object.keys(adv).length) { try { await track.applyConstraints({ advanced: [adv] }); } catch {} }\n    $('bTorch').classList.toggle('on', !!settings.torch && !!caps.torch);\n  }\n\n  let cameras = [];\n  async function listCameras() {\n    try {\n      cameras = (await navigator.mediaDevices.enumerateDevices()).filter((d) => d.kind === 'videoinput');\n      const cur = track && track.getSettings().deviceId;\n      const sel = $('sCam');\n      sel.innerHTML = '';\n      cameras.forEach((c, i) => {\n        const o = document.createElement('option');\n        o.value = c.deviceId; o.textContent = c.label || ('Камера ' + (i + 1));\n        if (c.deviceId === cur) o.selected = true;\n        sel.appendChild(o);\n      });\n    } catch {}\n  }\n\n  function sendInfo() {\n    if (!track) return;\n    const s = track.getSettings();\n    const info = { t: 'info', label: track.label, facing: s.facingMode || settings.facing, width: s.width, height: s.height, fps: s.frameRate,\n      torchSupported: !!caps.torch, torch: !!settings.torch, zoom: caps.zoom ? { min: caps.zoom.min, max: caps.zoom.max, step: caps.zoom.step, value: s.zoom } : null,\n      cameras: cameras.map((c, i) => ({ id: c.deviceId, label: c.label || ('Камера ' + (i + 1)) })), deviceId: s.deviceId, paused, wake: !!wakeLock, battery };\n    send(JSON.stringify(info));\n  }\n\n  // ---------- настройки ----------\n  function applySettings(next, local) {\n    const prev = settings;\n    settings = { ...settings, ...next };\n    const reopen = prev.facing !== settings.facing || prev.deviceId !== settings.deviceId || +prev.res !== +settings.res || +prev.fps !== +settings.fps;\n    drawSettings();\n    if (reopen || !stream) openCamera();\n    else if (prev.torch !== settings.torch || prev.zoom !== settings.zoom) applyTrackOptions().then(sendInfo);\n    if (local) send(JSON.stringify({ t: 'set', patch: next }));\n  }\n  function drawSettings() {\n    for (const b of $('sRes').children) b.classList.toggle('on', +b.dataset.v === +settings.res);\n    for (const b of $('sFps').children) b.classList.toggle('on', +b.dataset.v === +settings.fps);\n    $('sQ').value = settings.quality; $('sMirror').checked = !!settings.mirror; $('sTorch').checked = !!settings.torch;\n    $('bMirror').classList.toggle('on', !!settings.mirror);\n    video.classList.toggle('mirror', !!settings.mirror);\n  }\n  $('sRes').onclick = (e) => { const v = e.target.dataset.v; if (v) applySettings({ res: +v }, true); };\n  $('sFps').onclick = (e) => { const v = e.target.dataset.v; if (v) applySettings({ fps: +v }, true); };\n  $('sQ').onchange = () => applySettings({ quality: +$('sQ').value }, true);\n  $('sMirror').onchange = () => applySettings({ mirror: $('sMirror').checked }, true);\n  $('sTorch').onchange = () => applySettings({ torch: $('sTorch').checked }, true);\n  $('sZoom').oninput = () => { settings.zoom = +$('sZoom').value; applyTrackOptions(); };\n  $('sZoom').onchange = () => applySettings({ zoom: +$('sZoom').value }, true);\n  $('sCam').onchange = () => applySettings({ deviceId: $('sCam').value }, true);\n  $('bMirror').onclick = () => applySettings({ mirror: !settings.mirror }, true);\n  $('bTorch').onclick = () => applySettings({ torch: !settings.torch }, true);\n  $('bFlip').onclick = () => {\n    // фронт ↔ зад; если камер больше двух и выбрана конкретная — по кругу\n    if (settings.deviceId && cameras.length > 2) {\n      const i = cameras.findIndex((c) => c.deviceId === settings.deviceId);\n      applySettings({ deviceId: cameras[(i + 1) % cameras.length].deviceId }, true);\n    } else applySettings({ facing: settings.facing === 'user' ? 'environment' : 'user', deviceId: '' }, true);\n    toast(settings.facing === 'user' ? 'Фронтальная камера' : 'Основная камера');\n  };\n  $('bPause').onclick = () => {\n    paused = !paused;\n    $('bPause').classList.toggle('live', !paused);\n    $('bPause').innerHTML = `<svg><use href=\"#i-${paused ? 'play' : 'pause'}\"/></svg>`;\n    status(); sendInfo();\n    toast(paused ? 'Пауза — компьютер покажет заставку' : 'Видео идёт');\n  };\n  $('bSet').onclick = (e) => { e.stopPropagation(); $('sheet').classList.toggle('open'); };\n  video.onclick = () => $('sheet').classList.remove('open');\n  drawSettings();\n\n  // ---------- связь с компьютером ----------\n  function send(data) { if (ws && ws.readyState === 1) ws.send(data); }\n  function connect() {\n    if (replaced) return;\n    ws = new WebSocket(`${location.protocol === 'https:' ? 'wss' : 'ws'}://${location.host}${base}ws`);\n    ws.binaryType = 'arraybuffer';\n    ws.onopen = () => { wsOk = true; retry = 0; inflight.clear(); status(); sendInfo(); };\n    ws.onmessage = (m) => {\n      let d; try { d = JSON.parse(m.data); } catch { return; }\n      if (d.t === 'a') {\n        const t0 = inflight.get(d.s);\n        if (t0) { rtt = performance.now() - t0; inflight.delete(d.s); }\n        pump();\n      } else if (d.t === 'hello') {\n        pcName = d.pc || pcName; watch = d.watch || watch;\n        applySettings(d.settings || {}, false);\n        status();\n      } else if (d.t === 'set') applySettings(d.settings || {}, false);\n      else if (d.t === 'watch') { watch = d; status(); }\n      else if (d.t === 'replaced') {\n        replaced = true; status();\n        message('Камера открыта на другом устройстве', 'Компьютер теперь получает видео с другого телефона или вкладки.', 'Подключить этот телефон', () => location.reload());\n      }\n    };\n    ws.onclose = () => {\n      wsOk = false; status();\n      if (!replaced) setTimeout(connect, Math.min(5000, 800 * ++retry));\n    };\n    ws.onerror = () => {};\n  }\n\n  // ---------- отправка кадров ----------\n  // два холста: пока один кадр сжимается, следующий уже рисуется (сжатие 720p в браузере ~20–45 мс)\n  const pool = [0, 1].map(() => {\n    const off = typeof OffscreenCanvas !== 'undefined' ? new OffscreenCanvas(16, 16) : null;\n    const c = off || document.createElement('canvas');\n    return { c, g: c.getContext('2d', { alpha: false }), busy: false,\n      encode: off && off.convertToBlob ? (q) => off.convertToBlob({ type: 'image/jpeg', quality: q }) : (q) => new Promise((r) => c.toBlob(r, 'image/jpeg', q)) };\n  });\n  let capSeq = 0, lastCapSent = 0;\n\n  async function pump() {\n    if (paused || !wsOk || !track || track.readyState !== 'live' || !video.videoWidth) return;\n    const slot = pool.find((p) => !p.busy);\n    if (!slot) return;\n    const now = performance.now();\n    for (const [s, t] of inflight) if (now - t > 3000) inflight.delete(s); // потерянные подтверждения\n    const encodingNow = pool.filter((p) => p.busy).length;\n    if (inflight.size + encodingNow >= 3 || now - lastSent < 1000 / settings.fps - 4) return;\n    if (ws.bufferedAmount > 1.5e6) return;\n    slot.busy = true;\n    lastSent = now;\n    const cap = ++capSeq;\n    try {\n      const vw = video.videoWidth, vh = video.videoHeight;\n      const k = Math.min(1, +settings.res / Math.min(vw, vh));\n      const w = Math.max(2, Math.round(vw * k / 2) * 2), h = Math.max(2, Math.round(vh * k / 2) * 2);\n      const { c, g } = slot;\n      if (c.width !== w || c.height !== h) { c.width = w; c.height = h; }\n      if (settings.mirror) g.setTransform(-1, 0, 0, 1, w, 0); else g.setTransform(1, 0, 0, 1, 0, 0);\n      g.drawImage(video, 0, 0, w, h);\n      const t0 = performance.now();\n      const blob = await slot.encode(+settings.quality);\n      const enc = performance.now() - t0;\n      encMs = encMs ? encMs * 0.8 + enc * 0.2 : enc;\n      if (!blob || !wsOk || cap < lastCapSent) return; // более новый кадр уже ушёл\n      const data = await blob.arrayBuffer();\n      if (cap < lastCapSent) return;\n      lastCapSent = cap;\n      const head = new DataView(new ArrayBuffer(12));\n      const id = ++seq >>> 0;\n      head.setUint32(0, id, true);\n      head.setUint16(4, Math.min(65535, Math.round(enc)), true);\n      head.setUint16(6, Math.min(65535, Math.round(rtt)), true);\n      head.setUint16(8, w, true);\n      head.setUint16(10, h, true);\n      const msg = new Uint8Array(12 + data.byteLength);\n      msg.set(new Uint8Array(head.buffer), 0);\n      msg.set(new Uint8Array(data), 12);\n      inflight.set(id, performance.now());\n      ws.send(msg);\n      sentFrames++; sentBytes += msg.byteLength;\n    } catch (e) {\n    } finally { slot.busy = false; }\n  }\n  if ('requestVideoFrameCallback' in HTMLVideoElement.prototype) {\n    const loop = () => { pump(); video.requestVideoFrameCallback(loop); };\n    video.requestVideoFrameCallback(loop);\n  }\n  setInterval(pump, 8);\n\n  setInterval(() => {\n    fpsOut = sentFrames; kbpsOut = Math.round(sentBytes * 8 / 1000);\n    sentFrames = 0; sentBytes = 0;\n    send(JSON.stringify({ t: 'stats', fps: fpsOut, rtt: Math.round(rtt), encodeMs: Math.round(encMs) }));\n    const s = track ? track.getSettings() : {};\n    const pill = $('statPill');\n    pill.hidden = !wsOk || paused;\n    pill.textContent = `${fpsOut} к/с · ${Math.round(rtt + encMs)} мс`;\n    $('stats').innerHTML = `Камера: ${s.width || '?'}×${s.height || '?'} @ ${Math.round(s.frameRate || 0)}<br>Отправка: ${fpsOut} к/с, ${(kbpsOut / 1000).toFixed(1)} Мбит/с<br>Задержка сети: ${Math.round(rtt)} мс, сжатие: ${Math.round(encMs)} мс`;\n  }, 1000);\n\n  // ---------- экран не гаснет ----------\n  let wakeLock = null;\n  async function wake() {\n    if (!('wakeLock' in navigator)) { $('wakeHint').textContent = 'браузер не умеет — включите «не выключать экран» в настройках'; return; }\n    try {\n      wakeLock = await navigator.wakeLock.request('screen');\n      $('wakeHint').textContent = 'включено';\n      wakeLock.addEventListener('release', () => { wakeLock = null; $('wakeHint').textContent = 'выключено'; });\n    } catch (e) { $('wakeHint').textContent = 'коснитесь экрана, чтобы включить'; }\n  }\n  document.addEventListener('click', () => { if (!wakeLock) wake(); }, { passive: true });\n  document.addEventListener('visibilitychange', () => {\n    if (document.hidden) return;\n    wake();\n    if (!track || track.readyState !== 'live' || track.muted) openCamera();\n    if (!ws || ws.readyState > 1) connect();\n  });\n\n  // ---------- батарея (Chrome на Android) ----------\n  let battery = null;\n  if (navigator.getBattery) navigator.getBattery().then((b) => {\n    const upd = () => { battery = { level: Math.round(b.level * 100), charging: b.charging }; sendInfo(); };\n    b.addEventListener('levelchange', upd); b.addEventListener('chargingchange', upd); upd();\n  }).catch(() => {});\n\n  status();\n  wake();\n  openCamera().then(connect);\n}\n</script>\n</body>\n</html>".Replace("{{HTTPS_PORT}}", _httpsPort.ToString()).Replace("{{PC}}", WebUtility.HtmlEncode(Environment.MachineName)).Replace("{{FP}}", _ca.Fingerprint);
			return Results.Content(content, "text/html; charset=utf-8");
		}));
		app.Map456("/c/{key}/ws", (Func<string, HttpContext, Task>)(async (string key, HttpContext ctx) =>
		{
			IPAddress ra = ctx.Connection.RemoteIpAddress;
			bool local = ra != null && IPAddress.IsLoopback(ra.IsIPv4MappedToIPv6 ? ra.MapToIPv4() : ra);
			if ((!ctx.Request.IsHttps && !local) || !ctx.WebSockets.IsWebSocketRequest)
			{
				ctx.Response.StatusCode = 400;
			}
			else if (!KeyOk(key))
			{
				Fail(Remote(ctx));
				ctx.Response.StatusCode = 401;
			}
			else
			{
				await HandlePhone(ctx);
			}
		}));
		await app.StartAsync();
		return app;
	}

	private async Task HandlePhone(HttpContext ctx)
	{
		using WebSocket ws = await ctx.WebSockets.AcceptWebSocketAsync();
		Phone p = new Phone(ws, ShareService.Device(ctx.Request.Headers.UserAgent.ToString()), Remote(ctx));
		Phone old;
		lock (_gate)
		{
			old = _phone;
			_phone = p;
		}
		if (old != null)
		{
			await old.Send("{\"t\":\"replaced\"}");
			old.Cts.Cancel();
		}
		Log.Info($"Вебка с телефона: подключился {p.Device} ({p.Ip})");
		await p.SendJson(new
		{
			t = "hello",
			pc = Environment.MachineName,
			settings = PhoneSettings(),
			watch = new
			{
				active = _consumer.Active,
				width = _consumer.Width,
				height = _consumer.Height
			}
		});
		Changed();
		_003C_003Ey__InlineArray3<CancellationToken> buffer = default;
		buffer[0] = p.Cts.Token;
		buffer[1] = ctx.RequestAborted;
		buffer[2] = _cts.Token;
		using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(buffer);
		CancellationToken ct = linked.Token;
		byte[] buf = new byte[6291456];
		try
		{
			try
			{
				while (!ct.IsCancellationRequested && ws.State == WebSocketState.Open)
				{
					int len = 0;
					ValueWebSocketReceiveResult r;
					do
					{
						if (len >= buf.Length)
						{
							throw new InvalidDataException("Слишком большой кадр");
						}
						r = await ws.ReceiveAsync(buf.AsMemory(len), ct);
						len += r.Count;
					}
					while (!r.EndOfMessage);
					if (r.MessageType != WebSocketMessageType.Close)
					{
						if (r.MessageType == WebSocketMessageType.Text)
						{
							OnText(p, Encoding.UTF8.GetString(buf, 0, len));
						}
						else if (len > 12)
						{
							await OnFrame(p, buf, len);
						}
						continue;
					}
					break;
				}
			}
			catch (OperationCanceledException)
			{
			}
			catch (WebSocketException)
			{
			}
			catch (InvalidDataException ex3)
			{
				Log.Info("Вебка с телефона: " + ex3.Message);
			}
		}
		finally
		{
			bool current = false;
			lock (_gate)
			{
				if (_phone == p)
				{
					_phone = null;
					current = true;
				}
			}
			if (current)
			{
				_frame = null;
				_vcam.NoSignal();
				_torch = false;
				Log.Info("Вебка с телефона: " + p.Device + " отключился");
				Changed();
			}
			try
			{
				WebSocketState state = ws.State;
				if ((state == WebSocketState.Open || state == WebSocketState.CloseReceived) ? true : false)
				{
					using CancellationTokenSource closeCts = new CancellationTokenSource(2000);
					await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "bye", closeCts.Token);
				}
			}
			catch
			{
			}
		}
	}

	private void OnText(Phone p, string text)
	{
		JsonObject m;
		try
		{
			m = JsonNode.Parse(text) as JsonObject;
		}
		catch
		{
			return;
		}
		if (m == null)
		{
			return;
		}
		switch (m.Str("t"))
		{
		case "info":
		{
			m.Remove("t");
			if (m.ToJsonString().Length < 16000)
			{
				p.Info = m;
			}
			if (m["torch"] is JsonValue tv && tv.TryGetValue<bool>(out var torch))
			{
				_torch = torch;
			}
			Changed();
			break;
		}
		case "set":
			if (m["patch"] is JsonObject patch)
			{
				SetPhone((JsonObject)patch.DeepClone());
			}
			break;
		case "stats":
		{
			if (m["fps"] is JsonValue fv && fv.TryGetValue<double>(out var f))
			{
				_phoneFps = f;
			}
			break;
		}
		}
	}

	private async Task OnFrame(Phone p, byte[] buf, int len)
	{
		uint seq = BitConverter.ToUInt32(buf, 0);
		ushort encode = BitConverter.ToUInt16(buf, 4);
		ushort rtt = BitConverter.ToUInt16(buf, 6);
		ushort w = BitConverter.ToUInt16(buf, 8);
		ushort h = BitConverter.ToUInt16(buf, 10);
		await p.Send($"{{\"t\":\"a\",\"s\":{seq}}}");
		if (buf[12] == byte.MaxValue && buf[13] == 216)
		{
			byte[] data = buf.AsSpan(12, len - 12).ToArray();
			_encodeMs = ((_encodeMs == 0.0) ? ((double)(int)encode) : (_encodeMs * 0.8 + (double)(int)encode * 0.2));
			if (rtt > 0)
			{
				_rttMs = ((_rttMs == 0.0) ? ((double)(int)rtt) : (_rttMs * 0.8 + (double)(int)rtt * 0.2));
			}
			Frame f = (_frame = new Frame(data, Interlocked.Increment(ref _frames), w, h, Now()));
			Interlocked.Increment(ref _secFrames);
			Interlocked.Add(ref _secBytes, len);
			Interlocked.Add(ref _bytes, len);
			TaskCompletionSource signal = Interlocked.Exchange(ref _frameSignal, new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
			signal.TrySetResult();
			if (_consumer.Active)
			{
				_toCamera.Writer.TryWrite(f);
			}
		}
	}
}
