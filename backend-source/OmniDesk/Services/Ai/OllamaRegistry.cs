using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using OmniDesk.Core;

namespace OmniDesk.Services.Ai;

public sealed class OllamaRegistry
{
	public sealed class Progress
	{
		public long Done;

		public long Total;

		public string Status = "";

		public string? Via;
	}

	private const string Registry = "https://registry.ollama.ai";

	private const long Chunk = 33554432L;

	private const int Workers = 4;

	private static readonly HttpClient Direct = Create();

	private static readonly HttpClient Relay = OmniServer.CreateClient(Timeout.InfiniteTimeSpan);

	private bool _viaServer;

	private static HttpClient Create()
	{
		HttpClient c = new HttpClient(new SocketsHttpHandler
		{
			AutomaticDecompression = DecompressionMethods.None,
			ConnectTimeout = TimeSpan.FromSeconds(20L)
		})
		{
			Timeout = Timeout.InfiniteTimeSpan
		};
		c.DefaultRequestHeaders.UserAgent.ParseAdd("OmniDesk/1.0");
		return c;
	}

	public static (string Ns, string Model, string Tag)? Parse(string name)
	{
		string tag = "latest";
		int i = name.LastIndexOf(':');
		if (i > 0)
		{
			string text = name;
			int num = i;
			if (!text.Substring(num, text.Length - num).Contains('/'))
			{
				text = name;
				num = i + 1;
				tag = text.Substring(num, text.Length - num);
				name = name.Substring(0, i);
			}
		}
		string[] parts = name.Split('/');
		if (parts.Length > 2 || parts.Any((string p) => p.Length == 0) || (parts.Length == 2 && parts[0].Contains('.')))
		{
			return null;
		}
		string model;
		string ns;
		if (parts.Length != 2)
		{
			string text = parts[0];
			model = text;
			ns = "library";
		}
		else
		{
			string obj = parts[0];
			string text = parts[1];
			model = text;
			ns = obj;
		}
		tag = tag.ToLowerInvariant();
		if (!Ok(ns) || !Ok(model.ToLowerInvariant()) || !Ok(tag))
		{
			return null;
		}
		return (ns, model.ToLowerInvariant(), tag);
		static bool Ok(string s)
		{
			return s.All((char c) =>
			{
				bool flag = char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c);
				bool flag2 = flag;
				if (!flag2)
				{
					bool flag3 = ((c == '-' || c == '.' || c == '_') ? true : false);
					flag2 = flag3;
				}
				return flag2;
			});
		}
	}

	private async Task<HttpResponseMessage> Get(string path, (long From, long To)? range, CancellationToken ct)
	{
		if (!_viaServer)
		{
			try
			{
				HttpResponseMessage r = await Send(Direct, "https://registry.ollama.ai" + path, range, ct);
				if (r.StatusCode != HttpStatusCode.Forbidden && r.StatusCode != HttpStatusCode.UnavailableForLegalReasons)
				{
					return r;
				}
				r.Dispose();
			}
			catch (Exception ex) when (((Func<bool>)delegate
			{
				// Could not convert BlockContainer to single expression
				bool flag = !ct.IsCancellationRequested;
				if (flag)
				{
					flag = ((ex is HttpRequestException || ex is TaskCanceledException || ex is IOException) ? true : false);
				}
				return flag;
			}).Invoke())
			{
				Log.Info("Ollama: библиотека моделей напрямую недоступна (" + ex.Message + ") — качаю через сервер OmniDesk");
			}
			_viaServer = true;
		}
		return await Send(Relay, OmniServer.Url + "/api/v1/ollama" + path, range, ct);
	}

	private static async Task<HttpResponseMessage> Send(HttpClient c, string url, (long From, long To)? range, CancellationToken ct)
	{
		using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
		cts.CancelAfter(TimeSpan.FromSeconds(30L));
		HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, url);
		req.Headers.TryAddWithoutValidation("Accept", "application/vnd.docker.distribution.manifest.v2+json");
		if (range.HasValue)
		{
			(long, long) r = range.GetValueOrDefault();
			req.Headers.Range = new RangeHeaderValue(r.Item1, r.Item2);
		}
		return await c.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cts.Token);
	}

	public async Task Pull(string name, string store, Progress p, CancellationToken ct)
	{
		(string, string, string) tuple = Parse(name) ?? throw new ArgumentException("не модель библиотеки");
		string ns = tuple.Item1;
		string model = tuple.Item2;
		string tag = tuple.Item3;
		p.Status = "Получаю описание модели…";
		string manifestText;
		using (HttpResponseMessage res = await Get($"/v2/{ns}/{model}/manifests/{tag}", null, ct))
		{
			if (res.StatusCode == HttpStatusCode.NotFound)
			{
				throw new ApiException("Такой модели нет в библиотеке Ollama");
			}
			if (!res.IsSuccessStatusCode)
			{
				throw new ApiException($"Библиотека моделей ответила {(int)res.StatusCode}");
			}
			manifestText = await res.Content.ReadAsStringAsync(ct);
		}
		JsonObject manifest = (JsonNode.Parse(manifestText) as JsonObject) ?? throw new ApiException("Библиотека моделей вернула непонятный ответ");
		List<(string, long)> blobs = new List<(string, long)>();
		if (manifest["config"] is JsonObject cfg)
		{
			blobs.Add(((string?)cfg["digest"], (long)cfg["size"]));
		}
		JsonNode? jsonNode = manifest["layers"];
		foreach (JsonObject l in ((jsonNode != null) ? jsonNode.AsArray().OfType<JsonObject>() : null) ?? Array.Empty<JsonObject>())
		{
			blobs.Add(((string?)l["digest"], (long)l["size"]));
		}
		if (blobs.Count == 0 || blobs.Any(((string Digest, long Size) tuple2) => !tuple2.Digest.StartsWith("sha256:") || tuple2.Digest.Length != 71))
		{
			throw new ApiException("Библиотека моделей вернула непонятный ответ");
		}
		string dir = Path.Combine(store, "blobs");
		Directory.CreateDirectory(dir);
		p.Total = blobs.Sum(((string Digest, long Size) tuple2) => tuple2.Size);
		p.Done = blobs.Where(((string Digest, long Size) b2) => Done(dir, b2)).Sum(((string Digest, long Size) tuple2) => tuple2.Size);
		p.Via = (_viaServer ? "через сервер OmniDesk" : null);
		foreach (var b in blobs.Where(((string Digest, long Size) b2) => !Done(dir, b2)).OrderBy(((string Digest, long Size) tuple2) => tuple2.Size))
		{
			await Blob(ns, model, dir, b, p, ct);
		}
		_003C_003Ey__InlineArray5<string> buffer = default;
		buffer[0] = store;
		buffer[1] = "manifests";
		buffer[2] = "registry.ollama.ai";
		buffer[3] = ns;
		buffer[4] = model;
		string mdir = Path.Combine(buffer);
		Directory.CreateDirectory(mdir);
		await File.WriteAllTextAsync(Path.Combine(mdir, tag), manifestText, ct);
		p.Status = "Готово";
	}

	private static string FileOf(string dir, string digest)
	{
		return Path.Combine(dir, digest.Replace(':', '-'));
	}

	private static bool Done(string dir, (string Digest, long Size) b)
	{
		FileInfo f = new FileInfo(FileOf(dir, b.Digest));
		if (f.Exists)
		{
			return f.Length == b.Size;
		}
		return false;
	}

	private async Task Blob(string ns, string model, string dir, (string Digest, long Size) b, Progress p, CancellationToken ct)
	{
		string target = FileOf(dir, b.Digest);
		string part = target + "-partial";
		string mapFile = part + ".chunks";
		int chunks = (int)Math.Max(1L, (b.Size + 33554432 - 1) / 33554432);
		bool[] have = new bool[chunks];
		try
		{
			if (File.Exists(part) && new FileInfo(part).Length == b.Size && File.Exists(mapFile))
			{
				string[] array = (await File.ReadAllTextAsync(mapFile, ct)).Split(',', StringSplitOptions.RemoveEmptyEntries);
				foreach (string s in array)
				{
					if (int.TryParse(s, out var k) && k >= 0 && k < chunks)
					{
						have[k] = true;
					}
				}
			}
		}
		catch
		{
		}
		if (!have.Any((bool x) => x))
		{
			await using FileStream f = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.ReadWrite);
			f.SetLength(b.Size);
		}
		for (int k2 = 0; k2 < chunks; k2++)
		{
			if (have[k2])
			{
				Interlocked.Add(ref p.Done, Math.Min(33554432L, b.Size - (long)k2 * 33554432L));
			}
		}
		p.Status = (_viaServer ? "Скачиваю через сервер OmniDesk…" : "Скачиваю…");
		int next = -1;
		object gate = new object();
		await Task.WhenAll(from _ in Enumerable.Range(0, Math.Min(4, chunks))
			select Task.Run((Func<Task?>)Worker, ct));
		p.Status = "Проверяю контрольную сумму…";
		string hash;
		await using (FileStream f2 = new FileStream(part, FileMode.Open, FileAccess.Read, FileShare.Read, 1048576, useAsync: true))
		{
			hash = Convert.ToHexString(await SHA256.HashDataAsync(f2, ct)).ToLowerInvariant();
		}
		if ("sha256:" + hash != b.Digest)
		{
			try
			{
				File.Delete(part);
				File.Delete(mapFile);
			}
			catch
			{
			}
			Interlocked.Add(ref p.Done, -b.Size);
			throw new ApiException("Файл модели скачался с ошибкой (не совпала контрольная сумма) — скачайте ещё раз");
		}
		File.Move(part, target, overwrite: true);
		try
		{
			File.Delete(mapFile);
		}
		catch
		{
		}
		async Task Worker()
		{
			await using FileStream fs = new FileStream(part, FileMode.Open, FileAccess.Write, FileShare.ReadWrite, 65536, useAsync: true);
			byte[] buf = new byte[65536];
			int n = default;
			bool flag3 = default;
			while (true)
			{
				int k3;
				lock (gate)
				{
					do
					{
						k3 = ++next;
					}
					while (k3 < chunks && have[k3]);
				}
				if (k3 >= chunks)
				{
					break;
				}
				long from = (long)k3 * 33554432L;
				long to = Math.Min(b.Size, from + 33554432) - 1;
				int attempt = 1;
				while (true)
				{
					long got = 0L;
					try
					{
						using HttpResponseMessage res = await Get($"/v2/{ns}/{model}/blobs/{b.Digest}", (from, to), ct);
						if (!res.IsSuccessStatusCode)
						{
							throw new HttpRequestException($"ответ {(int)res.StatusCode}");
						}
						bool partial = res.StatusCode == HttpStatusCode.PartialContent;
						await using Stream s2 = await res.Content.ReadAsStreamAsync(ct);
						fs.Position = from;
						long skip = (partial ? 0 : from);
						while (true)
						{
							bool flag = got < to - from + 1;
							bool flag2 = flag;
							if (flag2)
							{
								int num;
								n = (num = await ReadIdle(s2, buf, ct));
								flag2 = num > 0;
							}
							if (!flag2)
							{
								break;
							}
							int off = 0;
							if (skip > 0)
							{
								int sk = (int)Math.Min(skip, n);
								skip -= sk;
								off = sk;
								if (off == n)
								{
									continue;
								}
							}
							int len = (int)Math.Min(n - off, to - from + 1 - got);
							await fs.WriteAsync(buf.AsMemory(off, len), ct);
							got += len;
							Interlocked.Add(ref p.Done, len);
						}
						if (got != to - from + 1)
						{
							throw new IOException("соединение оборвалось");
						}
						lock (gate)
						{
							have[k3] = true;
							File.WriteAllText(mapFile, string.Join(',', from num2 in Enumerable.Range(0, chunks)
								where have[num2]
								select num2));
						}
					}
					catch (Exception ex) when (((Func<bool>)delegate
					{
						// Could not convert BlockContainer to single expression
						flag3 = !ct.IsCancellationRequested && attempt < 8;
						if (flag3)
						{
							flag3 = ((ex is HttpRequestException || ex is IOException || ex is TaskCanceledException) ? true : false);
						}
						return flag3;
					}).Invoke())
					{
						Interlocked.Add(ref p.Done, -got);
						p.Status = $"Связь прервалась — повторяю ({attempt}/7)…";
						await Task.Delay(TimeSpan.FromSeconds(Math.Min(30, 2 * attempt)), ct);
						p.Status = (_viaServer ? "Скачиваю через сервер OmniDesk…" : "Скачиваю…");
						goto IL_083b;
					}
					catch
					{
						Interlocked.Add(ref p.Done, -got);
						throw;
					}
					break;
					IL_083b:
					attempt++;
				}
			}
		}
	}

	private static async Task<int> ReadIdle(Stream s, byte[] buf, CancellationToken ct)
	{
		using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
		cts.CancelAfter(TimeSpan.FromSeconds(60L));
		try
		{
			return await s.ReadAsync(buf, cts.Token);
		}
		catch (OperationCanceledException) when (!ct.IsCancellationRequested)
		{
			throw new IOException("нет данных 60 с");
		}
	}
}
