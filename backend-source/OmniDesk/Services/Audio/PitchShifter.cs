using System;

namespace OmniDesk.Services.Audio;

public sealed class PitchShifter
{
	private readonly int _n;

	private readonly int _half;

	private readonly int _hop;

	private readonly int _osamp;

	private readonly int _latency;

	private readonly Fft _fft;

	private readonly float[] _win;

	private readonly float[] _inFifo;

	private readonly float[] _outFifo;

	private readonly float[] _accum;

	private readonly float[] _re;

	private readonly float[] _im;

	private readonly float[] _cre;

	private readonly float[] _cim;

	private readonly float[] _lastPhase;

	private readonly float[] _sumPhase;

	private readonly float[] _anaMag;

	private readonly float[] _anaPhase;

	private readonly float[] _anaFreq;

	private readonly float[] _logEnv;

	private readonly float[] _synMag;

	private readonly float[] _synFreq;

	private readonly int[] _synSrc;

	private readonly int[] _owner;

	private readonly bool[] _peak;

	private readonly DelayLine _dry;

	private readonly Random _rng = new Random(7);

	private int _rover;

	private float _gainSmooth = 1f;

	public double Pitch = 1.0;

	public double Formant = 1.0;

	public double Mix = 1.0;

	public int Mode;

	public int Latency => _latency;

	public PitchShifter(int n = 1024, int osamp = 8)
	{
		_n = n;
		_half = n / 2;
		_osamp = osamp;
		_hop = n / osamp;
		_latency = n - _hop;
		_fft = new Fft(n);
		_win = new float[n];
		for (int i = 0; i < n; i++)
		{
			_win[i] = (float)(0.5 - 0.5 * Math.Cos(Math.PI * 2.0 * (double)i / (double)n));
		}
		_inFifo = new float[n];
		_outFifo = new float[n];
		_accum = new float[2 * n];
		_re = new float[n];
		_im = new float[n];
		_cre = new float[n];
		_cim = new float[n];
		_lastPhase = new float[_half + 1];
		_sumPhase = new float[_half + 1];
		_anaMag = new float[_half + 1];
		_anaPhase = new float[_half + 1];
		_anaFreq = new float[_half + 1];
		_logEnv = new float[_half + 1];
		_synMag = new float[_half + 1];
		_synFreq = new float[_half + 1];
		_synSrc = new int[_half + 1];
		_owner = new int[_half + 1];
		_peak = new bool[_half + 1];
		_dry = new DelayLine(n + 8);
		_rover = _latency;
	}

	public void Process(Span<float> buf)
	{
		float mix = (float)Math.Clamp(Mix, 0.0, 1.0);
		for (int i = 0; i < buf.Length; i++)
		{
			float x = buf[i];
			_dry.Write(x);
			_inFifo[_rover] = x;
			float wet = _outFifo[_rover - _latency];
			_rover++;
			if (_rover >= _n)
			{
				_rover = _latency;
				Frame();
			}
			buf[i] = ((mix >= 1f) ? wet : (wet * mix + _dry.Read(_latency + 1) * (1f - mix)));
		}
	}

	private static float Wrap(float p)
	{
		p %= (float)Math.PI * 2f;
		if (p > (float)Math.PI)
		{
			p -= (float)Math.PI * 2f;
		}
		else if (p < -(float)Math.PI)
		{
			p += (float)Math.PI * 2f;
		}
		return p;
	}

