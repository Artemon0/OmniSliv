using System;
using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using OmniDesk.Core;

namespace OmniDesk.Services.Audio;

public sealed class AudioOutput : IWaveProvider, IDisposable
{
	private const int Block = 240;

	private readonly WasapiOut _out;

	private readonly WaveFormat _fmt;

	private readonly int _ch;

	private readonly StreamResampler _rs;

	private readonly FloatRing _voice = new FloatRing(96000);

	private readonly float[] _voiceTmp = new float[240];

	private readonly float[] _stereo = new float[480];

	private readonly float[] _devTmp;

	private float[] _fifo = new float[16384];

	private int _fifoCount;

	private bool _primed;

	private readonly int _target;

	private readonly int _maxFill;

	public readonly Action<float[], int>? Mix;

	public float Volume = 1f;

	public float VoiceGain = 1f;

	public float Peak;

	public long LastAudible = Environment.TickCount64;

	public string Role { get; }

	public string DeviceId { get; }

	public string Name { get; }

	public double OutLatencyMs { get; }

	public string? Error { get; private set; }

	public WaveFormat WaveFormat => _fmt;

	public double VoiceBufferMs => (double)_voice.Count * 1000.0 / 48000.0;

	public event Action<string>? Failed;

	public AudioOutput(MMDevice device, string role, Action<float[], int>? mix, int latencyMs = 20)
	{
		Role = role;
		DeviceId = device.ID;
		Name = AudioEngine.NameOf(device);
		Mix = mix;
		WaveFormat mixFmt = device.AudioClient.MixFormat;
		_ch = Math.Max(1, mixFmt.Channels);
		_fmt = NAudio.Wave.WaveFormat.CreateIeeeFloatWaveFormat(mixFmt.SampleRate, _ch);
		if (_ch > 2)
		{
			_fmt = new WaveFormatExtensible(mixFmt.SampleRate, 32, _ch);
		}
		_rs = new StreamResampler(48000, mixFmt.SampleRate, 2);
		_devTmp = new float[(240 * mixFmt.SampleRate / 48000 + 8) * 2];
		_target = Dsp.Ms(12.0);
		_maxFill = Dsp.Ms(70.0);
		_out = new WasapiOut(device, AudioClientShareMode.Shared, useEventSync: true, latencyMs);
		OutLatencyMs = latencyMs;
		_out.PlaybackStopped += (object? _, StoppedEventArgs e) =>
		{
			if (e.Exception != null)
			{
				Error = e.Exception.Message;
				Failed?.Invoke(Error);
			}
		};
		try
		{
			_out.Init(this);
		}
		catch when (_ch > 2)
		{
			_fmt = NAudio.Wave.WaveFormat.CreateIeeeFloatWaveFormat(mixFmt.SampleRate, _ch);
			_out.Init(this);
		}
		_out.Play();
	}

	public void PushVoice(ReadOnlySpan<float> mono)
	{
		_voice.Write(mono);
		if (_voice.Count > _maxFill)
		{
			_voice.Trim(_target);
		}
	}

	public void ClearVoice()
	{
		_voice.Clear();
		_primed = false;
	}

	public int Read(byte[] buffer, int offset, int count)
	{
		int frames = count / (4 * _ch);
		try
		{
			while (_fifoCount < frames * 2)
			{
				RenderBlock();
			}
			Span<float> span = MemoryMarshal.Cast<byte, float>(buffer.AsSpan(offset, frames * 4 * _ch));
			float peak = 0f;
			for (int f = 0; f < frames; f++)
			{
				float l = _fifo[f * 2] * Volume;
				float r = _fifo[f * 2 + 1] * Volume;
				float a = Math.Max(Math.Abs(l), Math.Abs(r));
				if (a > peak)
				{
					peak = a;
				}
				if (_ch == 1)
				{
					span[f] = (l + r) * 0.5f;
					continue;
				}
				int o = f * _ch;
				span[o] = l;
				span[o + 1] = r;
				for (int c = 2; c < _ch; c++)
				{
					span[o + c] = 0f;
				}
			}
			Peak = peak;
			if (peak > 0.0005f)
			{
				LastAudible = Environment.TickCount64;
			}
			int left = _fifoCount - frames * 2;
			Array.Copy(_fifo, frames * 2, _fifo, 0, left);
			_fifoCount = left;
		}
		catch (Exception ex)
		{
			Log.Error("Вывод звука", ex);
			Array.Clear(buffer, offset, count);
		}
		return frames * 4 * _ch;
	}

	private void RenderBlock()
	{
		Array.Clear(_stereo);
		if (!_primed && _voice.Count >= _target)
		{
			_primed = true;
		}
		if (_primed)
		{
			int n = _voice.Read(_voiceTmp);
			if (n < 240)
			{
				_primed = false;
				Array.Clear(_voiceTmp, n, 240 - n);
			}
			float g = VoiceGain;
			for (int i = 0; i < 240; i++)
			{
				float v = _voiceTmp[i] * g;
				_stereo[i * 2] = v;
				_stereo[i * 2 + 1] = v;
			}
		}
		Mix?.Invoke(_stereo, 240);
		int produced = _rs.Process(_stereo, 240, _devTmp);
		if (_fifo.Length < _fifoCount + produced * 2)
		{
			Array.Resize(ref _fifo, (_fifoCount + produced * 2) * 2);
		}
		Array.Copy(_devTmp, 0, _fifo, _fifoCount, produced * 2);
		_fifoCount += produced * 2;
	}

	public void Dispose()
	{
		try
		{
			_out.Stop();
		}
		catch
		{
		}
		try
		{
			_out.Dispose();
		}
		catch
		{
		}
	}
}
