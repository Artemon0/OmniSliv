using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using NAudio.Wave;
using OmniDesk.Core;
using Windows.Media.SpeechSynthesis;

namespace OmniDesk.Services.Audio;

public sealed class TtsService(AppPaths paths, TranslateService translator, EventHub hub) : IDisposable
{
	public sealed record Voice(string Engine, string Id, string Name, string Lang, string? Quality, long Size, bool Installed, string? Gender);

	public sealed record Options(string Engine = "auto", string? Voice = null, double Rate = 1.0, double Volume = 1.0);

	private sealed class PiperProc
	{
		public Process P;

		public readonly SemaphoreSlim Gate = new SemaphoreSlim(1, 1);

		public long Used;
	}

	private const string PiperZip = "https://github.com/rhasspy/piper/releases/download/2023.11.14-2/piper_windows_amd64.zip";

	private const string PiperSha = "f3c58906402b24f3a96d92145f58acba6d86c9b5db896d207f78dc80811efcea";

	private const string VoicesUrl = "https://huggingface.co/rhasspy/piper-voices/resolve/main/";

	private static readonly Dictionary<string, string> Samples = new Dictionary<string, string>
	{
		["ru"] = "Привет! Так будет звучать перевод вашего разговора.",
		["en"] = "Hello! This is how the translation of your conversation will sound.",
		["uk"] = "Привіт! Так звучатиме переклад вашої розмови.",
		["be"] = "Прывітанне! Так будзе гучаць пераклад вашай размовы.",
		["kk"] = "Сәлем! Сіздің әңгімеңіздің аудармасы осылай естіледі.",
		["de"] = "Hallo! So wird die Übersetzung Ihres Gesprächs klingen.",
		["fr"] = "Bonjour ! Voici comment sonnera la traduction de votre conversation.",
		["es"] = "¡Hola! Así sonará la traducción de tu conversación.",
		["it"] = "Ciao! Ecco come suonerà la traduzione della tua conversazione.",
		["pt"] = "Olá! É assim que vai soar a tradução da sua conversa.",
		["pl"] = "Cześć! Tak będzie brzmiało tłumaczenie twojej rozmowy.",
		["tr"] = "Merhaba! Konuşmanızın çevirisi böyle duyulacak.",
		["zh"] = "你好！这就是你们对话翻译的声音。",
		["ja"] = "こんにちは！会話の翻訳はこのように聞こえます。",
		["ko"] = "안녕하세요! 대화 번역은 이렇게 들립니다.",
		["ar"] = "مرحبا! هكذا ستبدو ترجمة محادثتك.",
		["hi"] = "नमस\u094dत\u0947! आपक\u0940 ब\u093eतच\u0940त क\u093e अन\u0941व\u093eद ऐस\u093e स\u0941न\u093eई द\u0947ग\u093e।",
		["nl"] = "Hallo! Zo klinkt de vertaling van je gesprek.",
		["sv"] = "Hej! Så här kommer översättningen av ert samtal att låta.",
		["cs"] = "Ahoj! Takto bude znít překlad vašeho rozhovoru.",
		["fi"] = "Hei! Tältä keskustelunne käännös kuulostaa.",
		["vi"] = "Xin chào! Bản dịch cuộc trò chuyện của bạn sẽ nghe như thế này.",
		["id"] = "Halo! Beginilah terjemahan percakapan Anda akan terdengar.",
		["ka"] = "გამარჯობა! ასე გაჟღერდება თქვენი საუბრის თარგმანი.",
		["hy"] = "Բարև։ Ահա թե ինչպես կհնչի ձեր զրույցի թարգմանությունը։",
		["ro"] = "Salut! Așa va suna traducerea conversației tale.",
		["hu"] = "Szia! Így fog szólni a beszélgetésed fordítása.",
		["el"] = "Γεια! Έτσι θα ακούγεται η μετάφραση της συνομιλίας σας.",
		["sr"] = "Здраво! Овако ће звучати превод вашег разговора.",
		["sk"] = "Ahoj! Takto bude znieť preklad vášho rozhovoru.",
		["da"] = "Hej! Sådan vil oversættelsen af jeres samtale lyde.",
		["no"] = "Hei! Slik vil oversettelsen av samtalen deres høres ut.",
		["he"] = "שלום! כך יישמע התרגום של השיחה שלכם.",
		["fa"] = "سلام! ترجمه گفتگوی شما این\u200cگونه شنیده می\u200cشود."
	};

