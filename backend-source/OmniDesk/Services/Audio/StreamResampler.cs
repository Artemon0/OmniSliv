using System;

namespace OmniDesk.Services.Audio;

public sealed class StreamResampler
{
	private readonly int _ch;

	private readonly double _step;

	private double _frac;

	private readonly float[] _hist;

	public bool Bypass => _step == 1.0;

	public StreamResampler(int inRate, int outRate, int channels)
	{
		_ch = channels;
		_step = (double)inRate / (double)outRate;
		_hist = new float[4 * channels];
	}

	public int Process(ReadOnlySpan<float> input, int frames, Span<float> output)
	{
		if (Bypass)
		{
			input.Slice(0, frames * _ch).CopyTo(output);
			return frames;
		}
		int outFrames = 0;
		int ch = _ch;
		for (int f = 0; f < frames; f++)
		{
			Array.Copy(_hist, ch, _hist, 0, 3 * ch);
			for (int c = 0; c < ch; c++)
			{
				_hist[3 * ch + c] = input[f * ch + c];
			}
			while (_frac < 1.0)
			{
				float t = (float)_frac;
				for (int i = 0; i < ch; i++)
				{
					output[outFrames * ch + i] = Hermite(_hist[i], _hist[ch + i], _hist[2 * ch + i], _hist[3 * ch + i], t);
				}
				outFrames++;
				_frac += _step;
			}
			_frac--;
		}
		return outFrames;
	}

	private static float Hermite(float xm1, float x0, float x1, float x2, float t)
	{
		float c = (x1 - xm1) * 0.5f;
		float v = x0 - x1;
		float w = c + v;
		float a = w + v + (x2 - x0) * 0.5f;
		float b = w + a;
		return ((a * t - b) * t + c) * t + x0;
	}
}
