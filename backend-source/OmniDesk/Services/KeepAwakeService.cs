using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class KeepAwakeService(EventHub hub) : IDisposable
{
	private readonly object _lock = new object();

	private Thread? _thread;

	private CancellationTokenSource? _cts;

	public bool Enabled { get; private set; }

	public bool KeepDisplay { get; private set; }

	public DateTime? Until { get; private set; }

	public object State()
	{
		return new
		{
			enabled = Enabled,
			keepDisplay = KeepDisplay,
			until = Until
		};
	}

	public void Enable(bool keepDisplay, int? minutes)
	{
		lock (_lock)
		{
			StopThread();
			KeepDisplay = keepDisplay;
			Until = ((minutes.HasValue && minutes.GetValueOrDefault() > 0) ? new DateTime?(DateTime.Now.AddMinutes(minutes.Value)) : ((DateTime?)null));
			Enabled = true;
			CancellationTokenSource cts = (_cts = new CancellationTokenSource());
			_thread = new Thread(() =>
			{
				Loop(cts.Token);
			})
			{
				IsBackground = true,
				Name = "KeepAwake"
			};
			_thread.Start();
		}
		hub.Publish("awake.changed", State());
	}

	private void Loop(CancellationToken ct)
	{
		if (!OperatingSystem.IsWindows())
		{
			LoopLinux(ct);
			return;
		}
		Native.ExecutionState flags = Native.ExecutionState.SystemRequired | Native.ExecutionState.Continuous;
		if (KeepDisplay)
		{
			flags |= Native.ExecutionState.DisplayRequired;
		}
		try
		{
			while (!ct.IsCancellationRequested)
			{
				Native.SetThreadExecutionState(flags);
				if (Until.HasValue)
				{
					DateTime now = DateTime.Now;
					DateTime? until = Until;
					if (now >= until)
					{
						Task.Run(() =>
						{
							Disable();
							hub.Notify("Не спать", "Время режима истекло — компьютер снова может уходить в сон", "awake");
						});
						break;
					}
				}
				ct.WaitHandle.WaitOne(TimeSpan.FromSeconds(20L));
			}
		}
		finally
		{
			Native.SetThreadExecutionState(Native.ExecutionState.Continuous);
		}
	}

	private void LoopLinux(CancellationToken ct)
	{
		Process p = null;
		try
		{
			if (!Os.Has("systemd-inhibit"))
			{
				Task.Run(() =>
				{
					Disable();
					hub.Notify("Не спать", "Нет systemd-inhibit — запретить сон в этой системе не получилось", "awake");
				});
				return;
			}
			ProcessStartInfo psi = new ProcessStartInfo("systemd-inhibit")
			{
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true
			};
			string[] array = new string[6]
			{
				"--what=" + (KeepDisplay ? "sleep:idle" : "sleep"),
				"--who=OmniDesk",
				"--why=Режим «Не спать»",
				"--mode=block",
				"sleep",
				"infinity"
			};
			foreach (string a in array)
			{
				psi.ArgumentList.Add(a);
			}
			p = Process.Start(psi);
			while (!ct.IsCancellationRequested)
			{
				if (p == null || p.HasExited)
				{
					p?.Dispose();
					p = Process.Start(psi);
				}
				if (Until.HasValue)
				{
					DateTime now = DateTime.Now;
					DateTime? until = Until;
					if (now >= until)
					{
						Task.Run(() =>
						{
							Disable();
							hub.Notify("Не спать", "Время режима истекло — компьютер снова может уходить в сон", "awake");
						});
						break;
					}
				}
				ct.WaitHandle.WaitOne(TimeSpan.FromSeconds(20L));
			}
		}
		catch (Exception ex)
		{
			Log.Error("Не спать (Linux)", ex);
		}
		finally
		{
			try
			{
				if (p != null && !p.HasExited)
				{
					p.Kill(entireProcessTree: true);
				}
			}
			catch
			{
			}
			p?.Dispose();
		}
	}

	private void StopThread()
	{
		_cts?.Cancel();
		if (_thread != null && _thread != Thread.CurrentThread)
		{
			_thread.Join(2000);
		}
		_thread = null;
		_cts = null;
	}

	public void Disable()
	{
		lock (_lock)
		{
			StopThread();
			Enabled = false;
			Until = null;
		}
		hub.Publish("awake.changed", State());
	}

	public void Toggle(bool keepDisplay = true)
	{
		if (Enabled)
		{
			Disable();
		}
		else
		{
			Enable(keepDisplay, null);
		}
	}

	public void Dispose()
	{
		StopThread();
	}
}
