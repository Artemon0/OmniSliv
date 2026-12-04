using System;
using System.IO;

namespace OmniDesk.Core;

public static class Log
{
	private static readonly object Gate = new object();

	private static string? _file;

	public static void Init(AppPaths paths)
	{
		_file = Path.Combine(paths.Sub("logs"), "backend.log");
	}

	public static void Info(string msg)
	{
		Write("INFO", msg);
	}

	public static void Error(string msg, Exception? ex = null)
	{
		Write("ERROR", (ex == null) ? msg : $"{msg}: {ex}");
	}

	private static void Write(string level, string msg)
	{
		string line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {msg}";
		Console.Error.WriteLine(line);
		if (_file == null)
		{
			return;
		}
		lock (Gate)
		{
			try
			{
				FileInfo fi = new FileInfo(_file);
				if (fi.Exists && fi.Length > 5242880)
				{
					File.Move(_file, _file + ".old", overwrite: true);
				}
				File.AppendAllText(_file, line + Environment.NewLine);
			}
			catch
			{
			}
		}
	}
}
