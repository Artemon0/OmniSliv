using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using NAudio.CoreAudioApi;
using NAudio.Dmo;
using NAudio.Wave;
using OmniDesk.Core;
using Whisper.net;

namespace OmniDesk.Services.Audio;

public sealed class VoiceNotes(AudioEngine engine, LiveTranslate whisper, DocStore docs, EventHub hub, AppPaths paths, SettingsService settings) : IHostedService
{
	public sealed record Config(string? Mic = null, string Lang = "ru", string? Model = null);

	private const int Rate = 16000;

	private const int MaxSeconds = 1800;

	private readonly object _gate = new object();

	private AudioInput? _in;

	private StreamResampler? _rs;

	private List<float> _pcm = new List<float>();

	private float[] _tmp = new float[8192];

	private long _started;

	private volatile bool _heard;

	private volatile float _level;

	private volatile string _phase = "idle";

	private string? _error;

	private string? _micName;

	private string? _micId;

	private CancellationTokenSource? _watch;

	private Config Cfg
	{
		get
		{
			try
			{
				return (settings.At("voiceNotes") is JsonObject o) ? (o.Deserialize<Config>(Json.Options) ?? new Config()) : new Config();
			}
			catch
			{
				return new Config();
			}
		}
	}

	private string Dir => paths.Sub("voice-notes");

	public object SetConfig(JsonObject patch)
	{
		settings.Patch(new JsonObject { ["voiceNotes"] = patch.DeepClone() });
		return State();
	}

	public string AudioPath(string id)
	{
		return Path.Combine(Dir, id + ".wav");
	}

	public object State()
	{
		lock (_gate)
		{
			return new
			{
				phase = _phase,
				seconds = ((_phase == "recording") ? ((double)(Environment.TickCount64 - _started) / 1000.0) : 0.0),
				level = _level,
				mic = _micName,
				error = _error,
				config = Cfg,
				hasModel = (whisper.ModelFile(Cfg.Model) != null)
			};
		}
	}

	private void Changed()
	{
		hub.Publish("voicenote.state", State());
	}

	public object Toggle(bool fromHotkey = false)
	{
		if (!(_phase == "recording"))
		{
			if (!(_phase == "idle"))
			{
				return State();
			}
			return Start(fromHotkey);
		}
		return Stop(fromHotkey);
	}

	public object Start(bool fromHotkey = false)
	{
		return Start(fromHotkey, retry: false);
	}

