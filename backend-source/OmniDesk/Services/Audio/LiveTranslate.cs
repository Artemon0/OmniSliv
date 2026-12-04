using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics.X86;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using OmniDesk.Core;
using Whisper.net;
using Whisper.net.LibraryLoader;

namespace OmniDesk.Services.Audio;

public sealed class LiveTranslate(AudioEngine engine, TranslateService translator, EventHub hub, AppPaths paths, SettingsService settings, TtsService tts) : IDisposable
{
	public sealed record WhisperModel(string Id, string Title, string File, long Size, string Sha256, string About);

	public sealed record Config(string MyLang = "ru", string TheirLang = "en", string Model = "good", string? Mic = null, string? MeOut = null, string? TheirSource = null, string? TheirOut = null, bool TheirVoice = true, int PauseMs = 600, TtsService.Options? TtsMe = null, TtsService.Options? TtsThem = null);

	private sealed class Dl
	{
		public string Id = "";

		public long Done;

		public long Total;

		public string? Error;

		public string? Note;

		public bool Finished;
	}

	private sealed class Direction : IDisposable
	{
		private const int Rate = 16000;

		private const int Frame = 320;

		private readonly LiveTranslate _o;

		private readonly string _dir;

		private readonly string _from;

		private readonly string _to;

		private readonly bool _speak;

		private readonly AudioInput _in;

		private readonly MMDevice? _out;

		private readonly string _inName;

		private readonly string _outName;

		public readonly string InputId;

		private long _lastSound = Environment.TickCount64;

		private readonly StreamResampler _down = new StreamResampler(48000, 16000, 1);

		private readonly WhisperFactory _factory;

		private readonly BlockingCollection<float[]> _phrases = new BlockingCollection<float[]>(8);

		private readonly BlockingCollection<string> _sayQueue = new BlockingCollection<string>(16);

		private readonly CancellationTokenSource _cts = new CancellationTokenSource();

		private float[] _tmp = new float[8192];

		private readonly List<float> _frame = new List<float>(320);

		private readonly PhraseCutter _cut;

		public volatile float Level;

		public volatile string Status = "Слушаю…";

		private long _mutedUntil;

		private int _count;

		private readonly TtsService.Options _tts;

		private static readonly string[] Junk = new string[9] { "продолжение следует", "субтитры", "спасибо за просмотр", "thank you for watching", "thanks for watching", "[music]", "[музыка]", "(музыка)", "[blank_audio]" };

		public Direction(LiveTranslate o, string dir, MMDevice input, bool loopback, MMDevice? output, string from, string to, bool speak, int pauseMs, TtsService.Options tts)
		{
			Direction direction = this;
			_tts = tts;
			_o = o;
			_dir = dir;
			_from = from;
			_to = to;
			_speak = speak && output != null;
			_out = output;
			_cut = new PhraseCutter(pauseMs);
			_inName = AudioEngine.NameOf(input);
			InputId = input.ID;
			_outName = ((output != null) ? AudioEngine.NameOf(output) : "");
			_factory = o._factory;
			_in = new AudioInput(input, OnAudio, 20, loopback);
			_in.Start();
			Thread thread = new Thread(Worker);
			thread.IsBackground = true;
			thread.Name = "livetr-" + dir;
			thread.Start();
			if (_speak)
			{
				Thread thread2 = new Thread(Speaker);
				thread2.IsBackground = true;
				thread2.Name = "livetr-say-" + dir;
				thread2.Start();
				Task.Run(async () =>
				{
					try
					{
						await o.Tts.Synthesize(".", to, tts, direction._cts.Token);
					}
					catch
					{
					}
				});
			}
			Log.Info($"Живой перевод ({dir}): {_inName} → {from}→{to}" + (_speak ? (" → " + _outName) : ""));
		}

		public object Info()
		{
			return new
			{
				on = true,
				input = _inName,
				inputId = InputId,
				output = _outName,
				from = _from,
				to = _to,
				level = Level,
				status = Status,
				phrases = _count,
				silent = (_dir == "me" && Environment.TickCount64 - Interlocked.Read(in _lastSound) > 6000)
			};
		}

