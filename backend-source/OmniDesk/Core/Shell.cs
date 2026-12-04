using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace OmniDesk.Core;

public static class Shell
{
	private static Encoding? _oem;

	public static Encoding Oem
	{
		get
		{
			if (_oem != null)
			{
				return _oem;
			}
			Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
			try
			{
				_oem = Encoding.GetEncoding((int)Native.GetOEMCP());
			}
			catch
			{
				_oem = Encoding.UTF8;
			}
			return _oem;
		}
	}

	public static (int Exit, string Output) Run(string file, string args, int timeoutMs = 15000, Encoding? enc = null)
	{
		ProcessStartInfo psi = new ProcessStartInfo(file, args)
		{
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			UseShellExecute = false,
			CreateNoWindow = true,
			StandardOutputEncoding = (enc ?? Oem),
			StandardErrorEncoding = (enc ?? Oem)
		};
		using Process p = Process.Start(psi) ?? throw new ApiException("Не удалось запустить " + file);
		Task<string> stdout = p.StandardOutput.ReadToEndAsync();
		Task<string> stderr = p.StandardError.ReadToEndAsync();
		if (!p.WaitForExit(timeoutMs))
		{
			try
			{
				p.Kill(entireProcessTree: true);
			}
			catch
			{
			}
			throw new ApiException(file + ": превышено время ожидания");
		}
		return (Exit: p.ExitCode, Output: stdout.Result + stderr.Result);
	}

	public static async Task<int> RunElevated(string file, string args, int timeoutMs = 60000)
	{
		ProcessStartInfo psi = new ProcessStartInfo(file, args)
		{
			UseShellExecute = true,
			Verb = "runas",
			WindowStyle = ProcessWindowStyle.Hidden
		};
		Process p;
		try
		{
			p = Process.Start(psi);
		}
		catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
		{
			throw new ApiException("Отменено: нужны права администратора");
		}
		if (p == null)
		{
			throw new ApiException("Не удалось запустить " + file);
		}
		using (p)
		{
			using CancellationTokenSource cts = new CancellationTokenSource(timeoutMs);
			try
			{
				await p.WaitForExitAsync(cts.Token);
			}
			catch (OperationCanceledException)
			{
				throw new ApiException(file + ": превышено время ожидания");
			}
			return p.ExitCode;
		}
	}

	public static void Open(string target, string? args = null)
	{
		ProcessStartInfo psi = new ProcessStartInfo(target)
		{
			UseShellExecute = true
		};
		if (!string.IsNullOrWhiteSpace(args))
		{
			psi.Arguments = args;
		}
		Process.Start(psi);
	}

	public static Process? Launch(string file, string? args = null, string? cwd = null)
	{
		ProcessStartInfo psi = new ProcessStartInfo(file)
		{
			UseShellExecute = true
		};
		if (!string.IsNullOrWhiteSpace(args))
		{
			psi.Arguments = args;
		}
		if (!string.IsNullOrWhiteSpace(cwd))
		{
			psi.WorkingDirectory = cwd;
		}
		return Process.Start(psi);
	}

	public static string Expand(string path)
	{
		return Environment.ExpandEnvironmentVariables(path.Trim().Trim('"'));
	}
}
