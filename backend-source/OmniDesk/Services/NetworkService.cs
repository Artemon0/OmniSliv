using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using System.Xml.Linq;
using Microsoft.Win32;
using OmniDesk.Core;
using OmniDesk.Linux;

namespace OmniDesk.Services;

public sealed class NetworkService(DocStore store)
{
	public sealed record AdapterInfo(string Id, string Name, string Description, string Type, bool Up, long Speed, string Mac, int Index, List<string> Ipv4, List<string> Ipv6, List<string> Gateways, List<string> Dns, bool DnsStatic, bool Dhcp, bool Virtual, bool Primary);

	public sealed record DnsPreset(string Id, string Name, string Note, string[] Servers);

	private sealed record SpeedServer(string Name, string Ping, string Down, string? Up, bool Cloudflare);

	private sealed record TransferResult(double Mbps);

	private sealed class CountingContent : HttpContent
	{
		private readonly long _length;

		private readonly Action<int> _progress;

		public CountingContent(long length, Action<int> progress)
		{
			_length = length;
			_progress = progress;
			Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
		}

		protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
		{
			return SerializeToStreamAsync(stream, context, CancellationToken.None);
		}

		protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context, CancellationToken ct)
		{
			long sent = 0L;
			while (sent < _length)
			{
				int n = (int)Math.Min(UploadChunk.Length, _length - sent);
				await stream.WriteAsync(UploadChunk.AsMemory(0, n), ct);
				sent += n;
				_progress(n);
			}
		}