	private object Start(bool fromHotkey, bool retry)
	{
		Os.RequireWindows("Голосовые заметки");
		if (whisper.ModelFile(Cfg.Model) == null)
		{
			if (fromHotkey)
			{
				hub.Notify("Голосовая заметка", "Для голосовых заметок нужна модель распознавания речи — скачайте её в «Заметках» (кнопка с микрофоном) или в «Аудио-студии» → «Живой перевод»", "notes", "warning");
			}
			throw new ApiException("Для голосовых заметок нужна модель распознавания речи — скачайте её в «Заметках» (кнопка с микрофоном) или в «Аудио-студии» → «Живой перевод»");
		}
		lock (_gate)
		{
			if (_phase != "idle")
			{
				return State();
			}
			MMDevice dev = Pick(Cfg.Mic) ?? throw new ApiException("Микрофон не найден");
			_pcm = new List<float>(960000);
			_heard = false;
			_level = 0f;
			_error = null;
			_rs = null;
			_micName = AudioEngine.NameOf(dev);
			_micId = dev.ID;
			AudioInput input = new AudioInput(dev, OnAudio, 20);
			_rs = new StreamResampler(48000, 16000, 1);
			input.Failed += (string e) =>
			{
				_error = "Микрофон отключился: " + e;
				Task.Run(() => Stop(fromHotkey));
			};
			try
			{
				input.Start();
			}
			catch (Exception ex)
			{
				input.Dispose();
				throw new ApiException("Не удалось открыть микрофон «" + _micName + "»: " + ex.Message);
			}
			_in = input;
			_started = Environment.TickCount64;
			_phase = "recording";
			_watch = new CancellationTokenSource();
		}
		CancellationToken ct = _watch.Token;
		Task.Run(async () =>
		{
			_ = 1;
			try
			{
				long last = 0L;
				(string Id, string Name) alt = default;
				while (!ct.IsCancellationRequested)
				{
					await Task.Delay(100, ct);
					long ms = Environment.TickCount64 - _started;
					if (ms > 2000 && !_heard)
					{
						string? micId = _micId;
						string micName = _micName;
						string deadName = micName;
						string deadId = micId;
						Cancel();
						bool flag = !retry && string.IsNullOrEmpty(Cfg.Mic);
						bool flag2 = flag;
						if (flag2)
						{
							(string, string)? tuple = await BestMic(deadId);
							int num;
							if (tuple.HasValue)
							{
								alt = tuple.GetValueOrDefault();
								num = 1;
							}
							else
							{
								num = 0;
							}
							flag2 = (byte)num != 0;
						}
						if (flag2)
						{
							settings.Patch(new JsonObject { ["voiceNotes"] = new JsonObject { ["mic"] = alt.Id } });
							Log.Info($"Голосовая заметка: «{deadName}» молчит — переключаюсь на «{alt.Name}»");
							try
							{
								Start(fromHotkey, retry: true);
							}
							catch (Exception ex2)
							{
								_error = ex2.Message;
								Changed();
								break;
							}
							hub.Notify("Голосовая заметка: другой микрофон", $"«{deadName}» не передаёт звук — записываю с «{alt.Name}». Начните фразу заново. Сменить микрофон: правый клик по кнопке микрофона в «Заметках».", "notes");
						}
						else
						{
							_error = "Микрофон «" + deadName + "» не передаёт звук — выберите другой: правый клик по кнопке микрофона в «Заметках»";
							Changed();
							if (fromHotkey)
							{
								hub.Notify("Голосовая заметка не записана", _error, "notes", "warning");
							}
						}
						break;
					}
					if (ms > 1800000)
					{
						Task.Run(() => Stop(fromHotkey));
						break;
					}
					if (ms - last >= 200)
					{
						last = ms;
						Changed();
					}
				}
			}
			catch (OperationCanceledException)
			{
			}
		}, ct);
		if (fromHotkey && !retry)
		{
			hub.Notify("Идёт запись голосовой заметки", "Говорите. Нажмите сочетание ещё раз, чтобы закончить — текст появится в «Заметках».", "notes");
		}
		Log.Info("Голосовая заметка: запись с «" + _micName + "»");
		Changed();
		return State();
	}

	private void OnAudio(float[] buf, int n)
	{
		StreamResampler rs = _rs;
		if (rs == null)
		{
			return;
		}
		float peak = 0f;
		for (int i = 0; i < n; i++)
		{
			float a = Math.Abs(buf[i]);
			if (a > peak)
			{
				peak = a;
			}
		}
		if (peak > 0f)
		{
			_heard = true;
		}
		_level = Math.Max(peak, _level * 0.8f);
		if (_tmp.Length < n)
		{
			_tmp = new float[n * 2];
		}
		int m = rs.Process(buf, n, _tmp);
		lock (_gate)
		{
			if (_phase == "recording")
			{
				for (int j = 0; j < m; j++)
				{
					_pcm.Add(_tmp[j]);
				}
			}
		}
	}

	private float[] Halt()
	{
		AudioInput input;
		float[] pcm;
		lock (_gate)
		{
			input = _in;
			_in = null;
			_rs = null;
			_watch?.Cancel();
			pcm = _pcm.ToArray();
			_pcm = new List<float>();
		}
		try
		{
			input?.Dispose();
		}
		catch
		{
		}
		return pcm;
	}

	public object Cancel()
	{
		if (_phase != "recording")
		{
			return State();
		}
		Halt();
		_phase = "idle";
		_level = 0f;
		Changed();
		return State();
	}

