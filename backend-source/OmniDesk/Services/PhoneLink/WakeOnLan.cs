using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using OmniDesk.Core;

namespace OmniDesk.Services.PhoneLink;

public static class WakeOnLan
{
	public static readonly int[] Ports = new int[2] { 9, 7 };

	private static readonly string[] MagicKeys = new string[1] { "*WakeOnMagicPacket" };

	private static readonly string[] S5Keys = new string[7] { "S5WakeOnLan", "EnablePME", "WakeFromS5", "WolS5", "*WakeOnMagicPacketFromS5", "WakeOnMagicPacketFromS5", "PowerOffWol" };

	private const string StatusScript = "[Console]::OutputEncoding = [Text.Encoding]::UTF8\n$ErrorActionPreference = 'SilentlyContinue'\n$list = @()\nforeach ($a in Get-NetAdapter -Physical) {\n  $adv = @(Get-NetAdapterAdvancedProperty -Name $a.Name -AllProperties | Where-Object { $_.RegistryKeyword -match 'Wake|PME|S5|Wol|EEE|Green|PowerSaving' } |\n    ForEach-Object { [pscustomobject]@{ k = $_.RegistryKeyword; n = $_.DisplayName; v = [string]($_.RegistryValue -join ','); d = [string]$_.DisplayValue } })\n  $list += [pscustomobject]@{ name = $a.Name; desc = $a.InterfaceDescription; mac = $a.MacAddress; status = [string]$a.Status; media = [string]$a.PhysicalMediaType; adv = $adv }\n}\n$hb = (Get-ItemProperty 'HKLM:\\SYSTEM\\CurrentControlSet\\Control\\Session Manager\\Power' -Name HiberbootEnabled).HiberbootEnabled\n$hib = (Get-ItemProperty 'HKLM:\\SYSTEM\\CurrentControlSet\\Control\\Power' -Name HibernateEnabled).HibernateEnabled\n[pscustomobject]@{ adapters = @($list); hiberboot = $hb; hibernate = $hib } | ConvertTo-Json -Depth 5 -Compress";

	public static string? NormMac(string? s)
	{
		if (string.IsNullOrWhiteSpace(s))
		{
			return null;
		}
		string hex = new string(s.Where(Uri.IsHexDigit).ToArray()).ToUpperInvariant();
		if (hex.Length != 12 || !(hex != "000000000000") || !(hex != "FFFFFFFFFFFF"))
		{
			return null;
		}
		return hex;
	}

	public static byte[] Packet(string mac)
	{
		byte[] m = Convert.FromHexString(NormMac(mac) ?? throw new ArgumentException("Неверный MAC-адрес"));
		byte[] p = new byte[102];
		for (int i = 0; i < 6; i++)
		{
			p[i] = byte.MaxValue;
		}
		for (int j = 0; j < 16; j++)
		{
			Buffer.BlockCopy(m, 0, p, 6 + j * 6, 6);
		}
		return p;
	}

	public static int Send(IEnumerable<string> macs)
	{
		List<byte[]> packets = macs.Select(NormMac).OfType<string>().Distinct()
			.Select(Packet)
			.ToList();
		if (packets.Count == 0)
		{
			return 0;
		}
		int sent = 0;
		foreach (var (local, bcast) in LocalNets())
		{
			try
			{
				using UdpClient u = new UdpClient(new IPEndPoint(local, 0))
				{
					EnableBroadcast = true
				};
				foreach (byte[] p in packets)
				{
					foreach (IPAddress target in new IPAddress[2]
					{
						bcast,
						IPAddress.Broadcast
					}.Distinct())
					{
						int[] ports = Ports;
						foreach (int port in ports)
						{
							try
							{
								u.Send(p, p.Length, new IPEndPoint(target, port));
								sent++;
							}
							catch
							{
							}
						}
					}
				}
			}
			catch
			{
			}
		}
		return sent;
	}

