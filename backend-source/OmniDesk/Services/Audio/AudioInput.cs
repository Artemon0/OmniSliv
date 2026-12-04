using System;
using NAudio.CoreAudioApi;
using NAudio.Dmo;
using NAudio.Wave;
using OmniDesk.Core;

namespace OmniDesk.Services.Audio;

public sealed class AudioInput : IDisposable
{
	private readonly WasapiCapture _cap;

	private readonly StreamResampler _rs;

	private readonly WaveFormat _fmt;

	private readonly int _ch;

	private readonly int _bytes;

	private readonly bool _float;

	private float[] _mono = new float[4096];

	private float[] _out = new float[8192];

	private readonly Action<float[], int> _sink;

	public float Peak;

	public string DeviceId { get; }

	public string Name { get; }

	public double BufferMs { get; }

	public string? Error { get; private set; }

	public event Action<string>? Failed;

	public AudioInput(MMDevice device, Action<float[], int> sink, int bufferMs = 10, bool loopback = false)
	{
		DeviceId = device.ID;
		Name = AudioEngine.NameOf(device);
		_sink = sink;
		_cap = (loopback ? new WasapiLoopbackCapture(device) : new WasapiCapture(device, useEventSync: true, bufferMs));
		_fmt = _cap.WaveFormat;
		_ch = Math.Max(1, _fmt.Channels);
		_bytes = _fmt.BitsPerSample / 8;
		_float = _fmt.Encoding == WaveFormatEncoding.IeeeFloat || (_fmt is WaveFormatExtensible ext && ext.SubFormat == AudioMediaSubtypes.MEDIASUBTYPE_IEEE_FLOAT);
		_rs = new StreamResampler(_fmt.SampleRate, 48000, 1);
		BufferMs = bufferMs;
		_cap.DataAvailable += OnData;
		_cap.RecordingStopped += (object? _, StoppedEventArgs e) =>
		{
			if (e.Exception != null)
			{
				Error = e.Exception.Message;
				Failed?.Invoke(Error);
			}
		};
	}

	public void Start()
	{
		_cap.StartRecording();
	}

	private void OnData(object? sender, WaveInEventArgs e)
	{
		try
		{
			int frames = e.BytesRecorded / (_bytes * _ch);
			if (frames <= 0)
			{
				return;
			}
			if (_mono.Length < frames)
			{
				_mono = new float[frames * 2];
			}
			byte[] b = e.Buffer;
			float peak = 0f;
			for (int f = 0; f < frames; f++)
			{
				float sum = 0f;
				for (int c = 0; c < _ch; c++)
				{
					int o = (f * _ch + c) * _bytes;
					sum += ((_float && _bytes == 4) ? BitConverter.ToSingle(b, o) : ((_bytes == 2) ? ((float)BitConverter.ToInt16(b, o) / 32768f) : ((_bytes == 3) ? ((float)(((b[o] << 8) | (b[o + 1] << 16) | (b[o + 2] << 24)) >> 8) / 8388608f) : ((_bytes == 4) ? ((float)BitConverter.ToInt32(b, o) / 2.1474836E+09f) : 0f))));
				}
				float v = sum / (float)_ch;
				_mono[f] = v;
				float a = Math.Abs(v);
				if (a > peak)
				{
					peak = a;
				}
			}
			Peak = peak;
			int need = (int)((double)frames * 48000.0 / (double)_fmt.SampleRate) + 4;
			if (_out.Length < need)
			{
				_out = new float[need * 2];
			}
			int n = _rs.Process(_mono, frames, _out);
			_sink(_out, n);
		}
		catch (Exception ex)
		{
			Log.Error("Захват звука", ex);
		}
	}

	public void Dispose()
	{
		try
		{
			_cap.StopRecording();
		}
		catch
		{
		}
		try
		{
			_cap.Dispose();
		}
		catch
		{
		}
	}
}
