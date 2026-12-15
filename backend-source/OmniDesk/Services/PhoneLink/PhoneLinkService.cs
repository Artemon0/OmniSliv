using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Net.Security;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Generated;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.AspNetCore.Server.Kestrel.Https;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Primitives;
using OmniDesk.Core;
using OmniDesk.Services.PhoneCam;
using OmniDesk.Services.PhoneRemote;
using OmniDesk.Services.PhoneTablet;

namespace OmniDesk.Services.PhoneLink;

public sealed class PhoneLinkService(AppPaths paths, SecretStore secrets, DocStore docs, SettingsService settings, EventHub hub, ShareService share, NetworkService net, IServiceProvider sp) : IHostedService
{
	private CancellationTokenSource? _relayCts;

	private string _relayState = "off";

	private string? _relayError;

	private string? _publicIp;

	private readonly ConcurrentDictionary<int, byte> _relayPorts = new ConcurrentDictionary<int, byte>();

	private readonly SemaphoreSlim _relayLife = new SemaphoreSlim(1, 1);

	private DateTime _lastWake;

	public static readonly int Port = TestPort("OMNI_LINK_PORT") ?? 48100;

	public static readonly int ApkPort = TestPort("OMNI_LINK_APK_PORT") ?? 48102;

	internal static readonly IPAddress Bind = TestPort("OMNI_LINK_PORT").HasValue ? IPAddress.Loopback : IPAddress.Any;

	private const string Col = "phone-link-devices";

	private static readonly TimeSpan PairTtl = TimeSpan.FromMinutes(5L);

	private static readonly string[] Denied = new string[6] { "/api/license", "/api/backup", "/api/cloud/restore", "/api/settings/reset", "/api/phonelink", "/api/remaps" };

	private static readonly string[] UiRoots = new string[4] { "renderer/", "node_modules/lucide/dist/umd/", "node_modules/marked/lib/", "assets/" };

	private LocalCa? _ca;

	private WebApplication? _app;

	private string? _error;

	private bool? _firewall;

	private readonly SemaphoreSlim _life = new SemaphoreSlim(1, 1);

	private readonly ConcurrentDictionary<string, DateTime> _codes = new ConcurrentDictionary<string, DateTime>();

	private readonly ConcurrentDictionary<string, (int N, DateTime Until)> _fails = new ConcurrentDictionary<string, (int, DateTime)>();

	private readonly HttpClient _inner = new HttpClient(new SocketsHttpHandler
	{
		AllowAutoRedirect = false,
		AutomaticDecompression = DecompressionMethods.None,
		UseProxy = false,
		UseCookies = false
	})
	{
		Timeout = Timeout.InfiniteTimeSpan
	};

