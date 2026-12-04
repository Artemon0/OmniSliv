using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using OmniDesk.Core;

namespace OmniDesk.Services.Recorder;

public sealed class AudioTap : IDisposable
{
	public sealed class Sink
	{
		internal readonly Channel<byte[]> Queue = Channel.CreateBounded<byte[]>(new BoundedChannelOptions(400)
		{
			FullMode = BoundedChannelFullMode.DropOldest,
			SingleReader = true
		});

		internal readonly Stopwatch Clock = Stopwatch.StartNew();

		internal TimeSpan Offset;

		internal long Frames;

		internal Task? Writer;

		internal long Expected(int rate)
		{
			return (long)((Offset + Clock.Elapsed).TotalSeconds * (double)rate);
		}
	}

	[StructLayout(LayoutKind.Sequential, Pack = 2)]
	private struct WaveFormatEx
	{
		public ushort FormatTag;

		public ushort Channels;

		public uint SamplesPerSec;

		public uint AvgBytesPerSec;

		public ushort BlockAlign;

		public ushort BitsPerSample;

		public ushort Size;
	}

	[StructLayout(LayoutKind.Sequential, Pack = 2)]
	private struct WaveFormatExtensible
	{
		public WaveFormatEx Format;

		public ushort ValidBits;

		public uint ChannelMask;

		public Guid SubFormat;
	}

	[ComImport]
	[Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2")]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	private interface IAudioClient
	{
		[PreserveSig]
		int Initialize(int shareMode, int streamFlags, long bufferDuration, long periodicity, nint format, nint sessionGuid);

		[PreserveSig]
		int GetBufferSize(out uint frames);

		[PreserveSig]
		int GetStreamLatency(out long latency);

		[PreserveSig]
		int GetCurrentPadding(out uint padding);

		[PreserveSig]
		int IsFormatSupported(int shareMode, nint format, out nint closest);

		[PreserveSig]
		int GetMixFormat(out nint format);

		[PreserveSig]
		int GetDevicePeriod(out long def, out long min);

		[PreserveSig]
		int Start();

		[PreserveSig]
		int Stop();

		[PreserveSig]
		int Reset();

		[PreserveSig]
		int SetEventHandle(nint handle);

		[PreserveSig]
		int GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object service);
	}

