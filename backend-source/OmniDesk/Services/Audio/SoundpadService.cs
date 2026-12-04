using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using NAudio.Vorbis;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using OmniDesk.Core;

namespace OmniDesk.Services.Audio;

public sealed class SoundpadService(DocStore store, AudioEngine engine, HotkeyService hotkeys, EventHub hub, SettingsService settings) : IHostedService
{
	private sealed class DownmixToStereo(ISampleProvider src) : ISampleProvider
	{
		private readonly int _ch = src.WaveFormat.Channels;

		private float[] _tmp = Array.Empty<float>();

		public WaveFormat WaveFormat { get; } = NAudio.Wave.WaveFormat.CreateIeeeFloatWaveFormat(src.WaveFormat.SampleRate, 2);

		public int Read(float[] buffer, int offset, int count)
		{
			int frames = count / 2;
			if (_tmp.Length < frames * _ch)
			{
				_tmp = new float[frames * _ch];
			}
			int got = src.Read(_tmp, 0, frames * _ch) / _ch;
			for (int f = 0; f < got; f++)
			{
				float l = _tmp[f * _ch];
				float r = _tmp[f * _ch + 1];
				if (_ch > 2)
				{
					float c = _tmp[f * _ch + 2] * 0.7f;
					l += c;
					r += c;
				}
				buffer[offset + f * 2] = l;
				buffer[offset + f * 2 + 1] = r;
			}
			return got * 2;
		}
	}

	public const string Col = "soundpad";

	public static readonly string[] Exts = new string[11]
	{
		".mp3", ".wav", ".ogg", ".oga", ".flac", ".m4a", ".aac", ".wma", ".opus", ".mp4",
		".webm"
	};

	private readonly Dictionary<string, (string Key, float[] Data)> _cache = new Dictionary<string, (string, float[])>();

	private readonly LinkedList<string> _lru = new LinkedList<string>();

	private long _cacheBytes;

	private const long CacheMax = 419430400L;

	public Task StartAsync(CancellationToken ct)
	{
		hotkeys.Triggered += OnHotkey;
		store.Changed += (string col, string _, JsonObject? _) =>
		{
			if (col == "soundpad")
			{
				Register();
			}
		};
		settings.Changed += (JsonObject _) =>
		{
			Register();
		};
		engine.SoundsChanged += () =>
		{
			hub.Publish("audio.pad", new
			{
				playing = engine.PlayingIds()
			});
		};
		Register();
		return Task.CompletedTask;
	}

	public Task StopAsync(CancellationToken ct)
	{
		return Task.CompletedTask;
	}

	public List<PadSound> List()
	{
		return (from PadSound s in from s in store.List("soundpad").Select((JsonObject d) =>
				{
					try
					{
						return d.Deserialize<PadSound>(Json.Options);
					}
					catch
					{
						return (PadSound)null;
					}
				})
				where s != null
				select s
			orderby s.Favorite descending, s.Category, s.Name
			select s).ToList();
	}

	private PadSound Get(string id)
	{
		return store.GetAs<PadSound>("soundpad", id) ?? throw new ApiException("Звук не найден", 404);
	}

	private void Save(PadSound s)
	{
		store.PutAs("soundpad", s.Id, s);
	}

	public object State()
	{
		return new
		{
			items = List(),
			playing = engine.PlayingInfo(),
			pad = engine.Pad,
			stopHotkey = engine.Hotkeys.StopSounds,
			cable = (engine.Cable().InputId != null)
		};
	}