	private JsonObject? _catalog;

	private long _catalogAt;

	private readonly Dictionary<string, object> _dl = new Dictionary<string, object>();

	private string? _piperInstall;

	private readonly ConcurrentDictionary<string, PiperProc> _procs = new ConcurrentDictionary<string, PiperProc>();

	private string ToolDir => Path.Combine(paths.Sub("tools"), "piper");

	private string PiperExe => Path.Combine(ToolDir, "piper", "piper.exe");

	private string VoiceDir => Path.Combine(paths.Sub("models"), "piper");

	public bool PiperReady => File.Exists(PiperExe);

	public static string Sample(string lang)
	{
		return Samples.GetValueOrDefault(lang) ?? Samples["en"];
	}

	private async Task<JsonObject> Catalog(CancellationToken ct)
	{
		string file = Path.Combine(VoiceDir, "voices.json");
		if (_catalog != null && Environment.TickCount64 - _catalogAt < 3600000)
		{
			return _catalog;
		}
		if (!File.Exists(file) || DateTime.UtcNow - File.GetLastWriteTimeUtc(file) > TimeSpan.FromDays(7))
		{
			try
			{
				Directory.CreateDirectory(VoiceDir);
				string text = await Http.Client.GetStringAsync("https://huggingface.co/rhasspy/piper-voices/resolve/main/voices.json", ct);
				if (JsonNode.Parse(text) is JsonObject)
				{
					await File.WriteAllTextAsync(file, text, ct);
				}
			}
			catch (Exception ex) when (!(ex is OperationCanceledException))
			{
				Log.Info("Голоса Piper: каталог: " + ex.Message);
			}
		}
		JsonObject catalog = ((!File.Exists(file)) ? new JsonObject() : ((JsonNode.Parse(await File.ReadAllTextAsync(file, ct)) as JsonObject) ?? new JsonObject()));
		_catalog = catalog;
		_catalogAt = Environment.TickCount64;
		return _catalog;
	}

	private string VoicePath(string key)
	{
		return Path.Combine(VoiceDir, key, key + ".onnx");
	}

	public async Task<object> Voices(string lang, CancellationToken ct)
	{
		List<Voice> piper = (from v in (from v in (await Catalog(ct)).Select((KeyValuePair<string, JsonNode> kv) => kv.Value as JsonObject).OfType<JsonObject>()
				where v["language"]?.Str("family") == lang
				select v).Select((JsonObject v) =>
			{
				string text = v.Str("key") ?? "";
				JsonObject obj = v["files"] as JsonObject;
				long size = ((obj != null) ? obj.Where((KeyValuePair<string, JsonNode> f) => f.Key.EndsWith(".onnx")).Sum((KeyValuePair<string, JsonNode> f) => f.Value.Long("size_bytes").GetValueOrDefault()) : 0);
				return new Voice("piper", text, Cap(v.Str("name")) + " (" + v["language"]?.Str("region") + ")", lang, v.Str("quality"), size, File.Exists(VoicePath(text)), null);
			})
			orderby v.Installed descending, QualityRank(v.Quality), v.Name
			select v).ToList();
		List<Voice> win = (from v in WindowsVoices()
			where v.Lang == lang
			select v).ToList();
		lock (_dl)
		{
			return new
			{
				lang = lang,
				sample = Sample(lang),
				piperReady = PiperReady,
				piperInstalling = _piperInstall,
				piper = piper.Select((Voice v) => new
				{
					Id = v.Id,
					Name = v.Name,
					Quality = v.Quality,
					Size = v.Size,
					Installed = v.Installed,
					download = _dl.GetValueOrDefault(v.Id)
				}),
				windows = win.Select((Voice v) => new { v.Id, v.Name, v.Gender }),
				google = true
			};
		}
	}

