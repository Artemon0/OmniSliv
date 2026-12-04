using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace OmniDesk.Services.Servers;

internal static class OpenSshKnownHosts
{
	public static bool? Check(string host, int port, string type, byte[] keyBlob)
	{
		try
		{
			string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".ssh", "known_hosts");
			if (!File.Exists(file))
			{
				return null;
			}
			string name = ((port == 22) ? host : $"[{host}]:{port}");
			string blob = Convert.ToBase64String(keyBlob);
			bool? result = null;
			foreach (string raw in File.ReadLines(file))
			{
				string line = raw.Trim();
				if (line.Length == 0 || line[0] == '#' || line.StartsWith("@revoked") || line.StartsWith("@cert-authority"))
				{
					continue;
				}
				string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
				if (parts.Length >= 3 && !(parts[1] != type) && parts[0].Split(',').Any((string h) => Matches(h, name)))
				{
					if (parts[2] == blob)
					{
						return true;
					}
					result = false;
				}
			}
			return result;
		}
		catch
		{
			return null;
		}
	}

	private static bool Matches(string pattern, string name)
	{
		if (!pattern.StartsWith("|1|"))
		{
			return string.Equals(pattern, name, StringComparison.OrdinalIgnoreCase);
		}
		string[] p = pattern.Split('|');
		if (p.Length < 4)
		{
			return false;
		}
		try
		{
			using HMACSHA1 hmac = new HMACSHA1(Convert.FromBase64String(p[2]));
			return Convert.ToBase64String(hmac.ComputeHash(Encoding.UTF8.GetBytes(name))) == p[3];
		}
		catch
		{
			return false;
		}
	}
}