	public object Stop(bool fromHotkey = false)
	{
		lock (_gate)
		{
			if (_phase != "recording")
			{
				return State();
			}
			_phase = "transcribing";
		}
		float[] pcm = Halt();
		_level = 0f;
		Changed();
		Task.Run(() => Finish(() => pcm, null));
		return State();
	}

	public object FromFile(string path)
	{
		if (!File.Exists(path))
		{
			throw new ApiException("Файл не найден");
		}
		if (whisper.ModelFile(Cfg.Model) == null)
		{
			throw new ApiException("Сначала скачайте модель распознавания речи");
		}
		lock (_gate)
		{
			if (_phase != "idle")
			{
				throw new ApiException("Сейчас идёт запись или распознавание — дождитесь окончания");
			}
			_phase = "transcribing";
		}
		_error = null;
		Changed();
		Task.Run(() => Finish(() => Decode(path), Path.GetFileNameWithoutExtension(path)));
		return State();
	}

	private static float[] Decode(string path)
	{
		using MediaFoundationReader reader = new MediaFoundationReader(path);
		if (reader.TotalTime.TotalSeconds > 10800.0)
		{
			throw new ApiException("Файл длиннее 3 часов — так много за раз не распознать");
		}
		int ch = reader.WaveFormat.Channels;
		ISampleProvider sp = reader.ToSampleProvider();
		StreamResampler rs = new StreamResampler(reader.WaveFormat.SampleRate, 16000, 1);
		List<float> res = new List<float>((int)(reader.TotalTime.TotalSeconds * 16000.0) + 16000);
		float[] buf = new float[8192 * ch];
		float[] mono = new float[8192];
		float[] outBuf = new float[8192];
		int n;
		while ((n = sp.Read(buf, 0, buf.Length)) > 0)
		{
			int frames = n / ch;
			for (int i = 0; i < frames; i++)
			{
				float s = 0f;
				for (int c = 0; c < ch; c++)
				{
					s += buf[i * ch + c];
				}
				mono[i] = s / (float)ch;
			}
			int m = rs.Process(mono, frames, outBuf);
			for (int j = 0; j < m; j++)
			{
				res.Add(outBuf[j]);
			}
		}
		return res.ToArray();
	}

	private async Task Finish(Func<float[]> source, string? name)
	{
		try
		{
			float[] pcm = source();
			if (pcm.Length < 8000)
			{
				throw new ApiException("Запись слишком короткая");
			}
			Config cfg = Cfg;
			Stopwatch sw = Stopwatch.StartNew();
			string text = await Transcribe(pcm, cfg.Lang, cfg.Model, CancellationToken.None);
			string id = DocStore.NewId();
			Directory.CreateDirectory(Dir);
			SaveWav(AudioPath(id), pcm);
			double seconds = Math.Round((double)pcm.Length / 16000.0, 1);
			DateTime now = DateTime.Now;
			string title = TitleOf(text) ?? name ?? $"Голосовая заметка {now:dd.MM HH:mm}";
			docs.Put("notes", new JsonObject
			{
				["title"] = title,
				["body"] = ((text.Length > 0) ? text : "_(речь не распознана — послушайте запись)_"),
				["tags"] = new JsonArray(),
				["pinned"] = false,
				["color"] = "",
				["voice"] = new JsonObject
				{
					["seconds"] = seconds,
					["lang"] = cfg.Lang
				}
			}, id);
			Log.Info($"Голосовая заметка: {seconds} с, распознано за {sw.ElapsedMilliseconds} мс, {text.Length} симв.");
			hub.Publish("voicenote.done", new { id, title, text, seconds });
			EventHub eventHub = hub;
			string body;
			if (text.Length <= 0)
			{
				body = title;
			}
			else
			{
				body = ((text.Length > 140) ? (text.Substring(0, 140) + "…") : text);
			}
			eventHub.Notify("Голосовая заметка сохранена", body, "notes", "success");
		}
		catch (Exception ex)
		{
			_error = ((ex is ApiException) ? ex.Message : ("Не удалось распознать: " + ex.Message));
			Log.Error("Голосовая заметка", ex);
			hub.Notify("Голосовая заметка не сохранена", _error, "notes", "error");
		}
		finally
		{
			_phase = "idle";
			Changed();
		}
	}

