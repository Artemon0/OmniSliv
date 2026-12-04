using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class CloudBackupService(BackupService backup, LicenseService license, SettingsService settings, EventHub hub) : IHostedService, IDisposable
{
	private static readonly HttpClient Client = OmniServer.CreateClient(TimeSpan.FromMinutes(10L));

	private Timer? _timer;

	private readonly SemaphoreSlim _busy = new SemaphoreSlim(1, 1);

	private string Password => "omnidesk-cloud-v1|" + (license.StoredKey ?? throw new ApiException("Нужен действующий ключ OmniDesk"));

	private HttpRequestMessage Req(HttpMethod m, string path)
	{
		HttpRequestMessage req = new HttpRequestMessage(m, OmniServer.Url + "/api/v1/cloud" + path);
		req.Headers.TryAddWithoutValidation("X-Omni-Key", license.StoredKey ?? "");
		req.Headers.TryAddWithoutValidation("X-Omni-Device", license.DeviceId);
		req.Headers.TryAddWithoutValidation("X-Omni-Device-Name", Environment.MachineName);
		req.Headers.TryAddWithoutValidation("X-Omni-Version", LicenseService.AppVersion);
		return req;
	}

	private static async Task<JsonNode?> Read(HttpResponseMessage res, CancellationToken ct)
	{
		string text = await res.Content.ReadAsStringAsync(ct);
		JsonNode j = null;
		try
		{
			j = JsonNode.Parse(text);
		}
		catch
		{
		}
		if (!res.IsSuccessStatusCode)
		{
			throw new ApiException(j?["error"]?.GetValue<string>() ?? $"Сервер OmniDesk ответил {(int)res.StatusCode}");
		}
		return j;
	}

	public async Task<object> List(CancellationToken ct)
	{
		_ = 1;
		try
		{
			using HttpResponseMessage res = await Client.SendAsync(Req(HttpMethod.Get, ""), ct);
			bool on = default;
			return new
			{
				items = await Read(res, ct),
				auto = ((settings.At("cloud.auto") is JsonValue v && v.TryGetValue<bool>(out on)) & on),
				last = settings.At("cloud.last")?.DeepClone()
			};
		}
		catch (HttpRequestException)
		{
			throw new ApiException("Нет связи с сервером OmniDesk");
		}
	}

	public async Task<object> Create(CancellationToken ct)
	{
		if (!(await _busy.WaitAsync(0, ct)))
		{
			throw new ApiException("Копия уже создаётся");
		}
		try
		{
			hub.Publish("cloud.progress", new
			{
				stage = "Собираю копию…"
			});
			byte[] bytes = await Task.Run(() => backup.Create(Password), ct);
			hub.Publish("cloud.progress", new
			{
				stage = $"Отправляю на сервер ({(double)bytes.Length / 1048576.0:0.#} МБ)…"
			});
			using HttpRequestMessage req = Req(HttpMethod.Post, "");
			req.Content = new ByteArrayContent(bytes);
			req.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
			using HttpResponseMessage res = await Client.SendAsync(req, ct);
			JsonNode meta = await Read(res, ct);
			settings.Patch(new JsonObject { ["cloud"] = new JsonObject { ["last"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() } });
			Log.Info($"Облачная копия создана: {(double)bytes.Length / 1048576.0:0.#} МБ");
			return meta ?? new JsonObject();
		}
		catch (HttpRequestException)
		{
			throw new ApiException("Нет связи с сервером OmniDesk");
		}
		finally
		{
			_busy.Release();
			hub.Publish("cloud.progress", new
			{
				stage = (string)null
			});
		}
	}

	public async Task<object> Restore(string id, CancellationToken ct)
	{
		if (!Regex.IsMatch(id, "^[0-9]{14}-[a-f0-9]{6}$"))
		{
			throw new ApiException("Неверная копия");
		}
		byte[] bytes;
		try
		{
			using HttpResponseMessage res = await Client.SendAsync(Req(HttpMethod.Get, "/" + id), ct);
			if (!res.IsSuccessStatusCode)
			{
				await Read(res, ct);
				throw new ApiException("Не удалось скачать копию");
			}
			bytes = await res.Content.ReadAsByteArrayAsync(ct);
		}
		catch (HttpRequestException)
		{
			throw new ApiException("Нет связи с сервером OmniDesk");
		}
		BackupService.RestoreResult r = backup.Restore(bytes, Password);
		Log.Info("Облачная копия " + id + " восстановлена — нужен перезапуск");
		return new
		{
			ok = true,
			needsRestart = true,
			info = r.Info
		};
	}

	public async Task<object> Delete(string id, CancellationToken ct)
	{
		using HttpResponseMessage res = await Client.SendAsync(Req(HttpMethod.Delete, "/" + id), ct);
		await Read(res, ct);
		return new
		{
			ok = true
		};
	}

	public object SetAuto(bool on)
	{
		settings.Patch(new JsonObject { ["cloud"] = new JsonObject { ["auto"] = on } });
		return new
		{
			ok = true,
			auto = on
		};
	}

	public Task StartAsync(CancellationToken ct)
	{
		_timer = new Timer((object? _) =>
		{
			_ = AutoTick();
		}, null, TimeSpan.FromMinutes(5L), TimeSpan.FromHours(1));
		return Task.CompletedTask;
	}

	private async Task AutoTick()
	{
		try
		{
			if (license.Valid && settings.At("cloud.auto") is JsonValue v && v.TryGetValue<bool>(out var on) && on)
			{
				long last = ((settings.At("cloud.last") is JsonValue lv && lv.TryGetValue<long>(out var l)) ? l : 0);
				if (DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - last >= 86400000)
				{
					await Create(CancellationToken.None);
				}
			}
		}
		catch (Exception ex)
		{
			Log.Info("Облачная копия (авто) не создана: " + ex.Message);
		}
	}

	public Task StopAsync(CancellationToken ct)
	{
		_timer?.Dispose();
		return Task.CompletedTask;
	}

	public void Dispose()
	{
		_timer?.Dispose();
	}
}
