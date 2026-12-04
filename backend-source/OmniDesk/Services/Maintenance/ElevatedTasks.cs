using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using OmniDesk.Core;

namespace OmniDesk.Services.Maintenance;

public static class ElevatedTasks
{
	public static async Task<int> Main(string[] args)
	{
		if (args.Length < 4)
		{
			return 2;
		}
		string task = args[1];
		ElevatedOut output = new ElevatedOut(args[3]);
		JsonObject a;
		try
		{
			a = (JsonNode.Parse(File.ReadAllText(args[2])) as JsonObject) ?? new JsonObject();
		}
		catch
		{
			output.Error("Не удалось прочитать задание");
			return 3;
		}
		try
		{
			switch (task)
			{
			case "defrag":
				await SystemTools.ElevatedDefrag(a, output);
				break;
			case "sfc":
				await SystemTools.ElevatedSfc(output);
				break;
			case "dism":
				await SystemTools.ElevatedDism(a, output);
				break;
			case "restore-list":
				await SystemTools.ElevatedRestoreList(output);
				break;
			case "restore-create":
				await SystemTools.ElevatedRestoreCreate(a, output);
				break;
			case "restore-enable":
				await SystemTools.ElevatedRestoreEnable(a, output);
				break;
			case "reg":
				RegistryTools.ElevatedReg(a, output);
				break;
			case "startup-hklm":
				StartupManager.ElevatedSetMachine(a, output);
				break;
			case "usb-write":
				await UsbWriter.ElevatedWrite(a, output);
				break;
			case "usb-windows":
				await UsbWriter.ElevatedWindows(a, output);
				break;
			case "hosts":
				ParentalService.ElevatedHosts(a, output);
				break;
			default:
				output.Error("Неизвестная задача");
				return 4;
			}
			return 0;
		}
		catch (Exception ex)
		{
			output.Error(ex.Message);
			return 1;
		}
	}

	public static async Task<int> RunTool(string file, string args, Action<string> onLine, Encoding? enc = null)
	{
		ProcessStartInfo psi = new ProcessStartInfo(file, args)
		{
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			UseShellExecute = false,
			CreateNoWindow = true,
			StandardOutputEncoding = (enc ?? Shell.Oem),
			StandardErrorEncoding = (enc ?? Shell.Oem)
		};
		using (Process p = Process.Start(psi) ?? throw new Exception("Не удалось запустить " + file))
		{
			_003C_003Ey__InlineArray3<Task> buffer = default;
			buffer[0] = Read(p.StandardOutput);
			buffer[1] = Read(p.StandardError);
			buffer[2] = p.WaitForExitAsync();
			await Task.WhenAll(buffer);
			return p.ExitCode;
		}
		async Task Read(StreamReader r)
		{
			char[] buf = new char[512];
			StringBuilder sb = new StringBuilder();
			int n;
			while ((n = await r.ReadAsync(buf)) > 0)
			{
				for (int i = 0; i < n; i++)
				{
					char c = buf[i];
					if ((c == '\n' || c == '\r') ? true : false)
					{
						if (sb.Length > 0)
						{
							onLine(sb.ToString());
							sb.Clear();
						}
					}
					else if (c != '\0')
					{
						sb.Append(c);
					}
				}
			}
			if (sb.Length > 0)
			{
				onLine(sb.ToString());
			}
		}
	}
}