		private void OnAudio(float[] buf, int n)
		{
			if (_tmp.Length < n)
			{
				_tmp = new float[n * 2];
			}
			int m = _down.Process(buf, n, _tmp);
			for (int i = 0; i < m; i++)
			{
				_frame.Add(_tmp[i]);
				if (_frame.Count == 320)
				{
					OnFrame(_frame.ToArray());
					_frame.Clear();
				}
			}
		}

		private void OnFrame(float[] f)
		{
			if (Environment.TickCount64 < Interlocked.Read(in _mutedUntil))
			{
				_cut.Reset();
				Level = 0f;
				Interlocked.Exchange(ref _lastSound, Environment.TickCount64);
				return;
			}
			float[] phrase = _cut.Push(f);
			Level = _cut.Level;
			if (Level > 0.002f)
			{
				Interlocked.Exchange(ref _lastSound, Environment.TickCount64);
			}
			if (phrase != null && !_phrases.IsAddingCompleted)
			{
				_phrases.TryAdd(phrase);
			}
		}

		private async void Worker()
		{
			_ = 1;
			try
			{
				foreach (float[] phrase in _phrases.GetConsumingEnumerable(_cts.Token))
				{
					Status = "Распознаю…";
					string text = await Recognize(_factory, phrase, _from, _cts.Token);
					if (IsNoise(text))
					{
						Status = "Слушаю…";
						continue;
					}
					Status = "Перевожу…";
					string translated;
					try
					{
						translated = JsonSerializer.SerializeToNode(await _o.Translator.Translate(text, _from, _to, _cts.Token), Json.Options)?["text"]?.GetValue<string>() ?? text;
					}
					catch (Exception ex) when (!(ex is OperationCanceledException))
					{
						translated = "(не переведено: " + ex.Message + ")";
					}
					_count++;
					_o.Line(_dir, text, translated, _from, _to);
					if (_speak && !translated.StartsWith("(не переведено") && !_sayQueue.IsAddingCompleted)
					{
						_sayQueue.TryAdd(translated);
					}
					Status = "Слушаю…";
				}
			}
			catch (OperationCanceledException)
			{
			}
			catch (Exception ex3)
			{
				Status = "Ошибка: " + ex3.Message;
				Log.Error("Живой перевод (" + _dir + ")", ex3);
			}
		}

		internal static bool IsNoise(string t)
		{
			string s = t.Trim().Trim(new char[5] { '.', '!', '?', ' ', '…' }).ToLowerInvariant();
			if (s.Length < 2)
			{
				return true;
			}
			if (s.StartsWith('[') || s.StartsWith('(') || s.StartsWith('*'))
			{
				return true;
			}
			if (!(s == "you"))
			{
				return Junk.Any((string j) => s == j || (s.Length < 40 && s.Contains(j)));
			}
			return true;
		}

		private async void Speaker()
		{
			try
			{
				foreach (string text in _sayQueue.GetConsumingEnumerable(_cts.Token))
				{
					await Speak(text);
				}
			}
			catch (OperationCanceledException)
			{
			}
		}

		private async Task Speak(string text)
		{
			if (_out == null)
			{
				return;
			}
			try
			{
				var (samples, rate) = await _o.Tts.Synthesize(text, _to, _tts, _cts.Token);
				if (samples.Length == 0)
				{
					return;
				}
				byte[] bytes = new byte[samples.Length * 4];
				Buffer.BlockCopy(samples, 0, bytes, 0, bytes.Length);
				using RawSourceWaveStream src = new RawSourceWaveStream(new MemoryStream(bytes), WaveFormat.CreateIeeeFloatWaveFormat(rate, 1));
				using WasapiOut wo = new WasapiOut(_out, AudioClientShareMode.Shared, useEventSync: true, 60);
				TaskCompletionSource done = new TaskCompletionSource();
				wo.PlaybackStopped += (object? _, StoppedEventArgs _) =>
				{
					done.TrySetResult();
				};
				wo.Init(src);
				long ms = (long)((double)samples.Length * 1000.0 / (double)rate);
				if (_dir == "them")
				{
					Interlocked.Exchange(ref _mutedUntil, Environment.TickCount64 + ms + 500);
				}
				wo.Play();
				await Task.WhenAny(done.Task, Task.Delay((int)Math.Min(ms + 3000, 120000L), _cts.Token));
			}
			catch (OperationCanceledException)
			{
			}
			catch (Exception ex2)
			{
				Log.Info("Живой перевод: озвучка: " + ex2.Message);
			}
		}