	private static int QualityRank(string? q)
	{
		return q switch
		{
			"high" => 0, 
			"medium" => 1, 
			"low" => 2, 
			_ => 3, 
		};
	}

	private static string Cap(string? s)
	{
		if (!string.IsNullOrEmpty(s))
		{
			return char.ToUpperInvariant(s[0]) + s.Substring(1, s.Length - 1).Replace('_', ' ');
		}
		return "";
	}

	private static List<Voice> WindowsVoices()
	{
		try
		{
			return SpeechSynthesizer.AllVoices.Select((VoiceInformation v) => new Voice("windows", v.Id, v.DisplayName.Replace("Microsoft ", ""), v.Language.Split('-')[0].ToLowerInvariant(), null, 0L, Installed: true, (v.Gender == VoiceGender.Female) ? "female" : "male")).ToList();
		}
		catch
		{
			return new List<Voice>();
		}
	}

	public object InstallPiper()
	{
		lock (_dl)
		{
			if (_piperInstall == "installing")
			{
				return new
				{
					ok = true
				};
			}
			_piperInstall = "installing";
		}
		Task.Run(async () =>
		{
			_ = 2;
			try
			{
				Directory.CreateDirectory(ToolDir);
				string zip = Path.Combine(ToolDir, "piper.zip");
				await Fetch(Http.Streaming, "https://github.com/rhasspy/piper/releases/download/2023.11.14-2/piper_windows_amd64.zip", zip, null);
				string sha;
				await using (FileStream fs = File.OpenRead(zip))
				{
					sha = Convert.ToHexString(await SHA256.HashDataAsync(fs)).ToLowerInvariant();
				}
				if (sha != "f3c58906402b24f3a96d92145f58acba6d86c9b5db896d207f78dc80811efcea")
				{
					File.Delete(zip);
					throw new ApiException("Файл синтезатора повреждён (не совпала контрольная сумма)");
				}
				string tmp = Path.Combine(ToolDir, "unpack");
				if (Directory.Exists(tmp))
				{
					Directory.Delete(tmp, recursive: true);
				}
				ZipFile.ExtractToDirectory(zip, tmp);
				string dst = Path.Combine(ToolDir, "piper");
				if (Directory.Exists(dst))
				{
					Directory.Delete(dst, recursive: true);
				}
				Directory.Move(Path.Combine(tmp, "piper"), dst);
				Directory.Delete(tmp, recursive: true);
				File.Delete(zip);
				lock (_dl)
				{
					_piperInstall = null;
				}
				Log.Info("Голоса Piper: синтезатор установлен");
			}
			catch (Exception ex)
			{
				lock (_dl)
				{
					_piperInstall = "error:" + ((ex is ApiException) ? ex.Message : ex.Message);
				}
			}
			hub.Publish("tts.changed", new { });
		});
		return new
		{
			ok = true
		};
	}