		protected override bool TryComputeLength(out long length)
		{
			length = _length;
			return true;
		}
	}

	private sealed record ProbeResult(IPAddress? Address, double? Ms, IPStatus Status);

	private sealed record ArpEntry(IPAddress Ip, string Mac);

	public sealed record WifiProfile(string Name, string Ssid, string Auth, string Cipher, string? Key, bool KeyProtected, bool Auto, string Interface, bool Connected);

	private static readonly string[] VirtualHints = new string[20]
	{
		"virtual", "hyper-v", "vmware", "virtualbox", "vbox", "tap-", "tap ", "wintun", "wireguard", "sing-box",
		"singbox", "tun", "npcap", "loopback", "vpn", "zerotier", "tailscale", "radmin", "hamachi", "bluetooth"
	};

	public static readonly DnsPreset[] Presets = new DnsPreset[8]
	{
		new DnsPreset("cloudflare", "Cloudflare", "Быстрый, без журналов", new string[4] { "1.1.1.1", "1.0.0.1", "2606:4700:4700::1111", "2606:4700:4700::1001" }),
		new DnsPreset("cloudflare-family", "Cloudflare Family", "Без вредоносных и «взрослых» сайтов", new string[4] { "1.1.1.3", "1.0.0.3", "2606:4700:4700::1113", "2606:4700:4700::1003" }),
		new DnsPreset("google", "Google", "Надёжный и быстрый", new string[4] { "8.8.8.8", "8.8.4.4", "2001:4860:4860::8888", "2001:4860:4860::8844" }),
		new DnsPreset("quad9", "Quad9", "Блокирует вредоносные домены", new string[4] { "9.9.9.9", "149.112.112.112", "2620:fe::fe", "2620:fe::9" }),
		new DnsPreset("adguard", "AdGuard", "Блокирует рекламу и трекеры", new string[4] { "94.140.14.14", "94.140.15.15", "2a10:50c0::ad1:ff", "2a10:50c0::ad2:ff" }),
		new DnsPreset("yandex", "Яндекс", "Базовый", new string[4] { "77.88.8.8", "77.88.8.1", "2a02:6b8::feed:0ff", "2a02:6b8:0:1::feed:0ff" }),
		new DnsPreset("yandex-safe", "Яндекс Безопасный", "Без мошеннических сайтов", new string[4] { "77.88.8.88", "77.88.8.2", "2a02:6b8::feed:bad", "2a02:6b8:0:1::feed:bad" }),
		new DnsPreset("opendns", "OpenDNS", "Cisco", new string[4] { "208.67.222.222", "208.67.220.220", "2620:119:35::35", "2620:119:53::53" })
	};

	private static readonly string[] BenchDomains = new string[8] { "google.com", "youtube.com", "yandex.ru", "vk.com", "github.com", "wikipedia.org", "microsoft.com", "telegram.org" };

	private const string SpeedBase = "https://speed.cloudflare.com/";

	private SpeedServer _speed;

	private bool _direct;

	private static readonly HttpClient SpeedHttp = CreateSpeedClient(useProxy: true);

	private static readonly HttpClient SpeedHttpDirect = CreateSpeedClient(useProxy: false);

	private static readonly byte[] UploadChunk = RandomChunk();

	private static readonly Dictionary<string, string?> VendorCache = new Dictionary<string, string>();

	private static readonly (int Port, string Name)[] CommonPorts = new (int, string)[22]
	{
		(21, "FTP"),
		(22, "SSH"),
		(23, "Telnet"),
		(53, "DNS"),
		(80, "HTTP"),
		(139, "NetBIOS"),
		(443, "HTTPS"),
		(445, "SMB (общие папки)"),
		(554, "RTSP (камера)"),
		(631, "IPP (принтер)"),
		(1883, "MQTT"),
		(3389, "Удалённый рабочий стол"),
		(5000, "HTTP 5000"),
		(5357, "WSD"),
		(5900, "VNC"),
		(8000, "HTTP 8000"),
		(8008, "Chromecast"),
		(8080, "HTTP 8080"),
		(8443, "HTTPS 8443"),
		(8888, "HTTP 8888"),
		(9100, "Принтер (RAW)"),
		(32400, "Plex")
	};

	private HttpClient Client
	{
		get
		{
			if (!_direct)
			{
				return SpeedHttp;
			}
			return SpeedHttpDirect;
		}
	}

	public List<AdapterInfo> Adapters()
	{
		List<AdapterInfo> list = new List<AdapterInfo>();
		NetworkInterface[] allNetworkInterfaces = NetworkInterface.GetAllNetworkInterfaces();
		foreach (NetworkInterface ni in allNetworkInterfaces)
		{
			if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback)
			{
				continue;
			}
			IPInterfaceProperties ip;
			try
			{
				ip = ni.GetIPProperties();
			}
			catch
			{
				continue;
			}
			int index = -1;
			bool dhcp = false;
			try
			{
				IPv4InterfaceProperties v4 = ip.GetIPv4Properties();
				if (v4 != null)
				{
					index = v4.Index;
					dhcp = v4.IsDhcpEnabled;
				}
			}
			catch
			{
			}
			if (index < 0)
			{
				try
				{
					index = ip.GetIPv6Properties()?.Index ?? (-1);
				}
				catch
				{
				}
			}
			if (index >= 0)
			{
				List<string> ipv4 = (from a in ip.UnicastAddresses
					where a.Address.AddressFamily == AddressFamily.InterNetwork
					select $"{a.Address}/{a.PrefixLength}").ToList();
				List<string> ipv6 = (from a in ip.UnicastAddresses
					where a.Address.AddressFamily == AddressFamily.InterNetworkV6 && !a.Address.IsIPv6LinkLocal
					select a.Address.ToString()).ToList();
				List<string> gws = (from g in ip.GatewayAddresses
					select g.Address into a
					where !a.Equals(IPAddress.Any) && !a.Equals(IPAddress.IPv6Any)
					select a.ToString()).ToList();
				List<string> dns = (from a in ip.DnsAddresses
					where !a.IsIPv6SiteLocal || !a.ToString().StartsWith("fec0:", StringComparison.OrdinalIgnoreCase)
					select a.ToString()).ToList();
				string text = (ni.Name + " " + ni.Description).ToLowerInvariant();
				NetworkInterfaceType networkInterfaceType = ni.NetworkInterfaceType;
				bool flag = ((networkInterfaceType == NetworkInterfaceType.Ppp || networkInterfaceType == NetworkInterfaceType.Tunnel) ? true : false);
				bool isVirtual = flag || VirtualHints.Any(text.Contains);
				string mac = string.Join(":", from b in ni.GetPhysicalAddress().GetAddressBytes()
					select b.ToString("X2"));
				list.Add(new AdapterInfo(ni.Id, ni.Name, ni.Description, TypeName(ni.NetworkInterfaceType), ni.OperationalStatus == OperationalStatus.Up, ni.Speed, mac, index, ipv4, ipv6, gws, dns, StaticDns(ni.Id), dhcp, isVirtual, Primary: false));
			}
		}
		AdapterInfo primary = (from a in list
			where a.Up && a.Gateways.Count > 0 && a.Ipv4.Count > 0
			orderby a.Virtual
			select a).FirstOrDefault();
		return (from a in list
			select (!(a == primary)) ? a : a with
			{
				Primary = true
			} into a
			orderby a.Primary descending, a.Up descending, a.Virtual, a.Gateways.Count descending
			select a).ToList();
	}

	private static string TypeName(NetworkInterfaceType t)
	{
		switch (t)
		{
		case NetworkInterfaceType.Wireless80211:
			return "Wi-Fi";
		case NetworkInterfaceType.Ethernet:
		case NetworkInterfaceType.FastEthernetT:
		case NetworkInterfaceType.FastEthernetFx:
		case NetworkInterfaceType.GigabitEthernet:
			return "Ethernet";
		case NetworkInterfaceType.Tunnel:
			return "Туннель";
		case NetworkInterfaceType.Ppp:
			return "PPP";
		case NetworkInterfaceType.Wwanpp:
		case NetworkInterfaceType.Wwanpp2:
			return "Мобильная сеть";
		default:
			return Enum.IsDefined(t) ? t.ToString() : "Виртуальный";
		}
	}

	private static bool StaticDns(string id)
	{
		try
		{
			string[] array = new string[2] { "Tcpip", "Tcpip6" };
			foreach (string ver in array)
			{
				using RegistryKey k = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Services\\" + ver + "\\Parameters\\Interfaces\\" + id);
				if (k?.GetValue("NameServer") is string s && !string.IsNullOrWhiteSpace(s))
				{
					return true;
				}
			}
		}
		catch
		{
		}
		return false;
	}

	public async Task<List<AdapterInfo>> SetDns(int index, List<string>? servers)
	{
		AdapterInfo adapter = Adapters().FirstOrDefault((AdapterInfo adapterInfo) => adapterInfo.Index == index) ?? throw new ApiException("Адаптер не найден", 404);
		List<string> clean = new List<string>();
		foreach (string s in servers ?? new List<string>())
		{
			if (!string.IsNullOrWhiteSpace(s))
			{
				if (!IPAddress.TryParse(s.Trim(), out IPAddress a))
				{
					throw new ApiException("Неверный адрес DNS: " + s);
				}
				clean.Add(a.ToString());
			}
		}
		if (!OperatingSystem.IsWindows())
		{
			await Task.Run(() =>
			{
				LinuxNet.SetDns(adapter.Name, clean);
			});
			Log.Info("DNS «" + adapter.Name + "»: " + ((clean.Count == 0) ? "автоматически" : string.Join(", ", clean)));
			await Task.Delay(700);
			return Adapters();
		}
		string cmd = ((clean.Count == 0) ? $"Set-DnsClientServerAddress -InterfaceIndex {index} -ResetServerAddresses -ErrorAction Stop" : $"Set-DnsClientServerAddress -InterfaceIndex {index} -ServerAddresses @({string.Join(",", clean.Select((string x) => "'" + x + "'"))}) -ErrorAction Stop");
		cmd += "; Clear-DnsClientCache; exit 0";
		string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(cmd));
		int code = await Shell.RunElevated("powershell.exe", "-NoProfile -NonInteractive -WindowStyle Hidden -ExecutionPolicy Bypass -EncodedCommand " + encoded, 45000);
		if (code != 0)
		{
			throw new ApiException($"Windows не дала сменить DNS для «{adapter.Name}» (код {code})");
		}
		Log.Info("DNS «" + adapter.Name + "»: " + ((clean.Count == 0) ? "автоматически" : string.Join(", ", clean)));
		await Task.Delay(700);
		return Adapters();
	}

	public object FlushDns()
	{
		if (!OperatingSystem.IsWindows())
		{
			return LinuxNet.FlushDns();
		}
		var (exit, output) = Shell.Run("ipconfig", "/flushdns");
		return new
		{
			ok = (exit == 0),
			output = output.Trim()
		};
	}

	public async Task<List<object>> DnsBench(List<string> servers, CancellationToken ct)
	{
		IEnumerable<Task<object>> tasks = servers.Distinct().Take(24).Select((Func<string, Task<object>>)(async (string s) =>
		{
			if (!IPAddress.TryParse(s, out IPAddress ip))
			{
				return new
				{
					server = s,
					ok = 0,
					failed = 0,
					ms = (double?)null,
					error = "неверный адрес"
				};
			}
			List<double> times = new List<double>();
			int failed = 0;
			string[] benchDomains = BenchDomains;
			foreach (string d in benchDomains)
			{
				ct.ThrowIfCancellationRequested();
				double? t = await DnsQuery(ip, d, 1500, ct);
				if (t.HasValue)
				{
					double ms = t.GetValueOrDefault();
					times.Add(ms);
				}
				else
				{
					failed++;
				}
			}
			times.Sort();
			return new
			{
				server = s,
				ok = times.Count,
				failed = failed,
				ms = ((times.Count > 0) ? new double?(Math.Round(times[times.Count / 2], 1)) : ((double?)null)),
				min = ((times.Count > 0) ? new double?(Math.Round(times[0], 1)) : ((double?)null)),
				error = (string)null
			};
		}));
		return (await Task.WhenAll(tasks)).ToList();
	}

	private static async Task<double?> DnsQuery(IPAddress server, string name, int timeoutMs, CancellationToken ct)
	{
		_ = 1;
		try
		{
			using UdpClient udp = new UdpClient(server.AddressFamily);
			udp.Connect(server, 53);
			ushort id = (ushort)Random.Shared.Next(1, 65535);
			List<byte> q = new List<byte>
			{
				(byte)(id >> 8),
				(byte)id,
				1,
				0,
				0,
				1,
				0,
				0,
				0,
				0,
				0,
				0
			};
			string[] array = name.Split('.');
			foreach (string label in array)
			{
				q.Add((byte)label.Length);
				q.AddRange(Encoding.ASCII.GetBytes(label));
			}
			q.AddRange(new _003C_003Ez__ReadOnlyArray<byte>(new byte[5] { 0, 0, 1, 0, 1 }));
			using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
			cts.CancelAfter(timeoutMs);
			Stopwatch sw = Stopwatch.StartNew();
			await udp.SendAsync(q.ToArray(), cts.Token);
			byte[] b;
			do
			{
				b = (await udp.ReceiveAsync(cts.Token)).Buffer;
			}
			while (b.Length < 12 || b[0] != (byte)(id >> 8) || b[1] != (byte)id);
			int rcode = b[3] & 0xF;
			bool flag = ((rcode == 0 || rcode == 3) ? true : false);
			return flag ? new double?(sw.Elapsed.TotalMilliseconds) : ((double?)null);
		}
		catch (OperationCanceledException) when (!ct.IsCancellationRequested)
		{
			return null;
		}
		catch (SocketException)
		{
			return null;
		}
	}

	private static List<SpeedServer> SpeedServers()
	{
		SpeedServer cf = new SpeedServer("Cloudflare", "https://speed.cloudflare.com/__down?bytes=0", "https://speed.cloudflare.com/__down?bytes=50000000", "https://speed.cloudflare.com/__up", Cloudflare: true);
		SpeedServer fsn = new SpeedServer("Hetzner · Германия", "https://fsn1-speed.hetzner.com/100MB.bin", "https://fsn1-speed.hetzner.com/1GB.bin", null, Cloudflare: false);
		SpeedServer hel = new SpeedServer("Hetzner · Финляндия", "https://hel1-speed.hetzner.com/100MB.bin", "https://hel1-speed.hetzner.com/1GB.bin", null, Cloudflare: false);
		SpeedServer ash = new SpeedServer("Hetzner · США", "https://ash-speed.hetzner.com/100MB.bin", "https://ash-speed.hetzner.com/1GB.bin", null, Cloudflare: false);
		SpeedServer ovh = new SpeedServer("OVH · Франция", "https://proof.ovh.net/files/1Mb.dat", "https://proof.ovh.net/files/1Gb.dat", null, Cloudflare: false);
		string cc = RegionService.CountryCode;
		bool flag;
		switch (cc)
		{
		case "US":
		case "CA":
		case "MX":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (flag)
		{
			int num = 4;
			List<SpeedServer> list = new List<SpeedServer>(num);
			CollectionsMarshal.SetCount(list, num);
			Span<SpeedServer> span = CollectionsMarshal.AsSpan(list);
			int num2 = 0;
			span[num2] = cf;
			num2++;
			span[num2] = ash;
			num2++;
			span[num2] = fsn;
			num2++;
			span[num2] = ovh;
			return list;
		}
		bool flag2;
		switch (cc)
		{
		case "RU":
		case "FI":
		case "EE":
		case "LV":
		case "LT":
		case "SE":
		case "NO":
		case "BY":
			flag2 = true;
			break;
		default:
			flag2 = false;
			break;
		}
		List<SpeedServer> list2;
		if (!flag2)
		{
			int num2 = 4;
			list2 = new List<SpeedServer>(num2);
			CollectionsMarshal.SetCount(list2, num2);
			Span<SpeedServer> span2 = CollectionsMarshal.AsSpan(list2);
			int num = 0;
			span2[num] = cf;
			num++;
			span2[num] = fsn;
			num++;
			span2[num] = ovh;
			num++;
			span2[num] = hel;
		}
		else
		{
			int num = 4;
			list2 = new List<SpeedServer>(num);
			CollectionsMarshal.SetCount(list2, num);
			Span<SpeedServer> span3 = CollectionsMarshal.AsSpan(list2);
			int num2 = 0;
			span3[num2] = cf;
			num2++;
			span3[num2] = hel;
			num2++;
			span3[num2] = fsn;
			num2++;
			span3[num2] = ovh;
		}
		return list2;
	}

	private async Task<(SpeedServer, Dictionary<string, string>)> PickSpeedServer(CancellationToken ct)
	{
		List<SpeedServer> servers = SpeedServers();
		bool proxied = IsProxied(new Uri("https://speed.cloudflare.com/"));
		List<(SpeedServer S, bool Direct)> cands = new List<(SpeedServer, bool)>();
		foreach (SpeedServer s in servers)
		{
			cands.Add((s, false));
		}
		if (proxied)
		{
			foreach (SpeedServer s2 in servers)
			{
				cands.Add((s2, true));
			}
		}
		CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
		try
		{
			cts.CancelAfter(6000);
			List<Task<(Dictionary<string, string> Trace, string Error)>> probes = cands.Select(((SpeedServer S, bool Direct) c) => Probe(c.S, c.Direct ? SpeedHttpDirect : SpeedHttp, cts.Token)).ToList();
			for (int i = 0; i < cands.Count; i++)
			{
				(Dictionary<string, string>, string) tuple = await probes[i];
				var (trace, _) = tuple;
				_ = tuple.Item2;
				if (trace == null)
				{
					continue;
				}
				cts.Cancel();
				_direct = cands[i].Direct;
				if (i > 0)
				{
					Log.Info($"Тест скорости: {cands[i].S.Name}{(_direct ? " напрямую" : "")}; не ответили: {string.Join("; ", probes.Take(i).Select((Task<(Dictionary<string, string> Trace, string Error)> p, int k) => cands[k].S.Name + (cands[k].Direct ? " напрямую" : "") + " — " + p.Result.Error))}");
				}
				return (cands[i].S, trace);
			}
			ct.ThrowIfCancellationRequested();
			List<string> errors = probes.Select((Task<(Dictionary<string, string> Trace, string Error)> p, int k) =>
			{
				string name = cands[k].S.Name;
				string text = (cands[k].Direct ? " (напрямую)" : (proxied ? " (через прокси)" : ""));
				return name + text + ": " + p.Result.Error;
			}).ToList();
			Log.Info("Тест скорости: серверы недоступны — " + string.Join("; ", errors));
			throw new ApiException("Серверы замера недоступны — похоже, сейчас проблемы с интернетом" + (proxied ? " (или VPN/прокси пропускает не всё)" : "") + ".\n• " + string.Join("\n• ", errors));
		}
		finally
		{
			if (cts != null)
			{
				((IDisposable)cts).Dispose();
			}
		}
	}

	private static async Task<(Dictionary<string, string>? Trace, string? Error)> Probe(SpeedServer s, HttpClient http, CancellationToken ct)
	{
		_ = 1;
		try
		{
			Dictionary<string, string> trace = new Dictionary<string, string>();
			if (s.Cloudflare)
			{
				string[] array = (await http.GetStringAsync("https://speed.cloudflare.com/cdn-cgi/trace", ct)).Split('\n');
				foreach (string line in array)
				{
					int i2 = line.IndexOf('=');
					if (i2 > 0)
					{
						string key = line.Substring(0, i2);
						string text = line;
						int num = i2 + 1;
						trace[key] = text.Substring(num, text.Length - num).Trim();
					}
				}
			}
			else
			{
				using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, s.Ping);
				req.Headers.Range = new RangeHeaderValue(0L, 0L);
				using HttpResponseMessage r = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
				r.EnsureSuccessStatusCode();
				trace["colo"] = s.Name;
			}
			return (Trace: trace, Error: null);
		}
		catch (OperationCanceledException)
		{
			return (Trace: null, Error: "нет ответа за 6 с");
		}
		catch (Exception ex2)
		{
			return (Trace: null, Error: (ex2.InnerException ?? ex2).Message);
		}
	}

	private static bool IsProxied(Uri u)
	{
		try
		{
			Uri p = HttpClient.DefaultProxy.GetProxy(u);
			return p != null && p != u;
		}
		catch
		{
			return false;
		}
	}

	private static HttpClient CreateSpeedClient(bool useProxy)
	{
		HttpClient c = new HttpClient(new SocketsHttpHandler
		{
			UseProxy = useProxy,
			MaxConnectionsPerServer = 16,
			PooledConnectionLifetime = TimeSpan.FromMinutes(2L),
			AutomaticDecompression = DecompressionMethods.None,
			ConnectTimeout = TimeSpan.FromSeconds(10L)
		})
		{
			Timeout = Timeout.InfiniteTimeSpan
		};
		c.DefaultRequestHeaders.UserAgent.ParseAdd("OmniDesk/0.1");
		c.DefaultRequestHeaders.Referrer = new Uri("https://speed.cloudflare.com/");
		return c;
	}

	private static byte[] RandomChunk()
	{
		byte[] b = new byte[65536];
		Random.Shared.NextBytes(b);
		return b;
	}

	public async IAsyncEnumerable<object> SpeedTest(double seconds, [EnumeratorCancellation] CancellationToken ct)
	{
		seconds = Math.Clamp(seconds, 4.0, 30.0);
		(SpeedServer, Dictionary<string, string>) tuple = await PickSpeedServer(ct);
		SpeedServer server = tuple.Item1;
		Dictionary<string, string> trace = tuple.Item2;
		_speed = server;
		yield return new
		{
			t = "info",
			server = server.Name,
			cloudflare = server.Cloudflare,
			direct = _direct,
			ip = trace.GetValueOrDefault("ip"),
			colo = trace.GetValueOrDefault("colo"),
			loc = trace.GetValueOrDefault("loc"),
			http = trace.GetValueOrDefault("http")
		};
		yield return new
		{
			t = "phase",
			v = "ping"
		};
		List<double> pings = new List<double>();
		for (int i = 0; i < 14; i++)
		{
			double? ms = await Latency(ct);
			if (i != 0 && ms.HasValue)
			{
				double v = ms.GetValueOrDefault();
				pings.Add(v);
				yield return new
				{
					t = "ping",
					ms = Math.Round(v, 1),
					n = pings.Count
				};
			}
		}
		if (pings.Count == 0)
		{
			throw new ApiException("Сервер теста не отвечает");
		}
		List<double> sorted = pings.OrderBy((double result) => result).ToList();
		double ping = sorted[sorted.Count / 2];
		double jitter = ((pings.Count > 1) ? pings.Zip(pings.Skip(1), (double a, double b) => Math.Abs(a - b)).Average() : 0.0);
		yield return new
		{
			t = "latency",
			ping = Math.Round(ping, 1),
			jitter = Math.Round(jitter, 1),
			min = Math.Round(sorted[0], 1)
		};
		double down = 0.0;
		double up = 0.0;
		yield return new
		{
			t = "phase",
			v = "download"
		};
		await foreach (object x in Transfer(upload: false, seconds, ct))
		{
			if (!(x is TransferResult r))
			{
				yield return x;
			}
			else
			{
				down = r.Mbps;
			}
		}
		yield return new
		{
			t = "download",
			mbps = Math.Round(down, 2)
		};
		double? upOrNull = null;
		if (server.Up != null)
		{
			yield return new
			{
				t = "phase",
				v = "upload"
			};
			await foreach (object x2 in Transfer(upload: true, Math.Max(4.0, seconds * 0.8), ct))
			{
				if (!(x2 is TransferResult r2))
				{
					yield return x2;
				}
				else
				{
					up = r2.Mbps;
				}
			}
			upOrNull = Math.Round(up, 2);
		}
		yield return new
		{
			t = "upload",
			mbps = upOrNull,
			note = ((server.Up == null) ? ("Отдача не измерена: Cloudflare недоступен, а " + server.Name + " принимает только загрузку") : null)
		};
		int num = -1;
		JsonObject doc = new JsonObject
		{
			["at"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
			["download"] = Math.Round(down, 2),
			["upload"] = upOrNull,
			["ping"] = Math.Round(ping, 1),
			["jitter"] = Math.Round(jitter, 1),
			["ip"] = trace.GetValueOrDefault("ip"),
			["colo"] = trace.GetValueOrDefault("colo"),
			["loc"] = trace.GetValueOrDefault("loc"),
			["adapter"] = Adapters().FirstOrDefault((AdapterInfo a) => a.Primary)?.Name
		};
		JsonObject saved = store.Put("speedtests", doc);
		IEnumerator<JsonObject> enumerator = (from d in store.List("speedtests")
			orderby d.Long("at").GetValueOrDefault() descending
			select d).Skip(50).GetEnumerator();
		try
		{
			while (enumerator.MoveNext())
			{
				JsonObject old = enumerator.Current;
				string id = old.Str("id");
				if (id != null)
				{
					store.Delete("speedtests", id);
				}
			}
		}
		finally
		{
			if (num == -1)
			{
				enumerator?.Dispose();
			}
		}
		yield return new
		{
			t = "done",
			result = saved
		};
	}

	private async Task<double?> Latency(CancellationToken ct)
	{
		try
		{
			using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
			cts.CancelAfter(5000);
			Stopwatch sw = Stopwatch.StartNew();
			using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, _speed.Ping);
			if (!_speed.Cloudflare)
			{
				req.Headers.Range = new RangeHeaderValue(0L, 0L);
			}
			using HttpResponseMessage r = await Client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cts.Token);
			double ms = sw.Elapsed.TotalMilliseconds;
			if (r.Headers.TryGetValues("Server-Timing", out IEnumerable<string> st))
			{
				foreach (Match m in Regex.Matches(string.Join(",", st), "dur=([\\d.]+)"))
				{
					if (double.TryParse(m.Groups[1].Value, CultureInfo.InvariantCulture, out var server))
					{
						ms -= server;
					}
				}
			}
			return Math.Max(0.1, ms);
		}
		catch (OperationCanceledException) when (!ct.IsCancellationRequested)
		{
			return null;
		}
		catch (HttpRequestException)
		{
			return null;
		}
	}

	private async IAsyncEnumerable<object> Transfer(bool upload, double seconds, [EnumeratorCancellation] CancellationToken ct)
	{
		long total = 0L;
		int errors = 0;
		string lastError = null;
		string phase = (upload ? "upload" : "download");
		CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
		try
		{
			Task[] workers = (from _ in Enumerable.Range(0, upload ? 4 : 6)
				select Task.Run(async () =>
				{
					byte[] buf = new byte[131072];
					while (!cts.IsCancellationRequested)
					{
						try
						{
							if (upload)
							{
								using CountingContent content = new CountingContent(8388608L, (int num) =>
								{
									Interlocked.Add(ref total, num);
								});
								using (await Client.PostAsync(_speed.Up, content, cts.Token))
								{
								}
							}
							else
							{
								using HttpResponseMessage r = await Client.GetAsync(_speed.Down, HttpCompletionOption.ResponseHeadersRead, cts.Token);
								r.EnsureSuccessStatusCode();
								await using Stream s = await r.Content.ReadAsStreamAsync(cts.Token);
								int n;
								while ((n = await s.ReadAsync(buf, cts.Token)) > 0)
								{
									Interlocked.Add(ref total, n);
								}
							}
						}
						catch (OperationCanceledException) when (cts.IsCancellationRequested)
						{
							break;
						}
						catch (Exception ex2)
						{
							lastError = ex2.Message;
							if (Interlocked.Increment(ref errors) > 30)
							{
								break;
							}
							try
							{
								await Task.Delay(300, cts.Token);
							}
							catch
							{
								break;
							}
						}
					}
				})).ToArray();
			List<(double T, long B)> samples = new List<(double, long)> { (0.0, 0L) };
			Stopwatch sw = Stopwatch.StartNew();
			(double, long) tuple;
			while (sw.Elapsed.TotalSeconds < seconds && errors <= 30)
			{
				await Task.Delay(250, ct);
				double now = sw.Elapsed.TotalSeconds;
				long bytes = Interlocked.Read(in total);
				samples.Add((now, bytes));
				(double, long) back = samples.LastOrDefault(((double T, long B) s) => now - s.T >= 1.0);
				tuple = back;
				if (tuple.Item1 == 0.0 && tuple.Item2 == 0L)
				{
					back = samples[0];
				}
				double mbps = ((now - back.Item1 > 0.0) ? ((double)((bytes - back.Item2) * 8) / 1000000.0 / (now - back.Item1)) : 0.0);
				yield return new
				{
					t = "progress",
					phase = phase,
					mbps = Math.Round(mbps, 2),
					pct = Math.Min(100.0, Math.Round(now / seconds * 100.0)),
					bytes = bytes
				};
			}
			cts.Cancel();
			try
			{
				await Task.WhenAll(workers);
			}
			catch
			{
			}
			(double, long) last = samples[samples.Count - 1];
			if (last.Item2 == 0L)
			{
				throw new ApiException("Не удалось " + (upload ? "отправить" : "загрузить") + " данные: " + (lastError ?? "нет ответа"));
			}
			(double, long) warm = samples.FirstOrDefault(((double T, long B) s) => s.T >= 1.0);
			tuple = warm;
			if ((tuple.Item1 == 0.0 && tuple.Item2 == 0L) || last.Item1 - warm.Item1 < 0.5)
			{
				warm = samples[0];
			}
			yield return new TransferResult((double)((last.Item2 - warm.Item2) * 8) / 1000000.0 / Math.Max(0.001, last.Item1 - warm.Item1));
		}
		finally
		{
			if (cts != null)
			{
				((IDisposable)cts).Dispose();
			}
		}
	}

	private static async Task<IPAddress> Resolve(string host, CancellationToken ct)
	{
		host = host.Trim();
		if (Uri.TryCreate(host, UriKind.Absolute, out Uri u) && !string.IsNullOrEmpty(u.Host))
		{
			host = u.Host;
		}
		if (string.IsNullOrWhiteSpace(host))
		{
			throw new ApiException("Укажите адрес или домен");
		}
		if (IPAddress.TryParse(host, out IPAddress ip))
		{
			return ip;
		}
		try
		{
			IPAddress[] all = await Dns.GetHostAddressesAsync(host, ct);
			return all.FirstOrDefault((IPAddress a) => a.AddressFamily == AddressFamily.InterNetwork) ?? all.FirstOrDefault() ?? throw new ApiException("Не удалось найти адрес " + host);
		}
		catch (SocketException)
		{
			throw new ApiException("Домен не найден: " + host);
		}
	}

	public async IAsyncEnumerable<object> Ping(string host, int count, [EnumeratorCancellation] CancellationToken ct)
	{
		IPAddress ip = await Resolve(host, ct);
		yield return new
		{
			t = "start",
			host = host,
			ip = ip.ToString()
		};
		using Ping ping = new Ping();
		byte[] buffer = PingPayload(32);
		for (int seq = 1; count <= 0 || seq <= count; seq++)
		{
			long started = Stopwatch.GetTimestamp();
			PingReply reply = null;
			string error = null;
			try
			{
				reply = await ping.SendPingAsync(ip, TimeSpan.FromMilliseconds(2000L), buffer, new PingOptions(128, dontFragment: true), ct);
			}
			catch (OperationCanceledException)
			{
				yield break;
			}
			catch (PingException ex2)
			{
				error = ex2.InnerException?.Message ?? ex2.Message;
			}
			PingReply pingReply = reply;
			bool ok = pingReply != null && pingReply.Status == IPStatus.Success;
			yield return new
			{
				t = "reply",
				seq = seq,
				ok = ok,
				ms = (ok ? new long?(reply.RoundtripTime) : ((long?)null)),
				ttl = ((!ok) ? ((int?)null) : reply.Options?.Ttl),
				status = (error ?? StatusText(reply?.Status))
			};
			int wait = 1000 - (int)Stopwatch.GetElapsedTime(started).TotalMilliseconds;
			if (wait > 0)
			{
				await Task.Delay(wait, ct);
			}
		}
		yield return new
		{
			t = "end"
		};
	}

	private static byte[] PingPayload(int size)
	{
		if (!OperatingSystem.IsWindows())
		{
			return Array.Empty<byte>();
		}
		return new byte[size];
	}

	private static string StatusText(IPStatus? s)
	{
		switch (s)
		{
		case IPStatus.Success:
			return "ok";
		case IPStatus.TimedOut:
			return "нет ответа";
		case IPStatus.DestinationHostUnreachable:
			return "узел недоступен";
		case IPStatus.DestinationNetworkUnreachable:
			return "сеть недоступна";
		case IPStatus.TtlExpired:
		case IPStatus.TimeExceeded:
			return "TTL истёк";
		case IPStatus.PacketTooBig:
			return "пакет слишком большой";
		case null:
			return "ошибка";
		default:
			return s.ToString();
		}
	}

	public async IAsyncEnumerable<object> Traceroute(string host, int maxHops, [EnumeratorCancellation] CancellationToken ct)
	{
		maxHops = Math.Clamp(maxHops, 1, 64);
		IPAddress ip = await Resolve(host, ct);
		yield return new
		{
			t = "start",
			host = host,
			ip = ip.ToString(),
			maxHops = maxHops
		};
		Channel<object> ch = Channel.CreateUnbounded<object>();
		Task.Run(async () =>
		{
			List<Task> names = new List<Task>();
			bool reached = false;
			try
			{
				for (int ttl = 1; ttl <= maxHops; ttl++)
				{
					if (ct.IsCancellationRequested)
					{
						break;
					}
					ProbeResult[] probes = await Task.WhenAll(from _ in Enumerable.Range(0, 3)
						select Probe(ip, ttl, 2000, ct));
					IPAddress addr = probes.Select((ProbeResult p) => p.Address).FirstOrDefault((IPAddress a) => a != null);
					reached = probes.Any((ProbeResult p) => p.Status == IPStatus.Success);
					int hop = ttl;
					ch.Writer.TryWrite(new
					{
						t = "hop",
						hop = hop,
						ip = addr?.ToString(),
						rtt = probes.Select((ProbeResult p) => p.Ms).ToArray(),
						reached = reached,
						isPrivate = (addr != null && IsPrivate(addr))
					});
					if (addr != null)
					{
						names.Add(Task.Run(async () =>
						{
							string name = await ReverseName(addr, 2500);
							if (name != null)
							{
								ch.Writer.TryWrite(new
								{
									t = "name",
									hop = hop,
									name = name
								});
							}
						}));
					}
					if (reached)
					{
						break;
					}
				}
				await Task.WhenAll(names);
				ch.Writer.TryWrite(new
				{
					t = "end",
					reached = reached
				});
			}
			catch (OperationCanceledException)
			{
			}
			catch (Exception ex2)
			{
				ch.Writer.TryWrite(new
				{
					t = "err",
					v = ex2.Message
				});
			}
			finally
			{
				ch.Writer.TryComplete();
			}
		}, ct);
		await foreach (object item in ch.Reader.ReadAllAsync(ct))
		{
			yield return item;
		}
	}

	private static async Task<ProbeResult> Probe(IPAddress ip, int ttl, int timeoutMs, CancellationToken ct)
	{
		using Ping p = new Ping();
		Stopwatch sw = Stopwatch.StartNew();
		try
		{
			PingReply r = await p.SendPingAsync(ip, TimeSpan.FromMilliseconds(timeoutMs), PingPayload(32), new PingOptions(ttl, dontFragment: true), ct);
			double ms = Math.Round(sw.Elapsed.TotalMilliseconds, 1);
			ProbeResult result;
			switch (r.Status)
			{
			case IPStatus.Success:
				result = new ProbeResult(r.Address, (r.RoundtripTime > 0) ? ((double)r.RoundtripTime) : ms, r.Status);
				break;
			case IPStatus.TtlExpired:
			case IPStatus.TimeExceeded:
				result = new ProbeResult(r.Address, ms, r.Status);
				break;
			case IPStatus.TimedOut:
				result = new ProbeResult(null, null, r.Status);
				break;
			default:
			{
				IPAddress a = r.Address;
				result = new ProbeResult((a != null && !a.Equals(IPAddress.Any)) ? a : null, ms, r.Status);
				break;
			}
			}
			return result;
		}
		catch (PingException)
		{
			return new ProbeResult(null, null, IPStatus.Unknown);
		}
	}

	private static async Task<string?> ReverseName(IPAddress ip, int timeoutMs)
	{
		try
		{
			Task<IPHostEntry> t = Dns.GetHostEntryAsync(ip);
			if (await Task.WhenAny(t, Task.Delay(timeoutMs)) != t)
			{
				return null;
			}
			string name = t.Result.HostName;
			return (string.IsNullOrWhiteSpace(name) || name == ip.ToString()) ? null : name;
		}
		catch
		{
			return null;
		}
	}

	private static bool IsPrivate(IPAddress ip)
	{
		if (ip.AddressFamily == AddressFamily.InterNetworkV6)
		{
			if (!ip.IsIPv6LinkLocal && !ip.IsIPv6SiteLocal)
			{
				return ip.IsIPv6UniqueLocal;
			}
			return true;
		}
		byte[] b = ip.GetAddressBytes();
		if (b[0] != 10 && (b[0] != 172 || b[1] < 16 || b[1] > 31) && (b[0] != 192 || b[1] != 168) && (b[0] != 100 || b[1] < 64 || b[1] > 127) && b[0] != 127)
		{
			if (b[0] == 169)
			{
				return b[1] == 254;
			}
			return false;
		}
		return true;
	}

	public async IAsyncEnumerable<object> ScanLan(string? adapterId, [EnumeratorCancellation] CancellationToken ct)
	{
		List<AdapterInfo> adapters = Adapters();
		AdapterInfo ad = ((adapterId != null) ? adapters.FirstOrDefault((AdapterInfo a) => a.Id == adapterId) : null) ?? adapters.FirstOrDefault((AdapterInfo a) => a.Primary) ?? adapters.FirstOrDefault((AdapterInfo a) => a.Up && a.Ipv4.Count > 0) ?? throw new ApiException("Нет подключённого сетевого адаптера с IPv4");
		string cidr = ad.Ipv4.FirstOrDefault((string x) => !x.StartsWith("169.254.")) ?? ad.Ipv4.FirstOrDefault() ?? throw new ApiException("У адаптера нет IPv4 адреса");
		IPAddress self = IPAddress.Parse(cidr.Substring(0, cidr.IndexOf('/')));
		string text = cidr;
		int num = cidr.IndexOf('/') + 1;
		int prefix = int.Parse(text.Substring(num, text.Length - num));
		bool limited = prefix < 22;
		if (limited)
		{
			prefix = 24;
		}
		uint selfU = ToUInt(self);
		uint mask = ((prefix != 0) ? ((uint)(-1 << 32 - prefix)) : 0u);
		uint network = selfU & mask;
		uint broadcast = network | ~mask;
		List<IPAddress> hosts = new List<IPAddress>();
		for (uint u = network + 1; u < broadcast; u++)
		{
			hosts.Add(FromUInt(u));
		}
		IPAddress gateway = ad.Gateways.Select((string g) => (!IPAddress.TryParse(g, out IPAddress address)) ? null : address).FirstOrDefault((IPAddress a) => a != null && a.AddressFamily == AddressFamily.InterNetwork);
		yield return new
		{
			t = "start",
			adapter = ad.Name,
			adapterId = ad.Id,
			network = $"{FromUInt(network)}/{prefix}",
			total = hosts.Count,
			self = self.ToString(),
			gateway = gateway?.ToString(),
			limited = limited
		};
		Channel<object> ch = Channel.CreateUnbounded<object>();
		ConcurrentDictionary<string, bool> found = new ConcurrentDictionary<string, bool>();
		int done = 0;
		Task.Run(async () =>
		{
			_ = 1;
			try
			{
				SemaphoreSlim gate = new SemaphoreSlim(96);
				try
				{
					List<Task> tasks = ((IEnumerable<IPAddress>)hosts).Select((Func<IPAddress, Task>)(async (IPAddress h) =>
					{
						await gate.WaitAsync(ct);
						try
						{
							using Ping p = new Ping();
							PingReply r = await p.SendPingAsync(h, TimeSpan.FromMilliseconds(900L), PingPayload(16), new PingOptions(64, dontFragment: true), ct);
							if (r.Status == IPStatus.Success && found.TryAdd(h.ToString(), value: true))
							{
								ch.Writer.TryWrite(new
								{
									t = "device",
									ip = h.ToString(),
									rtt = r.RoundtripTime,
									ping = true
								});
							}
						}
						catch (OperationCanceledException)
						{
							throw;
						}
						catch
						{
						}
						finally
						{
							gate.Release();
							Interlocked.Increment(ref done);
						}
					})).ToList();
					Task.Run(async () =>
					{
						while (Volatile.Read(in done) < hosts.Count && !ct.IsCancellationRequested)
						{
							ch.Writer.TryWrite(new
							{
								t = "progress",
								done = Volatile.Read(in done),
								total = hosts.Count
							});
							await Task.Delay(300, ct);
						}
					}, ct);
					await Task.WhenAll(tasks);
					ch.Writer.TryWrite(new
					{
						t = "progress",
						done = hosts.Count,
						total = hosts.Count
					});
					List<ArpEntry> arp = (from arpEntry in ArpTable()
						where (ToUInt(arpEntry.Ip) & mask) == network
						select arpEntry).ToList();
					foreach (ArpEntry e in arp)
					{
						string ipText = e.Ip.ToString();
						bool fresh = found.TryAdd(ipText, value: true);
						ch.Writer.TryWrite(new
						{
							t = "device",
							ip = ipText,
							mac = e.Mac,
							randomMac = IsRandomMac(e.Mac),
							ping = (fresh ? new bool?(false) : ((bool?)null))
						});
					}
					found.TryAdd(self.ToString(), value: true);
					ch.Writer.TryWrite(new
					{
						t = "device",
						ip = self.ToString(),
						mac = ad.Mac,
						self = true,
						name = Environment.MachineName,
						ping = true
					});
					if (gateway != null)
					{
						ch.Writer.TryWrite(new
						{
							t = "device",
							ip = gateway.ToString(),
							gateway = true
						});
					}
					await Task.WhenAll(found.Keys.Where((string k) => k != self.ToString()).Select((Func<string, Task>)(async (string k) =>
					{
						string name = await ReverseName(IPAddress.Parse(k), 2500);
						if (name != null)
						{
							ch.Writer.TryWrite(new
							{
								t = "device",
								ip = k,
								name = name
							});
						}
					})));
					ch.Writer.TryWrite(new
					{
						t = "end",
						count = found.Count
					});
				}
				finally
				{
					if (gate != null)
					{
						((IDisposable)gate).Dispose();
					}
				}
			}
			catch (OperationCanceledException)
			{
			}
			catch (Exception ex2)
			{
				ch.Writer.TryWrite(new
				{
					t = "err",
					v = ex2.Message
				});
			}
			finally
			{
				ch.Writer.TryComplete();
			}
		}, ct);
		await foreach (object item in ch.Reader.ReadAllAsync(ct))
		{
			yield return item;
		}
	}

	private static uint ToUInt(IPAddress ip)
	{
		byte[] b = ip.GetAddressBytes();
		return (uint)((b[0] << 24) | (b[1] << 16) | (b[2] << 8) | b[3]);
	}

	private static IPAddress FromUInt(uint u)
	{
		_003C_003Ey__InlineArray4<byte> buffer = default;
		buffer[0] = (byte)(u >> 24);
		buffer[1] = (byte)(u >> 16);
		buffer[2] = (byte)(u >> 8);
		buffer[3] = (byte)u;
		return new IPAddress(buffer);
	}

	private static bool IsRandomMac(string mac)
	{
		if (mac.Length >= 2)
		{
			return (Convert.ToByte(mac.Substring(0, 2), 16) & 2) != 0;
		}
		return false;
	}

	[DllImport("iphlpapi.dll")]
	private static extern int GetIpNetTable(nint table, ref int size, bool order);

	private static List<ArpEntry> ArpTable()
	{
		if (!OperatingSystem.IsWindows())
		{
			return (from e in LinuxNet.Arp()
				where (Convert.ToByte(e.Mac.Substring(0, 2), 16) & 1) == 0
				select new ArpEntry(e.Ip, e.Mac)).ToList();
		}
		int size = 0;
		GetIpNetTable(IntPtr.Zero, ref size, order: true);
		if (size <= 0)
		{
			return new List<ArpEntry>();
		}
		nint buf = Marshal.AllocHGlobal(size);
		try
		{
			if (GetIpNetTable(buf, ref size, order: true) != 0)
			{
				return new List<ArpEntry>();
			}
			int n = Marshal.ReadInt32(buf);
			List<ArpEntry> list = new List<ArpEntry>();
			for (int i = 0; i < n; i++)
			{
				nint row = buf + 4 + i * 24;
				int len = Marshal.ReadInt32(row, 4);
				int type = Marshal.ReadInt32(row, 20);
				if (type == 2 || len != 6)
				{
					continue;
				}
				byte[] mac = new byte[6];
				Marshal.Copy(row + 8, mac, 0, 6);
				if (!mac.All((byte b) => b == 0) && !mac.All((byte b) => b == byte.MaxValue) && (mac[0] & 1) == 0)
				{
					uint addr = (uint)Marshal.ReadInt32(row, 16);
					IPAddress ip = new IPAddress(addr);
					list.Add(new ArpEntry(ip, string.Join(":", mac.Select((byte b) => b.ToString("X2")))));
				}
			}
			return list;
		}
		finally
		{
			Marshal.FreeHGlobal(buf);
		}
	}

	public async Task<string?> Vendor(string mac, CancellationToken ct)
	{
		string hex = new string(mac.Where(Uri.IsHexDigit).ToArray()).ToUpperInvariant();
		if (hex.Length < 6)
		{
			throw new ApiException("Неверный MAC");
		}
		string oui = $"{hex.Substring(0, 2)}:{hex.Substring(2, 2)}:{hex.Substring(4, 2)}";
		lock (VendorCache)
		{
			if (VendorCache.TryGetValue(oui, out string cached))
			{
				return cached;
			}
		}
		using HttpResponseMessage r = await Http.Client.GetAsync("https://api.macvendors.com/" + oui, ct);
		string vendor = null;
		if (r.IsSuccessStatusCode)
		{
			vendor = (await r.Content.ReadAsStringAsync(ct)).Trim();
		}
		else if (r.StatusCode == HttpStatusCode.TooManyRequests)
		{
			throw new ApiException("Сервис производителей просит подождать — попробуйте через минуту", 429);
		}
		lock (VendorCache)
		{
			VendorCache[oui] = vendor;
		}
		return vendor;
	}

	public async Task<List<object>> Ports(string host, CancellationToken ct)
	{
		IPAddress ip = await Resolve(host, ct);
		return (from x in await Task.WhenAll(CommonPorts.Select(async ((int Port, string Name) p) =>
			{
				using TcpClient c = new TcpClient(ip.AddressFamily);
				using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
				cts.CancelAfter(900);
				try
				{
					await c.ConnectAsync(ip, p.Port, cts.Token);
					return new
					{
						port = p.Port,
						name = p.Name
					};
				}
				catch
				{
					return (object)null;
				}
			}))
			where x != null
			select (x)).ToList();
	}

	public object Wake(string mac)
	{
		string hex = new string(mac.Where(Uri.IsHexDigit).ToArray());
		if (hex.Length != 12)
		{
			throw new ApiException("Неверный MAC адрес");
		}
		byte[] m = Convert.FromHexString(hex);
		byte[] packet = new byte[102];
		for (int i = 0; i < 6; i++)
		{
			packet[i] = byte.MaxValue;
		}
		for (int j = 0; j < 16; j++)
		{
			Buffer.BlockCopy(m, 0, packet, 6 + j * 6, 6);
		}
		using UdpClient udp = new UdpClient
		{
			EnableBroadcast = true
		};
		List<IPAddress> targets = new List<IPAddress> { IPAddress.Broadcast };
		foreach (AdapterInfo a in from adapterInfo in Adapters()
			where adapterInfo.Up && !adapterInfo.Virtual
			select adapterInfo)
		{
			foreach (string c in a.Ipv4)
			{
				IPAddress ip = IPAddress.Parse(c.Substring(0, c.IndexOf('/')));
				string text = c;
				int num = c.IndexOf('/') + 1;
				int prefix = int.Parse(text.Substring(num, text.Length - num));
				uint mask = ((prefix != 0) ? ((uint)(-1 << 32 - prefix)) : 0u);
				targets.Add(FromUInt(ToUInt(ip) | ~mask));
			}
		}
		foreach (IPAddress t in targets.Distinct())
		{
			int[] array = new int[2] { 9, 7 };
			foreach (int port in array)
			{
				try
				{
					udp.Send(packet, packet.Length, new IPEndPoint(t, port));
				}
				catch
				{
				}
			}
		}
		return new
		{
			ok = true,
			sentTo = from iPAddress in targets.Distinct()
				select iPAddress.ToString()
		};
	}

	public object WifiProfiles()
	{
		if (!OperatingSystem.IsWindows())
		{
			(bool Available, string? Reason, List<LinuxNet.Wifi> List) tuple = LinuxNet.WifiProfiles();
			bool ok = tuple.Available;
			string reason = tuple.Reason;
			List<LinuxNet.Wifi> nets = tuple.List;
			List<WifiProfile> profiles = nets.Select((LinuxNet.Wifi w) => new WifiProfile(w.Name, w.Ssid, w.Auth, (w.Auth == "Открытая") ? "—" : "AES", w.Key, w.Key == null && w.Auth != "Открытая", w.Auto, w.Device, w.Connected)).ToList();
			return new
			{
				available = ok,
				reason = reason,
				profiles = profiles,
				needAdmin = false
			};
		}
		List<WifiProfile> res = new List<WifiProfile>();
		nint handle = IntPtr.Zero;
		int err = WlanOpenHandle(2u, IntPtr.Zero, out var negotiatedVersion, out handle);
		switch (err)
		{
		case 2:
		case 1062:
			return new
			{
				available = false,
				reason = "Служба WLAN не запущена или на компьютере нет Wi-Fi",
				profiles = res,
				needAdmin = false
			};
		default:
			return new
			{
				available = false,
				reason = $"WLAN API: ошибка {err}",
				profiles = res,
				needAdmin = false
			};
		case 0:
		{
			try
			{
				if (WlanEnumInterfaces(handle, IntPtr.Zero, out var ifList) != 0)
				{
					return new
					{
						available = false,
						reason = "Не удалось получить адаптеры Wi-Fi",
						profiles = res,
						needAdmin = false
					};
				}
				try
				{
					int count = Marshal.ReadInt32(ifList);
					for (int i = 0; i < count; i++)
					{
						nint info = ifList + 8 + i * 532;
						Guid guid = Marshal.PtrToStructure<Guid>(info);
						string desc = Marshal.PtrToStringUni(info + 16) ?? "";
						string connected = CurrentProfile(handle, guid);
						if (WlanGetProfileList(handle, ref guid, IntPtr.Zero, out var pList) != 0)
						{
							continue;
						}
						try
						{
							int n = Marshal.ReadInt32(pList);
							for (int j = 0; j < n; j++)
							{
								string name = Marshal.PtrToStringUni(pList + 8 + j * 516) ?? "";
								uint flags = 4u;
								if (WlanGetProfile(handle, ref guid, name, IntPtr.Zero, out var xmlPtr, ref flags, out negotiatedVersion) != 0)
								{
									continue;
								}
								try
								{
									string xml = Marshal.PtrToStringUni(xmlPtr) ?? "";
									WifiProfile p = ParseProfile(xml, desc, name == connected);
									if ((object)p != null)
									{
										res.Add(p);
									}
								}
								finally
								{
									WlanFreeMemory(xmlPtr);
								}
							}
						}
						finally
						{
							WlanFreeMemory(pList);
						}
					}
				}
				finally
				{
					WlanFreeMemory(ifList);
				}
			}
			finally
			{
				WlanCloseHandle(handle, IntPtr.Zero);
			}
			List<WifiProfile> sorted = res.OrderByDescending((WifiProfile wifiProfile) => wifiProfile.Connected).ThenBy((WifiProfile wifiProfile) => wifiProfile.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
			return new
			{
				available = true,
				reason = (string)null,
				profiles = sorted,
				needAdmin = sorted.Any((WifiProfile wifiProfile) => wifiProfile.KeyProtected)
			};
		}
		}
	}

	public async Task<object> WifiProfilesElevated()
	{
		if (!OperatingSystem.IsWindows())
		{
			throw new ApiException("В Linux пароли сетей отдаёт NetworkManager; если пароль скрыт — посмотрите его командой: sudo nmcli -s -g 802-11-wireless-security.psk connection show «имя сети»");
		}
		string dir = Path.Combine(Path.GetTempPath(), "omni-wifi-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(dir);
		try
		{
			int code = await Shell.RunElevated("netsh.exe", "wlan export profile key=clear folder=\"" + dir + "\"", 30000);
			HashSet<string> connected = new HashSet<string>();
			nint handle = IntPtr.Zero;
			if (WlanOpenHandle(2u, IntPtr.Zero, out var _, out handle) == 0)
			{
				try
				{
					if (WlanEnumInterfaces(handle, IntPtr.Zero, out var ifList) == 0)
					{
						for (int i = 0; i < Marshal.ReadInt32(ifList); i++)
						{
							string c = CurrentProfile(handle, Marshal.PtrToStructure<Guid>(ifList + 8 + i * 532));
							if (c != null)
							{
								connected.Add(c);
							}
						}
						WlanFreeMemory(ifList);
					}
				}
				finally
				{
					WlanCloseHandle(handle, IntPtr.Zero);
				}
			}
			List<WifiProfile> list = (from p in Directory.EnumerateFiles(dir, "*.xml").Select((string f) =>
				{
					string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(f);
					string xml = File.ReadAllText(f);
					WifiProfile wifiProfile = ParseProfile(xml, fileNameWithoutExtension.Contains('-') ? fileNameWithoutExtension.Substring(0, fileNameWithoutExtension.IndexOf('-')) : "", connected: false);
					return (!(wifiProfile == null)) ? wifiProfile with
					{
						Connected = connected.Contains(wifiProfile.Name)
					} : null;
				})
				where p != null
				select (p) into p
				orderby p.Connected descending
				select p).ThenBy((WifiProfile p) => p.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
			if (list.Count == 0 && code != 0)
			{
				throw new ApiException($"netsh завершился с кодом {code}");
			}
			return new
			{
				available = true,
				reason = (string)null,
				profiles = list,
				needAdmin = false
			};
		}
		finally
		{
			try
			{
				Directory.Delete(dir, recursive: true);
			}
			catch (Exception ex)
			{
				Log.Error("Не удалось удалить временную папку профилей Wi-Fi", ex);
			}
		}
	}

	private static WifiProfile? ParseProfile(string xml, string iface, bool connected)
	{
		try
		{
			XDocument doc = XDocument.Parse(xml);
			string name = El(doc, "name")?.Value ?? "";
			XElement ssidEl = El(El(doc, "SSIDConfig"), "SSID");
			string ssid = El(ssidEl, "name")?.Value ?? name;
			string auth = El(doc, "authentication")?.Value ?? "";
			string cipher = El(doc, "encryption")?.Value ?? "";
			XElement shared = El(doc, "sharedKey");
			string key = El(shared, "keyMaterial")?.Value;
			bool prot = string.Equals(El(shared, "protected")?.Value, "true", StringComparison.OrdinalIgnoreCase);
			bool auto = !string.Equals(El(doc, "connectionMode")?.Value, "manual", StringComparison.OrdinalIgnoreCase);
			if (prot)
			{
				key = null;
			}
			return new WifiProfile(name, ssid, AuthName(auth), cipher, key, prot, auto, iface, connected);
		}
		catch
		{
			return null;
		}
		static XElement? El(XContainer? parent, string text)
		{
			return parent?.Descendants().FirstOrDefault((XElement e) => e.Name.LocalName == text);
		}
	}

	private static string AuthName(string a)
	{
		switch (a)
		{
		case "open":
			return "Открытая";
		case "WPA2PSK":
			return "WPA2-Personal";
		case "WPA3SAE":
			return "WPA3-Personal";
		case "WPAPSK":
			return "WPA-Personal";
		case "WPA2":
			return "WPA2-Enterprise";
		case "WPA3ENT":
		case "WPA3ENT192":
			return "WPA3-Enterprise";
		case "WPA":
			return "WPA-Enterprise";
		case "shared":
			return "WEP";
		case "OWE":
			return "Enhanced Open";
		default:
			return a;
		}
	}

	private static string? CurrentProfile(nint handle, Guid guid)
	{
		if (WlanQueryInterface(handle, ref guid, 7, IntPtr.Zero, out var _, out var data, IntPtr.Zero) != 0)
		{
			return null;
		}
		try
		{
			int state = Marshal.ReadInt32(data);
			return (state == 1) ? Marshal.PtrToStringUni(data + 8) : null;
		}
		finally
		{
			WlanFreeMemory(data);
		}
	}

	[DllImport("wlanapi.dll")]
	private static extern int WlanOpenHandle(uint clientVersion, nint reserved, out uint negotiatedVersion, out nint handle);

	[DllImport("wlanapi.dll")]
	private static extern int WlanCloseHandle(nint handle, nint reserved);

	[DllImport("wlanapi.dll")]
	private static extern int WlanEnumInterfaces(nint handle, nint reserved, out nint interfaceList);

	[DllImport("wlanapi.dll")]
	private static extern int WlanGetProfileList(nint handle, ref Guid interfaceGuid, nint reserved, out nint profileList);

	[DllImport("wlanapi.dll", CharSet = CharSet.Unicode)]
	private static extern int WlanGetProfile(nint handle, ref Guid interfaceGuid, string profileName, nint reserved, out nint profileXml, ref uint flags, out uint grantedAccess);

	[DllImport("wlanapi.dll")]
	private static extern int WlanQueryInterface(nint handle, ref Guid interfaceGuid, int opCode, nint reserved, out int dataSize, out nint data, nint opcodeValueType);

	[DllImport("wlanapi.dll")]
	private static extern void WlanFreeMemory(nint memory);
}
