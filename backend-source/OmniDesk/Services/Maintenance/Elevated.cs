using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using OmniDesk.Core;

namespace OmniDesk.Services.Maintenance;

public static class Elevated
{
	public sealed record Line(string Kind, string? Text, double? Percent, JsonNode? Data);

	public static async Task<JsonNode?> Run(string task, object args, Action<Line>? onLine = null, CancellationToken ct = default(CancellationToken), int timeoutMinutes = 180)
	{
		string exe = Environment.ProcessPath ?? throw new ApiException("Не удалось определить путь программы");
		string dir = Path.Combine(Path.GetTempPath(), "OmniDesk-elevated");
		Directory.CreateDirectory(dir);
		string id = Guid.NewGuid().ToString("N");
		string argsFile = Path.Combine(dir, id + ".args.json");
		string outFile = Path.Combine(dir, id + ".out.jsonl");
		await File.WriteAllTextAsync(argsFile, JsonSerializer.Serialize(args, Json.Options), ct);
		File.WriteAllText(outFile, "");
		Process p;
		try
		{
			p = Process.Start(new ProcessStartInfo(exe, $"--elevated {task} \"{argsFile}\" \"{outFile}\"")
			{
				UseShellExecute = true,
				Verb = "runas",
				WindowStyle = ProcessWindowStyle.Hidden,
				WorkingDirectory = AppContext.BaseDirectory
			});
		}
		catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
		{
			Cleanup();
			throw new ApiException("Отменено: нужны права администратора");
		}
		if (p == null)
		{
			Cleanup();
			throw new ApiException("Не удалось запустить задачу с правами администратора");
		}
		JsonNode result = null;
		string error = null;
		long pos = 0L;
		DateTime started = DateTime.UtcNow;
		using (p)
		{
			_ = 1;
			try
			{
				while (!p.HasExited)
				{
					if (DateTime.UtcNow - started > TimeSpan.FromMinutes(timeoutMinutes))
					{
						try
						{
							p.Kill(entireProcessTree: true);
						}
						catch
						{
						}
						throw new ApiException("Задача выполнялась слишком долго и была остановлена");
					}
					if (ct.IsCancellationRequested)
					{
						try
						{
							p.Kill(entireProcessTree: true);
						}
						catch
						{
						}
						ct.ThrowIfCancellationRequested();
					}
					Pump();
					await Task.Delay(400, CancellationToken.None);
				}
				Pump();
			}
			finally
			{
				Cleanup();
			}
			if (error != null)
			{
				throw new ApiException(error);
			}
			if (p.ExitCode != 0 && result == null)
			{
				throw new ApiException($"Задача завершилась с кодом {p.ExitCode}");
			}
		}
		return result;
		void Cleanup()
		{
			try
			{
				File.Delete(argsFile);
			}
			catch
			{
			}
			try
			{
				File.Delete(outFile);
			}
			catch
			{
			}
		}
		void Pump()
		{
			using FileStream fs = new FileStream(outFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
			if (fs.Length <= pos)
			{
				return;
			}
			fs.Seek(pos, SeekOrigin.Begin);
			using StreamReader r = new StreamReader(fs, Encoding.UTF8);
			string chunk = r.ReadToEnd();
			int last = chunk.LastIndexOf('\n');
			if (last >= 0)
			{
				pos += Encoding.UTF8.GetByteCount(chunk.Substring(0, last + 1));
				string[] array = chunk.Substring(0, last).Split('\n');
				foreach (string raw in array)
				{
					if (!string.IsNullOrWhiteSpace(raw))
					{
						JsonNode n;
						try
						{
							n = JsonNode.Parse(raw);
						}
						catch
						{
							continue;
						}
						string kind = ((string?)n?["k"]) ?? "text";
						if (kind == "result")
						{
							result = n?["data"];
						}
						else if (kind == "error")
						{
							error = (string?)n?["text"];
						}
						onLine?.Invoke(new Line(kind, (string?)n?["text"], (double?)n?["p"], n?["data"]));
					}
				}
			}
		}
	}
}