	public List<PadSound> Import(IEnumerable<string> paths, string? category)
	{
		List<PadSound> added = new List<PadSound>();
		HashSet<string> existing = (from s in List()
			select s.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
		foreach (string raw in paths)
		{
			string p = Shell.Expand(raw);
			if (Directory.Exists(p))
			{
				foreach (string f in Directory.EnumerateFiles(p, "*", SearchOption.AllDirectories).Where(IsAudio))
				{
					string rel = Path.GetRelativePath(p, Path.GetDirectoryName(f));
					string cat = category ?? ((rel == ".") ? Path.GetFileName(p.TrimEnd(new char[2] { '\\', '/' })) : rel.Replace('\\', ' ').Replace('/', ' '));
					if (existing.Add(f))
					{
						added.Add(Add(f, cat));
					}
				}
			}
			else if (File.Exists(p) && IsAudio(p) && existing.Add(p))
			{
				added.Add(Add(p, category ?? ""));
			}
		}
		return added;
	}

	private static bool IsAudio(string f)
	{
		return Exts.Contains(Path.GetExtension(f).ToLowerInvariant());
	}

	private PadSound Add(string path, string category)
	{
		PadSound s = new PadSound
		{
			Id = DocStore.NewId(),
			Name = Path.GetFileNameWithoutExtension(path),
			Path = path,
			Category = category,
			Added = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
		};
		try
		{
			s.Duration = Math.Round((double)Decode(s).Length / 2.0 / 48000.0, 3);
		}
		catch (Exception ex)
		{
			Log.Error("Саундпад: " + path, ex);
		}
		Save(s);
		return s;
	}

	public PadSound Patch(string id, JsonObject patch)
	{
		JsonObject doc = store.Patch("soundpad", id, patch);
		return doc.Deserialize<PadSound>(Json.Options);
	}

	public bool Delete(string id)
	{
		engine.Stop(id);
		lock (_cache)
		{
			if (_cache.Remove(id, out (string, float[]) c))
			{
				_cacheBytes -= (long)c.Item2.Length * 4L;
				_lru.Remove(id);
			}
		}
		return store.Delete("soundpad", id);
	}

	private float[] Decode(PadSound s)
	{
		string key = s.Path + "|" + File.GetLastWriteTimeUtc(s.Path).Ticks;
		lock (_cache)
		{
			if (_cache.TryGetValue(s.Id, out (string, float[]) c) && c.Item1 == key)
			{
				_lru.Remove(s.Id);
				_lru.AddFirst(s.Id);
				return c.Item2;
			}
		}
		if (!File.Exists(s.Path))
		{
			throw new ApiException("Файл не найден: " + s.Path, 404);
		}
		float[] data = DecodeFile(s.Path);
		lock (_cache)
		{
			if (_cache.Remove(s.Id, out (string, float[]) old))
			{
				_cacheBytes -= (long)old.Item2.Length * 4L;
				_lru.Remove(s.Id);
			}
			_cache[s.Id] = (key, data);
			_lru.AddFirst(s.Id);
			_cacheBytes += (long)data.Length * 4L;
			while (_cacheBytes > 419430400 && _lru.Count > 1)
			{
				string last = _lru.Last.Value;
				_lru.RemoveLast();
				if (_cache.Remove(last, out (string, float[]) e))
				{
					_cacheBytes -= (long)e.Item2.Length * 4L;
				}
			}
		}
		return data;
	}

	public static float[] DecodeFile(string path)
	{
		WaveStream reader = ((Path.GetExtension(path).Equals(".ogg", StringComparison.OrdinalIgnoreCase) || Path.GetExtension(path).Equals(".oga", StringComparison.OrdinalIgnoreCase)) ? OpenOgg(path) : new MediaFoundationReader(path));
		using (reader)
		{
			ISampleProvider sp = reader.ToSampleProvider();
			if (sp.WaveFormat.Channels == 1)
			{
				sp = new MonoToStereoSampleProvider(sp);
			}
			else if (sp.WaveFormat.Channels > 2)
			{
				sp = new DownmixToStereo(sp);
			}
			if (sp.WaveFormat.SampleRate != 48000)
			{
				sp = new WdlResamplingSampleProvider(sp, 48000);
			}
			int max = 57600000;
			List<float> list = new List<float>(Math.Min(max, (int)Math.Min(2147483647.0, Math.Max(reader.TotalTime.TotalSeconds, 1.0) * 48000.0 * 2.0 + 1024.0)));
			float[] buf = new float[48000];
			int n;
			while ((n = sp.Read(buf, 0, buf.Length)) > 0 && list.Count < max)
			{
				list.AddRange(buf.AsSpan(0, n));
			}
			return list.ToArray();
		}
	}

	private static WaveStream OpenOgg(string path)
	{
		try
		{
			return new VorbisWaveReader(path);
		}
		catch
		{
			return new MediaFoundationReader(path);
		}
	}

	public object Peaks(string id, int n)
	{
		PadSound s = Get(id);
		float[] d = Decode(s);
		int frames = d.Length / 2;
		n = Math.Clamp(n, 16, 2000);
		float[] res = new float[n];
		for (int i = 0; i < n; i++)
		{
			int a = (int)((long)frames * (long)i / n);
			int b = (int)((long)frames * (long)(i + 1) / n);
			float m = 0f;
			for (int f = a; f < b; f++)
			{
				m = Math.Max(m, Math.Max(Math.Abs(d[f * 2]), Math.Abs(d[f * 2 + 1])));
			}
			res[i] = MathF.Round(m, 3);
		}
		return new
		{
			duration = (double)frames / 48000.0,
			peaks = res
		};
	}

	public object Play(string id, bool meOnly = false)
	{
		PadSound s = Get(id);
		float[] data = Decode(s);
		int frames = data.Length / 2;
		int start = (int)Math.Clamp(s.TrimStart * 48000.0, 0.0, frames);
		int end = ((s.TrimEnd > 0.0) ? ((int)Math.Clamp(s.TrimEnd * 48000.0, start, frames)) : frames);
		if (end <= start)
		{
			end = frames;
		}
		SoundpadConfig pad = engine.Pad;
		List<string> playing = engine.PlayingIds();
		switch (pad.Mode)
		{
		case "single":
			engine.Stop(null);
			break;
		case "restart":
			if (playing.Contains(id))
			{
				engine.Stop(id);
			}
			break;
		case "toggle":
			if (playing.Contains(id))
			{
				engine.Stop(id);
				return new
				{
					ok = true,
					stopped = true
				};
			}
			break;
		}
		float vol = (float)Math.Clamp(s.Volume, 0.0, 2.0);
		if (!engine.Play(new PlayingSound
		{
			SoundId = id,
			Data = data,
			Start = start,
			End = end,
			ToMic = (pad.ToMic && !meOnly),
			ToMe = (pad.ToMe | meOnly),
			GainMic = vol * (float)pad.MicVolume,
			GainMe = vol * (float)(meOnly ? Math.Max(pad.MeVolume, 0.5) : pad.MeVolume)
		}, pad.Mode == "queue"))
		{
			throw new ApiException("Некуда играть: нет устройства для микрофона (VB-CABLE) и выключено «себе в наушники»");
		}
		s.Plays++;
		if (s.Duration <= 0.0)
		{
			s.Duration = Math.Round((double)frames / 48000.0, 3);
		}
		Save(s);
		return new
		{
			ok = true
		};
	}

	private void Register()
	{
		List<KeyValuePair<string, string>> list = (from s in List()
			where !string.IsNullOrWhiteSpace(s.Hotkey)
			select new KeyValuePair<string, string>("pad." + s.Id, s.Hotkey)).ToList();
		string stop = engine.Hotkeys.StopSounds;
		if (!string.IsNullOrWhiteSpace(stop))
		{
			list.Add(new KeyValuePair<string, string>("pad.stop", stop));
		}
		hotkeys.SetExtra("soundpad", list);
	}

	public void Reregister()
	{
		Register();
	}

	private void OnHotkey(string id, bool down)
	{
		if (!down || !id.StartsWith("pad."))
		{
			return;
		}
		try
		{
			if (id == "pad.stop")
			{
				engine.Stop(null);
			}
			else
			{
				Play(id.Substring(4, id.Length - 4));
			}
		}
		catch (Exception ex)
		{
			hub.Notify("Саундпад", ex.Message, "audio", "warning");
		}
	}
}