	private async Task<string> Transcribe(float[] pcm, string lang, string? model, CancellationToken ct)
	{
		string file = whisper.ModelFile(model) ?? throw new ApiException("Нет скачанной модели распознавания речи");
		using WhisperFactory f = LiveTranslate.Open(file);
		List<string> parts = new List<string>();
		int pos = 0;
		while (pos < pcm.Length)
		{
			int end = Math.Min(pcm.Length, pos + 448000);
			if (end < pcm.Length)
			{
				int best = end;
				double bestE = double.MaxValue;
				for (int i = pos + 288000; i + 320 <= end; i += 320)
				{
					double e = 0.0;
					for (int k = 0; k < 320; k++)
					{
						e += (double)(pcm[i + k] * pcm[i + k]);
					}
					if (e < bestE)
					{
						bestE = e;
						best = i + 160;
					}
				}
				end = best;
			}
			float[] chunk = pcm[pos..end];
			pos = end;
			if (!(Rms(chunk) < 0.002))
			{
				string t = (await LiveTranslate.Recognize(f, chunk, lang, ct)).Trim();
				if (t.Length > 0 && !LiveTranslate.IsJunk(t))
				{
					parts.Add(t);
				}
			}
		}
		return string.Join(" ", parts).Trim();
	}

	private static double Rms(float[] a)
	{
		if (a.Length == 0)
		{
			return 0.0;
		}
		double s = 0.0;
		foreach (float x in a)
		{
			s += (double)(x * x);
		}
		return Math.Sqrt(s / (double)a.Length);
	}

	private static string? TitleOf(string text)
	{
		string t = text.Trim();
		if (t.Length == 0)
		{
			return null;
		}
		int cut = t.IndexOfAny(new char[4] { '.', '!', '?', '\n' });
		if (cut > 0)
		{
			t = t.Substring(0, cut);
		}
		if (t.Length > 60)
		{
			int sp = t.LastIndexOf(' ', 60);
			t = t.Substring(0, (sp > 30) ? sp : 60) + "…";
		}
		return t.Trim();
	}

	private static void SaveWav(string path, float[] pcm)
	{
		using WaveFileWriter w = new WaveFileWriter(path, new WaveFormat(16000, 16, 1));
		byte[] buf = new byte[pcm.Length * 2];
		for (int i = 0; i < pcm.Length; i++)
		{
			short v = (short)Math.Clamp((int)(pcm[i] * 32767f), -32768, 32767);
			buf[i * 2] = (byte)v;
			buf[i * 2 + 1] = (byte)(v >> 8);
		}
		w.Write(buf, 0, buf.Length);
	}

