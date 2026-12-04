using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using OmniDesk.Core;

namespace OmniDesk.Linux;

public sealed class LinuxEvdev : IDisposable
{
	public delegate void Handler(int type, int code, int value);

	public const int EvKey = 1;

	public const int EvRel = 2;

	public const int RelX = 0;

	public const int RelY = 1;

	public const int RelHWheel = 6;

	public const int RelWheel = 8;

	public const int BtnLeft = 272;

	public const int BtnRight = 273;

	public const int BtnMiddle = 274;

	public const int BtnSide = 275;

	public const int BtnExtra = 276;

	private readonly List<FileStream> _streams = new List<FileStream>();

	private volatile bool _stop;

	public int Devices => _streams.Count;

	public string? Error { get; }

	public LinuxEvdev(Handler onEvent)
	{
		LinuxEvdev linuxEvdev = this;
		string[] devs;
		try
		{
			devs = Directory.GetFiles("/dev/input", "event*");
		}
		catch
		{
			Error = "Нет /dev/input";
			return;
		}
		int denied = 0;
		foreach (string path in devs.OrderBy((string x) => x))
		{
			if (!IsKeyboardOrMouse(Path.GetFileName(path)))
			{
				continue;
			}
			try
			{
				FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1, useAsync: false);
				_streams.Add(fs);
				Thread thread = new Thread(() =>
				{
					linuxEvdev.Loop(fs, onEvent);
				});
				thread.IsBackground = true;
				thread.Name = "evdev-" + Path.GetFileName(path);
				thread.Start();
			}
			catch (UnauthorizedAccessException)
			{
				denied++;
			}
			catch (Exception ex2)
			{
				Log.Error("evdev " + path, ex2);
			}
		}
		if (_streams.Count == 0)
		{
			Error = ((denied > 0) ? "Нет доступа к /dev/input: выполните «sudo usermod -aG input $USER» и войдите в систему заново" : "Клавиатура и мышь не найдены");
		}
	}

	private static bool IsKeyboardOrMouse(string ev)
	{
		try
		{
			string caps = "/sys/class/input/" + ev + "/device/capabilities";
			string rel = (File.Exists(caps + "/rel") ? File.ReadAllText(caps + "/rel").Trim() : "0");
			if (rel != "0")
			{
				return true;
			}
			string[] key = (File.Exists(caps + "/key") ? File.ReadAllText(caps + "/key").Trim().Split(' ') : Array.Empty<string>());
			int result;
			if (key.Length != 0)
			{
				ulong w = Convert.ToUInt64(key[^1], 16);
				result = (((w & 0x40000000) != 0) ? 1 : 0);
			}
			else
			{
				result = 0;
			}
			return (byte)result != 0;
		}
		catch
		{
			return true;
		}
	}

	private void Loop(FileStream fs, Handler onEvent)
	{
		byte[] buf = new byte[1536];
		try
		{
			while (!_stop)
			{
				int n = fs.Read(buf, 0, buf.Length);
				if (n <= 0)
				{
					break;
				}
				for (int o = 0; o + 24 <= n; o += 24)
				{
					int type = BitConverter.ToUInt16(buf, o + 16);
					int code = BitConverter.ToUInt16(buf, o + 18);
					int value = BitConverter.ToInt32(buf, o + 20);
					if ((uint)(type - 1) <= 1u)
					{
						try
						{
							onEvent(type, code, value);
						}
						catch (Exception ex)
						{
							Log.Error("evdev: обработка", ex);
						}
					}
				}
			}
		}
		catch (Exception) when (_stop)
		{
		}
		catch (IOException)
		{
		}
	}

	public static (int Make, bool E0) Scan(int code)
	{
		return code switch
		{
			103 => (Make: 72, E0: true), 
			108 => (Make: 80, E0: true), 
			105 => (Make: 75, E0: true), 
			106 => (Make: 77, E0: true), 
			102 => (Make: 71, E0: true), 
			107 => (Make: 79, E0: true), 
			104 => (Make: 73, E0: true), 
			109 => (Make: 81, E0: true), 
			110 => (Make: 82, E0: true), 
			111 => (Make: 83, E0: true), 
			97 => (Make: 29, E0: true), 
			100 => (Make: 56, E0: true), 
			96 => (Make: 28, E0: true), 
			98 => (Make: 53, E0: true), 
			125 => (Make: 91, E0: true), 
			126 => (Make: 92, E0: true), 
			127 => (Make: 93, E0: true), 
			_ => (Make: (code < 128) ? code : 0, E0: false), 
		};
	}

	public void Dispose()
	{
		_stop = true;
		foreach (FileStream s in _streams)
		{
			try
			{
				s.Dispose();
			}
			catch
			{
			}
		}
		_streams.Clear();
	}
}