		internal static IEnumerable<string> Split(string text, int max)
		{
			string rest = text.Trim();
			while (rest.Length > max)
			{
				int cut = rest.LastIndexOfAny(new char[6] { '.', '!', '?', ',', ';', ' ' }, max);
				if (cut < max / 2)
				{
					cut = max;
				}
				yield return rest.Substring(0, cut).Trim();
				string text2 = rest;
				int num = cut;
				rest = text2.Substring(num, text2.Length - num).Trim();
			}
			if (rest.Length > 0)
			{
				yield return rest;
			}
		}

		public void Dispose()
		{
			_cts.Cancel();
			_phrases.CompleteAdding();
			_sayQueue.CompleteAdding();
			try
			{
				_in.Dispose();
			}
			catch
			{
			}
		}
	}

	public static readonly List<WhisperModel> Models;

	private static bool _runtimeChosen;

	private readonly ConcurrentDictionary<string, Dl> _downloads = new ConcurrentDictionary<string, Dl>();

	private static readonly HttpClient Mirror;

	private readonly object _gate = new object();

	private Direction? _me;

	private Direction? _them;

	private WhisperFactory? _factory;

	private string? _factoryFile;

	private readonly List<object> _lines = new List<object>();

	private TranslateService Translator => translator;

	private TtsService Tts => tts;

	public static string? Engine { get; private set; }

	private string Dir => Path.Combine(paths.Sub("models"), "whisper");

	private Config Cfg
	{
		get
		{
			try
			{
				return (settings.At("liveTranslate") is JsonObject o) ? (o.Deserialize<Config>(Json.Options) ?? new Config()) : new Config();
			}
			catch
			{
				return new Config();
			}
		}
	}

	private static void ChooseRuntime(string model)
	{
		if (_runtimeChosen)
		{
			return;
		}
		_runtimeChosen = true;
		if (Avx2.IsSupported && Fma.IsSupported)
		{
			int num = 3;
			List<RuntimeLibrary> list = new List<RuntimeLibrary>(num);
			CollectionsMarshal.SetCount(list, num);
			Span<RuntimeLibrary> span = CollectionsMarshal.AsSpan(list);
			int num2 = 0;
			span[num2] = RuntimeLibrary.Vulkan;
			num2++;
			span[num2] = RuntimeLibrary.Cpu;
			num2++;
			span[num2] = RuntimeLibrary.CpuNoAvx;
			RuntimeOptions.RuntimeLibraryOrder = list;
			Log.Info("Живой перевод: Whisper — видеокарта (Vulkan) или процессор");
			Engine = "gpu";
			return;
		}
		string dir = GpuNoAvxDir();
		if (dir != null && ProbeOk(dir, model))
		{
			RuntimeOptions.LibraryPath = Path.Combine(dir, "whisper.dll");
			int num2 = 1;
			List<RuntimeLibrary> list2 = new List<RuntimeLibrary>(num2);
			CollectionsMarshal.SetCount(list2, num2);
			Span<RuntimeLibrary> span2 = CollectionsMarshal.AsSpan(list2);
			int num = 0;
			span2[num] = RuntimeLibrary.Vulkan;
			RuntimeOptions.RuntimeLibraryOrder = list2;
			Log.Info("Живой перевод: Whisper — видеокарта (Vulkan; процессорная часть без AVX2)");
			Engine = "gpu";
		}
		else
		{
			int num = 1;
			List<RuntimeLibrary> list3 = new List<RuntimeLibrary>(num);
			CollectionsMarshal.SetCount(list3, num);
			Span<RuntimeLibrary> span3 = CollectionsMarshal.AsSpan(list3);
			int num2 = 0;
			span3[num2] = RuntimeLibrary.CpuNoAvx;
			RuntimeOptions.RuntimeLibraryOrder = list3;
			Log.Info("Живой перевод: Whisper — процессор без AVX2 (медленнее)");
			Engine = "cpu-slow";
		}
	}