	private void Frame()
	{
		int n = _n;
		int half = _half;
		float expct = (float)Math.PI * 2f * (float)_hop / (float)n;
		for (int k = 0; k < n; k++)
		{
			_re[k] = _inFifo[k] * _win[k];
			_im[k] = 0f;
		}
		_fft.Transform(_re, _im, inverse: false);
		float eIn = 0f;
		for (int i = 0; i <= half; i++)
		{
			float re = _re[i];
			float im = _im[i];
			float mag = MathF.Sqrt(re * re + im * im);
			float ph = MathF.Atan2(im, re);
			float d = Wrap(ph - _lastPhase[i] - (float)i * expct);
			_lastPhase[i] = ph;
			_anaMag[i] = mag;
			_anaPhase[i] = ph;
			_anaFreq[i] = (float)i + d * (float)_osamp / ((float)Math.PI * 2f);
			eIn += mag * mag;
		}
		for (int j = 0; j <= half; j++)
		{
			float l = MathF.Log(_anaMag[j] + 1E-06f);
			_cre[j] = l;
			_cim[j] = 0f;
			if (j > 0 && j < half)
			{
				_cre[n - j] = l;
				_cim[n - j] = 0f;
			}
		}
		_fft.Transform(_cre, _cim, inverse: true);
		int lifter = Math.Min(38, half - 1);
		for (int q = 0; q < n; q++)
		{
			int qq = ((q <= half) ? q : (n - q));
			float w;
			if (qq < lifter)
			{
				w = 1f;
			}
			else
			{
				w = ((qq < lifter + 6) ? (0.5f + 0.5f * MathF.Cos((float)Math.PI * (float)(qq - lifter) / 6f)) : 0f);
			}
			_cre[q] *= w / (float)n;
			_cim[q] = 0f;
		}
		_fft.Transform(_cre, _cim, inverse: false);
		for (int m = 0; m <= half; m++)
		{
			_logEnv[m] = _cre[m];
		}
		Array.Clear(_synMag);
		Array.Clear(_synFreq);
		Array.Fill(_synSrc, -1);
		float pitch = (float)Math.Clamp(Pitch, 0.25, 4.0);
		bool robot = Mode == 1;
		bool whisper = Mode == 2;
		float shift = ((robot | whisper) ? 1f : pitch);
		for (int num = 0; num <= half; num++)
		{
			int j2 = (int)((float)num * shift + 0.5f);
			if (j2 > half)
			{
				break;
			}
			float exc = _anaMag[num] / MathF.Exp(_logEnv[num]);
			if (_synSrc[j2] < 0 || exc > _synMag[j2])
			{
				_synSrc[j2] = num;
				_synFreq[j2] = _anaFreq[num] * shift;
			}
			_synMag[j2] += exc;
		}
		float fr = (float)Math.Clamp(Formant, 0.4, 2.5);
		float eOut = 0f;
		for (int num2 = 0; num2 <= half; num2++)
		{
			if (_synMag[num2] != 0f)
			{
				float src = (float)num2 / fr;
				float le;
				if (src >= (float)half)
				{
					le = _logEnv[half] - (src - (float)half) * 0.02f;
				}
				else
				{
					int i2 = (int)src;
					float t = src - (float)i2;
					le = _logEnv[i2] + (_logEnv[Math.Min(i2 + 1, half)] - _logEnv[i2]) * t;
				}
				_synMag[num2] *= MathF.Exp(le);
				eOut += _synMag[num2] * _synMag[num2];
			}
		}
		float g = ((eOut > 1E-12f) ? MathF.Sqrt(eIn / eOut) : 1f);
		g = Math.Clamp(g, 0.25f, 4f);
		_gainSmooth += (g - _gainSmooth) * 0.5f;
		if (robot)
		{
			for (int num3 = 0; num3 <= half; num3++)
			{
				_sumPhase[num3] = (((num3 & 1) == 0) ? 0f : ((float)Math.PI));
			}
		}
		else if (whisper)
		{
			for (int num4 = 0; num4 <= half; num4++)
			{
				_sumPhase[num4] = (float)(_rng.NextDouble() * (Math.PI * 2.0));
			}
		}
		else
		{
			for (int num5 = 0; num5 <= half; num5++)
			{
				float m2 = _synMag[num5];
				_peak[num5] = m2 > 0f && (num5 < 1 || m2 >= _synMag[num5 - 1]) && (num5 < 2 || m2 >= _synMag[num5 - 2]) && (num5 + 1 > half || m2 > _synMag[num5 + 1]) && (num5 + 2 > half || m2 > _synMag[num5 + 2]);
			}
			int last = -1;
			for (int num6 = 0; num6 <= half; num6++)
			{
				if (_peak[num6])
				{
					last = num6;
				}
				_owner[num6] = last;
			}
			int next = -1;
			for (int k2 = half; k2 >= 0; k2--)
			{
				if (_peak[k2])
				{
					next = k2;
				}
				int prev = _owner[k2];
				if (prev < 0)
				{
					_owner[k2] = next;
				}
				else if (next >= 0 && next != prev && next - k2 < k2 - prev)
				{
					_owner[k2] = next;
				}
			}
			for (int num7 = 0; num7 <= half; num7++)
			{
				if (_peak[num7])
				{
					_sumPhase[num7] = Wrap(_sumPhase[num7] + (float)Math.PI * 2f * _synFreq[num7] / (float)_osamp);
				}
			}
			for (int num8 = 0; num8 <= half; num8++)
			{
				if (!_peak[num8] && _synMag[num8] != 0f)
				{
					int p = _owner[num8];
					if (p < 0 || _synSrc[num8] < 0 || _synSrc[p] < 0)
					{
						_sumPhase[num8] = Wrap(_sumPhase[num8] + (float)Math.PI * 2f * _synFreq[num8] / (float)_osamp);
					}
					else
					{
						_sumPhase[num8] = Wrap(_sumPhase[p] + (_anaPhase[_synSrc[num8]] - _anaPhase[_synSrc[p]]));
					}
				}
			}
		}
		for (int num9 = 0; num9 <= half; num9++)
		{
			float m3 = _synMag[num9] * _gainSmooth;
			float ph2 = _sumPhase[num9];
			_re[num9] = m3 * MathF.Cos(ph2);
			_im[num9] = m3 * MathF.Sin(ph2);
		}
		_im[0] = 0f;
		_im[half] = 0f;
		for (int num10 = 1; num10 < half; num10++)
		{
			_re[n - num10] = _re[num10];
			_im[n - num10] = 0f - _im[num10];
		}
		_fft.Transform(_re, _im, inverse: true);
		float scale = 1f / ((float)(n * _osamp) * 3f / 8f);
		for (int num11 = 0; num11 < n; num11++)
		{
			_accum[num11] += _win[num11] * _re[num11] * scale;
		}
		Array.Copy(_accum, _outFifo, _hop);
		Array.Copy(_accum, _hop, _accum, 0, n);
		Array.Clear(_accum, n, n);
		Array.Copy(_inFifo, _hop, _inFifo, 0, _latency);
	}
}
