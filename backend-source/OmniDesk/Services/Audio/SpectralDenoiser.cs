using System;

namespace OmniDesk.Services.Audio;

public sealed class SpectralDenoiser
{
	private const int N = 512;

	private const int Half = 256;

	private const int Hop = 256;

	private readonly Fft _fft = new Fft(512);

	private readonly float[] _win = new float[512];

	private readonly float[] _in = new float[512];

	private readonly float[] _out = new float[512];

	private readonly float[] _accum = new float[1024];

	private readonly float[] _re = new float[512];

	private readonly float[] _im = new float[512];

	private readonly float[] _smooth = new float[257];

	private readonly float[] _noise = new float[257];

	private readonly float[] _gain = new float[257];

	private readonly float[] _g2 = new float[257];

	private int _rover = 256;

	private int _frames;

	public float Amount = 0.7f;

	public float Floor = 0.08f;

	public SpectralDenoiser()
	{
		for (int i = 0; i < 512; i++)
		{
			_win[i] = (float)Math.Sqrt(0.5 - 0.5 * Math.Cos(Math.PI * 2.0 * (double)i / 512.0));
		}
		Array.Fill(_gain, 1f);
	}

	public void Process(Span<float> buf)
	{
		for (int i = 0; i < buf.Length; i++)
		{
			_in[_rover] = buf[i];
			buf[i] = _out[_rover - 256];
			if (++_rover >= 512)
			{
				_rover = 256;
				Frame();
			}
		}
	}

	private void Frame()
	{
		for (int k = 0; k < 512; k++)
		{
			_re[k] = _in[k] * _win[k];
			_im[k] = 0f;
		}
		_fft.Transform(_re, _im, inverse: false);
		_frames++;
		float over = 1f + Amount * 3f;
		for (int i = 0; i <= 256; i++)
		{
			float p = _re[i] * _re[i] + _im[i] * _im[i];
			_smooth[i] = ((_frames == 1) ? p : (_smooth[i] * 0.7f + p * 0.3f));
			if (_frames < 20)
			{
				_noise[i] = ((_frames == 1) ? _smooth[i] : (Math.Min(_noise[i], _smooth[i]) * 1.01f));
			}
			else if (_smooth[i] < _noise[i])
			{
				_noise[i] = _noise[i] * 0.9f + _smooth[i] * 0.1f;
			}
			else
			{
				_noise[i] *= 1.004f;
			}
			float g = ((p > 1E-20f) ? (1f - over * _noise[i] / p) : 0f);
			g = Math.Max(g, Floor);
			_gain[i] = ((g > _gain[i]) ? (_gain[i] * 0.3f + g * 0.7f) : (_gain[i] * 0.75f + g * 0.25f));
		}
		for (int j = 0; j <= 256; j++)
		{
			_g2[j] = (_gain[Math.Max(j - 1, 0)] + 2f * _gain[j] + _gain[Math.Min(j + 1, 256)]) * 0.25f;
		}
		for (int l = 0; l <= 256; l++)
		{
			_re[l] *= _g2[l];
			_im[l] *= _g2[l];
		}
		for (int m = 1; m < 256; m++)
		{
			_re[512 - m] = _re[m];
			_im[512 - m] = 0f - _im[m];
		}
		_fft.Transform(_re, _im, inverse: true);
		for (int n = 0; n < 512; n++)
		{
			_accum[n] += _win[n] * _re[n] / 512f;
		}
		Array.Copy(_accum, _out, 256);
		Array.Copy(_accum, 256, _accum, 0, 512);
		Array.Clear(_accum, 512, 512);
		Array.Copy(_in, 256, _in, 0, 256);
	}
}