	public static async Task<int> SendTo(IEnumerable<string> macs, string host, int port)
	{
		IPAddress[] array = ((!IPAddress.TryParse(host, out IPAddress a)) ? (await Dns.GetHostAddressesAsync(host)).Where((IPAddress x) => x.AddressFamily == AddressFamily.InterNetwork).ToArray() : new IPAddress[1] { a });
		IPAddress[] addrs = array;
		if (addrs.Length == 0)
		{
			throw new ApiException("Не нашёл адрес «" + host + "»");
		}
		using UdpClient u = new UdpClient(AddressFamily.InterNetwork)
		{
			EnableBroadcast = true
		};
		int sent = 0;
		foreach (string mac in macs.Select(NormMac).OfType<string>().Distinct())
		{
			byte[] p = Packet(mac);
			for (int i = 0; i < 3; i++)
			{
				await u.SendAsync(p, p.Length, new IPEndPoint(addrs[0], port));
				sent++;
			}
		}
		return sent;
	}

	public static List<(IPAddress Local, IPAddress Broadcast)> LocalNets()
	{
		List<(IPAddress, IPAddress)> list = new List<(IPAddress, IPAddress)>();
		NetworkInterface[] allNetworkInterfaces = NetworkInterface.GetAllNetworkInterfaces();
		foreach (NetworkInterface ni in allNetworkInterfaces)
		{
			bool flag = ni.OperationalStatus != OperationalStatus.Up;
			bool flag2 = flag;
			if (!flag2)
			{
				NetworkInterfaceType networkInterfaceType = ni.NetworkInterfaceType;
				bool flag3 = (((uint)(networkInterfaceType - 23) <= 1u || networkInterfaceType == NetworkInterfaceType.Tunnel) ? true : false);
				flag2 = flag3;
			}
			if (flag2)
			{
				continue;
			}
			foreach (UnicastIPAddressInformation u in ni.GetIPProperties().UnicastAddresses)
			{
				if (u.Address.AddressFamily != AddressFamily.InterNetwork || u.IPv4Mask == null)
				{
					continue;
				}
				byte[] ip = u.Address.GetAddressBytes();
				if (ip[0] != 169 || ip[1] != 254)
				{
					byte[] mask = u.IPv4Mask.GetAddressBytes();
					byte[] b = new byte[4];
					for (int j = 0; j < 4; j++)
					{
						b[j] = (byte)(ip[j] | ~mask[j]);
					}
					list.Add((u.Address, new IPAddress(b)));
				}
			}
		}
		return list;
	}

	public static List<JsonObject> Targets(NetworkService net)
	{
		List<JsonObject> res = new List<JsonObject>();
		IPAddress ip = default;
		int bits = default;
		foreach (NetworkService.AdapterInfo a in from adapterInfo in net.Adapters()
			where !adapterInfo.Virtual && adapterInfo.Ipv4.Count > 0
			orderby adapterInfo.Type.Contains("Ethernet", StringComparison.OrdinalIgnoreCase) descending
			select adapterInfo)
		{
			string mac = NormMac(a.Mac);
			if (mac == null)
			{
				continue;
			}
			JsonArray bcasts = new JsonArray();
			foreach (string cidr in a.Ipv4)
			{
				string[] parts = cidr.Split('/');
				bool flag = parts.Length != 2 || !IPAddress.TryParse(parts[0], out ip) || !int.TryParse(parts[1], out bits);
				bool flag2 = flag;
				if (!flag2)
				{
					bool flag3 = ((bits < 8 || bits > 30) ? true : false);
					flag2 = flag3;
				}
				if (!flag2)
				{
					uint v = BitConverter.ToUInt32(ip.GetAddressBytes().Reverse().ToArray());
					uint host = ((bits != 32) ? (uint.MaxValue >> bits) : 0u);
					bcasts.Add(new IPAddress(BitConverter.GetBytes(v | host).Reverse().ToArray()).ToString());
				}
			}
			res.Add(new JsonObject
			{
				["mac"] = mac,
				["bcast"] = bcasts,
				["wifi"] = a.Type.Contains("Wireless", StringComparison.OrdinalIgnoreCase) || a.Type.Contains("Wi-Fi", StringComparison.OrdinalIgnoreCase)
			});
		}
		return res;
	}