	private static string? GpuNoAvxDir()
	{
		try
		{
			string src = Path.Combine(AppContext.BaseDirectory, "runtimes", "vulkan", "win-x64");
			_003C_003Ey__InlineArray5<string> buffer = default;
			buffer[0] = AppContext.BaseDirectory;
			buffer[1] = "runtimes";
			buffer[2] = "noavx";
			buffer[3] = "win-x64";
			buffer[4] = "ggml-cpu-whisper.dll";
			string cpu = Path.Combine(buffer);
			if (!File.Exists(Path.Combine(src, "whisper.dll")) || !File.Exists(cpu))
			{
				return null;
			}
			string stamp = File.GetLastWriteTimeUtc(Path.Combine(src, "whisper.dll")).Ticks.ToString("x");
			string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OmniDesk", "whisper-gpu-" + stamp);
			string lib = Path.Combine(dir, "runtimes", "vulkan", "win-x64");
			if (!File.Exists(Path.Combine(dir, "ready")))
			{
				Directory.CreateDirectory(lib);
				string[] files = Directory.GetFiles(src, "*.dll");
				foreach (string f in files)
				{
					File.Copy(f, Path.Combine(lib, Path.GetFileName(f)), overwrite: true);
				}
				File.Copy(cpu, Path.Combine(lib, "ggml-cpu-whisper.dll"), overwrite: true);
				File.WriteAllText(Path.Combine(dir, "ready"), "");
			}
			return dir;
		}
		catch (Exception ex)
		{
			Log.Error("Живой перевод: подготовка Whisper для видеокарты", ex);
			return null;
		}
	}

	private static bool ProbeOk(string dir, string model)
	{
		string mark = Path.Combine(dir, "probe");
		try
		{
			if (File.Exists(mark))
			{
				return File.ReadAllText(mark).StartsWith("ok");
			}
		}
		catch
		{
		}
		string result;
		try
		{
			using Process p = Process.Start(new ProcessStartInfo(Environment.ProcessPath)
			{
				ArgumentList = { "--whisper-probe", dir, model },
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true
			});
			Task<string> outTask = p.StandardOutput.ReadToEndAsync();
			p.StandardError.ReadToEndAsync();
			if (!p.WaitForExit(90000))
			{
				try
				{
					p.Kill(entireProcessTree: true);
				}
				catch
				{
				}
				result = "fail: не ответила за 90 с";
			}
			else
			{
				string text = outTask.Result.Trim();
				result = ((p.ExitCode == 0 && text.Contains("WHISPER_OK")) ? ("ok " + text) : $"fail: код {p.ExitCode:x} {text}");
			}
		}
		catch (Exception ex)
		{
			result = "fail: " + ex.Message;
		}
		Log.Info("Живой перевод: проверка Whisper на видеокарте — " + result);
		try
		{
			File.WriteAllText(mark, result);
		}
		catch
		{
		}
		return result.StartsWith("ok");
	}

	public static async Task<int> Probe(string[] args)
	{
		RuntimeOptions.LibraryPath = Path.Combine(args[1], "whisper.dll");
		RuntimeOptions.RuntimeLibraryOrder = new List<RuntimeLibrary>(1) { RuntimeLibrary.Vulkan };
		Stopwatch sw = Stopwatch.StartNew();
		using WhisperFactory f = WhisperFactory.FromPath(args[2]);
		float[] tone = new float[32000];
		for (int i = 0; i < tone.Length; i++)
		{
			tone[i] = 0.1f * MathF.Sin((float)i * 0.05f);
		}
		await Recognize(f, tone, "ru", CancellationToken.None);
		sw.Restart();
		await Recognize(f, tone, "ru", CancellationToken.None);
		Console.WriteLine($"WHISPER_OK {RuntimeOptions.LoadedLibrary} {sw.ElapsedMilliseconds} мс");
		return 0;
	}

	internal static WhisperFactory Open(string file)
	{
		ChooseRuntime(file);
		return WhisperFactory.FromPath(file);
	}

	internal static async Task<string> Recognize(WhisperFactory f, float[] phrase, string lang, CancellationToken ct)
	{
		double sec = (double)phrase.Length / 16000.0;
		int ctx = (int)Math.Min(1500.0, Math.Ceiling((sec + 1.0) * 50.0 / 64.0) * 64.0);
		WhisperProcessorBuilder b = f.CreateBuilder().WithThreads(Math.Max(2, Environment.ProcessorCount / 2)).WithNoContext()
			.WithSingleSegment()
			.WithAudioContextSize(Math.Max(256, ctx));
		using WhisperProcessor proc = ((lang == "auto") ? b.WithLanguageDetection() : b.WithLanguage(lang)).Build();
		string text = "";
		await foreach (SegmentData seg in proc.ProcessAsync(phrase, ct))
		{
			text += seg.Text;
		}
		return text.Trim();
	}

