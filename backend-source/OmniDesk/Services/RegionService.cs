using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class RegionService(SettingsService settings, EventHub hub) : IHostedService
{
	public sealed record Region(string Country, string CountryName, string Currency, string Source, string? Isp, bool Vpn, string? VpnCountry, string? WindowsCountry, string? Detected, long CheckedAt);

	private Region? _auto;

	private Timer? _timer;

	private static RegionService? _inst;

	private long _lastNet;

	private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);

	private static readonly string[] Virtual = new string[27]
	{
		"tap", "tun", "wireguard", "wintun", "vpn", "virtual", "hyper-v", "vmware", "virtualbox", "radmin",
		"zerotier", "hamachi", "tailscale", "openvpn", "wan miniport", "loopback", "sing", "clash", "outline", "warp",
		"proton", "nord", "fortinet", "cisco anyconnect", "pangp", "teredo", "bluetooth"
	};

	private static readonly string[] Hosting = new string[33]
	{
		"m247", "datacamp", "hetzner", "ovh", "digitalocean", "vultr", "choopa", "leaseweb", "amazon", "google",
		"microsoft", "cloudflare", "akamai", "linode", "contabo", "proton", "mullvad", "tefincom", "nord", "surfshark",
		"hydra", "kaspersky", "packethub", "cdn77", "datapacket", "g-core", "gcore", "aeza", "h2nexus", "hosting",
		"server", "vps", "cloud"
	};

	private static readonly Dictionary<string, string> Names = new Dictionary<string, string>
	{
		["RU"] = "Россия",
		["BY"] = "Беларусь",
		["UA"] = "Украина",
		["KZ"] = "Казахстан",
		["UZ"] = "Узбекистан",
		["KG"] = "Киргизия",
		["AM"] = "Армения",
		["GE"] = "Грузия",
		["AZ"] = "Азербайджан",
		["MD"] = "Молдова",
		["DE"] = "Германия",
		["AT"] = "Австрия",
		["CH"] = "Швейцария",
		["FR"] = "Франция",
		["IT"] = "Италия",
		["ES"] = "Испания",
		["PT"] = "Португалия",
		["NL"] = "Нидерланды",
		["BE"] = "Бельгия",
		["PL"] = "Польша",
		["CZ"] = "Чехия",
		["SK"] = "Словакия",
		["HU"] = "Венгрия",
		["RO"] = "Румыния",
		["BG"] = "Болгария",
		["RS"] = "Сербия",
		["HR"] = "Хорватия",
		["SI"] = "Словения",
		["GR"] = "Греция",
		["CY"] = "Кипр",
		["FI"] = "Финляндия",
		["SE"] = "Швеция",
		["NO"] = "Норвегия",
		["DK"] = "Дания",
		["EE"] = "Эстония",
		["LV"] = "Латвия",
		["LT"] = "Литва",
		["IE"] = "Ирландия",
		["GB"] = "Великобритания",
		["US"] = "США",
		["CA"] = "Канада",
		["TR"] = "Турция",
		["IL"] = "Израиль",
		["AE"] = "ОАЭ",
		["ME"] = "Черногория",
		["MT"] = "Мальта",
		["LU"] = "Люксембург",
		["IS"] = "Исландия"
	};

	public static string CountryCode => _inst?.Country ?? WindowsCountry() ?? "RU";

	public Region Current
	{
		get
		{
			string manual = settings.Str("region.country").Trim().ToUpperInvariant();
			Region auto = _auto ?? Fallback();
			if (manual.Length == 2)
			{
				return Make(manual, "manual", auto.Isp, auto.Vpn, auto.VpnCountry, auto.WindowsCountry, auto.Country, auto.CheckedAt);
			}
			return auto;
		}
	}

	public string Country => Current.Country;

	public bool IsRussia => Country == "RU";

	public Task StartAsync(CancellationToken ct)
	{
		_inst = this;
		_timer = new Timer((object? _) =>
		{
			_ = Detect();
		}, null, TimeSpan.FromSeconds(3L), TimeSpan.FromHours(6));
		Task.Run(() =>
		{
			NetworkChange.NetworkAddressChanged += OnNetworkChanged;
		});
		return Task.CompletedTask;
	}

	public Task StopAsync(CancellationToken ct)
	{
		NetworkChange.NetworkAddressChanged -= OnNetworkChanged;
		_timer?.Dispose();
		return Task.CompletedTask;
	}

	private void OnNetworkChanged(object? s, EventArgs e)
	{
		long now = Environment.TickCount64;
		if (now - _lastNet >= 60000)
		{
			_lastNet = now;
			Task.Delay(5000).ContinueWith((Task _) => Detect());
		}
	}

	public async Task<Region> Detect()
	{
		if (!(await _gate.WaitAsync(0)))
		{
			await _gate.WaitAsync();
			_gate.Release();
			return Current;
		}
		try
		{
			string win = WindowsCountry();
			(string Country, string? Isp)? direct = null;
			foreach (IPAddress ip in PhysicalAddresses())
			{
				direct = await Lookup(ip);
				if (direct.HasValue)
				{
					break;
				}
			}
			(string, string)? routed = await Lookup(null);
			Region r;
			if (direct.HasValue)
			{
				(string, string) d = direct.GetValueOrDefault();
				bool vpn = routed.HasValue && routed.GetValueOrDefault().Item1 != d.Item1;
				r = Make(d.Item1, "provider", d.Item2, vpn, vpn ? routed.Value.Item1 : null, win, d.Item1, Now());
			}
			else
			{
				if (routed.HasValue)
				{
					(string, string) rt = routed.GetValueOrDefault();
					if (!LooksLikeVpn(rt.Item2))
					{
						r = Make(rt.Item1, "internet", rt.Item2, vpn: false, null, win, rt.Item1, Now());
						goto IL_039d;
					}
				}
				r = ((win == null) ? Fallback() : Make(win, "windows", routed?.Item2, routed.HasValue, routed?.Item1, win, null, Now()));
			}
			goto IL_039d;
			IL_039d:
			bool changed = _auto?.Country != r.Country || _auto?.Vpn != r.Vpn;
			_auto = r;
			if (changed)
			{
				Log.Info($"Регион: {r.Country} ({r.Source}{((r.Isp != null) ? (", " + r.Isp) : "")}{(r.Vpn ? (", через VPN видно " + r.VpnCountry) : "")})");
			}
			hub.Publish("region.changed", Current);
			return Current;
		}
		catch (Exception ex)
		{
			Log.Info("Регион: " + ex.Message);
			return Current;
		}
		finally
		{
			_gate.Release();
		}
	}

	private static long Now()
	{
		return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
	}

	private Region Fallback()
	{
		string win = WindowsCountry() ?? "RU";
		return Make(win, "windows", null, vpn: false, null, win, null, 0L);
	}

	private static Region Make(string cc, string source, string? isp, bool vpn, string? vpnCc, string? win, string? detected, long at)
	{
		string name = cc;
		string cur = "USD";
		try
		{
			RegionInfo ri = new RegionInfo(cc);
			name = (Names.TryGetValue(cc, out string ru) ? ru : ri.EnglishName);
			cur = ((cc == "BG") ? "EUR" : ri.ISOCurrencySymbol);
		}
		catch
		{
		}
		return new Region(cc, name, cur, source, isp, vpn, vpnCc, win, detected, at);
	}

	private static async Task<(string Country, string? Isp)?> Lookup(IPAddress? local)
	{
		using SocketsHttpHandler handler = new SocketsHttpHandler
		{
			ConnectTimeout = TimeSpan.FromSeconds(5L),
			UseProxy = (local == null)
		};
		if (local != null)
		{
			handler.ConnectCallback = async (SocketsHttpConnectionContext ctx, CancellationToken ct) =>
			{
				Socket s = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
				try
				{
					s.Bind(new IPEndPoint(local, 0));
					await s.ConnectAsync(ctx.DnsEndPoint, ct);
					return new NetworkStream(s, ownsSocket: true);
				}
				catch
				{
					s.Dispose();
					throw;
				}
			};
		}
		using HttpClient http = new HttpClient(handler)
		{
			Timeout = TimeSpan.FromSeconds(8L)
		};
		http.DefaultRequestHeaders.UserAgent.ParseAdd("OmniDesk");
		string cc = null;
		string isp = null;
		try
		{
			string? text = (await http.GetStringAsync("https://1.1.1.1/cdn-cgi/trace")).Split('\n').FirstOrDefault((string l) => l.StartsWith("loc="));
			object obj;
			if (text == null)
			{
				obj = null;
			}
			else
			{
				string text2 = text;
				obj = text2.Substring(4, text2.Length - 4).Trim().ToUpperInvariant();
			}
			cc = (string)obj;
		}
		catch
		{
		}
		try
		{
			JsonNode j = JsonNode.Parse(await http.GetStringAsync("https://ipwho.is/?fields=success,country_code,connection"));
			if (j.Bool("success"))
			{
				if (cc == null)
				{
					cc = j.Str("country_code")?.ToUpperInvariant();
				}
				isp = j?["connection"]?.Str("isp") ?? j?["connection"]?.Str("org");
			}
		}
		catch
		{
		}
		return (cc != null && cc.Length == 2 && cc != "XX" && cc != "T1") ? new (string, string)?((cc, isp)) : (((string, string)?)null);
	}

	private static IEnumerable<IPAddress> PhysicalAddresses()
	{
		NetworkInterface[] allNetworkInterfaces = NetworkInterface.GetAllNetworkInterfaces();
		foreach (NetworkInterface ni in allNetworkInterfaces)
		{
			if (ni.OperationalStatus != OperationalStatus.Up)
			{
				continue;
			}
			bool flag;
			switch (ni.NetworkInterfaceType)
			{
			case NetworkInterfaceType.Ethernet:
			case NetworkInterfaceType.FastEthernetT:
			case NetworkInterfaceType.Wireless80211:
			case NetworkInterfaceType.GigabitEthernet:
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (!flag)
			{
				continue;
			}
			string desc = (ni.Description + " " + ni.Name).ToLowerInvariant();
			if (Virtual.Any(desc.Contains))
			{
				continue;
			}
			IPInterfaceProperties p = ni.GetIPProperties();
			if (!p.GatewayAddresses.Any((GatewayIPAddressInformation g) => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)))
			{
				continue;
			}
			foreach (UnicastIPAddressInformation a in p.UnicastAddresses)
			{
				if (a.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a.Address))
				{
					yield return a.Address;
				}
			}
		}
	}

	private static bool LooksLikeVpn(string? isp)
	{
		if (isp != null)
		{
			return Hosting.Any((string h) => isp.Contains(h, StringComparison.OrdinalIgnoreCase));
		}
		return false;
	}

	private static string? WindowsCountry()
	{
		if (!OperatingSystem.IsWindows())
		{
			string[] array = new string[3] { "LC_ALL", "LC_MESSAGES", "LANG" };
			foreach (string v in array)
			{
				string loc = Environment.GetEnvironmentVariable(v);
				if (loc != null && loc.Length >= 5 && loc[2] == '_' && char.IsLetter(loc[3]) && char.IsLetter(loc[4]))
				{
					return loc.Substring(3, 2).ToUpperInvariant();
				}
			}
			return null;
		}
		try
		{
			int geo = GetUserGeoID(16);
			char[] sb = new char[8];
			int n = GetGeoInfoW(geo, 4, sb, sb.Length, 0);
			string s = ((n > 1) ? new string(sb, 0, n - 1).ToUpperInvariant() : null);
			return (s != null && s.Length == 2) ? s : null;
		}
		catch
		{
			return null;
		}
	}

	[DllImport("kernel32.dll")]
	private static extern int GetUserGeoID(int geoClass);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
	private static extern int GetGeoInfoW(int location, int geoType, char[] data, int size, ushort lang);

	public static object Countries()
	{
		return (from kv in Names
			select new
			{
				code = kv.Key,
				name = kv.Value
			} into x
			orderby x.name
			select x).ToList();
	}
}
