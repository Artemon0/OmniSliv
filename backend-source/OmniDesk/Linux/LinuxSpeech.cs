using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using OmniDesk.Core;

namespace OmniDesk.Linux;

public static class LinuxSpeech
{
    public sealed record Request(string Text, string Lang, double Rate = 1);

    public static async Task<byte[]> Render(Request input, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(input.Text) || input.Text.Length > 2000)
            throw new ApiException("Введите от 1 до 2000 символов");
        if (!Regex.IsMatch(input.Lang ?? "", @"\A[a-z]{2,3}(-[a-z]{2,3})?\z") ||
            !double.IsFinite(input.Rate) || input.Rate is < 0.5 or > 2)
            throw new ApiException("Проверьте язык и скорость речи");
        var exe = LinuxDesktop.FindProgram("espeak-ng") ?? LinuxDesktop.FindProgram("espeak")
            ?? throw new ApiException("Для озвучки установите espeak-ng", 501);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(30));
        using var process = Process.Start(new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            StandardInputEncoding = new UTF8Encoding(false),
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            ArgumentList = { "--stdin", "--stdout", "-b", "1", "-v", input.Lang, "-s",
                Math.Round(input.Rate * 175).ToString(CultureInfo.InvariantCulture) }
        });
        using var stop = deadline.Token.Register(() => {
            try { process.Kill(); } catch (InvalidOperationException) { }
        });
        using var wav = new MemoryStream();
        var output = process.StandardOutput.BaseStream.CopyToAsync(wav, deadline.Token);
        var errors = process.StandardError.ReadToEndAsync(deadline.Token);
        await process.StandardInput.WriteAsync(input.Text.AsMemory(), deadline.Token);
        process.StandardInput.Close();
        await Task.WhenAll(output, errors, process.WaitForExitAsync(deadline.Token));
        if (process.ExitCode != 0 || wav.Length <= 44 || !wav.GetBuffer().AsSpan(36, 4).SequenceEqual("data"u8))
            throw new ApiException("Не удалось озвучить текст. Проверьте голос eSpeak NG.");
        // Streaming WAV uses placeholder lengths. Fix them for seeking and saving.
        var bytes = wav.ToArray();
        BitConverter.TryWriteBytes(bytes.AsSpan(4), bytes.Length - 8);
        BitConverter.TryWriteBytes(bytes.AsSpan(40), bytes.Length - 44);
        return bytes;
    }
}
