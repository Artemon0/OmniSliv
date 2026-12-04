using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using OmniDesk.Core;
using OmniDesk.Linux;

namespace OmniDesk.Services.Recorder;

public sealed class ScreenRecorderService(AppPaths paths, EventHub hub, FfmpegTool ffmpeg, SettingsService settings) : IDisposable
{
	private readonly object _gate = new object();

	private Process? _proc;

	private StreamWriter? _stdin;

	private DateTime? _startedAt;

	private string? _currentFile;

	private string _status = "idle";

	private Timer? _timer;

	private readonly List<(AudioTap Tap, NamedPipeServerStream Pipe, AudioTap.Sink? Sink)> _audio = new List<(AudioTap, NamedPipeServerStream, AudioTap.Sink)>();

	private readonly Dictionary<NamedPipeServerStream, string> _pipeNames = new Dictionary<NamedPipeServerStream, string>();

	public string DefaultDir => paths.Sub("recordings");

	public string RecordingsDir
	{
		get
		{
			if (!(settings.At("recorder.dir") is JsonValue v) || !v.TryGetValue<string>(out string d) || string.IsNullOrWhiteSpace(d) || !Path.IsPathFullyQualified(d))
			{
				return DefaultDir;
			}
			return d;
		}
	}

	public bool IsRecording
	{
		get
		{
			lock (_gate)
			{
				return _status == "recording";
			}
		}
	}

	public object SetFolder(string? dir)
	{
		dir = (string.IsNullOrWhiteSpace(dir) ? null : dir.Trim());
		if (dir != null)
		{
			if (!Path.IsPathFullyQualified(dir))
			{
				throw new ApiException("Укажите полный путь к папке");
			}
			try
			{
				Directory.CreateDirectory(dir);
			}
			catch (Exception ex)
			{
				throw new ApiException("Не удалось открыть папку: " + ex.Message);
			}
		}
		settings.Patch(new JsonObject { ["recorder"] = new JsonObject { ["dir"] = dir ?? "" } });
		return Folder();
	}

	public object Folder()
	{
		return new
		{
			dir = RecordingsDir,
			defaultDir = DefaultDir,
			isDefault = (RecordingsDir == DefaultDir)
		};
	}

	public object Toggle()
	{
		if (IsRecording)
		{
			return Stop();
		}
		RecordStartBody body;
		try
		{
			JsonNode? jsonNode = settings.At("recorder.opts");
			body = ((jsonNode != null) ? jsonNode.Deserialize<RecordStartBody>(Json.Options) : null) ?? new RecordStartBody("display", 0, 0L);
		}
		catch
		{
			body = new RecordStartBody("display", 0, 0L);
		}
		return Start(body);
	}

	public object Status()
	{
		lock (_gate)
		{
			long size = 0L;
			if (_currentFile != null && File.Exists(_currentFile))
			{
				try
				{
					size = new FileInfo(_currentFile).Length;
				}
				catch
				{
				}
			}
			double elapsed = (_startedAt.HasValue ? (DateTime.UtcNow - _startedAt.Value).TotalSeconds : 0.0);
			return new
			{
				status = _status,
				file = _currentFile,
				fileName = ((_currentFile != null) ? Path.GetFileName(_currentFile) : null),
				startedAt = _startedAt,
				elapsed = (int)elapsed,
				audio = _audio.Select(((AudioTap Tap, NamedPipeServerStream Pipe, AudioTap.Sink Sink) a) => new
				{
					name = a.Tap.Name,
					loopback = a.Tap.Loopback,
					error = a.Tap.Error,
					level = Math.Round(a.Tap.TakeLevel(), 3),
					connected = (a.Sink != null)
				}).ToList(),
				size = size,
				ffmpeg = ffmpeg.Status()
			};
		}
	}

	public object Targets()
	{
		List<DxgiOutput> outputs = CaptureTargets.Outputs();
		List<WindowInfo> windows = (from w in CaptureTargets.Windows()
			where !w.Minimized && w.W > 50 && w.H > 50
			select w).ToList();
		List<AudioDevice> playback = (OperatingSystem.IsWindows() ? WasapiDevices.List(output: true) : LinuxAudio.Devices(output: true));
		List<AudioDevice> recording = (OperatingSystem.IsWindows() ? WasapiDevices.List(output: false) : LinuxAudio.Devices(output: false));
		return new { outputs, windows, playback, recording };
	}

