using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualBasic.FileIO;
using OmniDesk.Core;

namespace OmniDesk.Services.Bots;

public sealed class PcModule : IBotModule
{
	private static readonly Task<string?> Out;

	public string Prefix => "pc";

	public PcModule(IServiceProvider sp)
	{
	}

	static PcModule()
	{
		Out = Task.FromResult("out");
		Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
	}

	public void Register(Dictionary<string, NodeHandler> h)
	{
		h["pc.click"] = async (NodeCtx c) =>
		{
			string btn = c.Raw("button", "left");
			if (c.Raw("x").Length > 0 || c.Raw("y").Length > 0)
			{
				var (cx, cy) = InputSim.Cursor();
				InputSim.MoveTo((c.Raw("x").Length > 0) ? ((int)c.N("x")) : cx, (c.Raw("y").Length > 0) ? ((int)c.N("y")) : cy);
				await Task.Delay(30, c.Ct);
			}
			int count = (int)Math.Clamp(c.N("count", 1.0), 1.0, 5.0);
			for (int i = 0; i < count; i++)
			{
				InputSim.MouseButton(btn, down: true);
				await Task.Delay(20, c.Ct);
				InputSim.MouseButton(btn, down: false);
				if (i < count - 1)
				{
					await Task.Delay(70, c.Ct);
				}
			}
			return "out";
		};
		h["pc.move"] = (NodeCtx c) =>
		{
			InputSim.MoveTo((int)c.N("x"), (int)c.N("y"));
			return Out;
		};
		h["pc.scroll"] = (NodeCtx c) =>
		{
			InputSim.Wheel((int)(c.N("amount", -3.0) * 120.0), c.Raw("dir") == "h");
			return Out;
		};
		h["pc.type"] = async (NodeCtx c) =>
		{
			string text = c.S("text");
			int delay = (int)Math.Clamp(c.N("delay", 10.0), 0.0, 500.0);
			InputSim.WaitModifiersUp(c.Ct);
			string text2 = text;
			foreach (char ch in text2)
			{
				c.Ct.ThrowIfCancellationRequested();
				InputSim.Char(ch);
				if (delay > 0)
				{
					await Task.Delay(delay, c.Ct);
				}
			}
			return "out";
		};
		h["pc.key"] = async (NodeCtx c) =>
		{
			string combo = c.S("key").Trim();
			if (combo.Length == 0)
			{
				throw new BotException("Не указана клавиша");
			}
			int[] keys;
			try
			{
				keys = InputSim.ParseCombo(combo);
			}
			catch (ApiException ex)
			{
				throw new BotException(ex.Message);
			}
			int times = (int)Math.Clamp(c.N("repeat", 1.0), 1.0, 100.0);
			InputSim.WaitModifiersUp(c.Ct);
			for (int t = 0; t < times; t++)
			{
				int[] array = keys;
				foreach (int k in array)
				{
					InputSim.Key(k, down: true);
					await Task.Delay(15, c.Ct);
				}
				await Task.Delay(25, c.Ct);
				for (int i = keys.Length - 1; i >= 0; i--)
				{
					InputSim.Key(keys[i], down: false);
					await Task.Delay(10, c.Ct);
				}
				if (t < times - 1)
				{
					await Task.Delay(40, c.Ct);
				}
			}
			return "out";
		};
		h["pc.run"] = async (NodeCtx c) =>
		{
			string cmd = c.S("cmd").Trim();
			if (cmd.Length == 0)
			{
				throw new BotException("Не указана команда для запуска");
			}
			string args = c.S("args");
			string cwd = c.S("cwd").Trim();
			bool wait = c.B("wait");
			string shell = c.Raw("shell", "none");
			ProcessStartInfo processStartInfo = ((shell == "cmd") ? new ProcessStartInfo("cmd.exe", ("/d /c " + cmd + " " + args).TrimEnd()) : ((!(shell == "powershell")) ? new ProcessStartInfo(cmd, args) : new ProcessStartInfo("powershell.exe", ("-NoProfile -ExecutionPolicy Bypass -Command " + cmd + " " + args).TrimEnd())));
			ProcessStartInfo psi = processStartInfo;
			psi.WorkingDirectory = ((cwd.Length > 0) ? cwd : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
			if (wait)
			{
				psi.UseShellExecute = false;
				bool redirectStandardOutput = (psi.RedirectStandardError = true);
				psi.RedirectStandardOutput = redirectStandardOutput;
				psi.CreateNoWindow = true;
				Encoding standardOutputEncoding = (psi.StandardErrorEncoding = ((shell == "cmd") ? Encoding.GetEncoding(866) : Encoding.UTF8));
				psi.StandardOutputEncoding = standardOutputEncoding;
			}
			else
			{
				psi.UseShellExecute = shell == "none";
			}
			using Process p = Process.Start(psi) ?? throw new BotException("Не удалось запустить " + cmd);
			if (!wait)
			{
				return "out";
			}
			Task<string> outTask = p.StandardOutput.ReadToEndAsync(c.Ct);
			Task<string> errTask = p.StandardError.ReadToEndAsync(c.Ct);
			using CancellationTokenSource to = CancellationTokenSource.CreateLinkedTokenSource(c.Ct);
			to.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(c.N("timeout", 300.0), 1.0, 86400.0)));
			try
			{
				await p.WaitForExitAsync(to.Token);
			}
			catch (OperationCanceledException)
			{
				try
				{
					p.Kill(entireProcessTree: true);
				}
				catch
				{
				}
				throw;
			}
			Dictionary<string, object?> dictionary = new Dictionary<string, object> { ["exitCode"] = (double)p.ExitCode };
			Dictionary<string, object?> dictionary2 = dictionary;
			dictionary2["stdout"] = (await outTask).Trim();
			Dictionary<string, object?> dictionary3 = dictionary;
			dictionary3["stderr"] = (await errTask).Trim();
			c.Save(dictionary);
			string result = ((p.ExitCode == 0) ? "out" : (c.Bot.HasPort(c.Node.Id, "fail") ? "fail" : "out"));
			return result;
		};
		h["pc.open"] = (NodeCtx c) =>
		{
			string text = c.S("target").Trim();
			if (text.Length == 0)
			{
				throw new BotException("Не указано, что открыть");
			}
			Process.Start(new ProcessStartInfo(text)
			{
				UseShellExecute = true
			})?.Dispose();
			return Out;
		};
		h["pc.http"] = async (NodeCtx c) =>
		{
			string url = c.S("url").Trim();
			if (!Uri.TryCreate(url, UriKind.Absolute, out Uri uri))
			{
				throw new BotException("Неверный адрес: " + url);
			}
			using HttpRequestMessage req = new HttpRequestMessage(new HttpMethod(c.Raw("method", "GET").ToUpperInvariant()), uri);
			string ctype = null;
			string[] array = c.S("headers").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
			foreach (string line in array)
			{
				int i2 = line.IndexOf(':');
				if (i2 > 0)
				{
					string text = line.Substring(0, i2).Trim();
					string text2 = line;
					int num = i2 + 1;
					string v = text2.Substring(num, text2.Length - num).Trim();
					string k = text;
					if (k.Equals("Content-Type", StringComparison.OrdinalIgnoreCase))
					{
						ctype = v;
					}
					else
					{
						req.Headers.TryAddWithoutValidation(k, v);
					}
				}
			}
			string body = c.S("body");
			HttpRequestMessage httpRequestMessage;
			string content;
			Encoding uTF;
			string text4;
			bool flag;
			if (body.Length > 0 && req.Method != HttpMethod.Get)
			{
				httpRequestMessage = req;
				content = body;
				uTF = Encoding.UTF8;
				string text3 = ctype;
				text4 = text3;
				if (text4 == null)
				{
					string text2 = body.TrimStart();
					if (text2 != null)
					{
						int num = text2.Length;
						if (num >= 1)
						{
							char c2 = text2[0];
							if (c2 == '[' || c2 == '{')
							{
								flag = true;
								goto IL_01b6;
							}
						}
					}
					flag = false;
					goto IL_01b6;
				}
				goto IL_01c8;
			}
			goto IL_01da;
			IL_01b6:
			text4 = (flag ? "application/json" : "text/plain");
			goto IL_01c8;
			IL_01da:
			using (CancellationTokenSource to = CancellationTokenSource.CreateLinkedTokenSource(c.Ct))
			{
				to.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(c.N("timeout", 30.0), 1.0, 600.0)));
				using HttpResponseMessage resp = await BotHttp.Client.SendAsync(req, to.Token);
				string text5 = await resp.Content.ReadAsStringAsync(to.Token);
				object json = null;
				string text2 = text5.TrimStart();
				if (text2 != null)
				{
					int num = text2.Length;
					if (num >= 1)
					{
						char c2 = text2[0];
						if (c2 == '[' || c2 == '{')
						{
							flag = true;
							goto IL_0375;
						}
					}
				}
				flag = false;
				goto IL_0375;
				IL_0375:
				if (flag)
				{
					try
					{
						json = BotExpr.FromJson(JsonNode.Parse(text5));
					}
					catch
					{
					}
				}
				c.Save(new Dictionary<string, object>
				{
					["status"] = (double)resp.StatusCode,
					["ok"] = resp.IsSuccessStatusCode,
					["body"] = text5,
					["json"] = json
				});
				return (resp.IsSuccessStatusCode || !c.Bot.HasPort(c.Node.Id, "fail")) ? "out" : "fail";
			}
			IL_01c8:
			httpRequestMessage.Content = new StringContent(content, uTF, text4);
			goto IL_01da;
		};
		h["pc.window.find"] = (NodeCtx c) =>
		{
			string title = c.S("title").Trim();
			string proc = c.S("process").Trim().Replace(".exe", "", StringComparison.OrdinalIgnoreCase);
			PcNative.WinInfo winInfo = PcNative.ListWindows().FirstOrDefault((PcNative.WinInfo w) => (title.Length == 0 || w.Title.Contains(title, StringComparison.OrdinalIgnoreCase)) && (proc.Length == 0 || w.Process.Contains(proc, StringComparison.OrdinalIgnoreCase)));
			if (winInfo == null)
			{
				return Task.FromResult("notFound");
			}
			c.Save(new Dictionary<string, object>
			{
				["hwnd"] = (double)winInfo.Hwnd,
				["title"] = winInfo.Title,
				["process"] = winInfo.Process,
				["pid"] = (double)winInfo.Pid
			});
			return Task.FromResult("found");
		};
		h["pc.window.focus"] = (NodeCtx c) =>
		{
			long num = Hwnd(c);
			if (num != 0L)
			{
				PcNative.Activate(num);
			}
			return Out;
		};
		h["pc.window.close"] = (NodeCtx c) =>
		{
			long num = Hwnd(c);
			if (num != 0L)
			{
				PcNative.Close(num);
			}
			return Out;
		};
		h["pc.window.state"] = (NodeCtx c) =>
		{
			long num = Hwnd(c);
			if (num != 0L)
			{
				long hwnd = num;
				string text = c.Raw("state", "restore");
				int cmd = ((text == "maximize") ? 3 : ((!(text == "minimize")) ? 9 : 6));
				PcNative.Show(hwnd, cmd);
			}
			return Out;
		};
		h["pc.screenshot"] = async (NodeCtx c) =>
		{
			byte[] png = await PcNative.ScreenshotPng(c.B("all"));
			string file = c.S("file").Trim();
			if (file.Length > 0)
			{
				file = Environment.ExpandEnvironmentVariables(file);
				Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file)));
				await File.WriteAllBytesAsync(file, png, c.Ct);
			}
			else
			{
				string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "OmniDesk Bots");
				Directory.CreateDirectory(dir);
				file = Path.Combine(dir, $"shot-{DateTime.Now:yyyyMMdd-HHmmss-fff}.png");
				await File.WriteAllBytesAsync(file, png, c.Ct);
			}
			c.Save(file);
			return "out";
		};
		h["pc.findImage"] = async (NodeCtx c) =>
		{
			string path = c.S("image").Trim();
			if (!File.Exists(path))
			{
				throw new BotException("Файл шаблона не найден: " + path);
			}
			(byte[], int, int) tuple = await PcNative.DecodeImage(await File.ReadAllBytesAsync(path, c.Ct));
			byte[] bgra = tuple.Item1;
			int tw = tuple.Item2;
			int th = tuple.Item3;
			double thres = Math.Clamp(c.N("threshold", 0.85), 0.5, 1.0);
			double waitSec = Math.Clamp(c.N("wait"), 0.0, 3600.0);
			long until = Environment.TickCount64 + (long)(waitSec * 1000.0);
			while (true)
			{
				PcNative.Match m = PcNative.FindOnScreen(bgra, tw, th, thres, null);
				if (m != null)
				{
					c.Save(new Dictionary<string, object>
					{
						["x"] = (double)(m.X + m.W / 2),
						["y"] = (double)(m.Y + m.H / 2),
						["left"] = (double)m.X,
						["top"] = (double)m.Y,
						["w"] = (double)m.W,
						["h"] = (double)m.H,
						["score"] = m.Score
					});
					if (c.B("click"))
					{
						InputSim.MoveTo(m.X + m.W / 2, m.Y + m.H / 2);
						InputSim.MouseButton("left", down: true);
						await Task.Delay(20, c.Ct);
						InputSim.MouseButton("left", down: false);
					}
					return "found";
				}
				if (Environment.TickCount64 >= until)
				{
					break;
				}
				await Task.Delay(400, c.Ct);
			}
			return "notFound";
		};
		h["pc.clipboard.get"] = (NodeCtx c) =>
		{
			c.Save(PcNative.ClipboardText() ?? "");
			return Out;
		};
		h["pc.clipboard.set"] = (NodeCtx c) =>
		{
			PcNative.SetClipboardText(c.S("text"));
			return Out;
		};
		h["pc.notify"] = (NodeCtx c) =>
		{
			string text = c.S("title");
			c.Bot.Svc.Hub.Notify((text.Length > 0) ? text : c.Bot.Flow.Name, c.S("text"), "bots");
			return Out;
		};
		h["pc.file.read"] = async (NodeCtx c) =>
		{
			string path = Environment.ExpandEnvironmentVariables(c.S("path").Trim());
			if (!File.Exists(path))
			{
				throw new BotException("Файл не найден: " + path);
			}
			c.Save(await File.ReadAllTextAsync(path, c.Ct));
			return "out";
		};
		h["pc.file.write"] = async (NodeCtx c) =>
		{
			string path = Environment.ExpandEnvironmentVariables(c.S("path").Trim());
			if (path.Length == 0)
			{
				throw new BotException("Не указан файл");
			}
			Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
			string text = c.S("text");
			if (c.B("newline"))
			{
				text += Environment.NewLine;
			}
			if (!c.B("append"))
			{
				await File.WriteAllTextAsync(path, text, c.Ct);
			}
			else
			{
				await File.AppendAllTextAsync(path, text, c.Ct);
			}
			return "out";
		};
		h["pc.file.op"] = (NodeCtx c) =>
		{
			string text = Environment.ExpandEnvironmentVariables(c.S("from").Trim());
			string text2 = Environment.ExpandEnvironmentVariables(c.S("to").Trim());
			bool flag = Directory.Exists(text);
			if (!flag && !File.Exists(text))
			{
				throw new BotException("Не найдено: " + text);
			}
			string text3 = c.Raw("op", "move");
			if (!(text3 == "copy"))
			{
				if (text3 == "delete")
				{
					FileSystem.DeleteFile(text, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
				}
				else
				{
					if (Directory.Exists(text2))
					{
						text2 = Path.Combine(text2, Path.GetFileName(text));
					}
					if (flag)
					{
						Directory.Move(text, text2);
					}
					else
					{
						File.Move(text, text2, overwrite: true);
					}
				}
			}
			else
			{
				if (flag)
				{
					throw new BotException("Копирование папок не поддерживается — используйте «Запустить программу» с robocopy");
				}
				if (Directory.Exists(text2))
				{
					text2 = Path.Combine(text2, Path.GetFileName(text));
				}
				File.Copy(text, text2, overwrite: true);
			}
			c.Save(text2);
			return Out;
		};
	}

	private static long Hwnd(NodeCtx c)
	{
		object v = c.V("hwnd");
		if (v is IDictionary<string, object> d)
		{
			v = d.Val("hwnd");
		}
		double n = BotExpr.Num(v);
		if (!double.IsNaN(n))
		{
			return (long)n;
		}
		return 0L;
	}

	public IBotSession? CreateSession(BotRuntime rt)
	{
		if (!rt.Flow.Nodes.Any((BotNode n) => !n.Disabled && n.Type.StartsWith("pc.") && BotRuntime.IsTrigger(n.Type) && n.Type != "pc.hotkey"))
		{
			return null;
		}
		return new PcSession(rt);
	}
}
