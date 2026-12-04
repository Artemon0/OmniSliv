using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using OmniDesk.Core;

namespace OmniDesk.Services.Audio;

public sealed class AudioEngine(SettingsService settings, EventHub hub, DocStore store, HotkeyService hotkeys) : IHostedService, IDisposable
{
	public const string PresetCol = "audio-presets";

	private readonly object _gate = new object();

	private MMDeviceEnumerator? _en;

	private AudioInput? _input;

	private AudioOutput? _mic;

	private AudioOutput? _me;

	private readonly EffectChain _pre = new EffectChain();

	private readonly EffectChain _fx = new EffectChain();

	private readonly EffectChain _post = new EffectChain();

	private List<ChainItem>? _live;

	private VoiceConfig _cfg = new VoiceConfig();

	private SoundpadConfig _pad = new SoundpadConfig();

	private volatile bool _running;

	private string? _error;

	private bool _pttDown;

	private bool _toggled = true;

	private float _talkGain;

	private float _outPeak;

	private readonly List<PlayingSound> _playing = new List<PlayingSound>();

	private readonly Queue<PlayingSound> _queue = new Queue<PlayingSound>();

	private Timer? _timer;

	private long _restartAt;

	private float[]? _testDry;

	private float[]? _testWet;

	private int _testPos;

	private volatile bool _testing;

	private static readonly ConcurrentDictionary<string, string> Names = new ConcurrentDictionary<string, string>();

	private long _lastPublish;

	public VoiceConfig Config => _cfg;

	public SoundpadConfig Pad => _pad;

	public bool Running => _running;

	public MMDeviceEnumerator Enumerator => _en ?? (_en = new MMDeviceEnumerator());

	public AudioHotkeys Hotkeys => Read<AudioHotkeys>("audio.hotkeys");

	private bool Talking
	{
		get
		{
			string ptt = _cfg.Ptt;
			if (!(ptt == "hold"))
			{
				if (ptt == "toggle")
				{
					return _toggled;
				}
				return true;
			}
			return _pttDown;
		}
	}

	public double LatencyMs
	{
		get
		{
			AudioOutput o = _mic ?? _me;
			if (_input == null || o == null)
			{
				return 0.0;
			}
			double chain = (double)(_pre.Latency + ((!_cfg.Bypass) ? _fx.Latency : 0) + _post.Latency) * 1000.0 / 48000.0;
			return Math.Round(_input.BufferMs + 10.0 + chain + o.VoiceBufferMs + o.OutLatencyMs);
		}
	}

	public event Action? SoundsChanged;

	public Task StartAsync(CancellationToken ct)
	{
		LoadConfig();
		settings.Changed += (JsonObject _) =>
		{
			LoadConfig();
			ApplyLive();
			RegisterHotkeys();
		};
		hotkeys.Triggered += OnHotkey;
		store.Changed += (string col, string _, JsonObject? _) =>
		{
			if (col == "audio-presets")
			{
				RegisterHotkeys();
				RebuildChain();
			}
		};
		RegisterHotkeys();
		RebuildChain();
		_timer = new Timer((object? _) =>
		{
			Tick();
		}, null, 500, 66);
		if (_cfg.AutoStart)
		{
			Task.Run(() =>
			{
				try
				{
					Start();
				}
				catch (Exception ex)
				{
					Log.Error("Войсченджер: автозапуск", ex);
				}
			});
		}
		return Task.CompletedTask;
	}

	public Task StopAsync(CancellationToken ct)
	{
		Dispose();
		return Task.CompletedTask;
	}

	public void Dispose()
	{
		_timer?.Dispose();
		lock (_gate)
		{
			CloseAll();
		}
	}

	private void LoadConfig()
	{
		VoiceConfig old = _cfg;
		_cfg = Read<VoiceConfig>("audio.voice");
		if (old.InputId != _cfg.InputId || old.OutputId != _cfg.OutputId || old.MonitorId != _cfg.MonitorId)
		{
			Interlocked.Exchange(ref _restartAt, Environment.TickCount64 + 50);
		}
		_pad = Read<SoundpadConfig>("audio.soundpad");
	}

	private T Read<T>(string path) where T : new()
	{
		try
		{
			T result;
			if (!(settings.At(path) is JsonObject o))
			{
				result = new T();
			}
			else
			{
				T val = o.Deserialize<T>(Json.Options);
				result = ((val != null) ? val : new T());
			}
			return result;
		}
		catch
		{
			return new T();
		}
	}