	public object Start(RecordStartBody body)
	{
		lock (_gate)
		{
			if (_status != "idle")
			{
				throw new ApiException("Запись уже идёт");
			}
			string exe = ffmpeg.Exe;
			if (string.IsNullOrEmpty(exe))
			{
				throw new ApiException("ffmpeg не найден. Установите ffmpeg в модуле записи.", 409);
			}
			Directory.CreateDirectory(RecordingsDir);
			string timestamp = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss");
			_currentFile = Path.Combine(RecordingsDir, "rec_" + timestamp + ".mp4");
			int fps = Math.Clamp(body.Fps, 15, 60);
			string quality = body.Quality;
			string text;
			if (quality == "low")
			{
				text = "28";
			}
			else
			{
				text = ((!(quality == "medium")) ? "18" : "23");
			}
			string crf = text;
			StringBuilder args = new StringBuilder("-y ");
			if (!OperatingSystem.IsWindows())
			{
				StartLinux(exe, body, fps, crf, args);
				return Status();
			}
			StringBuilder stringBuilder;
			StringBuilder.AppendInterpolatedStringHandler handler;
			if (body.Target == "window" && body.Hwnd != 0L)
			{
				WindowInfo win = CaptureTargets.Windows().FirstOrDefault((WindowInfo w) => w.Hwnd == body.Hwnd);
				if (win != null)
				{
					string title = win.Title.Replace("\"", "\\\"");
					stringBuilder = args;
					StringBuilder stringBuilder2 = stringBuilder;
					handler = new StringBuilder.AppendInterpolatedStringHandler(35, 2, stringBuilder);
					handler.AppendLiteral("-f gdigrab -framerate ");
					handler.AppendFormatted(fps);
					handler.AppendLiteral(" -i title=\"");
					handler.AppendFormatted(title);
					handler.AppendLiteral("\" ");
					stringBuilder2.Append(ref handler);
				}
				else
				{
					stringBuilder = args;
					StringBuilder stringBuilder3 = stringBuilder;
					handler = new StringBuilder.AppendInterpolatedStringHandler(34, 1, stringBuilder);
					handler.AppendLiteral("-f gdigrab -framerate ");
					handler.AppendFormatted(fps);
					handler.AppendLiteral(" -i desktop ");
					stringBuilder3.Append(ref handler);
				}
			}
			else if (body.Target == "region" && body.W.HasValue && body.H.HasValue)
			{
				int rx = body.X.GetValueOrDefault();
				int ry = body.Y.GetValueOrDefault();
				int rw = body.W.Value / 2 * 2;
				int rh = body.H.Value / 2 * 2;
				stringBuilder = args;
				StringBuilder stringBuilder4 = stringBuilder;
				handler = new StringBuilder.AppendInterpolatedStringHandler(70, 5, stringBuilder);
				handler.AppendLiteral("-f gdigrab -framerate ");
				handler.AppendFormatted(fps);
				handler.AppendLiteral(" -offset_x ");
				handler.AppendFormatted(rx);
				handler.AppendLiteral(" -offset_y ");
				handler.AppendFormatted(ry);
				handler.AppendLiteral(" -video_size ");
				handler.AppendFormatted(rw);
				handler.AppendLiteral("x");
				handler.AppendFormatted(rh);
				handler.AppendLiteral(" -i desktop ");
				stringBuilder4.Append(ref handler);
			}
			else
			{
				List<DxgiOutput> outputs = CaptureTargets.Outputs();
				if (outputs.Count > body.Display && body.Display >= 0)
				{
					DxgiOutput o = outputs[body.Display];
					int ow = o.W / 2 * 2;
					int oh = o.H / 2 * 2;
					stringBuilder = args;
					StringBuilder stringBuilder5 = stringBuilder;
					handler = new StringBuilder.AppendInterpolatedStringHandler(70, 5, stringBuilder);
					handler.AppendLiteral("-f gdigrab -framerate ");
					handler.AppendFormatted(fps);
					handler.AppendLiteral(" -offset_x ");
					handler.AppendFormatted(o.X);
					handler.AppendLiteral(" -offset_y ");
					handler.AppendFormatted(o.Y);
					handler.AppendLiteral(" -video_size ");
					handler.AppendFormatted(ow);
					handler.AppendLiteral("x");
					handler.AppendFormatted(oh);
					handler.AppendLiteral(" -i desktop ");
					stringBuilder5.Append(ref handler);
				}
				else
				{
					stringBuilder = args;
					StringBuilder stringBuilder6 = stringBuilder;
					handler = new StringBuilder.AppendInterpolatedStringHandler(34, 1, stringBuilder);
					handler.AppendLiteral("-f gdigrab -framerate ");
					handler.AppendFormatted(fps);
					handler.AppendLiteral(" -i desktop ");
					stringBuilder6.Append(ref handler);
				}
			}
			StopAudio();
			if (body.SystemAudio)
			{
				AddAudio(null, loopback: true);
			}
			if (body.Microphone)
			{
				AddAudio(body.MicDeviceId, loopback: false);
			}
			foreach (var item in _audio)
			{
				AudioTap tap = item.Tap;
				NamedPipeServerStream pipe = item.Pipe;
				stringBuilder = args;
				StringBuilder stringBuilder7 = stringBuilder;
				handler = new StringBuilder.AppendInterpolatedStringHandler(58, 3, stringBuilder);
				handler.AppendLiteral("-thread_queue_size 1024 -f f32le -ar ");
				handler.AppendFormatted(tap.Rate);
				handler.AppendLiteral(" -ac ");
				handler.AppendFormatted(tap.Channels);
				handler.AppendLiteral(" -i \"\\\\.\\pipe\\");
				handler.AppendFormatted(_pipeNames[pipe]);
				handler.AppendLiteral("\" ");
				stringBuilder7.Append(ref handler);
			}
			args.Append("-map 0:v ");
			if (_audio.Count == 1)
			{
				args.Append("-map 1:a -c:a aac -b:a 192k ");
			}
			else if (_audio.Count == 2)
			{
				args.Append("-filter_complex \"[1:a][2:a]amix=inputs=2:duration=longest:normalize=0[a]\" -map \"[a]\" -c:a aac -b:a 192k ");
			}
			stringBuilder = args;
			StringBuilder stringBuilder8 = stringBuilder;
			handler = new StringBuilder.AppendInterpolatedStringHandler(54, 1, stringBuilder);
			handler.AppendLiteral("-c:v libx264 -preset ultrafast -crf ");
			handler.AppendFormatted(crf);
			handler.AppendLiteral(" -pix_fmt yuv420p ");
			stringBuilder8.Append(ref handler);
			stringBuilder = args;
			StringBuilder stringBuilder9 = stringBuilder;
			handler = new StringBuilder.AppendInterpolatedStringHandler(2, 1, stringBuilder);
			handler.AppendLiteral("\"");
			handler.AppendFormatted(_currentFile);
			handler.AppendLiteral("\"");
			stringBuilder9.Append(ref handler);
			ProcessStartInfo psi = new ProcessStartInfo
			{
				FileName = exe,
				Arguments = args.ToString(),
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardInput = true,
				RedirectStandardError = true
			};
			try
			{
				_proc = Process.Start(psi) ?? throw new ApiException("Не удалось запустить процесс ffmpeg");
				_stdin = _proc.StandardInput;
				_startedAt = DateTime.UtcNow;
				Process proc = _proc;
				Task.Run(async () =>
				{
					try
					{
						while (true)
						{
							string l = await proc.StandardError.ReadLineAsync();
							if (l == null)
							{
								break;
							}
							if (l.Contains("rror"))
							{
								Log.Info("ffmpeg запись: " + l);
							}
						}
					}
					catch
					{
					}
				});
				DateTime anchor = _startedAt.Value;
				for (int i = 0; i < _audio.Count; i++)
				{
					int idx = i;
					var (tap2, pipe2, _) = _audio[idx];
					pipe2.WaitForConnectionAsync().ContinueWith((Task t) =>
					{
						if (t.IsCompletedSuccessfully)
						{
							lock (_gate)
							{
								if (idx < _audio.Count && _audio[idx].Pipe == pipe2)
								{
									_audio[idx] = (tap2, pipe2, tap2.AddSink(pipe2, anchor));
								}
							}
						}
					});
				}
				_status = "recording";
				_timer = new Timer((object? _) =>
				{
					hub.Publish("recorder.state", Status());
				}, null, 1000, 1000);
				hub.Publish("recorder.state", Status());
				return Status();
			}
			catch (Exception ex)
			{
				_status = "idle";
				_currentFile = null;
				StopAudio();
				throw new ApiException("Ошибка старта записи: " + ex.Message);
			}
		}
	}