	[ComImport]
	[Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317")]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	private interface IAudioCaptureClient
	{
		[PreserveSig]
		int GetBuffer(out nint data, out uint frames, out uint flags, out ulong devicePosition, out ulong qpcPosition);

		[PreserveSig]
		int ReleaseBuffer(uint frames);

		[PreserveSig]
		int GetNextPacketSize(out uint frames);
	}

	private float _peak;

	private readonly List<Sink> _sinks = new List<Sink>();

	private Thread? _thread;

	private volatile bool _stop;

	private readonly ManualResetEventSlim _started = new ManualResetEventSlim(initialState: false);

	private static readonly Guid FloatSubtype = new Guid("00000003-0000-0010-8000-00aa00389b71");

	public string? DeviceId { get; }

	public bool Loopback { get; }

	public int Rate { get; private set; } = 48000;

	public int Channels { get; private set; } = 2;

	public string Name { get; private set; } = "";

	public string? Error { get; private set; }

	public bool Running
	{
		get
		{
			if (_thread != null)
			{
				return Error == null;
			}
			return false;
		}
	}

	public float Gain { get; set; } = 1f;

	public bool Muted { get; set; }

	public AudioTap(string? deviceId, bool loopback)
	{
		DeviceId = (string.IsNullOrWhiteSpace(deviceId) ? null : deviceId);
		Loopback = loopback;
	}

	public float TakeLevel()
	{
		float p = _peak;
		_peak = p * 0.55f;
		return Math.Min(1f, p);
	}

	public void Start()
	{
		if (_thread == null)
		{
			_thread = new Thread(Run)
			{
				IsBackground = true,
				Name = (Loopback ? "wasapi-loopback" : "wasapi-mic"),
				Priority = ThreadPriority.AboveNormal
			};
			_thread.Start();
			_started.Wait(3000);
		}
	}

	public Sink AddSink(Stream output, DateTime anchorUtc)
	{
		Sink sink = new Sink
		{
			Offset = DateTime.UtcNow - anchorUtc
		};
		if (sink.Offset < TimeSpan.Zero || sink.Offset > TimeSpan.FromSeconds(30L))
		{
			sink.Offset = TimeSpan.Zero;
		}
		long pre = sink.Expected(Rate) - Rate / 50;
		if (pre > 0)
		{
			sink.Queue.Writer.TryWrite(new byte[pre * Channels * 4]);
			sink.Frames = pre;
		}
		sink.Writer = Task.Run(async () =>
		{
			_ = 2;
			try
			{
				await foreach (byte[] buf in sink.Queue.Reader.ReadAllAsync())
				{
					await output.WriteAsync(buf);
				}
			}
			catch
			{
			}
			finally
			{
				try
				{
					output.Dispose();
				}
				catch
				{
				}
			}
		});
		lock (_sinks)
		{
			_sinks.Add(sink);
		}
		return sink;
	}

	public async Task RemoveSink(Sink sink)
	{
		lock (_sinks)
		{
			_sinks.Remove(sink);
		}
		sink.Queue.Writer.TryComplete();
		if (sink.Writer != null)
		{
			await Task.WhenAny(sink.Writer, Task.Delay(2000));
		}
	}

	private void Deliver(ReadOnlySpan<float> samples, bool silent)
	{
		lock (_sinks)
		{
			if (_sinks.Count == 0)
			{
				return;
			}
			int frames = samples.Length / Channels;
			foreach (Sink s in _sinks)
			{
				long expected = s.Expected(Rate);
				long ahead = s.Frames + frames - expected;
				if (ahead <= Rate / 5)
				{
					s.Queue.Writer.TryWrite(Encode(samples, silent || Muted));
					s.Frames += frames;
				}
			}
		}
	}

	private void PadSilence()
	{
		lock (_sinks)
		{
			foreach (Sink s in _sinks)
			{
				long expected = s.Expected(Rate);
				long behind = expected - s.Frames - Rate / 50;
				if (behind >= Rate / 20)
				{
					int frames = (int)Math.Min(behind, (long)Rate * 30L);
					s.Queue.Writer.TryWrite(new byte[frames * Channels * 4]);
					s.Frames += frames;
				}
			}
		}
	}

	private byte[] Encode(ReadOnlySpan<float> samples, bool silent)
	{
		byte[] bytes = new byte[samples.Length * 4];
		if (silent)
		{
			return bytes;
		}
		Span<float> dst = MemoryMarshal.Cast<byte, float>(bytes.AsSpan());
		float g = Gain;
		if (Math.Abs(g - 1f) < 0.001f)
		{
			samples.CopyTo(dst);
		}
		else
		{
			for (int i = 0; i < samples.Length; i++)
			{
				dst[i] = Math.Clamp(samples[i] * g, -1f, 1f);
			}
		}
		return bytes;
	}

	private unsafe void Run()
	{
		IMMDeviceEnumerator en = null;
		IMMDevice dev = null;
		IAudioClient client = null;
		IAudioCaptureClient capture = null;
		nint mix = 0;
		try
		{
			en = MMDeviceEnumeratorClass.Create();
			if (((DeviceId != null) ? en.GetDevice(DeviceId, out dev) : en.GetDefaultAudioEndpoint((!Loopback) ? 1 : 0, (!Loopback) ? 1 : 0, out dev)) != 0 || dev == null)
			{
				throw new ApiException(Loopback ? "Устройство вывода звука не найдено" : "Микрофон не найден");
			}
			Name = WasapiDevices.FriendlyName(dev);
			Guid iid = typeof(IAudioClient).GUID;
			Marshal.ThrowExceptionForHR(dev.Activate(ref iid, 23, 0, out object o));
			client = (IAudioClient)o;
			Marshal.ThrowExceptionForHR(client.GetMixFormat(out mix));
			WaveFormatEx* fmt = (WaveFormatEx*)mix;
			Rate = (int)fmt->SamplesPerSec;
			Channels = fmt->Channels;
			bool isFloat = fmt->FormatTag == 3 || (fmt->FormatTag == 65534 && ((WaveFormatExtensible*)mix)->SubFormat == FloatSubtype);
			ushort bits = fmt->BitsPerSample;
			if (!isFloat && bits != 16 && bits != 24 && bits != 32)
			{
				throw new ApiException($"Неподдерживаемый формат звука ({bits} бит)");
			}
			Marshal.ThrowExceptionForHR(client.Initialize(0, Loopback ? 131072 : 0, 2000000L, 0L, mix, 0));
			Guid cid = typeof(IAudioCaptureClient).GUID;
			Marshal.ThrowExceptionForHR(client.GetService(ref cid, out object co));
			capture = (IAudioCaptureClient)co;
			Marshal.ThrowExceptionForHR(client.Start());
			_started.Set();
			ushort block = fmt->BlockAlign;
			float[] buf = new float[Rate * Channels];
			while (!_stop)
			{
				Thread.Sleep(10);
				uint packet;
				nint data;
				uint frames;
				uint flags;
				ulong devicePosition;
				ulong qpcPosition;
				while (!_stop && capture.GetNextPacketSize(out packet) == 0 && packet != 0 && capture.GetBuffer(out data, out frames, out flags, out devicePosition, out qpcPosition) == 0)
				{
					int n = (int)frames * Channels;
					if (buf.Length < n)
					{
						buf = new float[n];
					}
					bool silent = (flags & 2) != 0;
					if (!silent)
					{
						Convert((byte*)data, n, isFloat, bits, block / Channels, buf);
					}
					capture.ReleaseBuffer(frames);
					Span<float> span = buf.AsSpan(0, n);
					if (!silent)
					{
						float peak = 0f;
						Span<float> span2 = span;
						for (int i = 0; i < span2.Length; i++)
						{
							float v = span2[i];
							float a = Math.Abs(v);
							if (a > peak)
							{
								peak = a;
							}
						}
						peak = ((!Muted) ? (peak * Gain) : 0f);
						if (peak > _peak)
						{
							_peak = peak;
						}
					}
					Deliver(span, silent);
				}
				PadSilence();
			}
			client.Stop();
		}
		catch (Exception ex)
		{
			Error = ((ex is ApiException) ? ex.Message : ("Не удалось захватить звук: " + ex.Message));
			Log.Error("WASAPI " + (Loopback ? "loopback" : "mic") + " " + DeviceId, ex);
			_started.Set();
			while (!_stop)
			{
				Thread.Sleep(20);
				PadSilence();
			}
		}
		finally
		{
			if (mix != 0)
			{
				Marshal.FreeCoTaskMem(mix);
			}
			Release(capture);
			Release(client);
			Release(dev);
			Release(en);
		}
	}

	private unsafe static void Convert(byte* src, int samples, bool isFloat, int bits, int bytesPerSample, float[] dst)
	{
		if (isFloat)
		{
			new ReadOnlySpan<float>(src, samples).CopyTo(dst);
			return;
		}
		for (int i = 0; i < samples; i++)
		{
			byte* p = src + i * bytesPerSample;
			int num = i;
			dst[num] = bits switch
			{
				16 => (float)(*(short*)p) / 32768f, 
				24 => (float)((*p << 8) | (p[1] << 16) | (p[2] << 24)) / 2.1474836E+09f, 
				_ => (float)(*(int*)p) / 2.1474836E+09f, 
			};
		}
	}

	public void Dispose()
	{
		_stop = true;
		_thread?.Join(1500);
		lock (_sinks)
		{
			foreach (Sink s in _sinks)
			{
				s.Queue.Writer.TryComplete();
			}
			_sinks.Clear();
		}
	}

	private static void Release(object? o)
	{
		if (o != null && Marshal.IsComObject(o))
		{
			try
			{
				Marshal.ReleaseComObject(o);
			}
			catch
			{
			}
		}
	}
}
