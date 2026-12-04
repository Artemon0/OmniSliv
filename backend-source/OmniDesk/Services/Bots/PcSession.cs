using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using OmniDesk.Core;

namespace OmniDesk.Services.Bots;

internal sealed class PcSession(BotRuntime rt) : IBotSession, IAsyncDisposable
{
	private CancellationTokenSource? _cts;

	private readonly List<FileSystemWatcher> _watchers = new List<FileSystemWatcher>();

	private readonly ConcurrentDictionary<string, long> _fileDebounce = new ConcurrentDictionary<string, long>();

	private readonly Dictionary<string, DateTime> _next = new Dictionary<string, DateTime>();

	private readonly HashSet<string> _idleFired = new HashSet<string>();

	public Task Start(CancellationToken ct)
	{
		_cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
		foreach (BotNode n in rt.NodesOf("pc.file"))
		{
			StartWatcher(n);
		}
		foreach (BotNode n2 in rt.NodesOf("pc.webhook"))
		{
			string key = n2.P("key").Trim();
			if (key.Length == 0)
			{
				key = n2.Id;
			}
			int port = (int)Math.Clamp(n2.PN("port", 48090.0), 1024.0, 65535.0);
			try
			{
				rt.Svc.Webhooks.Register(key, rt, n2, port, n2.PB("lan"));
				rt.Log("info", $"Вебхук «{n2.Title}»: http://{(n2.PB("lan") ? "<IP-этого-ПК>" : "127.0.0.1")}:{port}/hook/{Uri.EscapeDataString(key)}", n2.Id);
			}
			catch (Exception ex)
			{
				rt.Log("error", $"Вебхук: порт {port} занят или недоступен ({ex.Message})", n2.Id);
			}
		}
		Loop(_cts.Token);
		return Task.CompletedTask;
	}

	private void StartWatcher(BotNode n)
	{
		string path = Environment.ExpandEnvironmentVariables(n.P("path").Trim());
		if (!Directory.Exists(path))
		{
			rt.Log("warn", "Папка для слежения не найдена: " + path, n.Id);
			return;
		}
		FileSystemWatcher w = new FileSystemWatcher(path, string.IsNullOrWhiteSpace(n.P("filter")) ? "*" : n.P("filter").Trim())
		{
			IncludeSubdirectories = n.PB("subdirs"),
			NotifyFilter = (NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.Size | NotifyFilters.LastWrite)
		};
		string kinds = n.P("events", "created");
		w.Created += (object _, FileSystemEventArgs e) =>
		{
			Fire("created", e.FullPath);
		};
		w.Changed += (object _, FileSystemEventArgs e) =>
		{
			Fire("changed", e.FullPath);
		};
		w.Deleted += (object _, FileSystemEventArgs e) =>
		{
			Fire("deleted", e.FullPath);
		};
		w.Renamed += (object _, RenamedEventArgs e) =>
		{
			Fire("renamed", e.FullPath, e.OldFullPath);
		};
		w.Error += (object _, ErrorEventArgs e) =>
		{
			rt.Log("warn", "Слежение за папкой: " + e.GetException().Message, n.Id);
		};
		w.EnableRaisingEvents = true;
		_watchers.Add(w);
		void Fire(string kind, string full, string? old = null)
		{
			if (!(kinds != "all") || kinds.Contains(kind))
			{
				string key = $"{n.Id}|{kind}|{full}";
				long now = Environment.TickCount64;
				if (!_fileDebounce.TryGetValue(key, out var last) || now - last >= 800)
				{
					_fileDebounce[key] = now;
					if (_fileDebounce.Count > 2000)
					{
						_fileDebounce.Clear();
					}
					Task.Run(async () =>
					{
						await Task.Delay((kind == "created") ? 500 : 0);
						rt.Fire(n, new Dictionary<string, object>
						{
							["source"] = "file",
							["kind"] = kind,
							["path"] = full,
							["name"] = Path.GetFileName(full),
							["ext"] = Path.GetExtension(full).TrimStart('.').ToLowerInvariant(),
							["dir"] = Path.GetDirectoryName(full),
							["oldPath"] = old
						});
					});
				}
			}
		}
	}