	private static readonly HashSet<string> HopHeaders = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		"Host", "Connection", "Keep-Alive", "Transfer-Encoding", "Upgrade", "Cookie", "X-Omni-Device", "X-Omni-Token", "Proxy-Connection", "TE",
		"Trailer"
	};

	private string Rid => secrets.Get("phonelink.rid") ?? NewSecret("phonelink.rid", 16);

	private string Wid => secrets.Get("phonelink.wid") ?? NewSecret("phonelink.wid", 16);

	private string RelayKey => secrets.Get("phonelink.relayKey") ?? NewSecret("phonelink.relayKey", 32);

	private bool RelayOn
	{
		get
		{
			bool on = default;
			return (!(settings.At("phoneLink.relay") is JsonValue v) || !v.TryGetValue<bool>(out on)) | on;
		}
	}

	private bool HelperOn
	{
		get
		{
			bool on = default;
			return (settings.At("phoneLink.wakeHelper") is JsonValue v && v.TryGetValue<bool>(out on)) & on;
		}
	}

	private static string RelayBase
	{
		get
		{
			string e = Environment.GetEnvironmentVariable("OMNI_LINK_RELAY");
			return ((e != null && e.Length > 0) ? e : (OmniServer.Url + "/msg")).TrimEnd('/');
		}
	}

	private static string RelayWs => RelayBase.Replace("https://", "wss://").Replace("http://", "ws://");

	public string PcId => secrets.Get("phonelink.id") ?? NewPcId();

	private bool Enabled
	{
		get
		{
			bool on = default;
			return (settings.At("phoneLink.enabled") is JsonValue v && v.TryGetValue<bool>(out on)) & on;
		}
	}

	public static string? ApkPath
	{
		get
		{
			string e = Environment.GetEnvironmentVariable("OMNI_APK");
			if (e != null && e.Length > 0 && File.Exists(e))
			{
				return e;
			}
			string f = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "mobile", "OmniDesk.apk"));
			if (!File.Exists(f))
			{
				return null;
			}
			return f;
		}
	}

	public static string? ApkVersion
	{
		get
		{
			try
			{
				string apk = ApkPath;
				string f = ((apk != null) ? Path.Combine(Path.GetDirectoryName(apk), "output-metadata.json") : null);
				if (f == null || !File.Exists(f))
				{
					return null;
				}
				return (JsonNode.Parse(File.ReadAllText(f))?["elements"] as JsonArray)?[0]?["versionName"]?.GetValue<string>();
			}
			catch
			{
				return null;
			}
		}
	}

	private static string? UiDir
	{
		get
		{
			string d = Environment.GetEnvironmentVariable("OMNI_UI_DIR");
			if (d == null || d.Length <= 0 || !Directory.Exists(d))
			{
				return null;
			}
			return d;
		}
	}

	private bool PhoneModulesShown
	{
		get
		{
			bool mods = default;
			return (settings.At("phone.modules") is JsonValue mv && mv.TryGetValue<bool>(out mods)) & mods;
		}
	}

	private string NewSecret(string name, int bytes)
	{
		string v = B64(RandomNumberGenerator.GetBytes(bytes));
		secrets.Set(name, v);
		return v;
	}

	private static string B64(byte[] b)
	{
		return Convert.ToBase64String(b).Replace('+', '-').Replace('/', '_')
			.TrimEnd('=');
	}

	private JsonObject? RelayInfo()
	{
		if (!Enabled || !RelayOn)
		{
			return null;
		}
		return new JsonObject
		{
			["url"] = RelayBase,
			["rid"] = Rid,
			["spki"] = (RelayBase.StartsWith("https://") ? OmniServer.PinnedSpkiSha256 : null)
		};
	}

	private async Task RelaySync(bool restart = false)
	{
		await _relayLife.WaitAsync();
		try
		{
			bool want = (Enabled && _app != null && RelayOn) || HelperOn;
			if (restart && _relayCts != null)
			{
				_relayCts.Cancel();
				_relayCts = null;
			}
			if (want && _relayCts == null)
			{
				_relayCts = new CancellationTokenSource();
				CancellationToken ct = _relayCts.Token;
				Task.Run(() => RelayLoop(ct));
			}
			else if (!want && _relayCts != null)
			{
				_relayCts.Cancel();
				_relayCts = null;
				_relayState = "off";
				_relayError = null;
			}
		}
		finally
		{
			_relayLife.Release();
		}
	}

	private async Task RelayLoop(CancellationToken ct)
	{
		TimeSpan delay = TimeSpan.FromSeconds(2L);
		while (!ct.IsCancellationRequested)
		{
			_relayState = "connecting";
			try
			{
				using ClientWebSocket ws = NewSocket();
				ws.Options.CollectHttpResponseDetails = true;
				if (Enabled && _app != null && RelayOn)
				{
					ws.Options.SetRequestHeader("X-Link-Rid", Rid);
				}
				if (HelperOn)
				{
					ws.Options.SetRequestHeader("X-Link-Wid", Wid);
				}
				ws.Options.SetRequestHeader("X-Link-Key", RelayKey);
				string lic = secrets.Get("license.token");
				if (lic != null)
				{
					ws.Options.SetRequestHeader("X-Link-Lic", lic);
				}
				using (CancellationTokenSource t = CancellationTokenSource.CreateLinkedTokenSource(ct))
				{
					t.CancelAfter(TimeSpan.FromSeconds(20L));
					try
					{
						await ws.ConnectAsync(new Uri(RelayWs + "/v1/link/pc"), t.Token);
					}
					catch (Exception) when (ws.HttpStatusCode == HttpStatusCode.Forbidden)
					{
						throw new ApiException("Сервер пускает только активированный OmniDesk");
					}
					catch (Exception) when (ws.HttpStatusCode == HttpStatusCode.Conflict)
					{
						throw new ApiException("Сервер: этот идентификатор занят — переподключаюсь");
					}
					catch (Exception) when (ws.HttpStatusCode == HttpStatusCode.NotFound)
					{
						throw new ApiException("На сервере ещё нет связи с телефоном — обновите сервер");
					}
				}
				_relayState = "online";
				_relayError = null;
				delay = TimeSpan.FromSeconds(2L);
				Log.Info("Связь с телефоном: на связи через сервер");
				Changed();
				byte[] buf = new byte[8192];
				while (ws.State == WebSocketState.Open && !ct.IsCancellationRequested)
				{
					WebSocketReceiveResult r = await ws.ReceiveAsync(buf, ct);
					if (r.MessageType == WebSocketMessageType.Close)
					{
						break;
					}
					if (r.MessageType != WebSocketMessageType.Text || !r.EndOfMessage || !(JsonNode.Parse(Encoding.UTF8.GetString(buf, 0, r.Count)) is JsonObject m))
					{
						continue;
					}
					switch (m.Str("t"))
					{
					case "hello":
						_publicIp = m.Str("ip");
						break;
					case "open":
					{
						string text = m.Str("sid");
						if (text == null)
						{
							break;
						}
						int length = text.Length;
						if (length > 0 && length < 64)
						{
							Task.Run(() => Bridge(text, ct));
						}
						break;
					}
					case "wake":
						OnWakeRequest(m["macs"] as JsonArray);
						break;
					}
				}
			}
			catch (OperationCanceledException) when (ct.IsCancellationRequested)
			{
				break;
			}
			catch (Exception ex5)
			{
				_relayError = ((ex5 is ApiException) ? ex5.Message : "Сервер недоступен");
				if (!(ex5 is ApiException))
				{
					Log.Info("Связь с телефоном: сервер — " + ex5.GetBaseException().Message);
				}
			}
			if (ct.IsCancellationRequested)
			{
				break;
			}
			_relayState = "error";
			if (_relayError == null)
			{
				_relayError = "Связь с сервером прервалась";
			}
			Changed();
			try
			{
				await Task.Delay(delay, ct);
			}
			catch
			{
				break;
			}
			delay = TimeSpan.FromSeconds(Math.Min(60.0, delay.TotalSeconds * 2.0));
		}
		_relayState = "off";
	}

	private static ClientWebSocket NewSocket()
	{
		ClientWebSocket ws = new ClientWebSocket();
		ws.Options.RemoteCertificateValidationCallback = OmniServer.ValidateCertificate;
		ws.Options.KeepAliveInterval = TimeSpan.FromSeconds(25L);
		ws.Options.Proxy = null;
		return ws;
	}

	private async Task Bridge(string sid, CancellationToken ct)
	{
		ClientWebSocket ws = NewSocket();
		NetworkStream net2;
		CancellationTokenSource cts;
		try
		{
			ws.Options.SetRequestHeader("X-Link-Rid", Rid);
			ws.Options.SetRequestHeader("X-Link-Key", RelayKey);
			using TcpClient tcp = new TcpClient
			{
				NoDelay = true
			};
			int localPort = 0;
			try
			{
				using (CancellationTokenSource t = CancellationTokenSource.CreateLinkedTokenSource(ct))
				{
					t.CancelAfter(TimeSpan.FromSeconds(10L));
					await tcp.ConnectAsync(IPAddress.Loopback, Port, t.Token);
					localPort = ((IPEndPoint)tcp.Client.LocalEndPoint).Port;
					_relayPorts[localPort] = 1;
					await ws.ConnectAsync(new Uri(RelayWs + "/v1/link/data?sid=" + Uri.EscapeDataString(sid)), t.Token);
				}
				net2 = tcp.GetStream();
				cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
				try
				{
					_003C_003Ey__InlineArray2<Task> buffer = default;
					buffer[0] = Up();
					buffer[1] = Down();
					await Task.WhenAll(buffer);
					if (ws.State != WebSocketState.Open)
					{
						return;
					}
					try
					{
						using CancellationTokenSource t = new CancellationTokenSource(2000);
						await ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, t.Token);
					}
					catch
					{
					}
				}
				finally
				{
					if (cts != null)
					{
						((IDisposable)cts).Dispose();
					}
				}
			}
			catch
			{
			}
			finally
			{
				if (localPort != 0)
				{
					_relayPorts.TryRemove(localPort, out var _);
				}
			}
		}
		finally
		{
			if (ws != null)
			{
				((IDisposable)ws).Dispose();
			}
		}
		async Task Down()
		{
			byte[] b = new byte[65536];
			try
			{
				while (!cts.IsCancellationRequested)
				{
					int n = await net2.ReadAsync(b, cts.Token);
					if (n == 0)
					{
						break;
					}
					await ws.SendAsync(b.AsMemory(0, n), WebSocketMessageType.Binary, endOfMessage: true, cts.Token);
				}
			}
			catch
			{
			}
			finally
			{
				cts.Cancel();
			}
		}
		async Task Up()
		{
			byte[] b = new byte[65536];
			try
			{
				while (!cts.IsCancellationRequested)
				{
					WebSocketReceiveResult r = await ws.ReceiveAsync(b, cts.Token);
					if (r.MessageType == WebSocketMessageType.Close)
					{
						break;
					}
					await net2.WriteAsync(b.AsMemory(0, r.Count), cts.Token);
				}
			}
			catch
			{
			}
			finally
			{
				cts.Cancel();
			}
		}
	}

	private bool ViaRelay(HttpContext ctx)
	{
		IPAddress a = ctx.Connection.RemoteIpAddress;
		if (a != null && IPAddress.IsLoopback(a.IsIPv4MappedToIPv6 ? a.MapToIPv4() : a))
		{
			return _relayPorts.ContainsKey(ctx.Connection.RemotePort);
		}
		return false;
	}

	private void OnWakeRequest(JsonArray? macs)
	{
		if (HelperOn && macs != null && !(DateTime.UtcNow - _lastWake < TimeSpan.FromSeconds(5L)))
		{
			_lastWake = DateTime.UtcNow;
			List<string> list = macs.Select((JsonNode x) => WakeOnLan.NormMac(x?.GetValue<string>())).OfType<string>().Take(8)
				.ToList();
			int n = WakeOnLan.Send(list);
			Log.Info($"Wake-on-LAN по просьбе телефона: {list.Count} MAC, {n} пакетов");
			hub.Notify("Будим компьютер", "Телефон попросил включить компьютер в этой сети — пакет Wake-on-LAN отправлен", "phonelink");
		}
	}

	private static int? TestPort(string name)
	{
		if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("OMNI_DATA"))) return null;
		return int.TryParse(Environment.GetEnvironmentVariable(name), out int port)
			&& port is >= 1024 and <= 65535 ? port : null;
	}

	private string NewPcId()
	{
		string id = Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).ToLowerInvariant();
		secrets.Set("phonelink.id", id);
		return id;
	}

	public async Task StartAsync(CancellationToken ct)
	{
		_ca = new LocalCa(paths.Sub("phonecam"));
		MigratePhoneModules();
		if (Enabled)
		{
			Task.Run(() => SetEnabled(on: true));
		}
		else if (HelperOn)
		{
			Task.Run(() => RelaySync());
		}
		await Task.CompletedTask;
	}

	public async Task StopAsync(CancellationToken ct)
	{
		_relayCts?.Cancel();
		await StopServer();
	}

	private void MigratePhoneModules()
	{
		if (settings.At("phone.modules") is JsonValue)
		{
			return;
		}
		bool used = false;
		try
		{
			used = Devices().Count > 0 || new string[5] { "phoneLink", "phoneRemote", "phoneTablet", "phoneClip", "phoneCam" }.Any((string k) =>
			{
				bool value = default;
				return (settings.At(k + ".enabled") is JsonValue jsonValue && jsonValue.TryGetValue<bool>(out value)) & value;
			}) || new string[3] { "phoneremote", "phonetablet", "phoneclip" }.Any((string d) =>
			{
				string path = Path.Combine(paths.Sub(d), "devices.json");
				if (!File.Exists(path))
				{
					return false;
				}
				JsonNode jsonNode = JsonNode.Parse(File.ReadAllText(path));
				return jsonNode is JsonArray { Count: >0 } || (jsonNode is JsonObject source && source.Any((KeyValuePair<string, JsonNode> kv) => kv.Value is JsonArray jsonArray2 && jsonArray2.Count > 0));
			});
		}
		catch (Exception ex)
		{
			Log.Error("Телефон: проверка, пользовались ли телефоном", ex);
			used = true;
		}
		ShowPhoneModules(used);
		if (used)
		{
			Log.Info("Телефон: модули телефона остаются в меню (телефоном уже пользовались)");
		}
	}

	public void ShowPhoneModules(bool on)
	{
		settings.Patch(new JsonObject { ["phone"] = new JsonObject { ["modules"] = on } });
	}

	public async Task<object> SetEnabled(bool on)
	{
		await _life.WaitAsync();
		try
		{
			settings.Patch(new JsonObject { ["phoneLink"] = new JsonObject { ["enabled"] = on } });
			if (on && _app == null)
			{
				_error = null;
				try
				{
					X509Certificate2 cert = _ca.Server(from a in share.Addresses()
						select a.Ip);
					_app = await Launch(cert);
					Log.Info($"Связь с телефоном: шлюз https:{Port}");
				}
				catch (Exception ex)
				{
					bool flag = ((ex is IOException || ex is SocketException) ? true : false);
					_error = ((flag || ex.InnerException is SocketException) ? $"Порт {Port} занят другой программой" : ex.Message);
					Log.Error("Связь с телефоном: запуск", ex);
				}
				_firewall = await ShareService.HasFirewallRule();
				if (on && !PhoneModulesShown)
				{
					ShowPhoneModules(on: true);
				}
			}
			else if (!on)
			{
				await StopServer();
			}
			Task.Run(() => RelaySync());
			Changed();
			return State();
		}
		finally
		{
			_life.Release();
		}
	}

	private async Task StopServer()
	{
		WebApplication app = _app;
		_app = null;
		if (app == null)
		{
			return;
		}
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
	}

	private void Changed()
	{
		hub.Publish("phonelink.changed", State());
	}

	public object State()
	{
		return new
		{
			enabled = Enabled,
			running = (_app != null),
			error = _error,
			port = Port,
			firewall = _firewall,
			pcId = PcId,
			pcName = Environment.MachineName,
			addresses = from a in share.Addresses()
				select new { a.Ip, a.Adapter, a.Primary },
			fingerprint = _ca?.Fingerprint,
			apk = (ApkPath != null),
			apkPort = ApkPort,
			devices = from d in Devices()
				select new
				{
					id = d.Str("id"),
					name = d.Str("name"),
					model = d.Str("model"),
					android = d.Str("android"),
					created = d.Long("created"),
					lastSeen = d.Long("lastSeen"),
					lastIp = d.Str("lastIp"),
					appVersion = d.Str("appVersion"),
					via = d.Str("via")
				},
			relay = new
			{
				on = RelayOn,
				state = _relayState,
				error = _relayError,
				server = new Uri(RelayBase).Authority
			},
			helper = HelperOn,
			modules = PhoneModulesShown
		};
	}

	private List<JsonObject> Devices()
	{
		return (from d in docs.List("phone-link-devices")
			orderby d.Long("lastSeen").GetValueOrDefault() descending
			select d).ToList();
	}

	public object StartPairing()
	{
		if (_app == null)
		{
			throw new ApiException(_error ?? "Сначала включите связь с телефоном");
		}
		string key;
		foreach (KeyValuePair<string, DateTime> code2 in _codes)
		{
			code2.Deconstruct(out key, out var value);
			string c = key;
			DateTime until = value;
			if (until < DateTime.UtcNow)
			{
				_codes.TryRemove(c, out value);
			}
		}
		string code = new string((from b65 in RandomNumberGenerator.GetBytes(8)
			select "ABCDEFGHJKMNPQRSTUVWXYZ23456789"[b65 % "ABCDEFGHJKMNPQRSTUVWXYZ23456789".Length]).ToArray());
		_codes[code] = DateTime.UtcNow + PairTtl;
		List<ShareService.ShareAddress> addrs = share.Addresses();
		List<string> hosts = (from a in addrs
			where !a.Virtual
			select a.Ip).Take(2).ToList();
		if (hosts.Count == 0)
		{
			hosts = addrs.Select((ShareService.ShareAddress a) => a.Ip).Take(2).ToList();
		}
		JsonObject payload = new JsonObject
		{
			["v"] = 1,
			["h"] = new JsonArray(((IEnumerable<string>)hosts).Select((Func<string, JsonNode>)((string ip) => ip)).ToArray()),
			["p"] = Port,
			["c"] = code,
			["f"] = Convert.ToHexString(SHA256.HashData(_ca.RootDer)).ToLowerInvariant()
		};
		string b64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(payload.ToJsonString())).Replace('+', '-').Replace('/', '_')
			.TrimEnd('=');
		string qr = "omnidesk://link?d=" + b64;
		// Share the public trust anchor with the native Android client before it sends the pairing code.
		payload["a"] = Convert.ToBase64String(_ca.RootDer);
		string companion = "omnidesk://link?d=" + Convert.ToBase64String(Encoding.UTF8.GetBytes(payload.ToJsonString()))
			.Replace('+', '-').Replace('/', '_').TrimEnd('=');
		string text = code.Substring(0, 4);
		key = code;
		return new
		{
			qr = qr,
			companion = companion,
			code = text + "-" + key.Substring(4, key.Length - 4),
			expires = DateTimeOffset.UtcNow.Add(PairTtl).ToUnixTimeMilliseconds(),
			hosts = payload["h"],
			port = Port
		};
	}

	public object Unpair(string id)
	{
		docs.Delete("phone-link-devices", id);
		Changed();
		return State();
	}

	private JsonObject? DeviceBy(string? token)
	{
		if (string.IsNullOrEmpty(token) || token.Length < 20)
		{
			return null;
		}
		string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();
		return Devices().FirstOrDefault((JsonObject d) => CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(d.Str("tokenHash") ?? ""), Encoding.ASCII.GetBytes(hash)));
	}

	private static string? TokenOf(HttpContext ctx)
	{
		string h = ctx.Request.Headers["X-Omni-Device"].FirstOrDefault();
		if (h == null || h.Length <= 0)
		{
			if (!ctx.Request.Cookies.TryGetValue("omni_dt", out string c))
			{
				return null;
			}
			return c;
		}
		return h;
	}

	private async Task<WebApplication> Launch(X509Certificate2 cert)
	{
		WebApplicationBuilder b = WebApplication.CreateBuilder(new WebApplicationOptions
		{
			ContentRootPath = AppContext.BaseDirectory,
			ApplicationName = "OmniDesk.PhoneLink"
		});
		b.Logging.ClearProviders();
		b.WebHost.ConfigureKestrel((KestrelServerOptions k) =>
		{
			k.Listen(Bind, Port, (ListenOptions o) =>
			{
				o.UseHttps(new HttpsConnectionAdapterOptions
				{
					ServerCertificate = cert
				});
			});
			try
			{
				k.Listen(Bind, ApkPort);
			}
			catch
			{
			}
			k.AddServerHeader = false;
			k.Limits.MaxRequestBodySize = 209715200L;
		});
		WebApplication app = b.Build();
		app.UseWebSockets(new WebSocketOptions
		{
			KeepAliveInterval = TimeSpan.FromSeconds(20L)
		});
		app.Use(async (HttpContext ctx, Func<Task> next) =>
		{
			bool relayed = ViaRelay(ctx);
			string ip = (relayed ? "relay" : (ctx.Connection.RemoteIpAddress?.MapToIPv4().ToString() ?? ""));
			(int, DateTime) f;
			if (!IsLan(ctx.Connection.RemoteIpAddress))
			{
				ctx.Response.StatusCode = 403;
			}
			else if (!relayed && _fails.TryGetValue(ip, out f) && f.Item2 > DateTime.UtcNow && f.Item1 >= 10)
			{
				ctx.Response.StatusCode = 429;
			}
			else
			{
				ctx.Response.Headers["Cache-Control"] = "no-store";
				ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
				string path = ctx.Request.Path.Value ?? "";
				if (!ctx.Request.IsHttps)
				{
					if (path == "/app.apk")
					{
						await next();
					}
					else
					{
						ctx.Response.StatusCode = 404;
					}
				}
				else
				{
					bool flag;
					switch (path)
					{
					case "/link/ca.crt":
					case "/link/pair":
					case "/link/hello":
						flag = true;
						break;
					default:
						flag = false;
						break;
					}
					if (flag)
					{
						await next();
					}
					else
					{
						JsonObject dev = DeviceBy(TokenOf(ctx));
						if (dev == null)
						{
							if (!relayed)
							{
								Fail(ip);
							}
							ctx.Response.StatusCode = 401;
							await ctx.Response.WriteAsJsonAsync(new
							{
								error = "Телефон не связан с этим ПК"
							});
						}
						else
						{
							ctx.Items["dev"] = dev;
							Seen(dev, relayed ? "" : ip, ctx.Request.Headers["X-Omni-App"].FirstOrDefault(), relayed ? "relay" : "lan");
							if (Denied.Any((string d) => path.StartsWith(d, StringComparison.OrdinalIgnoreCase)))
							{
								ctx.Response.StatusCode = 403;
								await ctx.Response.WriteAsJsonAsync(new
								{
									error = "С телефона это недоступно — сделайте на компьютере"
								});
							}
							else
							{
								try
								{
									await next();
								}
								catch (OperationCanceledException)
								{
								}
								catch (Exception ex2) when (!ctx.Response.HasStarted)
								{
									ctx.Response.StatusCode = ((ex2 is ApiException a) ? a.Status : 502);
									await ctx.Response.WriteAsJsonAsync(new
									{
										error = ex2.Message
									});
								}
							}
						}
					}
				}
			}
		});
		app.MapGet453("/link/ca.crt", (Func<IResult>)(() => Results.Bytes(_ca.RootDer, "application/x-x509-ca-cert")));
		app.MapGet453("/app.apk", (Func<IResult>)(() =>
		{
			string apkPath = ApkPath;
			return (apkPath == null) ? Results.Text("Приложение для Android ещё не собрано", "text/plain; charset=utf-8", null, 404) : Results.File(apkPath, "application/vnd.android.package-archive", "OmniDesk.apk");
		}));
		app.MapGet453("/link/app.apk", (Func<IResult>)(() =>
		{
			string apkPath = ApkPath;
			return (apkPath == null) ? Results.NotFound() : Results.File(apkPath, "application/vnd.android.package-archive");
		}));
		app.MapGet453("/link/hello", (Func<IResult>)(() => Results.Json(new
		{
			app = "OmniDesk",
			id = PcId,
			name = Environment.MachineName,
			port = Port,
			wid = (HelperOn ? Wid : null)
		})));
		app.MapPost460("/link/pair", (Func<HttpContext, Task<IResult>>)(async (HttpContext ctx) =>
		{
			string ip = ctx.Connection.RemoteIpAddress?.MapToIPv4().ToString() ?? "";
			JsonObject body = ((await JsonNode.ParseAsync(ctx.Request.Body)) as JsonObject) ?? new JsonObject();
			string code = (body.Str("code") ?? "").ToUpperInvariant().Replace("-", "").Trim();
			if (code.Length != 8 || !_codes.TryRemove(code, out var until) || until < DateTime.UtcNow)
			{
				Fail(ip);
				return Results.Json(new
				{
					error = "Код не подошёл или устарел — покажите новый QR на компьютере"
				}, (JsonSerializerOptions?)null, (string?)null, (int?)403);
			}
			string token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).Replace('+', '-').Replace('/', '_')
				.TrimEnd('=');
			string id = Convert.ToHexString(RandomNumberGenerator.GetBytes(6)).ToLowerInvariant();
			docs.Put("phone-link-devices", new JsonObject
			{
				["id"] = id,
				["name"] = Cut(body.Str("name"), 60) ?? "Телефон",
				["model"] = Cut(body.Str("model"), 80),
				["android"] = Cut(body.Str("android"), 20),
				["appVersion"] = Cut(body.Str("appVersion"), 20),
				["tokenHash"] = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant(),
				["created"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
				["lastSeen"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
				["lastIp"] = ip
			}, id);
			Log.Info($"Связь с телефоном: связан «{body.Str("name")}» ({ip})");
			hub.Notify("Телефон связан", (body.Str("name") ?? "Телефон") + " теперь работает с этим компьютером", "phonelink", "success");
			Changed();
			return Results.Json(new
			{
				token = token,
				deviceId = id,
				pcId = PcId,
				pcName = Environment.MachineName,
				version = LicenseService.AppVersion,
				relay = RelayInfo(),
				wake = WakeInfo()
			});
		}));
		app.MapGet454("/link/ping", (Func<HttpContext, IResult>)((HttpContext ctx) =>
		{
			JsonObject node = (JsonObject)ctx.Items["dev"];
			return Results.Json(new
			{
				pcId = PcId,
				pcName = Environment.MachineName,
				version = LicenseService.AppVersion,
				device = node.Str("name"),
				hosts = from a in share.Addresses()
					where !a.Virtual
					select a.Ip,
				apkVersion = ApkVersion,
				apkPort = ApkPort,
				route = (ViaRelay(ctx) ? "relay" : "lan"),
				relay = RelayInfo(),
				wake = WakeInfo()
			});
		}));
		app.MapPost463("/link/upload", (Func<HttpContext, string, Task<IResult>>)(async (HttpContext ctx, string? name) =>
		{
			JsonObject d = (JsonObject)ctx.Items["dev"];
			string safe = string.Concat((name ?? "файл").Where((char c) => !Path.GetInvalidFileNameChars().Contains(c))).Trim().TrimStart('.');
			if (safe.Length == 0)
			{
				safe = "файл";
			}
			if (safe.Length > 120)
			{
				string text = safe;
				int length = text.Length;
				int num = length - 120;
				safe = text.Substring(num, length - num);
			}
			string dir = Path.Combine(Native.Downloads(), "OmniDesk", "С телефона");
			Directory.CreateDirectory(dir);
			string file = Path.Combine(dir, safe);
			int i = 2;
			while (File.Exists(file))
			{
				file = Path.Combine(dir, $"{Path.GetFileNameWithoutExtension(safe)} ({i}){Path.GetExtension(safe)}");
				i++;
			}
			string part = file + ".part";
			try
			{
				await using (FileStream fs = File.Create(part))
				{
					await ctx.Request.Body.CopyToAsync(fs, ctx.RequestAborted);
				}
				File.Move(part, file);
			}
			catch
			{
				try
				{
					File.Delete(part);
				}
				catch
				{
				}
				throw;
			}
			hub.Notify("Файл с телефона", Path.GetFileName(file) + " — от «" + d.Str("name") + "»", null, "success", new
			{
				sharePath = file
			});
			return Results.Json(new
			{
				ok = true,
				path = file
			});
		}));
		app.MapPost459("/link/unpair", (Func<HttpContext, IResult>)((HttpContext ctx) =>
		{
			JsonObject node = (JsonObject)ctx.Items["dev"];
			Unpair(node.Str("id"));
			return Results.Json(new
			{
				ok = true
			});
		}));
		app.MapPost460("/link/notify", (Func<HttpContext, Task<IResult>>)(async (HttpContext ctx) =>
		{
			JsonObject d = (JsonObject)ctx.Items["dev"];
			JsonObject body = ((await JsonNode.ParseAsync(ctx.Request.Body)) as JsonObject) ?? new JsonObject();
			string app2 = Cut2(body.Str("app"), 40);
			string title = Cut2(body.Str("title"), 120);
			string text = Cut2(body.Str("text"), 600);
			if (title.Length == 0 && text.Length == 0)
			{
				return Results.Json(new
				{
					ok = false
				});
			}
			hub.Notify((app2.Length > 0) ? (app2 + " · " + title).Trim(new char[2] { ' ', '·' }) : title, text, "phonelink", "info", new
			{
				phone = d.Str("name"),
				app = app2
			});
			return Results.Json(new
			{
				ok = true
			});
		}));
		app.MapGet464("/ui/{**path}", (Func<string, IResult>)((string? path) =>
		{
			string uiDir = UiDir;
			if (uiDir == null)
			{
				return Results.Json(new
				{
					error = "Интерфейс недоступен: перезапустите OmniDesk"
				}, (JsonSerializerOptions?)null, (string?)null, (int?)503);
			}
			path = (path ?? "").Replace('\\', '/');
			if (path.Length == 0)
			{
				path = "renderer/mobile.html";
			}
			if (!UiRoots.Any((string r) => path.StartsWith(r, StringComparison.OrdinalIgnoreCase)))
			{
				return Results.NotFound();
			}
			string fullPath = Path.GetFullPath(Path.Combine(uiDir, path));
			return (!fullPath.StartsWith(Path.GetFullPath(uiDir), StringComparison.OrdinalIgnoreCase) || !File.Exists(fullPath)) ? Results.NotFound() : Results.File(fullPath, ContentType(fullPath), null, null, null, enableRangeProcessing: true);
		}));
		app.Map("/api/{**rest}", Proxy);
		app.Map("/ws", ProxyWs);
		app.Map("/c/{**rest}", (HttpContext ctx) => ProxyService(ctx, sp.GetService<PhoneCamService>()?.GatewayPort ?? 0, "Вебка с телефона"));
		app.Map("/t/{**rest}", (HttpContext ctx) => ProxyService(ctx, sp.GetService<TabletService>()?.GatewayPort ?? 0, "Графический планшет"));
		app.Map("/r/{**rest}", (HttpContext ctx) => ProxyService(ctx, sp.GetService<RemoteService>()?.GatewayPort ?? 0, "Пульт"));
		app.MapGet453("/", (Func<IResult>)(() => Results.Redirect("/ui/renderer/mobile.html")));
		await app.StartAsync();
		return app;
		static string? Cut(string? s, int n)
		{
			if (s != null)
			{
				if (s.Length <= n)
				{
					return s;
				}
				return s.Substring(0, n);
			}
			return null;
		}
		static string Cut2(string? s, int n)
		{
			if (s != null)
			{
				if (s.Length <= n)
				{
					return s;
				}
				return s.Substring(0, n) + "…";
			}
			return "";
		}
	}

	private void Seen(JsonObject d, string ip, string? appVersion, string via)
	{
		long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
		if (now - d.Long("lastSeen").GetValueOrDefault() >= 60000 || (ip.Length != 0 && !(d.Str("lastIp") == ip)) || !(d.Str("via") == via))
		{
			d["lastSeen"] = now;
			if (ip.Length > 0)
			{
				d["lastIp"] = ip;
			}
			d["via"] = via;
			if (!string.IsNullOrEmpty(appVersion))
			{
				d["appVersion"] = ((appVersion.Length > 20) ? appVersion.Substring(0, 20) : appVersion);
			}
			docs.Put("phone-link-devices", d, d.Str("id"));
		}
	}

	private void Fail(string ip)
	{
		_fails.AddOrUpdate(ip, (string _) => (N: 1, Until: DateTime.UtcNow.AddMinutes(10.0)), (string _, (int N, DateTime Until) f) => (!(f.Until < DateTime.UtcNow)) ? (N: f.N + 1, Until: f.Until) : (N: 1, Until: DateTime.UtcNow.AddMinutes(10.0)));
	}

	private Task Proxy(HttpContext ctx)
	{
		if (BackendSelf.Url.Length == 0)
		{
			ctx.Response.StatusCode = 503;
			return Task.CompletedTask;
		}
		if (ctx.WebSockets.IsWebSocketRequest)
		{
			return ProxyWs(ctx);
		}
		return ProxyHttp(ctx, BackendSelf.Url, backend: true);
	}

	private async Task ProxyService(HttpContext ctx, int port, string title)
	{
		if (port == 0)
		{
			ctx.Response.StatusCode = 503;
			ctx.Response.ContentType = "text/html; charset=utf-8";
			await ctx.Response.WriteAsync("<meta name=viewport content=\"width=device-width\"><p style=\"font:16px sans-serif;padding:24px\">«" + title + "» на компьютере выключен — включите его в OmniDesk на ПК.</p>");
			return;
		}
		string url = $"http://127.0.0.1:{port}";
		if (ctx.WebSockets.IsWebSocketRequest)
		{
			await ProxyWsTo(ctx, "ws://127.0.0.1:" + port + ctx.Request.Path + ctx.Request.QueryString, null);
		}
		else
		{
			await ProxyHttp(ctx, url, backend: false);
		}
	}

	private async Task ProxyHttp(HttpContext ctx, string baseUrl, bool backend)
	{
		string target = baseUrl + ctx.Request.Path + ctx.Request.QueryString;
		using HttpRequestMessage req = new HttpRequestMessage(new HttpMethod(ctx.Request.Method), target);
		StringValues value;
		int num;
		if (!(ctx.Request.ContentLength > 0))
		{
			value = ctx.Request.Headers.TransferEncoding;
			num = ((value.Count > 0) ? 1 : 0);
		}
		else
		{
			num = 1;
		}
		if (num != 0)
		{
			req.Content = new StreamContent(ctx.Request.Body);
		}
		string key;
		foreach (KeyValuePair<string, StringValues> header in ctx.Request.Headers)
		{
			header.Deconstruct(out key, out value);
			string k = key;
			StringValues v = value;
			if (!HopHeaders.Contains(k) && !req.Headers.TryAddWithoutValidation(k, (IEnumerable<string?>)v))
			{
				req.Content?.Headers.TryAddWithoutValidation(k, (IEnumerable<string?>)v);
			}
		}
		if (backend)
		{
			req.Headers.TryAddWithoutValidation("X-Omni-Token", BackendSelf.Token);
		}
		using HttpResponseMessage res = await _inner.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ctx.RequestAborted);
		ctx.Response.StatusCode = (int)res.StatusCode;
		IEnumerable<string> value2;
		foreach (KeyValuePair<string, IEnumerable<string>> header2 in res.Headers)
		{
			header2.Deconstruct(out key, out value2);
			string k2 = key;
			IEnumerable<string> v2 = value2;
			if (!HopHeaders.Contains(k2))
			{
				ctx.Response.Headers[k2] = v2.ToArray();
			}
		}
		foreach (KeyValuePair<string, IEnumerable<string>> header3 in res.Content.Headers)
		{
			header3.Deconstruct(out key, out value2);
			string k3 = key;
			IEnumerable<string> v3 = value2;
			if (!HopHeaders.Contains(k3))
			{
				ctx.Response.Headers[k3] = v3.ToArray();
			}
		}
		ctx.Response.Headers.Remove("Transfer-Encoding");
		await res.Content.CopyToAsync(ctx.Response.Body, ctx.RequestAborted);
	}

	private Task ProxyWs(HttpContext ctx)
	{
		NameValueCollection q = HttpUtility.ParseQueryString(ctx.Request.QueryString.Value ?? "");
		q["token"] = BackendSelf.Token;
		string path = (ctx.Request.Path.StartsWithSegments("/api") ? ctx.Request.Path.Value : "/ws");
		return ProxyWsTo(ctx, BackendSelf.Url.Replace("http://", "ws://") + path + "?" + q, BackendSelf.Token);
	}

	private async Task ProxyWsTo(HttpContext ctx, string target, string? token)
	{
		if (!ctx.WebSockets.IsWebSocketRequest)
		{
			ctx.Response.StatusCode = 400;
			return;
		}
		CancellationTokenSource cts;
		using (ClientWebSocket inner = new ClientWebSocket())
		{
			if (token != null)
			{
				inner.Options.SetRequestHeader("X-Omni-Token", token);
			}
			else
			{
				string ua = ctx.Request.Headers.UserAgent.ToString();
				if (ua != null && ua.Length > 0)
				{
					inner.Options.SetRequestHeader("User-Agent", ua);
				}
			}
			await inner.ConnectAsync(new Uri(target), ctx.RequestAborted);
			using WebSocket outer = await ctx.WebSockets.AcceptWebSocketAsync();
			cts = CancellationTokenSource.CreateLinkedTokenSource(ctx.RequestAborted);
			try
			{
				_003C_003Ey__InlineArray2<Task> buffer = default;
				buffer[0] = Pump(inner, outer);
				buffer[1] = Pump(outer, inner);
				await Task.WhenAll(buffer);
				try
				{
					await outer.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None);
				}
				catch
				{
				}
			}
			finally
			{
				if (cts != null)
				{
					((IDisposable)cts).Dispose();
				}
			}
		}
		async Task Pump(WebSocket from, WebSocket to)
		{
			byte[] buf = new byte[65536];
			try
			{
				while (!cts.IsCancellationRequested)
				{
					WebSocketReceiveResult r = await from.ReceiveAsync(buf, cts.Token);
					if (r.MessageType == WebSocketMessageType.Close)
					{
						break;
					}
					await to.SendAsync(buf.AsMemory(0, r.Count), r.MessageType, r.EndOfMessage, cts.Token);
				}
			}
			catch
			{
			}
			finally
			{
				cts.Cancel();
			}
		}
	}

	private static string ContentType(string file)
	{
		switch (Path.GetExtension(file).ToLowerInvariant())
		{
		case ".html":
			return "text/html; charset=utf-8";
		case ".mjs":
		case ".js":
			return "text/javascript; charset=utf-8";
		case ".css":
			return "text/css; charset=utf-8";
		case ".json":
			return "application/json; charset=utf-8";
		case ".png":
			return "image/png";
		case ".svg":
			return "image/svg+xml";
		case ".jpeg":
		case ".jpg":
			return "image/jpeg";
		case ".webp":
			return "image/webp";
		case ".ico":
			return "image/x-icon";
		case ".woff2":
			return "font/woff2";
		case ".woff":
			return "font/woff";
		case ".ttf":
			return "font/ttf";
		case ".mp3":
			return "audio/mpeg";
		case ".wav":
			return "audio/wav";
		default:
			return "application/octet-stream";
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

	private JsonObject WakeInfo()
	{
		JsonObject jsonObject = new JsonObject();
		jsonObject["targets"] = new JsonArray(((IEnumerable<JsonObject>)WakeOnLan.Targets(net)).Select((Func<JsonObject, JsonNode>)((JsonObject x) => x)).ToArray());
		jsonObject["helpers"] = (settings.At("phoneLink.wake.helpers") as JsonArray) ?? new JsonArray();
		jsonObject["wan"] = settings.At("phoneLink.wake.wan") as JsonObject;
		return jsonObject;
	}

	public async Task<object> WolState()
	{
		JsonObject win = null;
		string error = null;
		try
		{
			win = await WakeOnLan.Status();
		}
		catch (Exception ex)
		{
			error = ex.Message;
		}
		return new
		{
			windows = win,
			error = error,
			wake = WakeInfo(),
			publicIp = _publicIp,
			helper = HelperOn,
			relay = new
			{
				state = _relayState,
				error = _relayError
			}
		};
	}

	public async Task<object> ScanHelpers()
	{
		List<string> mine = (from a in share.Addresses()
			where !a.Virtual
			select a.Ip into ip
			where IPAddress.TryParse(ip, out IPAddress _)
			select ip).Distinct().ToList();
		List<string> hosts = (from h in mine.SelectMany((string ip) =>
			{
				string p = ip.Substring(0, ip.LastIndexOf('.'));
				return from i in Enumerable.Range(1, 254)
					select $"{p}.{i}";
			}).Distinct()
			where !mine.Contains(h)
			select h).ToList();
		HttpClient http = new HttpClient(new SocketsHttpHandler
		{
			ConnectTimeout = TimeSpan.FromMilliseconds(800L),
			UseProxy = false,
			SslOptions = new SslClientAuthenticationOptions
			{
				RemoteCertificateValidationCallback = (object _, X509Certificate? _, X509Chain? _, SslPolicyErrors _) => true
			}
		})
		{
			Timeout = TimeSpan.FromSeconds(2L)
		};
		try
		{
			SemaphoreSlim gate = new SemaphoreSlim(64);
			try
			{
				ConcurrentBag<JsonObject> found = new ConcurrentBag<JsonObject>();
				await Task.WhenAll(((IEnumerable<string>)hosts).Select((Func<string, Task>)(async (string h) =>
				{
					await gate.WaitAsync();
					try
					{
						JsonObject j = await http.GetFromJsonAsync<JsonObject>($"https://{h}:{Port}/link/hello");
						if (j?.Str("app") == "OmniDesk")
						{
							string wid = j.Str("wid");
							if (wid != null && wid.Length >= 16 && j.Str("id") != PcId)
							{
								found.Add(new JsonObject
								{
									["wid"] = wid,
									["name"] = j.Str("name") ?? h,
									["pcId"] = j.Str("id"),
									["ip"] = h
								});
							}
						}
					}
					catch
					{
					}
					finally
					{
						gate.Release();
					}
				})));
				List<JsonObject> list = (from x in found
					group x by x.Str("wid") into g
					select g.First() into x
					orderby x.Str("name")
					select x).ToList();
				settings.Patch(new JsonObject { ["phoneLink"] = new JsonObject { ["wake"] = new JsonObject { ["helpers"] = new JsonArray(list.Select((JsonObject x) => x.DeepClone()).ToArray()) } } });
				Log.Info($"Wake-on-LAN: помощников в сети — {list.Count}");
				Changed();
				return new
				{
					helpers = list,
					scanned = hosts.Count
				};
			}
			finally
			{
				if (gate != null)
				{
					((IDisposable)gate).Dispose();
				}
			}
		}
		finally
		{
			if (http != null)
			{
				((IDisposable)http).Dispose();
			}
		}
	}

	public object SetWan(string? host, int? port)
	{
		host = host?.Trim();
		JsonNode wan = null;
		if (!string.IsNullOrEmpty(host))
		{
			if (host.Length > 120 || host.Any((char c) =>
			{
				bool flag = char.IsWhiteSpace(c);
				bool flag2 = flag;
				if (!flag2)
				{
					bool flag3 = ((c == '/' || c == ':' || c == '@') ? true : false);
					flag2 = flag3;
				}
				return flag2;
			}))
			{
				throw new ApiException("Укажите IP или имя без http:// и порта");
			}
			int p = port ?? 9;
			if ((p < 1 || p > 65535) ? true : false)
			{
				throw new ApiException("Порт — от 1 до 65535");
			}
			wan = new JsonObject
			{
				["host"] = host,
				["port"] = p
			};
		}
		JsonObject patch = new JsonObject { ["wan"] = wan };
		settings.Patch(new JsonObject { ["phoneLink"] = new JsonObject { ["wake"] = patch } });
		return WakeInfo();
	}

	public async Task<object> Configure(bool? relay, bool? helper, bool? modules)
	{
		JsonObject p = new JsonObject();
		if (relay.HasValue)
		{
			bool r = relay == true;
			p["relay"] = r;
		}
		if (helper.HasValue)
		{
			bool h = helper == true;
			p["wakeHelper"] = h;
		}
		if (p.Count > 0)
		{
			settings.Patch(new JsonObject { ["phoneLink"] = p });
		}
		if (modules.HasValue)
		{
			bool m = modules == true;
			ShowPhoneModules(m);
		}
		if (relay.HasValue || helper.HasValue)
		{
			await RelaySync(restart: true);
		}
		Changed();
		return State();
	}
}
