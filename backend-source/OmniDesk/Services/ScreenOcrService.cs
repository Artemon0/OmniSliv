using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using OmniDesk.Core;
using OmniDesk.Linux;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace OmniDesk.Services;

public sealed class ScreenOcrService(TranslateService translator)
{
	private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);

	private readonly Dictionary<string, (string Text, object Result)> _last = new Dictionary<string, (string, object)>();

	public static object Languages()
	{
		if (Os.IsLinux) return LinuxOcr.Languages();
		return new
		{
			available = OcrEngine.AvailableRecognizerLanguages.Select((Language l) => new
			{
				tag = l.LanguageTag,
				name = l.NativeName
			}).ToList(),
			profile = OcrEngine.TryCreateFromUserProfileLanguages()?.RecognizerLanguage.LanguageTag
		};
	}

	public async Task<object> Translate(int x, int y, int w, int h, string? from, string to, string? session, CancellationToken ct)
	{
		if (w < 4 || h < 4)
		{
			throw new ApiException("Слишком маленькая область");
		}
		if ((long)w * h > 9216000)
		{
			throw new ApiException("Слишком большая область — выделите часть экрана");
		}
		byte[] bgra = ScreenCapture.Capture(x, y, w, h);
		string hash = $"{from}|{to}|{w}x{h}|" + Convert.ToHexString(SHA1.HashData(bgra));
		session = session == null ? null : $"{session}|{from}|{to}";
		await _gate.WaitAsync(ct);
		try
		{
			if (session != null && _last.TryGetValue(session, out (string, object) prev) && prev.Item1 == hash)
			{
				return new
				{
					same = true
				};
			}
			string text = Os.IsLinux
				? await LinuxOcr.Read(LinuxOcr.ToPpm(bgra, w, h), from, ct)
				: await Recognize(bgra, w, h, from);
			object result;
			(string, object) t;
			if (string.IsNullOrWhiteSpace(text))
			{
				result = new
				{
					same = false,
					text = "",
					translated = "",
					src = (string)null,
					empty = true
				};
			}
			else if (session != null && _last.TryGetValue(session + "|text", out t) && t.Item1 == text)
			{
				result = t.Item2;
			}
			else
			{
				JsonNode node = JsonSerializer.SerializeToNode(await translator.Translate(text, string.IsNullOrWhiteSpace(from) ? "auto" : from, to, ct), Json.Options);
				result = new
				{
					same = false,
					text = text,
					translated = (node?["text"]?.GetValue<string>() ?? ""),
					src = node?["src"]?.GetValue<string>(),
					empty = false
				};
				if (session != null)
				{
					_last[session + "|text"] = (text, result);
				}
			}
			if (session != null)
			{
				_last[session] = (hash, result);
				if (_last.Count > 40)
				{
					_last.Clear();
				}
			}
			return result;
		}
		finally
		{
			_gate.Release();
		}
	}

	public async Task<object> TranslateImage(byte[] image, string? from, string to, CancellationToken ct)
	{
		if (image.Length == 0 || image.Length > 20000000)
		{
			throw new ApiException("Картинка пустая или больше 20 МБ");
		}
		string text = Os.IsLinux ? await LinuxOcr.Read(image, from, ct) : await ReadWindowsImage(image, from);
		return await TranslateText(text, from, to, ct);
	}

	private static async Task<string> ReadWindowsImage(byte[] image, string? from)
	{
		using MemoryStream ms = new MemoryStream(image);
		using SoftwareBitmap sb = await (await BitmapDecoder.CreateAsync(ms.AsRandomAccessStream())).GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
		int w = sb.PixelWidth;
		int h = sb.PixelHeight;
		byte[] bgra = new byte[w * h * 4];
		sb.CopyToBuffer(bgra.AsBuffer());
		return await Recognize(bgra, w, h, from);
	}

	private async Task<object> TranslateText(string text, string? from, string to, CancellationToken ct)
	{
		if (Os.IsLinux && !string.IsNullOrWhiteSpace(from) && from != "auto" && from == to)
			return new { text, translated = text, src = from, empty = string.IsNullOrWhiteSpace(text) };
		if (string.IsNullOrWhiteSpace(text))
		{
			return new
			{
				text = "",
				translated = "",
				src = (string)null,
				empty = true
			};
		}
		JsonNode node = JsonSerializer.SerializeToNode(await translator.Translate(text, string.IsNullOrWhiteSpace(from) ? "auto" : from, to, ct), Json.Options);
		return new
		{
			text = text,
			translated = (node?["text"]?.GetValue<string>() ?? ""),
			src = node?["src"]?.GetValue<string>(),
			empty = false
		};
	}

	public static async Task<string> TextOf(byte[] image)
	{
		if (image.Length == 0 || image.Length > 40000000)
		{
			return "";
		}
		if (Os.IsLinux)
		{
			try { return await LinuxOcr.Read(image, null, CancellationToken.None); }
			catch (ApiException) { return ""; }
		}
		using MemoryStream ms = new MemoryStream(image);
		BitmapDecoder decoder = await BitmapDecoder.CreateAsync(ms.AsRandomAccessStream());
		int max = (int)OcrEngine.MaxImageDimension;
		int w = (int)decoder.PixelWidth;
		int h = (int)decoder.PixelHeight;
		double k = Math.Min(1.0, Math.Min((double)max / (double)w, (double)max / (double)h));
		BitmapTransform tr = new BitmapTransform
		{
			ScaledWidth = (uint)Math.Max(1, (int)((double)w * k)),
			ScaledHeight = (uint)Math.Max(1, (int)((double)h * k)),
			InterpolationMode = BitmapInterpolationMode.Fant
		};
		using SoftwareBitmap sb = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, tr, ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);
		w = sb.PixelWidth;
		h = sb.PixelHeight;
		byte[] bgra = new byte[w * h * 4];
		sb.CopyToBuffer(bgra.AsBuffer());
		try
		{
			return await Recognize(bgra, w, h, null);
		}
		catch (ApiException)
		{
			return "";
		}
	}

	private static async Task<string> Recognize(byte[] bgra, int w, int h, string? from)
	{
		List<OcrEngine> engines = Engines(from);
		if (engines.Count == 0)
		{
			throw new ApiException("Распознавание текста недоступно: в Windows не установлен ни один язык OCR (Параметры → Время и язык → Язык → добавить язык с «Оптическим распознаванием»)");
		}
		if (h < 240 && w < 1800)
		{
			byte[] array = Upscale2(bgra, w, h);
			int num = w * 2;
			int num2 = h * 2;
			h = num2;
			w = num;
			bgra = array;
		}
		int max = (int)OcrEngine.MaxImageDimension;
		if (w > max || h > max)
		{
			throw new ApiException($"Область больше {max} px — выделите меньше");
		}
		Prepare(bgra);
		using SoftwareBitmap bmp = SoftwareBitmap.CreateCopyFromBuffer(bgra.AsBuffer(), BitmapPixelFormat.Bgra8, w, h, BitmapAlphaMode.Premultiplied);
		string best = "";
		double bestScore = double.MinValue;
		foreach (OcrEngine engine in engines)
		{
			string text = string.Join("\n", (await engine.RecognizeAsync(bmp)).Lines.Select((OcrLine l) => l.Text)).Trim();
			double score = Score(text);
			if (score > bestScore)
			{
				string text2 = text;
				double num3 = score;
				bestScore = num3;
				best = text2;
			}
		}
		return best;
	}

	private static double Score(string text)
	{
		double score = 0.0;
		string[] array = text.Split(new char[4] { ' ', '\n', '\r', '\t' }, StringSplitOptions.RemoveEmptyEntries);
		foreach (string word in array)
		{
			List<char> letters = word.Where(char.IsLetter).ToList();
			if (letters.Count != 0)
			{
				int cyr = Enumerable.Count(letters, (char c) => c >= 'Ѐ' && c <= 'ӿ');
				int lat = Enumerable.Count(letters, (char c) => c >= 'A' && c <= 'z');
				score += (double)((cyr > 0 && lat > 0) ? (-2) : letters.Count);
			}
		}
		return score;
	}

	private static List<OcrEngine> Engines(string? from)
	{
		List<Language> langs = OcrEngine.AvailableRecognizerLanguages.ToList();
		if (!string.IsNullOrWhiteSpace(from) && from != "auto")
		{
			Language lang = langs.FirstOrDefault((Language l) => l.LanguageTag.StartsWith(from, StringComparison.OrdinalIgnoreCase));
			if (lang != null)
			{
				OcrEngine e = OcrEngine.TryCreateFromLanguage(lang);
				if ((object)e != null)
				{
					int num = 1;
					List<OcrEngine> list = new List<OcrEngine>(num);
					CollectionsMarshal.SetCount(list, num);
					Span<OcrEngine> span = CollectionsMarshal.AsSpan(list);
					int index = 0;
					span[index] = e;
					return list;
				}
			}
		}
		List<OcrEngine> list2 = langs.Select(OcrEngine.TryCreateFromLanguage).OfType<OcrEngine>().Take(4)
			.ToList();
		if (list2.Count == 0)
		{
			OcrEngine p = OcrEngine.TryCreateFromUserProfileLanguages();
			if ((object)p != null)
			{
				list2.Add(p);
			}
		}
		return list2;
	}

	private static void Prepare(byte[] bgra)
	{
		long sum = 0L;
		for (int i = 0; i < bgra.Length; i += 4)
		{
			byte y = (byte)(bgra[i] * 29 + bgra[i + 1] * 150 + bgra[i + 2] * 77 >> 8);
			bgra[i] = (bgra[i + 1] = (bgra[i + 2] = y));
			bgra[i + 3] = byte.MaxValue;
			sum += y;
		}
		if (sum / Math.Max(1, bgra.Length / 4) < 110)
		{
			for (int j = 0; j < bgra.Length; j += 4)
			{
				bgra[j] = (bgra[j + 1] = (bgra[j + 2] = (byte)(255 - bgra[j])));
			}
		}
	}

	private static byte[] Upscale2(byte[] src, int w, int h)
	{
		byte[] dst = new byte[w * 2 * h * 2 * 4];
		int row = w * 2 * 4;
		for (int y = 0; y < h; y++)
		{
			for (int x = 0; x < w; x++)
			{
				int s = (y * w + x) * 4;
				int d = (y * 2 * w * 2 + x * 2) * 4;
				for (int k = 0; k < 4; k++)
				{
					dst[d + k] = src[s + k];
					dst[d + 4 + k] = src[s + k];
					dst[d + row + k] = src[s + k];
					dst[d + row + 4 + k] = src[s + k];
				}
			}
		}
		return dst;
	}
}
