using System;

namespace OmniDesk.Services.Audio;

public sealed class DelayLine(int maxSamples)
{
	private readonly float[] _buf = new float[Math.Max(4, maxSamples + 4)];

	private int _w;

	public void Write(float x)
	{
		_buf[_w] = x;
		if (++_w >= _buf.Length)
		{
			_w = 0;
		}
	}

	public float Read(double d)
	{
		d = Math.Clamp(d, 1.0, _buf.Length - 3);
		int i = (int)d;
		float f = (float)(d - (double)i);
		int a = _w - i;
		if (a < 0)
		{
			a += _buf.Length;
		}
		int b = a - 1;
		if (b < 0)
		{
			b += _buf.Length;
		}
		return _buf[a] + (_buf[b] - _buf[a]) * f;
	}
}
