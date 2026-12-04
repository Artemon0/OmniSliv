using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using OmniDesk.Core;

namespace OmniDesk.Linux;

public static class LinuxNet
{
	public sealed record Wifi(string Name, string Ssid, string Auth, string? Key, bool Auto, string Device, bool Connected);

	private static (int Exit, string Out) Nmcli(params string[] args)
	{
		return Os.Run("nmcli", args, 15000);
	}

	private static void RequireNmcli()
	{
		if (!Os.Has("nmcli"))
		{
			throw new ApiException("Нужен NetworkManager (nmcli) — в этой системе его нет", 501);
		}
	}

	private static string Connection(string iface)
	{
		(int Exit, string Out) tuple = Nmcli("-g", "GENERAL.CONNECTION", "device", "show", iface);
		int code = tuple.Exit;
		string outp = tuple.Out;
		string con = outp.Trim();
		if (code != 0 || con.Length == 0 || con == "--")
		{
			throw new ApiException("У «" + iface + "» нет подключения NetworkManager");
		}
		return con;
	}

	public static void SetDns(string iface, List<string> servers)
	{
		RequireNmcli();
		string con = Connection(iface);
		List<string> v4 = servers.Where((string s) => IPAddress.Parse(s).AddressFamily == AddressFamily.InterNetwork).ToList();
		List<string> v6 = servers.Except(v4).ToList();
		bool auto = servers.Count == 0;
		if (Nmcli("connection", "modify", con, "ipv4.dns", string.Join(' ', v4), "ipv4.ignore-auto-dns", auto ? "no" : "yes", "ipv6.dns", string.Join(' ', v6), "ipv6.ignore-auto-dns", (auto || v6.Count == 0) ? "no" : "yes").Exit != 0)
		{
			throw new ApiException("NetworkManager не дал сменить DNS для «" + con + "» (нужно разрешение администратора?)");
		}
		if (Nmcli("device", "reapply", iface).Exit != 0)
		{
			Nmcli("connection", "up", con);
		}
	}

	public static object FlushDns()
	{
		if (Os.Has("resolvectl"))
		{
			var (code, outp) = Os.Run("resolvectl", new _003C_003Ez__ReadOnlySingleElementList<string>("flush-caches"), 10000);
			return new
			{
				ok = (code == 0),
				output = ((code == 0) ? "Кэш DNS (systemd-resolved) очищен" : outp.Trim())
			};
		}
		return new
		{
			ok = false,
			output = "В системе нет systemd-resolved — кэша DNS для сброса нет"
		};
	}

	public static List<(IPAddress Ip, string Mac)> Arp()
	{
		List<(IPAddress, string)> list = new List<(IPAddress, string)>();
		string text;
		try
		{
			text = File.ReadAllText("/proc/net/arp");
		}
		catch
		{
			return list;
		}
		foreach (string l in text.Split('\n').Skip(1))
		{
			string[] p = l.Split(' ', StringSplitOptions.RemoveEmptyEntries);
			if (p.Length >= 4 && !(p[2] != "0x2") && IPAddress.TryParse(p[0], out IPAddress ip))
			{
				string mac = p[3].ToUpperInvariant();
				if (!(mac == "00:00:00:00:00:00"))
				{
					list.Add((ip, mac));
				}
			}
		}
		return list;
	}

	public static (bool Available, string? Reason, List<Wifi> List) WifiProfiles()
	{
		if (!Os.Has("nmcli"))
		{
			return (Available: false, Reason: "Нужен NetworkManager (nmcli)", List: new List<Wifi>());
		}
		var (code, outp) = Nmcli("-t", "-f", "NAME,TYPE,AUTOCONNECT,DEVICE", "connection", "show");
		if (code != 0)
		{
			return (Available: false, Reason: "NetworkManager не ответил", List: new List<Wifi>());
		}
		List<Wifi> res = new List<Wifi>();
		string[] array = outp.Split('\n');
		foreach (string line in array)
		{
			List<string> f = SplitTerse(line);
			if (f.Count < 4 || f[1] != "802-11-wireless")
			{
				continue;
			}
			(int Exit, string Out) tuple2 = Nmcli("-s", "-t", "-g", "802-11-wireless.ssid,802-11-wireless-security.key-mgmt,802-11-wireless-security.psk", "connection", "show", f[0]);
			int c2 = tuple2.Exit;
			string d = tuple2.Out;
			string[] g = ((c2 == 0) ? d.Split('\n') : Array.Empty<string>());
			string mgmt = At(1);
			List<Wifi> list = res;
			string name = f[0];
			string s = At(0);
			string ssid = ((s != null && s.Length > 0) ? s : f[0]);
			string text;
			switch (mgmt)
			{
			default:
				if (mgmt.Length != 0)
				{
					goto case null;
				}
				goto IL_01cc;
			case null:
				if (!(mgmt == "none"))
				{
					text = mgmt;
					break;
				}
				goto IL_01cc;
			case "wpa-psk":
				text = "WPA2-Personal";
				break;
			case "sae":
				text = "WPA3-Personal";
				break;
			case "wpa-eap":
				{
					text = "WPA2-Enterprise";
					break;
				}
				IL_01cc:
				text = "Открытая";
				break;
			}
			string auth = text;
			string k = At(2);
			list.Add(new Wifi(name, ssid, auth, (k != null && k.Length > 0) ? k : null, f[2] == "yes", f[3], f[3].Length > 0));
			string At(int num)
			{
				if (g.Length <= num)
				{
					return "";
				}
				return g[num].Trim();
			}
		}
		return (Available: true, Reason: null, List: res.OrderByDescending((Wifi w) => w.Connected).ThenBy((Wifi w) => w.Name, StringComparer.CurrentCultureIgnoreCase).ToList());
	}

	private static List<string> SplitTerse(string line)
	{
		List<string> res = new List<string>();
		StringBuilder cur = new StringBuilder();
		for (int i = 0; i < line.Length; i++)
		{
			if (line[i] == '\\' && i + 1 < line.Length)
			{
				cur.Append(line[++i]);
			}
			else if (line[i] == ':')
			{
				res.Add(cur.ToString());
				cur.Clear();
			}
			else
			{
				cur.Append(line[i]);
			}
		}
		res.Add(cur.ToString());
		return res;
	}
}