	public async Task<object> DownloadVoice(string key, CancellationToken ct)
	{
		JsonObject v = ((await Catalog(ct))[key] as JsonObject) ?? throw new ApiException("Нет такого голоса", 404);
		List<KeyValuePair<string, JsonNode>> files = ((v["files"] as JsonObject) ?? new JsonObject()).Where((KeyValuePair<string, JsonNode> f) => f.Key.EndsWith(".onnx") || f.Key.EndsWith(".onnx.json")).ToList();
		lock (_dl)
		{
			if (_dl.TryGetValue(key, out object cur) && cur is string s && s.StartsWith("downloading"))
			{
				return new
				{
					ok = true
				};
			}
			_dl[key] = "downloading 0";
		}
		Task.Run(async () =>
		{
			_ = 3;
			try
			{
				string dir = Path.Combine(VoiceDir, key);
				Directory.CreateDirectory(dir);
				long total = files.Sum((KeyValuePair<string, JsonNode> f) => f.Value.Long("size_bytes").GetValueOrDefault());
				long done = 0L;
				bool flag = default;
				foreach (var (rel, meta) in files)
				{
					string target = Path.Combine(dir, Path.GetFileName(rel));
					string part = target + ".part";
					long baseDone = done;
					int attempt = 0;
					while (true)
					{
						try
						{
							await Fetch(Http.Streaming, "https://huggingface.co/rhasspy/piper-voices/resolve/main/" + rel, part, (long n) =>
							{
								lock (_dl)
								{
									_dl[key] = $"downloading {(int)((baseDone + n) * 100 / Math.Max(1L, total))}";
								}
								hub.Publish("tts.changed", new { });
							});
						}
						catch (Exception ex) when (((Func<bool>)delegate
						{
							// Could not convert BlockContainer to single expression
							flag = attempt < 5;
							if (flag)
							{
								flag = ((ex is HttpRequestException || ex is IOException || ex is TaskCanceledException) ? true : false);
							}
							return flag;
						}).Invoke())
						{
							await Task.Delay(2000 * (attempt + 1));
							goto IL_02d8;
						}
						break;
						IL_02d8:
						attempt++;
					}
					string md5;
					await using (FileStream fs = File.OpenRead(part))
					{
						md5 = Convert.ToHexString(await MD5.HashDataAsync(fs)).ToLowerInvariant();
					}
					string want = meta.Str("md5_digest");
					if (want != null && want != md5)
					{
						File.Delete(part);
						throw new ApiException("Файл голоса повреждён — попробуйте ещё раз");
					}
					File.Move(part, target, overwrite: true);
					done += meta.Long("size_bytes").GetValueOrDefault();
					md5 = null;
				}
				lock (_dl)
				{
					_dl.Remove(key);
				}
				Log.Info("Голоса Piper: скачан " + key);
			}
			catch (Exception ex2)
			{
				lock (_dl)
				{
					_dl[key] = "error:" + ex2.Message;
				}
			}
			hub.Publish("tts.changed", new { });
		});
		return new
		{
			ok = true
		};
	}

	public object DeleteVoice(string key)
	{
		if (key.Contains("..") || key.Contains('/') || key.Contains('\\'))
		{
			throw new ApiException("Неверный голос");
		}
		StopPiper(key);
		string dir = Path.Combine(VoiceDir, key);
		if (Directory.Exists(dir))
		{
			Directory.Delete(dir, recursive: true);
		}
		hub.Publish("tts.changed", new { });
		return new
		{
			ok = true
		};
	}

