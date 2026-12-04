using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class ModuleHost(IServiceProvider sp, List<Type> gated) : IHostedService
{
	private readonly List<IHostedService> _started = new List<IHostedService>();

	private readonly SemaphoreSlim _lock = new SemaphoreSlim(1, 1);

	public Task StartAsync(CancellationToken ct) => StartAll(ct);

	private async Task StartAll(CancellationToken ct)
	{
		await _lock.WaitAsync(ct);
		try
		{
			if (_started.Count > 0)
			{
				return;
			}
			Stopwatch total = Stopwatch.StartNew();
			List<string> slow = new List<string>();
			foreach (Type t in gated)
			{
				Stopwatch sw = Stopwatch.StartNew();
				IHostedService svc = (IHostedService)sp.GetRequiredService(t);
				try
				{
					await svc.StartAsync(ct);
					_started.Add(svc);
				}
				catch (Exception ex)
				{
					Log.Error("Запуск " + t.Name, ex);
				}
				if (sw.ElapsedMilliseconds >= 40)
				{
					slow.Add($"{t.Name} {sw.ElapsedMilliseconds} мс");
				}
			}
			Log.Info($"Службы запущены за {total.ElapsedMilliseconds} мс{((slow.Count > 0) ? (": " + string.Join(", ", slow)) : "")}");
		}
		finally
		{
			_lock.Release();
		}
	}

	private async Task StopAll(CancellationToken ct)
	{
		await _lock.WaitAsync(ct);
		try
		{
			for (int i = _started.Count - 1; i >= 0; i--)
			{
				try
				{
					await _started[i].StopAsync(ct);
				}
				catch (Exception ex)
				{
					Log.Error("Остановка " + _started[i].GetType().Name, ex);
				}
			}
			_started.Clear();
		}
		finally
		{
			_lock.Release();
		}
	}

	public Task StopAsync(CancellationToken ct)
	{
		return StopAll(ct);
	}
}