	public object Stop()
	{
		lock (_gate)
		{
			if (_status == "idle" || _proc == null)
			{
				return Status();
			}
			_timer?.Dispose();
			_timer = null;
			try
			{
				_stdin?.WriteLine("q");
				_stdin?.Flush();
				if (!_proc.WaitForExit(4000))
				{
					_proc.Kill();
				}
			}
			catch
			{
			}
			finally
			{
				_proc?.Dispose();
				_proc = null;
				_stdin = null;
				StopAudio();
			}
			string savedFile = _currentFile;
			_status = "idle";
			_startedAt = null;
			hub.Publish("recorder.state", Status());
			return new
			{
				ok = true,
				file = savedFile,
				fileName = ((savedFile != null) ? Path.GetFileName(savedFile) : null)
			};
		}
	}

	private void StartLinux(string exe, RecordStartBody body, int fps, string crf, StringBuilder args)
	{
		if (Os.Wayland || string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")))
		{
			_status = "idle";
			_currentFile = null;
			throw new ApiException("Запись экрана в Linux работает в сеансе X11. В Wayland используйте встроенную запись рабочего стола (GNOME: Ctrl+Shift+Alt+R) или войдите в сеанс «на Xorg»", 501);
		}
		string display = Environment.GetEnvironmentVariable("DISPLAY");
		WindowInfo win = ((body.Target == "window" && body.Hwnd != 0L) ? CaptureTargets.Windows().FirstOrDefault((WindowInfo v) => v.Hwnd == body.Hwnd) : null);
		int y2;
		int x2;
		int w2;
		int h;
		if (win != null)
		{
			int x = win.X;
			int y = win.Y;
			int w = win.W;
			h = win.H;
			w2 = w;
			y2 = y;
			x2 = x;
		}
		else if (body.Target == "region" && body.W.HasValue && body.H.HasValue)
		{
			int valueOrDefault = body.X.GetValueOrDefault();
			int valueOrDefault2 = body.Y.GetValueOrDefault();
			int value = body.W.Value;
			h = body.H.Value;
			w2 = value;
			y2 = valueOrDefault2;
			x2 = valueOrDefault;
		}
		else
		{
			List<DxgiOutput> outs = CaptureTargets.Outputs();
			if (outs.Count <= body.Display || body.Display < 0)
			{
				(x2, y2, w2, h) = LinuxScreen.Virtual();
			}
			else
			{
				int x3 = outs[body.Display].X;
				int y3 = outs[body.Display].Y;
				int w3 = outs[body.Display].W;
				h = outs[body.Display].H;
				w2 = w3;
				y2 = y3;
				x2 = x3;
			}
		}
		w2 = w2 / 2 * 2;
		h = h / 2 * 2;
		StringBuilder stringBuilder = args;
		StringBuilder stringBuilder2 = stringBuilder;
		StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(57, 6, stringBuilder);
		handler.AppendLiteral("-f x11grab -framerate ");
		handler.AppendFormatted(fps);
		handler.AppendLiteral(" -draw_mouse 1 -video_size ");
		handler.AppendFormatted(w2);
		handler.AppendLiteral("x");
		handler.AppendFormatted(h);
		handler.AppendLiteral(" -i ");
		handler.AppendFormatted(display);
		handler.AppendLiteral("+");
		handler.AppendFormatted(x2);
		handler.AppendLiteral(",");
		handler.AppendFormatted(y2);
		handler.AppendLiteral(" ");
		stringBuilder2.Append(ref handler);
		int inputs = 0;
		if (body.SystemAudio)
		{
			args.Append("-thread_queue_size 1024 -f pulse -i @DEFAULT_MONITOR@ ");
			inputs++;
		}
		if (body.Microphone)
		{
			stringBuilder = args;
			StringBuilder stringBuilder3 = stringBuilder;
			handler = new StringBuilder.AppendInterpolatedStringHandler(37, 1, stringBuilder);
			handler.AppendLiteral("-thread_queue_size 1024 -f pulse -i ");
			handler.AppendFormatted(string.IsNullOrEmpty(body.MicDeviceId) ? "@DEFAULT_SOURCE@" : body.MicDeviceId);
			handler.AppendLiteral(" ");
			stringBuilder3.Append(ref handler);
			inputs++;
		}
		args.Append("-map 0:v ");
		switch (inputs)
		{
		case 1:
			args.Append("-map 1:a -c:a aac -b:a 192k ");
			break;
		case 2:
			args.Append("-filter_complex \"[1:a][2:a]amix=inputs=2:duration=longest:normalize=0[a]\" -map \"[a]\" -c:a aac -b:a 192k ");
			break;
		}
		stringBuilder = args;
		StringBuilder stringBuilder4 = stringBuilder;
		handler = new StringBuilder.AppendInterpolatedStringHandler(56, 2, stringBuilder);
		handler.AppendLiteral("-c:v libx264 -preset ultrafast -crf ");
		handler.AppendFormatted(crf);
		handler.AppendLiteral(" -pix_fmt yuv420p \"");
		handler.AppendFormatted(_currentFile);
		handler.AppendLiteral("\"");
		stringBuilder4.Append(ref handler);
		ProcessStartInfo psi = new ProcessStartInfo
		{
			FileName = exe,
			Arguments = args.ToString(),
			UseShellExecute = false,
			CreateNoWindow = true,
			RedirectStandardInput = true,
			RedirectStandardError = true
		};
		try
		{
			_proc = Process.Start(psi) ?? throw new ApiException("Не удалось запустить процесс ffmpeg");
			_stdin = _proc.StandardInput;
			_startedAt = DateTime.UtcNow;
			Process proc = _proc;
			Task.Run(async () =>
			{
				try
				{
					while (true)
					{
						string l = await proc.StandardError.ReadLineAsync();
						if (l == null)
						{
							break;
						}
						if (l.Contains("rror"))
						{
							Log.Info("ffmpeg запись: " + l);
						}
					}
				}
				catch
				{
				}
			});
			_status = "recording";
			_timer = new Timer((object? _) =>
			{
				hub.Publish("recorder.state", Status());
			}, null, 1000, 1000);
			hub.Publish("recorder.state", Status());
		}
		catch (Exception ex) when (!(ex is ApiException))
		{
			_status = "idle";
			_currentFile = null;
			throw new ApiException("Ошибка старта записи: " + ex.Message);
		}
	}

	private void AddAudio(string? deviceId, bool loopback)
	{
		AudioTap tap = new AudioTap(deviceId, loopback);
		tap.Start();
		if (tap.Error != null)
		{
			Log.Info("Запись экрана: " + (loopback ? "системный звук" : "микрофон") + " — " + tap.Error);
		}
		string name = $"omnidesk_rec_{Guid.NewGuid():N}";
		NamedPipeServerStream pipe = new NamedPipeServerStream(name, PipeDirection.Out, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 1048576);
		_pipeNames[pipe] = name;
		_audio.Add((tap, pipe, null));
	}

	private void StopAudio()
	{
		foreach (var (tap, pipe, sink) in _audio)
		{
			if (sink != null)
			{
				try
				{
					tap.RemoveSink(sink).Wait(2000);
				}
				catch
				{
				}
			}
			try
			{
				tap.Dispose();
			}
			catch
			{
			}
			try
			{
				pipe.Dispose();
			}
			catch
			{
			}
		}
		_audio.Clear();
		_pipeNames.Clear();
	}

	public List<object> List()
	{
		List<object> res = new List<object>();
		if (!Directory.Exists(RecordingsDir))
		{
			return res;
		}
		foreach (string f in Directory.GetFiles(RecordingsDir, "*.mp4").OrderByDescending(File.GetCreationTimeUtc))
		{
			FileInfo fi = new FileInfo(f);
			res.Add(new
			{
				path = f,
				name = fi.Name,
				size = fi.Length,
				createdAt = fi.CreationTimeUtc
			});
		}
		return res;
	}

	public bool Delete(string name)
	{
		string path = Path.Combine(RecordingsDir, Path.GetFileName(name));
		if (File.Exists(path))
		{
			File.Delete(path);
			return true;
		}
		return false;
	}

	public void Dispose()
	{
		Stop();
	}
}