	private static string Encode(string script)
	{
		return Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
	}

	public static async Task<JsonObject> Status()
	{
		string output = (await Task.Run(() => Shell.Run("powershell.exe", "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + Encode("[Console]::OutputEncoding = [Text.Encoding]::UTF8\n$ErrorActionPreference = 'SilentlyContinue'\n$list = @()\nforeach ($a in Get-NetAdapter -Physical) {\n  $adv = @(Get-NetAdapterAdvancedProperty -Name $a.Name -AllProperties | Where-Object { $_.RegistryKeyword -match 'Wake|PME|S5|Wol|EEE|Green|PowerSaving' } |\n    ForEach-Object { [pscustomobject]@{ k = $_.RegistryKeyword; n = $_.DisplayName; v = [string]($_.RegistryValue -join ','); d = [string]$_.DisplayValue } })\n  $list += [pscustomobject]@{ name = $a.Name; desc = $a.InterfaceDescription; mac = $a.MacAddress; status = [string]$a.Status; media = [string]$a.PhysicalMediaType; adv = $adv }\n}\n$hb = (Get-ItemProperty 'HKLM:\\SYSTEM\\CurrentControlSet\\Control\\Session Manager\\Power' -Name HiberbootEnabled).HiberbootEnabled\n$hib = (Get-ItemProperty 'HKLM:\\SYSTEM\\CurrentControlSet\\Control\\Power' -Name HibernateEnabled).HibernateEnabled\n[pscustomobject]@{ adapters = @($list); hiberboot = $hb; hibernate = $hib } | ConvertTo-Json -Depth 5 -Compress"), 30000, Encoding.UTF8))).Item2;
		int start = output.IndexOf('{');
		object obj;
		if (start < 0)
		{
			obj = null;
		}
		else
		{
			string text = output;
			int num = start;
			obj = JsonNode.Parse(text.Substring(num, text.Length - num).Trim()) as JsonObject;
		}
		JsonObject raw = (JsonObject)obj;
		if (raw == null)
		{
			throw new ApiException("Не удалось прочитать настройки сетевых карт");
		}
		string armedOut = (await Task.Run(() => Shell.Run("powercfg.exe", "/devicequery wake_armed"))).Item2;
		List<string> armed = (from text2 in armedOut.Split('\n')
			select text2.Trim() into text2
			where text2.Length > 0
			select text2).ToList();
		JsonArray adapters = new JsonArray();
		foreach (JsonObject a in ((raw["adapters"] as JsonArray) ?? new JsonArray()).OfType<JsonObject>())
		{
			List<JsonObject> adv = ((a["adv"] as JsonArray) ?? new JsonArray()).OfType<JsonObject>().ToList();
			JsonObject magic = Prop(MagicKeys);
			JsonObject s5 = Prop(S5Keys);
			string desc = ((string?)a["desc"]) ?? "";
			string media = ((string?)a["media"]) ?? "";
			bool wifi = media.Contains("802.11", StringComparison.Ordinal) || media.Contains("Wireless", StringComparison.OrdinalIgnoreCase) || desc.Contains("Wi-Fi", StringComparison.OrdinalIgnoreCase) || desc.Contains("Wireless", StringComparison.OrdinalIgnoreCase);
			adapters.Add(new JsonObject
			{
				["name"] = (string?)a["name"],
				["desc"] = desc,
				["mac"] = NormMac((string?)a["mac"]),
				["up"] = (string?)a["status"] == "Up",
				["wifi"] = wifi,
				["magic"] = On(magic),
				["s5"] = On(s5),
				["s5Name"] = ((string?)s5?["n"]) ?? ((string?)s5?["k"]),
				["armed"] = armed.Any((string x) => x.Equals(desc, StringComparison.OrdinalIgnoreCase)),
				["pattern"] = On(Prop(new string[1] { "*WakeOnPattern" })),
				["eee"] = On(Prop(new string[5] { "*EEE", "EEE", "EnableGreenEthernet", "GreenEthernet", "AdvancedEEE" }))
			});
			JsonObject? Prop(string[] keys)
			{
				return adv.FirstOrDefault((JsonObject p) => keys.Contains((string?)p["k"], StringComparer.OrdinalIgnoreCase));
			}
		}
		int? hb = ((raw["hiberboot"] is JsonValue hv && hv.TryGetValue<int>(out var h)) ? new int?(h) : ((int?)null));
		return new JsonObject
		{
			["adapters"] = adapters,
			["fastStartup"] = ((!hb.HasValue) ? null : ((JsonNode)(hb != 0)))
		};
		static bool? On(JsonObject? p)
		{
			bool? result;
			if (p == null)
			{
				result = null;
			}
			else
			{
				bool value;
				switch ((string?)p["v"])
				{
				case "1":
				case "2":
				case "3":
					value = true;
					break;
				default:
					value = false;
					break;
				}
				result = value;
			}
			return result;
		}
	}

	public static async Task Fix(string? adapter, bool disableFastStartup)
	{
		StringBuilder sb = new StringBuilder("$ErrorActionPreference = 'SilentlyContinue'\n");
		if (!string.IsNullOrEmpty(adapter))
		{
			string n = adapter.Replace("'", "''");
			StringBuilder stringBuilder = sb;
			StringBuilder stringBuilder2 = stringBuilder;
			StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(8, 1, stringBuilder);
			handler.AppendLiteral("$n = '");
			handler.AppendFormatted(n);
			handler.AppendLiteral("'\n");
			stringBuilder2.Append(ref handler);
			sb.Append("$a = Get-NetAdapter -Name $n\n");
			sb.Append("if (-not $a) { exit 3 }\n");
			sb.Append("Set-NetAdapterPowerManagement -Name $n -WakeOnMagicPacket Enabled -WakeOnPattern Disabled -NoRestart\n");
			sb.Append("$props = Get-NetAdapterAdvancedProperty -Name $n -AllProperties\n");
			foreach (string k in MagicKeys.Concat(S5Keys))
			{
				stringBuilder = sb;
				StringBuilder stringBuilder3 = stringBuilder;
				handler = new StringBuilder.AppendInterpolatedStringHandler(149, 2, stringBuilder);
				handler.AppendLiteral("if ($props | Where-Object { $_.RegistryKeyword -eq '");
				handler.AppendFormatted(k);
				handler.AppendLiteral("' }) { Set-NetAdapterAdvancedProperty -Name $n -RegistryKeyword '");
				handler.AppendFormatted(k);
				handler.AppendLiteral("' -RegistryValue 1 -NoRestart }\n");
				stringBuilder3.Append(ref handler);
			}
			sb.Append("& powercfg.exe /deviceenablewake \"$($a.InterfaceDescription)\" | Out-Null\n");
		}
		if (disableFastStartup)
		{
			sb.Append("Set-ItemProperty -Path 'HKLM:\\SYSTEM\\CurrentControlSet\\Control\\Session Manager\\Power' -Name HiberbootEnabled -Value 0 -Type DWord\n");
		}
		sb.Append("exit 0\n");
		int code = await Shell.RunElevated("powershell.exe", "-NoProfile -NonInteractive -WindowStyle Hidden -ExecutionPolicy Bypass -EncodedCommand " + Encode(sb.ToString()));
		switch (code)
		{
		case 3:
			throw new ApiException("Адаптер «" + adapter + "» не найден");
		case 0:
			Log.Info("Wake-on-LAN: настроено" + ((adapter != null) ? (" «" + adapter + "»") : "") + (disableFastStartup ? ", быстрый запуск выключен" : ""));
			return;
		}
		throw new ApiException($"Windows не дала поменять настройки (код {code})");
	}
}
