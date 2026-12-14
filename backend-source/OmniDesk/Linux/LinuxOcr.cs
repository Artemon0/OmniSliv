using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using OmniDesk.Core;

namespace OmniDesk.Linux;

internal static class LinuxOcr
{
	private static readonly Dictionary<string, string> Codes = CultureInfo.GetCultures(CultureTypes.NeutralCultures)
		.Where(c => c.TwoLetterISOLanguageName.Length == 2)
		.GroupBy(c => c.TwoLetterISOLanguageName)
		.ToDictionary(g => g.Key, g => g.First().ThreeLetterISOLanguageName);

	private static string Code(string language) => language.ToLowerInvariant() switch
	{
		"zh-tw" or "zh-hant" => "chi_tra",
		"zh" or "zh-cn" or "zh-hans" => "chi_sim",
		_ => Codes.GetValueOrDefault(language.Split('-')[0].ToLowerInvariant(), "")
	};

	private static string[] Installed() => Os.Run("tesseract", ["--list-langs"]).Out
		.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
		.Where(s => s is "chi_sim" or "chi_tra" || (s.Length == 3 && s != "osd" && s.All(char.IsAsciiLetterLower))).ToArray();

	public static object Languages()
	{
		var installed = Installed();
		var available = Codes.Keys.Concat(["zh-TW"]).Where(tag => installed.Contains(Code(tag)))
			.Select(tag => new { tag, name = CultureInfo.GetCultureInfo(tag).NativeName }).ToList();
		return new { available, profile = available.FirstOrDefault()?.tag };
	}

	// Tesseract reads binary PPM directly. ScreenCapture returns BGRA.
	public static byte[] ToPpm(byte[] pixels, int width, int height)
	{
		var header = Encoding.ASCII.GetBytes($"P6\n{width} {height}\n255\n");
		var result = new byte[header.Length + width * height * 3];
		header.CopyTo(result, 0);
		for (int i = 0, j = header.Length; i < pixels.Length; i += 4)
		{
			result[j++] = pixels[i + 2];
			result[j++] = pixels[i + 1];
			result[j++] = pixels[i];
		}
		return result;
	}

	public static async Task<string> Read(byte[] image, string? from, CancellationToken ct)
	{
		if (!Os.Has("tesseract")) throw new ApiException("Установите Tesseract OCR и языковые модели.", 501);
		var installed = Installed();
		string languages;
		if (string.IsNullOrWhiteSpace(from) || from == "auto")
		{
			var preferred = new[] { Code(CultureInfo.CurrentCulture.Name), "eng", "rus", "ukr" };
			languages = string.Join("+", preferred.Concat(installed).Where(installed.Contains).Distinct().Take(4));
			if (languages == "") throw new ApiException("Установите языковые модели Tesseract.", 501);
		}
		else
		{
			languages = Code(from);
			if (languages == "") throw new ApiException("Для этого языка выберите автоопределение OCR.");
			if (!installed.Contains(languages)) throw new ApiException($"Установите языковую модель Tesseract {languages}.", 501);
		}
		using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
		timeout.CancelAfter(TimeSpan.FromSeconds(30));
		var info = new ProcessStartInfo("tesseract")
		{
			ArgumentList = { "stdin", "stdout", "-l", languages },
			RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
			UseShellExecute = false
		};
		using var process = Process.Start(info);
		try
		{
			var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
			var errors = process.StandardError.ReadToEndAsync(timeout.Token);
			await process.StandardInput.BaseStream.WriteAsync(image, timeout.Token);
			process.StandardInput.Close();
			await process.WaitForExitAsync(timeout.Token);
			await errors;
			if (process.ExitCode != 0) throw new ApiException("Tesseract не смог распознать изображение.");
			return (await output).Trim();
		}
		catch (OperationCanceledException) when (!ct.IsCancellationRequested)
		{
			throw new ApiException("Распознавание заняло более 30 секунд.");
		}
		catch (IOException) { throw new ApiException("Ошибка чтения изображения в Tesseract."); }
		finally
		{
			if (!process.HasExited) process.Kill();
		}
	}
}