	private MMDevice? Pick(string? id)
	{
		MMDeviceEnumerator en = engine.Enumerator;
		try
		{
			if (!string.IsNullOrEmpty(id))
			{
				return en.GetDevice(id);
			}
		}
		catch
		{
		}
		try
		{
			return en.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Communications);
		}
		catch
		{
			return null;
		}
	}

	public async Task<object> Mics(CancellationToken ct)
	{
		Os.RequireWindows("Голосовые заметки");
		MMDeviceEnumerator en = engine.Enumerator;
		string def = null;
		try
		{
			def = en.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Communications).ID;
		}
		catch
		{
		}
		(List<MMDevice>, float[]) tuple = await Scan(ct);
		List<MMDevice> devs = tuple.Item1;
		float[] peak = tuple.Item2;
		string cur = Cfg.Mic;
		return new
		{
			current = ((string.IsNullOrEmpty(cur) || devs.All((MMDevice d) => d.ID != cur)) ? null : cur),
			@default = def,
			mics = devs.Select((MMDevice d, int i) => new
			{
				id = d.ID,
				name = AudioEngine.NameOf(d),
				peak = Math.Round(peak[i], 5),
				silent = (peak[i] == 0f),
				failed = (peak[i] < 0f)
			}).ToList()
		};
	}

	private async Task<(string Id, string Name)?> BestMic(string? except)
	{
		try
		{
			(List<MMDevice>, float[]) tuple = await Scan(CancellationToken.None);
			List<MMDevice> devs = tuple.Item1;
			float[] peak = tuple.Item2;
			(MMDevice, float) best = (from x in devs.Select((MMDevice d, int i) => (d: d, p: peak[i]))
				where x.d.ID != except && x.p > 0f && !Regex.IsMatch(AudioEngine.NameOf(x.d), "CABLE|VB-Audio|Voicemeeter|Steam Streaming|Virtual", RegexOptions.IgnoreCase)
				orderby x.p descending
				select x).FirstOrDefault();
			return (best.Item1 == null) ? (((string, string)?)null) : new (string, string)?((best.Item1.ID, AudioEngine.NameOf(best.Item1)));
		}
		catch (Exception ex)
		{
			Log.Error("Голосовая заметка: поиск микрофона", ex);
			return null;
		}
	}

	private async Task<(List<MMDevice> Devs, float[] Peak)> Scan(CancellationToken ct)
	{
		List<MMDevice> devs = engine.Enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active).ToList();
		float[] peak = new float[devs.Count];
		List<WasapiCapture> caps = new List<WasapiCapture>();
		for (int i = 0; i < devs.Count; i++)
		{
			int k = i;
			try
			{
				WasapiCapture c = new WasapiCapture(devs[i]);
				c.DataAvailable += (object? _, WaveInEventArgs e) =>
				{
					WaveFormat waveFormat = c.WaveFormat;
					float num = 0f;
					if (waveFormat.Encoding == WaveFormatEncoding.IeeeFloat || (waveFormat is WaveFormatExtensible waveFormatExtensible && waveFormatExtensible.SubFormat == AudioMediaSubtypes.MEDIASUBTYPE_IEEE_FLOAT))
					{
						for (int j = 0; j + 4 <= e.BytesRecorded; j += 4)
						{
							num = Math.Max(num, Math.Abs(BitConverter.ToSingle(e.Buffer, j)));
						}
					}
					else if (waveFormat.BitsPerSample == 16)
					{
						for (int l = 0; l + 2 <= e.BytesRecorded; l += 2)
						{
							num = Math.Max(num, Math.Abs((float)BitConverter.ToInt16(e.Buffer, l) / 32768f));
						}
					}
					else
					{
						for (int m = 0; m < e.BytesRecorded; m++)
						{
							if (e.Buffer[m] != 0)
							{
								num = Math.Max(num, 0.0001f);
								break;
							}
						}
					}
					lock (peak)
					{
						peak[k] = Math.Max(peak[k], num);
					}
				};
				c.StartRecording();
				caps.Add(c);
			}
			catch
			{
				peak[k] = -1f;
			}
		}
		try
		{
			await Task.Delay(1500, ct);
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
		return (Devs: devs, Peak: peak);
	}

	private void OnHotkey(string id)
	{
		if (id != "voiceNote")
		{
			return;
		}
		try
		{
			Toggle(fromHotkey: true);
		}
		catch (ApiException)
		{
		}
		catch (Exception ex2)
		{
			Log.Error("Голосовая заметка: горячая клавиша", ex2);
		}
	}

	private void OnDoc(string name, string id, JsonObject? doc)
	{
		if (name != "notes" || doc != null)
		{
			return;
		}
		try
		{
			string p = AudioPath(id);
			if (File.Exists(p))
			{
				File.Delete(p);
			}
		}
		catch
		{
		}
	}

	public Task StartAsync(CancellationToken ct)
	{
		HotkeyService.Pressed += OnHotkey;
		docs.Changed += OnDoc;
		return Task.CompletedTask;
	}

	public Task StopAsync(CancellationToken ct)
	{
		HotkeyService.Pressed -= OnHotkey;
		docs.Changed -= OnDoc;
		Cancel();
		return Task.CompletedTask;
	}
}
