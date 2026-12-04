using System;

namespace OmniDesk.Services.Audio;

public sealed class Biquad
{
	public enum Kind
	{
		LowPass,
		HighPass,
		BandPass,
		Peak,
		LowShelf,
		HighShelf,
		Notch
	}

	private float _b0 = 1f;

	private float _b1;

	private float _b2;

	private float _a1;

	private float _a2;

	private float _z1;

	private float _z2;

	public Biquad()
	{
	}

	public Biquad(Kind kind, double freq, double q = 0.707, double gainDb = 0.0)
	{
		Set(kind, freq, q, gainDb);
	}

	public void Set(Kind kind, double freq, double q = 0.707, double gainDb = 0.0)
	{
		freq = Math.Clamp(freq, 10.0, 23520.0);
		q = Math.Max(q, 0.05);
		double w = Math.PI * 2.0 * freq / 48000.0;
		double cs = Math.Cos(w);
		double sn = Math.Sin(w);
		double alpha = sn / (2.0 * q);
		double A = Math.Pow(10.0, gainDb / 40.0);
		double b0;
		double b1;
		double b2;
		double a0;
		double a1;
		double a2;
		switch (kind)
		{
		case Kind.LowPass:
			b0 = (1.0 - cs) / 2.0;
			b1 = 1.0 - cs;
			b2 = b0;
			a0 = 1.0 + alpha;
			a1 = -2.0 * cs;
			a2 = 1.0 - alpha;
			break;
		case Kind.HighPass:
			b0 = (1.0 + cs) / 2.0;
			b1 = 0.0 - (1.0 + cs);
			b2 = b0;
			a0 = 1.0 + alpha;
			a1 = -2.0 * cs;
			a2 = 1.0 - alpha;
			break;
		case Kind.BandPass:
			b0 = alpha;
			b1 = 0.0;
			b2 = 0.0 - alpha;
			a0 = 1.0 + alpha;
			a1 = -2.0 * cs;
			a2 = 1.0 - alpha;
			break;
		case Kind.Notch:
			b0 = 1.0;
			b1 = -2.0 * cs;
			b2 = 1.0;
			a0 = 1.0 + alpha;
			a1 = -2.0 * cs;
			a2 = 1.0 - alpha;
			break;
		case Kind.Peak:
			b0 = 1.0 + alpha * A;
			b1 = -2.0 * cs;
			b2 = 1.0 - alpha * A;
			a0 = 1.0 + alpha / A;
			a1 = -2.0 * cs;
			a2 = 1.0 - alpha / A;
			break;
		case Kind.LowShelf:
		{
			double sq2 = 2.0 * Math.Sqrt(A) * alpha;
			b0 = A * (A + 1.0 - (A - 1.0) * cs + sq2);
			b1 = 2.0 * A * (A - 1.0 - (A + 1.0) * cs);
			b2 = A * (A + 1.0 - (A - 1.0) * cs - sq2);
			a0 = A + 1.0 + (A - 1.0) * cs + sq2;
			a1 = -2.0 * (A - 1.0 + (A + 1.0) * cs);
			a2 = A + 1.0 + (A - 1.0) * cs - sq2;
			break;
		}
		default:
		{
			double sq = 2.0 * Math.Sqrt(A) * alpha;
			b0 = A * (A + 1.0 + (A - 1.0) * cs + sq);
			b1 = -2.0 * A * (A - 1.0 + (A + 1.0) * cs);
			b2 = A * (A + 1.0 + (A - 1.0) * cs - sq);
			a0 = A + 1.0 - (A - 1.0) * cs + sq;
			a1 = 2.0 * (A - 1.0 - (A + 1.0) * cs);
			a2 = A + 1.0 - (A - 1.0) * cs - sq;
			break;
		}
		}
		_b0 = (float)(b0 / a0);
		_b1 = (float)(b1 / a0);
		_b2 = (float)(b2 / a0);
		_a1 = (float)(a1 / a0);
		_a2 = (float)(a2 / a0);
	}

	public float Tick(float x)
	{
		float y = _b0 * x + _z1;
		_z1 = _b1 * x - _a1 * y + _z2;
		_z2 = _b2 * x - _a2 * y;
		return y;
	}

	public void Process(Span<float> buf)
	{
		for (int i = 0; i < buf.Length; i++)
		{
			buf[i] = Tick(buf[i]);
		}
		if (float.IsNaN(_z1) || float.IsInfinity(_z1))
		{
			_z1 = (_z2 = 0f);
		}
	}
}