	public void SaveVoice(JsonObject patch)
	{
		settings.Patch(new JsonObject { ["audio"] = new JsonObject { ["voice"] = patch } });
	}

	public MMDevice? Device(string id, DataFlow flow)
	{
		try
		{
			if (string.IsNullOrEmpty(id))
			{
				MMDevice def = Enumerator.GetDefaultAudioEndpoint(flow, Role.Multimedia);
				if (flow == DataFlow.Capture && IsCable(def))
				{
					return DefaultDevices.RealDevice(Enumerator, DataFlow.Capture) ?? def;
				}
				return def;
			}
			MMDevice d = Enumerator.GetDevice(id);
			return (d.State == DeviceState.Active) ? d : null;
		}
		catch
		{
			return null;
		}
	}

	public (string? InputId, string? InputName, string? OutputName) Cable()
	{
		try
		{
			MMDevice r = Enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active).FirstOrDefault(IsCable);
			MMDevice c = Enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active).FirstOrDefault(IsCable);
			return (InputId: r?.ID, InputName: (r == null) ? null : NameOf(r), OutputName: (c == null) ? null : NameOf(c));
		}
		catch
		{
			return (InputId: null, InputName: null, OutputName: null);
		}
	}

	public object Devices()
	{
		return new
		{
			inputs = List(DataFlow.Capture),
			outputs = List(DataFlow.Render)
		};
		object[] List(DataFlow flow)
		{
			try
			{
				string def = "";
				try
				{
					def = Enumerator.GetDefaultAudioEndpoint(flow, Role.Multimedia).ID;
				}
				catch
				{
				}
				return ((IEnumerable<MMDevice>)Enumerator.EnumerateAudioEndPoints(flow, DeviceState.Active)).Select((Func<MMDevice, object>)((MMDevice d) => new
				{
					id = d.ID,
					name = NameOf(d),
					isDefault = (d.ID == def),
					cable = IsCable(d)
				})).ToArray();
			}
			catch
			{
				return Array.Empty<object>();
			}
		}
	}

	public static string NameOf(MMDevice d)
	{
		string id;
		try
		{
			id = d.ID;
		}
		catch
		{
			return "";
		}
		return Names.GetOrAdd(id, (string _) =>
		{
			try
			{
				return d.FriendlyName ?? "";
			}
			catch
			{
				return "";
			}
		});
	}

	public static void ForgetName(string id)
	{
		Names.TryRemove(id, out string _);
	}

	public static bool IsCable(MMDevice d)
	{
		string n = NameOf(d);
		if (n.Contains("CABLE", StringComparison.OrdinalIgnoreCase))
		{
			if (!n.Contains("VB-Audio", StringComparison.OrdinalIgnoreCase) && !n.Contains("Input", StringComparison.OrdinalIgnoreCase))
			{
				return n.Contains("Output", StringComparison.OrdinalIgnoreCase);
			}
			return true;
		}
		return false;
	}

	private MMDevice? MicTarget()
	{
		if (!string.IsNullOrEmpty(_cfg.OutputId))
		{
			return Device(_cfg.OutputId, DataFlow.Render);
		}
		string cable = Cable().InputId;
		if (cable != null)
		{
			return Device(cable, DataFlow.Render);
		}
		return null;
	}

	private AudioOutput? EnsureMic()
	{
		if (_mic != null)
		{
			return _mic;
		}
		MMDevice d = MicTarget();
		if (d == null)
		{
			return null;
		}
		_mic = Open(d, "mic");
		return _mic;
	}

	private AudioOutput? EnsureMe()
	{
		if (_me != null)
		{
			return _me;
		}
		MMDevice d = Device(_cfg.MonitorId, DataFlow.Render);
		if (d == null)
		{
			return null;
		}
		_me = Open(d, "me");
		if (_me != null)
		{
			_me.VoiceGain = (_cfg.Monitor ? ((float)_cfg.MonitorVolume) : 0f);
		}
		return _me;
	}

	private AudioOutput? Open(MMDevice d, string role)
	{
		try
		{
			AudioOutput o = new AudioOutput(d, role, (float[] buf, int n) =>
			{
				MixSounds(role, buf, n);
			});
			o.Failed += (string err) =>
			{
				_error = o.Name + ": " + err;
				Log.Error("Аудио-вывод " + o.Name + ": " + err);
				ScheduleRestart();
			};
			return o;
		}
		catch (Exception ex)
		{
			_error = "Не удалось открыть «" + NameOf(d) + "»: " + ex.Message;
			Log.Error("Аудио-вывод", ex);
			return null;
		}
	}

	private void CloseAll()
	{
		_input?.Dispose();
		_input = null;
		_mic?.Dispose();
		_mic = null;
		_me?.Dispose();
		_me = null;
		_running = false;
	}

	private void ScheduleRestart()
	{
		Interlocked.Exchange(ref _restartAt, Environment.TickCount64 + 2000);
	}

	public void Start()
	{
		lock (_gate)
		{
			_error = null;
			_input?.Dispose();
			_input = null;
			MMDevice dev = Device(_cfg.InputId, DataFlow.Capture) ?? throw new ApiException("Микрофон не найден");
			EnsureMic();
			EnsureMe();
			if (_me != null)
			{
				_me.VoiceGain = (_cfg.Monitor ? ((float)_cfg.MonitorVolume) : 0f);
			}
			if (_mic == null && !_cfg.Monitor)
			{
				_error = "Нет устройства для голоса: установите VB-CABLE или выберите выход вручную. Пока голос слышно только при «Слышать себя».";
			}
			_input = new AudioInput(dev, OnVoice);
			_input.Failed += (string err) =>
			{
				_error = "Микрофон: " + err;
				ScheduleRestart();
			};
			_mic?.ClearVoice();
			_me?.ClearVoice();
			_input.Start();
			_running = true;
		}
		Publish();
	}

	public void Stop()
	{
		lock (_gate)
		{
			_input?.Dispose();
			_input = null;
			_running = false;
			_testing = false;
			_mic?.ClearVoice();
			_me?.ClearVoice();
		}
		Publish();
	}

	public void Restart()
	{
		bool was = _running;
		lock (_gate)
		{
			_input?.Dispose();
			_input = null;
			_mic?.Dispose();
			_mic = null;
			_me?.Dispose();
			_me = null;
			_running = false;
		}
		if (was)
		{
			Start();
		}
		else
		{
			Publish();
		}
	}

	private void ApplyLive()
	{
		if (_me != null)
		{
			_me.VoiceGain = (_cfg.Monitor ? ((float)_cfg.MonitorVolume) : 0f);
		}
		RebuildChain();
	}

	public void SetLiveChain(List<ChainItem>? chain)
	{
		_live = chain;
		RebuildChain();
	}

	public List<VoicePreset> Presets()
	{
		List<VoicePreset> custom = (from p in store.List("audio-presets").Select((JsonObject d) =>
			{
				try
				{
					return d.Deserialize<VoicePreset>(Json.Options);
				}
				catch
				{
					return (VoicePreset)null;
				}
			})
			where p != null
			select p).Cast<VoicePreset>().ToList();
		List<VoicePreset> list = new List<VoicePreset>();
		VoicePreset[] all = VoicePresets.All;
		foreach (VoicePreset b in all)
		{
			VoicePreset meta = custom.FirstOrDefault((VoicePreset c) => c.Id == b.Id);
			list.Add(new VoicePreset
			{
				Id = b.Id,
				Name = b.Name,
				Category = b.Category,
				Icon = b.Icon,
				Hint = b.Hint,
				Builtin = true,
				Chain = b.Chain,
				Hotkey = (meta?.Hotkey ?? ""),
				Favorite = (meta?.Favorite ?? false)
			});
		}
		list.AddRange(custom.Where((VoicePreset c) => VoicePresets.All.All((VoicePreset voicePreset) => voicePreset.Id != c.Id)).Select((VoicePreset c) =>
		{
			c.Builtin = false;
			return c;
		}));
		return list;
	}

	public VoicePreset? Preset(string id)
	{
		return Presets().FirstOrDefault((VoicePreset p) => p.Id == id);
	}

	private void RebuildChain()
	{
		try
		{
			_pre.Set(VoicePresets.Cleanup(_cfg));
			_fx.Set(_live ?? Preset(_cfg.Preset)?.Chain ?? new List<ChainItem>());
			_post.Set(VoicePresets.Final(_cfg));
		}
		catch (Exception ex)
		{
			Log.Error("Цепочка эффектов", ex);
		}
	}

	private void OnVoice(float[] buf, int n)
	{
		Span<float> span = buf.AsSpan(0, n);
		if (_testing && _testDry != null)
		{
			span[..Math.Min(n, _testDry.Length - _testPos)].CopyTo(_testDry.AsSpan(_testPos));
		}
		_pre.Process(span);
		if (!_cfg.Bypass)
		{
			_fx.Process(span);
		}
		_post.Process(span);
		if (_testing && _testWet != null)
		{
			int k = Math.Min(n, _testWet.Length - _testPos);
			span.Slice(0, k).CopyTo(_testWet.AsSpan(_testPos));
			_testPos += k;
			if (_testPos >= _testWet.Length)
			{
				_testing = false;
				ThreadPool.QueueUserWorkItem((object? _) =>
				{
					hub.Publish("audio.test", new
					{
						state = "ready",
						seconds = (double)_testWet.Length / 48000.0
					});
				});
			}
		}
		float target = (Talking ? 1f : 0f);
		float step = 1f / (float)Dsp.Ms(5.0);
		float peak = 0f;
		for (int i = 0; i < n; i++)
		{
			if (_talkGain < target)
			{
				_talkGain = Math.Min(target, _talkGain + step);
			}
			else if (_talkGain > target)
			{
				_talkGain = Math.Max(target, _talkGain - step);
			}
			span[i] *= _talkGain;
			float a = Math.Abs(span[i]);
			if (a > peak)
			{
				peak = a;
			}
		}
		_outPeak = Math.Max(peak, _outPeak * 0.6f);
		_mic?.PushVoice(span);
		AudioOutput me = _me;
		if (me != null && _cfg.Monitor)
		{
			me.PushVoice(span);
		}
	}

	public void StartTest(double seconds)
	{
		if (!_running)
		{
			Start();
		}
		int n = (int)(Math.Clamp(seconds, 1.0, 20.0) * 48000.0);
		_testDry = new float[n];
		_testWet = new float[n];
		_testPos = 0;
		_testing = true;
		hub.Publish("audio.test", new
		{
			state = "recording",
			seconds = seconds
		});
	}

	public object PlayTest(string which)
	{
		float[] src = ((which == "dry") ? _testDry : _testWet);
		if (src == null || _testing)
		{
			throw new ApiException("Сначала запишите пробу");
		}
		int len = Math.Max(_testPos, 1);
		float[] data = new float[len * 2];
		for (int i = 0; i < len; i++)
		{
			data[i * 2] = src[i];
			data[i * 2 + 1] = src[i];
		}
		Stop("__test");
		Play(new PlayingSound
		{
			SoundId = "__test",
			Data = data,
			Start = 0,
			End = len,
			GainMe = 1f,
			ToMe = true
		}, queue: false);
		return new
		{
			ok = true,
			seconds = (double)len / 48000.0
		};
	}

	public byte[] TestWav(string which)
	{
		float[] src = ((which == "dry") ? _testDry : _testWet);
		if (src == null || _testing)
		{
			throw new ApiException("Сначала запишите пробу");
		}
		int n = Math.Max(_testPos, 1);
		using MemoryStream ms = new MemoryStream();
		using (WaveFileWriter w = new WaveFileWriter(ms, new WaveFormat(48000, 16, 1)))
		{
			for (int i = 0; i < n; i++)
			{
				w.WriteSample(Math.Clamp(src[i], -1f, 1f));
			}
		}
		return ms.ToArray();
	}

	public bool Play(PlayingSound s, bool queue)
	{
		lock (_gate)
		{
			AudioOutput mic = (s.ToMic ? EnsureMic() : null);
			AudioOutput me = (s.ToMe ? EnsureMe() : null);
			if (mic == null)
			{
				s.ToMic = false;
			}
			if (me == null)
			{
				s.ToMe = false;
			}
			if (!s.ToMic && !s.ToMe)
			{
				return false;
			}
		}
		s.PosMic = (s.PosMe = s.Start);
		lock (_playing)
		{
			if (queue && _playing.Any((PlayingSound p) => p.Queued && !p.Done))
			{
				s.Queued = true;
				_queue.Enqueue(s);
			}
			else
			{
				s.Queued = queue;
				_playing.Add(s);
			}
		}
		SoundsChanged?.Invoke();
		return true;
	}

	public void Stop(string? soundId)
	{
		lock (_playing)
		{
			foreach (PlayingSound p in _playing)
			{
				if (soundId == null || p.SoundId == soundId)
				{
					p.Stopped = true;
				}
			}
			if (soundId == null)
			{
				_queue.Clear();
			}
			else
			{
				List<PlayingSound> keep = _queue.Where((PlayingSound playingSound) => playingSound.SoundId != soundId).ToList();
				_queue.Clear();
				foreach (PlayingSound q in keep)
				{
					_queue.Enqueue(q);
				}
			}
		}
		SoundsChanged?.Invoke();
	}

	public List<string> PlayingIds()
	{
		lock (_playing)
		{
			return (from p in _playing
				where !p.Done && p.SoundId != "__test"
				select p.SoundId).Concat(_queue.Select((PlayingSound q) => q.SoundId)).Distinct().ToList();
		}
	}

	public List<object> PlayingInfo()
	{
		lock (_playing)
		{
			return _playing.Where((PlayingSound p) => !p.Done && p.SoundId != "__test").Select((Func<PlayingSound, object>)((PlayingSound p) => new
			{
				id = p.SoundId,
				pos = Math.Round((double)((p.ToMe ? p.PosMe : p.PosMic) - p.Start) * 1000.0 / 48000.0),
				duration = Math.Round(p.DurationMs)
			})).ToList();
		}
	}

	private void MixSounds(string role, float[] stereo, int frames)
	{
		bool finished = false;
		lock (_playing)
		{
			if (_playing.Count == 0)
			{
				return;
			}
			bool mic = role == "mic";
			foreach (PlayingSound p in _playing)
			{
				if (p.Stopped || (mic ? (!p.ToMic) : (!p.ToMe)))
				{
					continue;
				}
				int pos = (mic ? p.PosMic : p.PosMe);
				if (pos < p.End)
				{
					float g = (mic ? p.GainMic : p.GainMe);
					int n = Math.Min(frames, p.End - pos);
					int fadeLen = Dsp.Ms(3.0);
					for (int i = 0; i < n; i++)
					{
						int idx = pos + i;
						float e = Math.Min(1f, Math.Min((float)(idx - p.Start) / (float)fadeLen, (float)(p.End - idx) / (float)fadeLen));
						stereo[i * 2] += p.Data[idx * 2] * g * e;
						stereo[i * 2 + 1] += p.Data[idx * 2 + 1] * g * e;
					}
					if (mic)
					{
						p.PosMic += n;
					}
					else
					{
						p.PosMe += n;
					}
				}
			}
			int before = _playing.Count;
			_playing.RemoveAll((PlayingSound playingSound) => playingSound.Done);
			if (!_playing.Any((PlayingSound playingSound) => playingSound.Queued) && _queue.Count > 0)
			{
				PlayingSound next = _queue.Dequeue();
				next.PosMic = (next.PosMe = next.Start);
				_playing.Add(next);
				finished = true;
			}
			if (_playing.Count != before)
			{
				finished = true;
			}
		}
		if (finished)
		{
			ThreadPool.QueueUserWorkItem((object? _) =>
			{
				SoundsChanged?.Invoke();
			});
		}
	}

	private void RegisterHotkeys()
	{
		AudioHotkeys hk = Hotkeys;
		List<KeyValuePair<string, string>> list = new List<KeyValuePair<string, string>>
		{
			new KeyValuePair<string, string>("audio.ptt", hk.Ptt),
			new KeyValuePair<string, string>("audio.bypass", hk.Bypass),
			new KeyValuePair<string, string>("audio.voice", hk.Voice),
			new KeyValuePair<string, string>("audio.nextPreset", hk.NextPreset)
		};
		try
		{
			list.AddRange(from p in Presets()
				where !string.IsNullOrWhiteSpace(p.Hotkey)
				select new KeyValuePair<string, string>("audio.preset." + p.Id, p.Hotkey));
		}
		catch
		{
		}
		hotkeys.SetExtra("audio", list.Where((KeyValuePair<string, string> kv) => !string.IsNullOrWhiteSpace(kv.Value)));
	}

	private void OnHotkey(string id, bool down)
	{
		if (!id.StartsWith("audio."))
		{
			return;
		}
		if (id == "audio.ptt")
		{
			if (_cfg.Ptt == "hold")
			{
				_pttDown = down;
			}
			else if (down)
			{
				_toggled = !_toggled;
			}
			hub.Publish("audio.talk", new
			{
				talking = Talking
			});
		}
		else
		{
			if (!down)
			{
				return;
			}
			switch (id)
			{
			case "audio.bypass":
				SaveVoice(new JsonObject { ["bypass"] = !_cfg.Bypass });
				break;
			case "audio.voice":
				try
				{
					if (_running)
					{
						Stop();
					}
					else
					{
						Start();
					}
					break;
				}
				catch (Exception ex)
				{
					hub.Notify("Войсченджер", ex.Message, "audio", "error");
					break;
				}
			case "audio.nextPreset":
			{
				List<VoicePreset> fav = (from p in Presets()
					where p.Favorite
					select p).ToList();
				if (fav.Count == 0)
				{
					fav = Presets();
				}
				int i = fav.FindIndex((VoicePreset p) => p.Id == _cfg.Preset);
				SelectPreset(fav[(i + 1) % fav.Count].Id);
				break;
			}
			default:
				if (id.StartsWith("audio.preset."))
				{
					int length = "audio.preset.".Length;
					SelectPreset(id.Substring(length, id.Length - length));
				}
				break;
			}
		}
	}

	public void SelectPreset(string id)
	{
		_live = null;
		SaveVoice(new JsonObject { ["preset"] = id });
		VoicePreset p = Preset(id);
		if (p != null)
		{
			hub.Publish("audio.preset", new
			{
				id = id,
				name = p.Name
			});
		}
	}

	private void Tick()
	{
		try
		{
			long now = Environment.TickCount64;
			long restart = Interlocked.Read(in _restartAt);
			if (restart != 0L && now >= restart)
			{
				Interlocked.Exchange(ref _restartAt, 0L);
				if (_running)
				{
					try
					{
						Restart();
					}
					catch (Exception ex)
					{
						_error = ex.Message;
						ScheduleRestart();
					}
				}
				else
				{
					lock (_gate)
					{
						_mic?.Dispose();
						_mic = null;
						_me?.Dispose();
						_me = null;
					}
				}
			}
			if (_running && hub.ClientCount > 0)
			{
				hub.Publish("audio.level", new
				{
					input = (_input?.Peak ?? 0f),
					output = _outPeak,
					talking = Talking,
					latency = LatencyMs
				});
				_outPeak *= 0.5f;
			}
			if (now - _lastPublish <= 1000)
			{
				return;
			}
			_lastPublish = now;
			lock (_gate)
			{
				bool sounds;
				lock (_playing)
				{
					sounds = _playing.Count > 0 || _queue.Count > 0;
				}
				if (!_running && !sounds)
				{
					if (_mic != null && now - _mic.LastAudible > 20000)
					{
						_mic.Dispose();
						_mic = null;
					}
					if (_me != null && now - _me.LastAudible > 20000)
					{
						_me.Dispose();
						_me = null;
					}
				}
				else if (_running && !_cfg.Monitor && !sounds && _me != null && now - _me.LastAudible > 20000)
				{
					_me.Dispose();
					_me = null;
				}
				lock (_playing)
				{
					_playing.RemoveAll((PlayingSound p) => (double)(now - p.StartedAt) > p.DurationMs + 5000.0);
				}
			}
		}
		catch (Exception ex2)
		{
			Log.Error("Аудио-движок: фон", ex2);
		}
	}

	public object State()
	{
		(string, string, string) cable = Cable();
		AudioOutput mic = _mic;
		AudioOutput me = _me;
		bool running = _running;
		string? error = _error;
		VoiceConfig cfg = _cfg;
		SoundpadConfig pad = _pad;
		AudioHotkeys audioHotkeys = Hotkeys;
		bool talking = Talking;
		bool live = _live != null;
		double latencyMs = LatencyMs;
		double chainLatency = Math.Round((double)(_pre.Latency + _fx.Latency + _post.Latency) * 1000.0 / 48000.0, 1);
		string input = _input?.Name;
		object obj = mic?.Name;
		if (obj == null)
		{
			MMDevice mt = MicTarget();
			obj = ((mt != null) ? NameOf(mt) : null);
		}
		return new
		{
			running = running,
			error = error,
			config = cfg,
			pad = pad,
			hotkeys = audioHotkeys,
			talking = talking,
			live = live,
			latency = latencyMs,
			chainLatency = chainLatency,
			input = input,
			output = (string)obj,
			monitor = me?.Name,
			inputId = _cfg.InputId,
			outputId = _cfg.OutputId,
			monitorId = _cfg.MonitorId,
			cable = new
			{
				installed = (cable.Item1 != null),
				inputId = cable.Item1,
				inputName = cable.Item2,
				outputName = cable.Item3
			},
			defaults = ((cable.Item1 != null) ? DefaultDevices.Check(Enumerator) : null),
			testing = _testing,
			hasTest = (_testWet != null && !_testing)
		};
	}

	private void Publish()
	{
		hub.Publish("audio.voice", State());
	}
}
