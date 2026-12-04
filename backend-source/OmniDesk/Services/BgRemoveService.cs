using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class BgRemoveService(EventHub hub, AppPaths paths) : IDisposable
{
	public sealed record ModelDef(string Id, string Name, string Note, string File, long Size, int Input, float[] Mean, float[] Std);

	private sealed class Download
	{
		public long Received;

		public long Total;

		public readonly CancellationTokenSource Cts = new CancellationTokenSource();
	}

	private const string BaseUrl = "https://github.com/danielgatis/rembg/releases/download/v0.0.0/";

	private static readonly float[] ImageNetMean = new float[3] { 0.485f, 0.456f, 0.406f };

	private static readonly float[] ImageNetStd = new float[3] { 0.229f, 0.224f, 0.225f };

	public static readonly ModelDef[] Models = new ModelDef[5]
	{
		new ModelDef("silueta", "Быстрая — Silueta", "Компактная U²-Net: быстро и хорошо для большинства фото", "silueta.onnx", 44173029L, 320, ImageNetMean, ImageNetStd),
		new ModelDef("isnet-general-use", "Точная — IS-Net", "Аккуратнее края, волосы и мелкие детали; медленнее", "isnet-general-use.onnx", 178648008L, 1024, new float[3] { 0.5f, 0.5f, 0.5f }, new float[3] { 1f, 1f, 1f }),
		new ModelDef("u2net", "Универсальная — U²-Net", "Классическая модель rembg", "u2net.onnx", 175997641L, 320, ImageNetMean, ImageNetStd),
		new ModelDef("u2net_human_seg", "Люди — U²-Net Human", "Портреты и фигуры людей", "u2net_human_seg.onnx", 175997641L, 320, ImageNetMean, ImageNetStd),
		new ModelDef("isnet-anime", "Рисунки — IS-Net Anime", "Аниме, арты и иллюстрации", "isnet-anime.onnx", 176069933L, 1024, ImageNetMean, new float[3] { 1f, 1f, 1f })
	};

	private readonly ConcurrentDictionary<string, Download> _downloads = new ConcurrentDictionary<string, Download>();

	private readonly SemaphoreSlim _sessionGate = new SemaphoreSlim(1, 1);

	private InferenceSession? _session;

	private string? _sessionModel;

	private long _lastUse;

	private Timer? _idle;

	private string Dir => paths.Sub("models");

	private string PathOf(ModelDef m)
	{
		return Path.Combine(Dir, m.File);
	}

	private static ModelDef Def(string id)
	{
		return Models.FirstOrDefault((ModelDef m) => m.Id == id) ?? throw new ApiException("Неизвестная модель: " + id, 404);
	}

	public object Status()
	{
		return Models.Select((ModelDef m) =>
		{
			FileInfo fileInfo = new FileInfo(PathOf(m));
			_downloads.TryGetValue(m.Id, out Download value);
			return new
			{
				id = m.Id,
				name = m.Name,
				note = m.Note,
				size = m.Size,
				input = m.Input,
				downloaded = (fileInfo.Exists && fileInfo.Length == m.Size),
				downloading = (value != null),
				received = (value?.Received ?? (File.Exists(PathOf(m) + ".part") ? new FileInfo(PathOf(m) + ".part").Length : 0)),
				total = (value?.Total ?? m.Size),
				loaded = (_sessionModel == m.Id)
			};
		}).ToList();
	}

	public object StartDownload(string id)
	{
		ModelDef m = Def(id);
		if (File.Exists(PathOf(m)) && new FileInfo(PathOf(m)).Length == m.Size)
		{
			return Status();
		}
		Download d = new Download
		{
			Total = m.Size
		};
		if (_downloads.TryAdd(id, d))
		{
			Task.Run(() => DoDownload(m, d));
		}
		return Status();
	}

	public object CancelDownload(string id)
	{
		if (_downloads.TryGetValue(id, out Download d))
		{
			d.Cts.Cancel();
		}
		return Status();
	}

	public object DeleteModel(string id)
	{
		ModelDef m = Def(id);
		CancelDownload(id);
		if (_sessionModel == id)
		{
			DropSession();
		}
		string[] array = new string[2]
		{
			PathOf(m),
			PathOf(m) + ".part"
		};
		foreach (string f in array)
		{
			try
			{
				if (File.Exists(f))
				{
					File.Delete(f);
				}
			}
			catch (IOException)
			{
				throw new ApiException("Модель сейчас используется — попробуйте через минуту");
			}
		}
		return Status();
	}

	private async Task DoDownload(ModelDef m, Download d)
	{
		string dest = PathOf(m);
		string part = dest + ".part";
		try
		{
			long have = (File.Exists(part) ? new FileInfo(part).Length : 0);
			if (have > m.Size)
			{
				File.Delete(part);
				have = 0L;
			}
			using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, "https://github.com/danielgatis/rembg/releases/download/v0.0.0/" + m.File);
			if (have > 0)
			{
				req.Headers.Range = new RangeHeaderValue(have, null);
			}
			using HttpResponseMessage res = await Http.Streaming.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, d.Cts.Token);
			res.EnsureSuccessStatusCode();
			bool append = have > 0 && res.StatusCode == HttpStatusCode.PartialContent;
			if (!append)
			{
				have = 0L;
			}
			d.Received = have;
			d.Total = m.Size;
			await using (Stream src = await res.Content.ReadAsStreamAsync(d.Cts.Token))
			{
				await using FileStream fs = new FileStream(part, append ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None, 1048576, useAsync: true);
				byte[] buf = new byte[262144];
				long last = 0L;
				while (true)
				{
					int num;
					int n = (num = await src.ReadAsync(buf, d.Cts.Token));
					if (num <= 0)
					{
						break;
					}
					await fs.WriteAsync(buf.AsMemory(0, n), d.Cts.Token);
					d.Received += n;
					long now = Environment.TickCount64;
					if (now - last > 300)
					{
						last = now;
						hub.Publish("bg.download", new
						{
							id = m.Id,
							received = d.Received,
							total = d.Total
						});
					}
				}
			}
			if (new FileInfo(part).Length != m.Size)
			{
				throw new IOException($"Файл модели скачался не полностью ({new FileInfo(part).Length} из {m.Size} байт)");
			}
			File.Move(part, dest, overwrite: true);
			hub.Publish("bg.download", new
			{
				id = m.Id,
				received = m.Size,
				total = m.Size,
				done = true
			});
			Log.Info("Модель удаления фона скачана: " + m.File);
		}
		catch (OperationCanceledException)
		{
			hub.Publish("bg.download", new
			{
				id = m.Id,
				received = d.Received,
				total = d.Total,
				canceled = true
			});
		}
		catch (Exception ex2)
		{
			Log.Error("Загрузка модели " + m.File, ex2);
			hub.Publish("bg.download", new
			{
				id = m.Id,
				received = d.Received,
				total = d.Total,
				error = ex2.Message
			});
		}
		finally
		{
			_downloads.TryRemove(m.Id, out Download _);
		}
	}

	private async Task<InferenceSession> Session(ModelDef m)
	{
		await _sessionGate.WaitAsync();
		try
		{
			if (_session != null && _sessionModel == m.Id)
			{
				return _session;
			}
			string file = PathOf(m);
			if (!File.Exists(file) || new FileInfo(file).Length != m.Size)
			{
				throw new ApiException("Модель «" + m.Name + "» ещё не скачана", 409);
			}
			_session?.Dispose();
			_session = null;
			_sessionModel = null;
			SessionOptions opts = new SessionOptions
			{
				GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL
			};
			opts.IntraOpNumThreads = Math.Max(1, Environment.ProcessorCount - 1);
			_session = await Task.Run(() => new InferenceSession(file, opts));
			_sessionModel = m.Id;
			if (_idle == null)
			{
				_idle = new Timer((object? _) =>
				{
					if (Environment.TickCount64 - Interlocked.Read(in _lastUse) > 600000)
					{
						DropSession();
					}
				}, null, 60000, 60000);
			}
			return _session;
		}
		finally
		{
			_sessionGate.Release();
		}
	}

	private void DropSession()
	{
		_sessionGate.Wait();
		try
		{
			_session?.Dispose();
			_session = null;
			_sessionModel = null;
		}
		finally
		{
			_sessionGate.Release();
		}
	}

	public async Task<byte[]> Mask(string modelId, byte[] rgba, int w, int h, CancellationToken ct)
	{
		ModelDef m = Def(modelId);
		if (w != m.Input || h != m.Input)
		{
			throw new ApiException($"Нужна картинка {m.Input}×{m.Input}");
		}
		if (rgba.Length != w * h * 4)
		{
			throw new ApiException("Неверный размер данных");
		}
		InferenceSession session = await Session(m);
		Interlocked.Exchange(ref _lastUse, Environment.TickCount64);
		return await Task.Run(() =>
		{
			int num = w * h;
			_003C_003Ey__InlineArray4<int> buffer = default;
			buffer[0] = 1;
			buffer[1] = 3;
			buffer[2] = h;
			buffer[3] = w;
			DenseTensor<float> denseTensor = new DenseTensor<float>(buffer);
			Memory<float> buffer2 = denseTensor.Buffer;
			Span<float> span = buffer2.Span;
			float num2 = 1E-06f;
			for (int i = 0; i < num; i++)
			{
				int num3 = i * 4;
				num2 = Math.Max(num2, (int)Math.Max(rgba[num3], Math.Max(rgba[num3 + 1], rgba[num3 + 2])));
			}
			for (int j = 0; j < num; j++)
			{
				int num4 = j * 4;
				span[j] = ((float)(int)rgba[num4] / num2 - m.Mean[0]) / m.Std[0];
				span[num + j] = ((float)(int)rgba[num4 + 1] / num2 - m.Mean[1]) / m.Std[1];
				span[2 * num + j] = ((float)(int)rgba[num4 + 2] / num2 - m.Mean[2]) / m.Std[2];
			}
			ct.ThrowIfCancellationRequested();
			NamedOnnxValue item = NamedOnnxValue.CreateFromTensor(session.InputMetadata.Keys.First(), denseTensor);
			using IDisposableReadOnlyCollection<DisposableNamedOnnxValue> source = session.Run(new _003C_003Ez__ReadOnlySingleElementList<NamedOnnxValue>(item));
			Tensor<float> tensor = source.First().AsTensor<float>();
			float[] array;
			if (!(tensor is DenseTensor<float> denseTensor2))
			{
				array = tensor.ToArray()[..num];
			}
			else
			{
				buffer2 = denseTensor2.Buffer;
				array = buffer2.Span.Slice(0, num).ToArray();
			}
			float[] array2 = array;
			float num5 = float.MaxValue;
			float num6 = float.MinValue;
			float[] array3 = array2;
			foreach (float num7 in array3)
			{
				if (num7 < num5)
				{
					num5 = num7;
				}
				if (num7 > num6)
				{
					num6 = num7;
				}
			}
			float num8 = Math.Max(1E-06f, num6 - num5);
			byte[] array4 = new byte[num];
			for (int l = 0; l < num; l++)
			{
				array4[l] = (byte)Math.Clamp((array2[l] - num5) / num8 * 255f + 0.5f, 0f, 255f);
			}
			Interlocked.Exchange(ref _lastUse, Environment.TickCount64);
			return array4;
		}, ct);
	}

	public void Dispose()
	{
		_idle?.Dispose();
		foreach (Download d in _downloads.Values)
		{
			d.Cts.Cancel();
		}
		_session?.Dispose();
	}
}
