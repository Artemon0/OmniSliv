using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class ProcessRunner : IDisposable
{
	private const int MaxLines = 5000;

	private readonly EventHub _hub;

	private readonly ConcurrentDictionary<string, RunInfo> _runs = new ConcurrentDictionary<string, RunInfo>();

	private readonly Timer _flush;

	private static readonly Regex Ansi = new Regex("\\x1B\\[[0-9;?]*[ -/]*[@-~]|\\x1B\\][^\\x07]*\\x07", RegexOptions.Compiled);

	public ProcessRunner(EventHub hub)
	{
		_hub = hub;
		_flush = new Timer((object? _) =>
		{
			Flush();
		}, null, 150, 150);
	}

	public RunInfo Start(string projectId, string projectName, string command, string cmdline, string cwd)
	{
		if (!Directory.Exists(cwd))
		{
			throw new ApiException("Папка не найдена: " + cwd);
		}
		RunInfo run = new RunInfo
		{
			ProjectId = projectId,
			ProjectName = projectName,
			Command = command,
			Cmdline = cmdline,
			Cwd = cwd
		};
		ProcessStartInfo psi = new ProcessStartInfo(Os.IsLinux ? "/bin/sh" : "cmd.exe", Os.IsLinux ? "" : "/d /s /c \"chcp 65001>nul & " + cmdline + "\"")
		{
			WorkingDirectory = cwd,
			UseShellExecute = false,
			CreateNoWindow = true,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			RedirectStandardInput = true,
			StandardOutputEncoding = Encoding.UTF8,
			StandardErrorEncoding = Encoding.UTF8
		};
		if (Os.IsLinux)
		{
			psi.ArgumentList.Add("-c");
			psi.ArgumentList.Add(cmdline);
		}
		psi.Environment["PYTHONIOENCODING"] = "utf-8";
		psi.Environment["PYTHONUNBUFFERED"] = "1";
		psi.Environment["DOTNET_CLI_UI_LANGUAGE"] = "en";
		Process p = new Process
		{
			StartInfo = psi,
			EnableRaisingEvents = true
		};
		p.OutputDataReceived += (object _, DataReceivedEventArgs e) =>
		{
			if (e.Data != null)
			{
				Append(run, e.Data, err: false);
			}
		};
		p.ErrorDataReceived += (object _, DataReceivedEventArgs e) =>
		{
			if (e.Data != null)
			{
				Append(run, e.Data, err: true);
			}
		};
		p.Exited += (object? _, EventArgs _) =>
		{
			try
			{
				run.ExitCode = p.ExitCode;
			}
			catch
			{
			}
			run.EndedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
			Append(run, $"[процесс завершён, код {run.ExitCode}]", err: false, system: true);
			Flush();
			_hub.Publish("proc.exit", run);
			_hub.Publish("proc.changed", List());
		};
		if (!p.Start())
		{
			throw new ApiException("Не удалось запустить процесс");
		}
		run.Process = p;
		run.Pid = p.Id;
		p.BeginOutputReadLine();
		p.BeginErrorReadLine();
		_runs[run.Id] = run;
		Append(run, "> " + cmdline, err: false, system: true);
		_hub.Publish("proc.changed", List());
		return run;
	}

	private void Append(RunInfo run, string line, bool err, bool system = false)
	{
		line = Ansi.Replace(line, "");
		lock (run.Buffer)
		{
			List<string> buffer = run.Buffer;
			string text;
			if (err)
			{
				text = "\u0001";
			}
			else
			{
				text = (system ? "\u0002" : "");
			}
			buffer.Add(text + line);
			if (run.Buffer.Count > 5000)
			{
				run.Buffer.RemoveRange(0, run.Buffer.Count - 5000);
			}
			run.Pending.Add(new { line, err, system });
		}
	}

	private void Flush()
	{
		foreach (RunInfo run in _runs.Values)
		{
			object[] batch;
			lock (run.Buffer)
			{
				if (run.Pending.Count == 0)
				{
					continue;
				}
				batch = run.Pending.ToArray();
				run.Pending.Clear();
				goto IL_005f;
			}
			IL_005f:
			_hub.Publish("proc.output", new
			{
				runId = run.Id,
				lines = batch
			});
		}
	}

	public void Stop(string id)
	{
		if (!_runs.TryGetValue(id, out RunInfo run))
		{
			throw new ApiException("Запуск не найден", 404);
		}
		try
		{
			run.Process?.Kill(entireProcessTree: true);
		}
		catch
		{
		}
	}

	public void StopProject(string projectId)
	{
		foreach (RunInfo r in _runs.Values.Where((RunInfo runInfo) => runInfo.ProjectId == projectId && runInfo.Running))
		{
			Stop(r.Id);
		}
	}

	public void Input(string id, string text)
	{
		if (!_runs.TryGetValue(id, out RunInfo run) || !run.Running)
		{
			throw new ApiException("Процесс не запущен");
		}
		run.Process.StandardInput.WriteLine(text);
		Append(run, text, err: false, system: true);
	}

	public List<RunInfo> List()
	{
		return _runs.Values.OrderByDescending((RunInfo r) => r.StartedAt).ToList();
	}

	public List<object> Output(string id)
	{
		if (!_runs.TryGetValue(id, out RunInfo run))
		{
			throw new ApiException("Запуск не найден", 404);
		}
		lock (run.Buffer)
		{
			return ((IEnumerable<string>)run.Buffer).Select((Func<string, object>)((string l) =>
			{
				bool flag = l.Length > 0;
				bool flag2 = flag;
				if (flag2)
				{
					char c = l[0];
					bool flag3 = ((c == '\u0001' || c == '\u0002') ? true : false);
					flag2 = flag3;
				}
				string line;
				if (!flag2)
				{
					line = l;
				}
				else
				{
					line = l.Substring(1, l.Length - 1);
				}
				return new
				{
					line = line,
					err = l.StartsWith('\u0001'),
					system = l.StartsWith('\u0002')
				};
			})).ToList();
		}
	}

	public void Remove(string id)
	{
		if (_runs.TryGetValue(id, out RunInfo r) && r.Running)
		{
			throw new ApiException("Сначала остановите процесс");
		}
		_runs.TryRemove(id, out RunInfo _);
		_hub.Publish("proc.changed", List());
	}

	public void Dispose()
	{
		_flush.Dispose();
		foreach (RunInfo r in _runs.Values.Where((RunInfo runInfo) => runInfo.Running))
		{
			try
			{
				r.Process?.Kill(entireProcessTree: true);
			}
			catch
			{
			}
		}
	}
}