	private async Task Loop(CancellationToken ct)
	{
		foreach (BotNode n in rt.NodesOf("pc.start"))
		{
			rt.Fire(n, new Dictionary<string, object> { ["source"] = "start" });
		}
		uint lastClip = 0u;
		try
		{
			lastClip = PcNative.ClipboardSeq();
		}
		catch
		{
		}
		HashSet<string> procs = null;
		HashSet<string> drives = null;
		long lastWin = 0L;
		long tick = 0L;
		List<BotNode> procNodes = rt.NodesOf("pc.process").ToList();
		List<BotNode> winNodes = rt.NodesOf("pc.window").ToList();
		List<BotNode> usbNodes = rt.NodesOf("pc.usb").ToList();
		List<BotNode> schedNodes = rt.NodesOf("pc.schedule").ToList();
		List<BotNode> idleNodes = rt.NodesOf("pc.idle").ToList();
		List<BotNode> clipNodes = rt.NodesOf("pc.clipboard").ToList();
		foreach (BotNode n2 in schedNodes)
		{
			_next[n2.Id] = NextFire(n2, DateTime.Now, first: true);
		}
		while (!ct.IsCancellationRequested)
		{
			try
			{
				await Task.Delay(500, ct);
				tick++;
				DateTime now = DateTime.Now;
				foreach (BotNode n3 in schedNodes)
				{
					if (!(now < _next[n3.Id]))
					{
						_next[n3.Id] = NextFire(n3, now, first: false);
						rt.Fire(n3, new Dictionary<string, object>
						{
							["source"] = "schedule",
							["time"] = now.ToString("HH:mm:ss"),
							["date"] = now.ToString("yyyy-MM-dd")
						});
					}
				}
				if (clipNodes.Count > 0)
				{
					uint seq = PcNative.ClipboardSeq();
					if (seq != lastClip)
					{
						lastClip = seq;
						string txt = PcNative.ClipboardText();
						if (!string.IsNullOrEmpty(txt))
						{
							foreach (BotNode n4 in clipNodes)
							{
								Dictionary<string, object> ev = new Dictionary<string, object>
								{
									["source"] = "clipboard",
									["text"] = txt
								};
								if (BotHttp.Match(n4, txt, ev))
								{
									rt.Fire(n4, ev);
								}
							}
						}
					}
				}
				if (idleNodes.Count > 0)
				{
					double idle = PcNative.IdleSeconds();
					foreach (BotNode n5 in idleNodes)
					{
						double limit = n5.PN("seconds", 300.0);
						if (idle >= limit && _idleFired.Add(n5.Id))
						{
							rt.Fire(n5, new Dictionary<string, object>
							{
								["source"] = "idle",
								["seconds"] = Math.Round(idle)
							});
						}
						else if (idle < limit)
						{
							_idleFired.Remove(n5.Id);
						}
					}
				}
				if (winNodes.Count > 0)
				{
					PcNative.WinInfo fg = PcNative.Foreground();
					if ((object)fg != null && fg.Hwnd != lastWin)
					{
						lastWin = fg.Hwnd;
						foreach (BotNode n6 in winNodes)
						{
							string t = n6.P("title").Trim();
							string p = n6.P("process").Trim().Replace(".exe", "", StringComparison.OrdinalIgnoreCase);
							if ((t.Length == 0 || fg.Title.Contains(t, StringComparison.OrdinalIgnoreCase)) && (p.Length == 0 || fg.Process.Equals(p, StringComparison.OrdinalIgnoreCase)))
							{
								rt.Fire(n6, new Dictionary<string, object>
								{
									["source"] = "window",
									["title"] = fg.Title,
									["process"] = fg.Process,
									["hwnd"] = (double)fg.Hwnd,
									["pid"] = (double)fg.Pid
								});
							}
						}
					}
				}
				if (tick % 4 == 0L && procNodes.Count > 0)
				{
					HashSet<string> cur = Process.GetProcesses().Select((Process process) =>
					{
						using (process)
						{
							return process.ProcessName.ToLowerInvariant();
						}
					}).ToHashSet();
					if (procs != null)
					{
						foreach (BotNode n7 in procNodes)
						{
							string name = n7.P("name").Trim().ToLowerInvariant()
								.Replace(".exe", "");
							if (name.Length != 0)
							{
								string on = n7.P("event", "start");
								bool flag = ((on == "start" || on == "both") ? true : false);
								if (flag && cur.Contains(name) && !procs.Contains(name))
								{
									rt.Fire(n7, new Dictionary<string, object>
									{
										["source"] = "process",
										["kind"] = "start",
										["name"] = name
									});
								}
								flag = ((on == "stop" || on == "both") ? true : false);
								if (flag && !cur.Contains(name) && procs.Contains(name))
								{
									rt.Fire(n7, new Dictionary<string, object>
									{
										["source"] = "process",
										["kind"] = "stop",
										["name"] = name
									});
								}
							}
						}
					}
					procs = cur;
				}
				if (tick % 4 != 2 || usbNodes.Count <= 0)
				{
					continue;
				}
				HashSet<string> cur2 = (from driveInfo in DriveInfo.GetDrives()
					where driveInfo.DriveType == DriveType.Removable && driveInfo.IsReady
					select driveInfo.Name).ToHashSet();
				if (drives != null)
				{
					foreach (string d in cur2.Except(drives))
					{
						string label = "";
						try
						{
							label = new DriveInfo(d).VolumeLabel;
						}
						catch
						{
						}
						foreach (BotNode n8 in usbNodes.Where((BotNode botNode) =>
						{
							string text = botNode.P("event", "inserted");
							return (text == "inserted" || text == "both") ? true : false;
						}))
						{
							rt.Fire(n8, new Dictionary<string, object>
							{
								["source"] = "usb",
								["kind"] = "inserted",
								["drive"] = d,
								["label"] = label
							});
						}
					}
					foreach (string d2 in drives.Except(cur2))
					{
						foreach (BotNode n9 in usbNodes.Where((BotNode botNode) =>
						{
							string text = botNode.P("event", "inserted");
							return (text == "removed" || text == "both") ? true : false;
						}))
						{
							rt.Fire(n9, new Dictionary<string, object>
							{
								["source"] = "usb",
								["kind"] = "removed",
								["drive"] = d2
							});
						}
					}
				}
				drives = cur2;
			}
			catch (OperationCanceledException)
			{
				break;
			}
			catch (Exception ex2)
			{
				Log.Error("Бот " + rt.Flow.Name + ": триггеры ПК", ex2);
			}
		}
	}

