using System;
using System.Threading;
using System.Threading.Tasks;
using OmniDesk.Core;

namespace OmniDesk.Services;

public abstract class JobRunner(EventHub hub)
{
	protected ScanJob? Job;

	public object? Status()
	{
		return Job?.Snapshot();
	}

	public void Cancel()
	{
		Job?.Cts.Cancel();
	}

	protected ScanJob Run(string kind, Action<ScanJob, CancellationToken> work)
	{
		ScanJob job = Job;
		if (job != null && job.State == "running")
		{
			throw new ApiException("Сканирование уже идёт");
		}
		ScanJob job2 = (Job = new ScanJob
		{
			Kind = kind
		});
		CancellationToken ct = job2.Cts.Token;
		Timer ticker = new Timer((object? _) =>
		{
			hub.Publish("scan.progress", job2.Snapshot());
		}, null, 0, 300);
		Task.Run(() =>
		{
			try
			{
				work(job2, ct);
				job2.State = "done";
			}
			catch (OperationCanceledException)
			{
				job2.State = "cancelled";
			}
			catch (Exception ex2)
			{
				job2.State = "error";
				job2.Error = ex2.Message;
				Log.Error("Задача " + kind, ex2);
			}
			finally
			{
				job2.EndedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
				ticker.Dispose();
				hub.Publish("scan.progress", job2.Snapshot());
				if (job2.State == "done")
				{
					hub.Notify("Сканирование завершено", Summary(job2), (kind == "space") ? "space" : "scanner", "success");
				}
			}
		}, ct);
		return job2;
	}

	protected virtual string Summary(ScanJob job)
	{
		return $"Проверено файлов: {job.Files:N0}";
	}
}