	internal string? ModelFile(string? preferred)
	{
		string[] array = new string[5] { preferred, Cfg.Model, "good", "best", "fast" };
		foreach (string id in array)
		{
			WhisperModel m = Models.FirstOrDefault((WhisperModel whisperModel) => whisperModel.Id == id);
			if ((object)m != null && File.Exists(PathOf(m)))
			{
				return PathOf(m);
			}
		}
		return Models.Select(PathOf).FirstOrDefault(File.Exists);
	}

	internal static bool IsJunk(string text)
	{
		return Direction.IsNoise(text);
	}

	private string PathOf(WhisperModel m)
	{
		return Path.Combine(Dir, m.File);
	}

	public object SetConfig(JsonObject patch)
	{
		settings.Patch(new JsonObject { ["liveTranslate"] = patch.DeepClone() });
		try
		{
			bool me = _me != null;
			bool them = _them != null;
			if (me && Any(patch, new string[7] { "mic", "meOut", "myLang", "theirLang", "pauseMs", "ttsMe", "model" }))
			{
				Start("me");
			}
			if (them && (_them == null || Any(patch, new string[8] { "theirSource", "theirOut", "theirVoice", "myLang", "theirLang", "pauseMs", "ttsThem", "model" })))
			{
				Start("them");
			}
		}
		catch (ApiException)
		{
			throw;
		}
		catch (Exception ex2)
		{
			Log.Error("Живой перевод: перезапуск после смены настроек", ex2);
		}
		return State();
		static bool Any(JsonObject p, params string[] keys)
		{
			return keys.Any(p.ContainsKey);
		}
	}