	private static DateTime NextFire(BotNode n, DateTime now, bool first)
	{
		if (n.P("mode", "interval") == "daily")
		{
			string[] parts = n.P("time", "09:00").Split(':');
			int hh = ((parts.Length != 0 && int.TryParse(parts[0], out var a)) ? Math.Clamp(a, 0, 23) : 9);
			int mm = ((parts.Length > 1 && int.TryParse(parts[1], out var b)) ? Math.Clamp(b, 0, 59) : 0);
			string days = n.P("days", "1234567");
			for (int i = 0; i < 8; i++)
			{
				DateTime d = now.Date.AddDays(i).AddHours(hh).AddMinutes(mm);
				int dow = (int)(d.DayOfWeek + 6) % 7 + 1;
				if (d > now && (days.Length == 0 || days.Contains((char)(48 + dow))))
				{
					return d;
				}
			}
			return now.AddDays(1.0);
		}
		double every = Math.Max(1.0, n.PN("every", 60.0));
		string text = n.P("unit", "s");
		double num;
		if (text == "m")
		{
			num = every * 60.0;
		}
		else
		{
			num = ((!(text == "h")) ? every : (every * 3600.0));
		}
		double sec = num;
		sec = Math.Max(1.0, sec);
		if (!first || !n.PB("now"))
		{
			return now.AddSeconds(sec);
		}
		return now;
	}

	public ValueTask DisposeAsync()
	{
		_cts?.Cancel();
		foreach (FileSystemWatcher w in _watchers)
		{
			try
			{
				w.EnableRaisingEvents = false;
				w.Dispose();
			}
			catch
			{
			}
		}
		_watchers.Clear();
		rt.Svc.Webhooks.Unregister(rt);
		return ValueTask.CompletedTask;
	}
}