	private static async Task Fetch(HttpClient client, string url, string part, Action<long>? progress)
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
		byte[] buf = new byte[1048576];
		long got = have;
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
			got += n;
			if (progress != null && Environment.TickCount64 - last > 500)
			{
				last = Environment.TickCount64;
				progress(got);
			}
			continue;
		}
	}

	public async Task<(string Engine, string? Voice)> Resolve(Options o, string lang, CancellationToken ct)
	{
		if (o.Engine == "piper" && o.Voice != null && PiperReady && File.Exists(VoicePath(o.Voice)) && o.Voice.StartsWith(lang + "_"))
		{
			return (Engine: "piper", Voice: o.Voice);
		}
		if (o.Engine == "windows" && o.Voice != null && WindowsVoices().Any((Voice v) => v.Id == o.Voice && v.Lang == lang))
		{
			return (Engine: "windows", Voice: o.Voice);
		}
		if (o.Engine == "google")
		{
			return (Engine: "google", Voice: null);
		}
		if (PiperReady && Directory.Exists(VoiceDir))
		{
			string installed = Directory.EnumerateDirectories(VoiceDir, lang + "_*").Select(Path.GetFileName).OfType<string>()
				.FirstOrDefault((string k) => File.Exists(VoicePath(k)));
			if (installed != null)
			{
				return (Engine: "piper", Voice: installed);
			}
		}
		Voice w = WindowsVoices().FirstOrDefault((Voice v) => v.Lang == lang);
		if ((object)w != null)
		{
			return (Engine: "windows", Voice: w.Id);
		}
		await Task.CompletedTask;
		return (Engine: "google", Voice: null);
	}

	public async Task<(float[] Samples, int Rate)> Synthesize(string text, string lang, Options o, CancellationToken ct)
	{
		DropIdle();
		var (engine, voice) = await Resolve(o, lang, ct);
		var (samples, rate) = ((engine == "piper") ? (await PiperSay(voice, text, o.Rate, ct)) : ((!(engine == "windows")) ? (await GoogleSay(text, lang, ct)) : (await WindowsSay(voice, text, o.Rate, ct))));
		if (Math.Abs(o.Volume - 1.0) > 0.01)
		{
			float g = (float)Math.Clamp(o.Volume, 0.0, 3.0);
			for (int i = 0; i < samples.Length; i++)
			{
				samples[i] = Math.Clamp(samples[i] * g, -1f, 1f);
			}
		}
		return (Samples: samples, Rate: rate);
	}

	public async Task<byte[]> PreviewWav(string lang, Options o, string? text, CancellationToken ct)
	{
		var (s, rate) = await Synthesize(string.IsNullOrWhiteSpace(text) ? Sample(lang) : text, lang, o, ct);
		return Wav(s, rate);
	}

	private async Task<(float[], int)> PiperSay(string key, string text, double rate, CancellationToken ct)
	{
		PiperProc pp = _procs.GetOrAdd(key, (string k) =>
		{
			ProcessStartInfo startInfo = new ProcessStartInfo(PiperExe, "--model \"" + VoicePath(k) + "\" --json-input --quiet")
			{
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardInput = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				StandardInputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
				StandardOutputEncoding = Encoding.UTF8,
				WorkingDirectory = Path.GetDirectoryName(PiperExe)
			};
			Process process = Process.Start(startInfo);
			process.StandardError.ReadToEndAsync();
			return new PiperProc
			{
				P = process
			};
		});
		await pp.Gate.WaitAsync(ct);
		try
		{
			if (pp.P.HasExited)
			{
				_procs.TryRemove(key, out PiperProc _);
				return await PiperSay(key, text, rate, ct);
			}
			string wav = Path.Combine(Path.GetTempPath(), $"omnidesk-tts-{Guid.NewGuid():N}.wav");
			string line = JsonSerializer.Serialize(new Dictionary<string, object>
			{
				["text"] = text.Replace('\n', ' '),
				["output_file"] = wav,
				["length_scale"] = Math.Clamp(1.0 / Math.Clamp(rate, 0.4, 2.5), 0.4, 2.5)
			});
			await pp.P.StandardInput.WriteLineAsync(line.AsMemory(), ct);
			await pp.P.StandardInput.FlushAsync(ct);
			using CancellationTokenSource to = CancellationTokenSource.CreateLinkedTokenSource(ct);
			to.CancelAfter(TimeSpan.FromSeconds(30L));
			string outLine = (await pp.P.StandardOutput.ReadLineAsync(to.Token)) ?? throw new IOException("Piper закрылся");
			pp.Used = Environment.TickCount64;
			try
			{
				return ReadWav(await File.ReadAllBytesAsync(outLine.Trim(), ct));
			}
			finally
			{
				try
				{
					File.Delete(outLine.Trim());
				}
				catch
				{
				}
			}
		}
		finally
		{
			pp.Gate.Release();
		}
	}

	private void StopPiper(string key)
	{
		if (_procs.TryRemove(key, out PiperProc pp))
		{
			try
			{
				pp.P.Kill();
			}
			catch
			{
			}
		}
	}

	public void StopAll()
	{
		foreach (string k in _procs.Keys.ToList())
		{
			StopPiper(k);
		}
	}

	public void Dispose()
	{
		StopAll();
	}

	private void DropIdle()
	{
		foreach (var (k, pp) in _procs)
		{
			if (pp.Used > 0 && Environment.TickCount64 - pp.Used > 600000 && pp.Gate.CurrentCount == 1)
			{
				StopPiper(k);
			}
		}
	}

	private static async Task<(float[], int)> WindowsSay(string id, string text, double rate, CancellationToken ct)
	{
		using SpeechSynthesizer synth = new SpeechSynthesizer();
		synth.Voice = SpeechSynthesizer.AllVoices.First((VoiceInformation v) => v.Id == id);
		synth.Options.SpeakingRate = Math.Clamp(rate, 0.5, 3.0);
		using SpeechSynthesisStream stream = await synth.SynthesizeTextToStreamAsync(text).AsTask(ct);
		using MemoryStream ms = new MemoryStream();
		await stream.AsStreamForRead().CopyToAsync(ms, ct);
		return ReadWav(ms.ToArray());
	}

	private async Task<(float[], int)> GoogleSay(string text, string lang, CancellationToken ct)
	{
		List<float> all = new List<float>();
		int rate = 24000;
		foreach (string part in LiveTranslateSplit(text, 190))
		{
			using MemoryStream ms = new MemoryStream(await translator.Speak(part, lang, ct));
			using StreamMediaFoundationReader reader = new StreamMediaFoundationReader(ms);
			ISampleProvider sp = reader.ToSampleProvider();
			rate = sp.WaveFormat.SampleRate;
			int ch = sp.WaveFormat.Channels;
			float[] buf = new float[4096 * ch];
			int n;
			while ((n = sp.Read(buf, 0, buf.Length)) > 0)
			{
				for (int i = 0; i + ch <= n; i += ch)
				{
					all.Add(buf[i]);
				}
			}
		}
		return (all.ToArray(), rate);
	}

	private static IEnumerable<string> LiveTranslateSplit(string text, int max)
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

	private static (float[], int) ReadWav(byte[] b)
	{
		int rate = 22050;
		int ch = 1;
		int bits = 16;
		int pos = 12;
		int dataAt = -1;
		int dataLen = 0;
		int len;
		for (; pos + 8 <= b.Length; pos += 8 + len + (len & 1))
		{
			string id = Encoding.ASCII.GetString(b, pos, 4);
			len = BitConverter.ToInt32(b, pos + 4);
			if (id == "fmt ")
			{
				ch = BitConverter.ToInt16(b, pos + 10);
				rate = BitConverter.ToInt32(b, pos + 12);
				bits = BitConverter.ToInt16(b, pos + 22);
			}
			else if (id == "data")
			{
				dataAt = pos + 8;
				dataLen = Math.Min(len, b.Length - dataAt);
				break;
			}
		}
		if (dataAt < 0 || bits != 16)
		{
			return (Array.Empty<float>(), rate);
		}
		int frames = dataLen / (2 * ch);
		float[] s = new float[frames];
		for (int i = 0; i < frames; i++)
		{
			s[i] = (float)BitConverter.ToInt16(b, dataAt + i * 2 * ch) / 32768f;
		}
		return (s, rate);
	}

	public static byte[] Wav(float[] s, int rate)
	{
		using MemoryStream ms = new MemoryStream();
		using BinaryWriter w = new BinaryWriter(ms);
		w.Write("RIFF"u8);
		w.Write(36 + s.Length * 2);
		w.Write("WAVE"u8);
		w.Write("fmt "u8);
		w.Write(16);
		w.Write((short)1);
		w.Write((short)1);
		w.Write(rate);
		w.Write(rate * 2);
		w.Write((short)2);
		w.Write((short)16);
		w.Write("data"u8);
		w.Write(s.Length * 2);
		foreach (float v in s)
		{
			w.Write((short)Math.Clamp(v * 32767f, -32768f, 32767f));
		}
		w.Flush();
		return ms.ToArray();
	}
}