	public async Task<object> ScanMics(CancellationToken ct)
	{
		Os.RequireWindows("Живой перевод");
		string cableOut = engine.Cable().OutputName;
		List<MMDevice> devs = (from d2 in engine.Enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active)
			where !AudioEngine.NameOf(d2).Contains("CABLE Output", StringComparison.OrdinalIgnoreCase) && (cableOut == null || AudioEngine.NameOf(d2) != cableOut)
			select d2).ToList();
		List<WasapiCapture> caps = new List<WasapiCapture>();
		foreach (MMDevice d in devs)
		{
			try
			{
				WasapiCapture c = new WasapiCapture(d);
				c.DataAvailable += (object? _, WaveInEventArgs _) =>
				{
				};
				c.StartRecording();
				caps.Add(c);
			}
			catch
			{
			}
		}
		float[] peak = new float[devs.Count];
		try
		{
			long until = Environment.TickCount64 + 2200;
			while (Environment.TickCount64 < until)
			{
				for (int i = 0; i < devs.Count; i++)
				{
					try
					{
						peak[i] = Math.Max(peak[i], devs[i].AudioMeterInformation.MasterPeakValue);
					}
					catch
					{
					}
				}
				await Task.Delay(40, ct);
			}
		}
		finally
		{
			foreach (WasapiCapture c2 in caps)
			{
				try
				{
					c2.StopRecording();
					c2.Dispose();
				}
				catch
				{
				}
			}
		}
		return new
		{
			current = _me?.InputId,
			mics = (from m in devs.Select((MMDevice mMDevice, int num) => new
				{
					id = mMDevice.ID,
					name = AudioEngine.NameOf(mMDevice),
					peak = Math.Round(peak[num], 4)
				})
				orderby m.peak descending
				select m).ToList()
		};
	}

	public object Download(string id)
	{
		WhisperModel m = Models.FirstOrDefault((WhisperModel x) => x.Id == id) ?? throw new ApiException("Нет такой модели", 404);
		if (_downloads.TryGetValue(id, out Dl cur) && !cur.Finished)
		{
			return State();
		}
		Dl d = new Dl
		{
			Id = id,
			Total = m.Size
		};
		_downloads[id] = d;
		Task.Run(async () =>
		{
			_ = 3;
			try
			{
				Directory.CreateDirectory(Dir);
				string part = PathOf(m) + ".part";
				(string Url, HttpClient Client)[] sources = new (string, HttpClient)[2]
				{
					("https://huggingface.co/ggerganov/whisper.cpp/resolve/main/" + m.File, Http.Streaming),
					(OmniServer.Url + "/updates/" + m.File, Mirror)
				};
				string lastError = null;
				for (int attempt = 0; attempt < 7; attempt++)
				{
					var (url, client) = sources[(attempt >= 2) ? 1u : 0u];
					try
					{
						await Fetch(client, url, part, d);
						lastError = null;
					}
					catch (Exception ex) when ((ex is HttpRequestException || ex is IOException || ex is TaskCanceledException) ? true : false)
					{
						lastError = ex.Message;
						d.Note = ((attempt + 1 < 2) ? "связь прервалась — пробую ещё раз" : "пробую копию с сервера OmniDesk");
						Changed();
						Log.Info($"Живой перевод: загрузка {m.File} прервалась ({ex.Message}), попытка {attempt + 2}");
						await Task.Delay(TimeSpan.FromSeconds(Math.Min(10, 2 + attempt * 2)));
						continue;
					}
					break;
				}
				if (lastError != null)
				{
					throw new ApiException("Не удалось скачать: обрывается связь (" + lastError + "). Нажмите «Скачать» ещё раз — загрузка продолжится с того же места.");
				}
				d.Note = "проверяю файл…";
				Changed();
				string got;
				await using (FileStream fs = File.OpenRead(part))
				{
					got = Convert.ToHexString(await SHA256.HashDataAsync(fs)).ToLowerInvariant();
				}
				if (got != m.Sha256)
				{
					File.Delete(part);
					throw new ApiException("Файл повреждён при загрузке (не совпала контрольная сумма) — попробуйте ещё раз");
				}
				File.Move(part, PathOf(m), overwrite: true);
				d.Note = null;
				Log.Info("Живой перевод: скачана модель Whisper " + m.File);
			}
			catch (Exception ex2)
			{
				d.Error = ((ex2 is ApiException) ? ex2.Message : ("Не удалось скачать: " + ex2.Message));
			}
			d.Finished = true;
			Changed();
		});
		Changed();
		return State();
	}

	private async Task Fetch(HttpClient client, string url, string part, Dl d)
	{
		long have = (File.Exists(part) ? new FileInfo(part).Length : 0);
		using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, url);
		if (have > 0)
		{
			req.Headers.Range = new RangeHeaderValue(have, null);
		}
		using HttpResponseMessage res = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead);
		if (have > 0 && res.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable)
		{
			return;
		}
		res.EnsureSuccessStatusCode();
		if (res.StatusCode != HttpStatusCode.PartialContent)
		{
			have = 0L;
		}
		await using Stream src = await res.Content.ReadAsStreamAsync();
		await using FileStream dst = new FileStream(part, (have > 0) ? FileMode.Append : FileMode.Create, FileAccess.Write);
		d.Done = have;
		byte[] buf = new byte[1048576];
		long last = 0L;
		while (true)
		{
			using CancellationTokenSource idle = new CancellationTokenSource(TimeSpan.FromSeconds(30L));
			int n = await src.ReadAsync(buf, idle.Token);
			if (n <= 0)
			{
				break;
			}
			await dst.WriteAsync(buf.AsMemory(0, n));
			d.Done += n;
			d.Note = null;
			if (Environment.TickCount64 - last > 500)
			{
				last = Environment.TickCount64;
				Changed();
			}
			continue;
		}
		if (d.Done < d.Total)
		{
			throw new IOException("файл скачан не до конца");
		}
	}

	public object State()
	{
		Config cfg = Cfg;
		(string, string, string) cable = engine.Cable();
		lock (_gate)
		{
			return new
			{
				config = cfg,
				engine = Engine,
				models = Models.Select((WhisperModel m) => new
				{
					Id = m.Id,
					Title = m.Title,
					Size = m.Size,
					About = m.About,
					installed = File.Exists(PathOf(m)),
					download = (_downloads.TryGetValue(m.Id, out Dl value) ? new { value.Done, value.Total, value.Error, value.Finished, value.Note } : null)
				}),
				cable = new
				{
					installed = (cable.Item1 != null),
					input = cable.Item2,
					output = cable.Item3
				},
				me = _me?.Info(),
				them = _them?.Info(),
				lines = _lines.TakeLast(60).ToList()
			};
		}
	}

	private void Changed()
	{
		hub.Publish("livetr.state", State());
	}

	public object Start(string dir)
	{
		Config cfg = Cfg;
		WhisperModel model = Models.FirstOrDefault((WhisperModel m) => m.Id == cfg.Model) ?? Models[1];
		if (!File.Exists(PathOf(model)))
		{
			model = Models.FirstOrDefault((WhisperModel m) => File.Exists(PathOf(m))) ?? throw new ApiException("Сначала скачайте модель распознавания речи");
		}
		lock (_gate)
		{
			if (_factory == null || _factoryFile != PathOf(model))
			{
				_me?.Dispose();
				_them?.Dispose();
				_me = (_them = null);
				_factory?.Dispose();
				_factory = Open(PathOf(model));
				_factoryFile = PathOf(model);
			}
			MMDeviceEnumerator en = engine.Enumerator;
			if (dir == "me")
			{
				_me?.Dispose();
				MMDevice mic = Pick(en, DataFlow.Capture, cfg.Mic, Role.Communications) ?? throw new ApiException("Микрофон не найден");
				string outId = (string.IsNullOrEmpty(cfg.MeOut) ? engine.Cable().InputId : cfg.MeOut);
				MMDevice output = ((outId == null) ? null : Pick(en, DataFlow.Render, outId, Role.Multimedia));
				if (output == null)
				{
					throw new ApiException("Нужен VB-CABLE: ваш переведённый голос идёт в него, а в Discord/Zoom микрофоном выбирается «CABLE Output». Установите его в «Аудио-студии» или выберите выход вручную.");
				}
				_me = new Direction(this, "me", mic, loopback: false, output, cfg.MyLang, cfg.TheirLang, speak: true, cfg.PauseMs, cfg.TtsMe ?? new TtsService.Options());
			}
			else
			{
				_them?.Dispose();
				MMDevice src = Pick(en, DataFlow.Render, cfg.TheirSource, Role.Communications) ?? throw new ApiException("Устройство вывода не найдено");
				MMDevice play = (cfg.TheirVoice ? Pick(en, DataFlow.Render, string.IsNullOrEmpty(cfg.TheirOut) ? src.ID : cfg.TheirOut, Role.Multimedia) : null);
				_them = new Direction(this, "them", src, loopback: true, play, cfg.TheirLang, cfg.MyLang, cfg.TheirVoice, cfg.PauseMs, cfg.TtsThem ?? new TtsService.Options());
			}
		}
		Changed();
		return State();
	}

	public object Stop(string dir)
	{
		lock (_gate)
		{
			if ((dir == "me" || dir == "all") ? true : false)
			{
				_me?.Dispose();
				_me = null;
			}
			if ((dir == "them" || dir == "all") ? true : false)
			{
				_them?.Dispose();
				_them = null;
			}
			if (_me == null && _them == null)
			{
				WhisperFactory f = _factory;
				if (f != null)
				{
					_factory = null;
					_factoryFile = null;
					Task.Delay(5000).ContinueWith((Task _) =>
					{
						f.Dispose();
					});
				}
			}
		}
		Changed();
		return State();
	}

	private static MMDevice? Pick(MMDeviceEnumerator en, DataFlow flow, string? id, Role role)
	{
		try
		{
			if (!string.IsNullOrEmpty(id))
			{
				return en.GetDevice(id);
			}
			return en.GetDefaultAudioEndpoint(flow, role);
		}
		catch
		{
			return null;
		}
	}

	private void Line(string dir, string original, string translated, string from, string to)
	{
		var line = new
		{
			dir = dir,
			original = original,
			translated = translated,
			from = from,
			to = to,
			at = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
		};
		lock (_gate)
		{
			_lines.Add(line);
			if (_lines.Count > 200)
			{
				_lines.RemoveRange(0, 100);
			}
		}
		hub.Publish("livetr.line", line);
	}

	public void Dispose()
	{
		Stop("all");
	}

	public async Task<object> TestFile(string path, string from, string to, string modelId, CancellationToken ct)
	{
		WhisperModel model = Models.FirstOrDefault((WhisperModel whisperModel) => whisperModel.Id == modelId && File.Exists(PathOf(whisperModel))) ?? Models.FirstOrDefault((WhisperModel m2) => File.Exists(PathOf(m2))) ?? throw new ApiException("Нет скачанной модели");
		float[] mono16;
		using (MediaFoundationReader reader = new MediaFoundationReader(path))
		{
			int ch = reader.WaveFormat.Channels;
			List<float> all = new List<float>();
			float[] buf = new float[4096 * ch];
			ISampleProvider sp = reader.ToSampleProvider();
			int n;
			while ((n = sp.Read(buf, 0, buf.Length)) > 0)
			{
				for (int i = 0; i + ch <= n; i += ch)
				{
					float s = 0f;
					for (int c = 0; c < ch; c++)
					{
						s += buf[i + c];
					}
					all.Add(s / (float)ch);
				}
			}
			StreamResampler rs = new StreamResampler(reader.WaveFormat.SampleRate, 16000, 1);
			float[] src = all.ToArray();
			mono16 = new float[(int)((double)src.Length * 16000.0 / (double)reader.WaveFormat.SampleRate) + 16];
			int m = rs.Process(src, src.Length, mono16);
			Array.Resize(ref mono16, m);
		}
		PhraseCutter cut = new PhraseCutter(Cfg.PauseMs);
		List<float[]> phrases = new List<float[]>();
		float[] padded = mono16.Concat(new float[32000]).ToArray();
		for (int i2 = 0; i2 + 320 <= padded.Length; i2 += 320)
		{
			float[] ph = cut.Push(padded[i2..(i2 + 320)]);
			if (ph != null)
			{
				phrases.Add(ph);
			}
		}
		using WhisperFactory factory = Open(PathOf(model));
		List<object> res = new List<object>();
		foreach (float[] ph2 in phrases)
		{
			Stopwatch sw = Stopwatch.StartNew();
			string text = await Recognize(factory, ph2, from, ct);
			long sttMs = sw.ElapsedMilliseconds;
			if (Direction.IsNoise(text))
			{
				res.Add(new
				{
					seconds = (double)ph2.Length / 16000.0,
					text = text,
					skipped = true
				});
				continue;
			}
			sw.Restart();
			string translated = JsonSerializer.SerializeToNode(await translator.Translate(text, from, to, ct), Json.Options)?["text"]?.GetValue<string>() ?? "";
			long trMs = sw.ElapsedMilliseconds;
			sw.Restart();
			double ttsSec = 0.0;
			foreach (string part in Direction.Split(translated, 190))
			{
				using MemoryStream ms = new MemoryStream(await translator.Speak(part, to, ct));
				using StreamMediaFoundationReader rd = new StreamMediaFoundationReader(ms);
				ttsSec += rd.TotalTime.TotalSeconds;
			}
			res.Add(new
			{
				seconds = Math.Round((double)ph2.Length / 16000.0, 2),
				text = text,
				translated = translated,
				sttMs = sttMs,
				translateMs = trMs,
				ttsMs = sw.ElapsedMilliseconds,
				ttsSeconds = Math.Round(ttsSec, 2)
			});
		}
		return new
		{
			model = model.File,
			phrases = res
		};
	}

	static LiveTranslate()
	{
		int num = 3;
		List<WhisperModel> list = new List<WhisperModel>(num);
		CollectionsMarshal.SetCount(list, num);
		Span<WhisperModel> span = CollectionsMarshal.AsSpan(list);
		int num2 = 0;
		span[num2] = new WhisperModel("fast", "Быстрая", "ggml-base-q5_1.bin", 59707625L, "422f1ae452ade6f30a004d7e5c6a43195e4433bc370bf23fac9cc591f01a8898", "60 МБ · почти без задержки, ошибается на шуме и редких словах");
		num2++;
		span[num2] = new WhisperModel("good", "Точная", "ggml-small-q5_1.bin", 190085487L, "ae85e4a935d7a567bd102fe55afc16bb595bdb618e11b2fc7591bc08120411bb", "190 МБ · хороший баланс — рекомендуется");
		num2++;
		span[num2] = new WhisperModel("best", "Лучшая", "ggml-large-v3-turbo-q5_0.bin", 574041195L, "394221709cd5ad1f40c46e6031ca61bce88931e6e088c188294c6d5a55ffa7e2", "574 МБ · почти без ошибок, нужен мощный процессор");
		Models = list;
		Mirror = OmniServer.CreateClient(Timeout.InfiniteTimeSpan);
	}
}
