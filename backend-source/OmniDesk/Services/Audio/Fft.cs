using System;

namespace OmniDesk.Services.Audio;

public sealed class Fft
{
	public readonly int N;

	private readonly int[] _rev;

	private readonly float[] _cos;

	private readonly float[] _sin;

	public Fft(int n)
	{
		if ((n & (n - 1)) != 0)
		{
			throw new ArgumentException("размер БПФ — степень двойки");
		}
		N = n;
		_rev = new int[n];
		int bits = (int)Math.Log2(n);
		for (int i = 0; i < n; i++)
		{
			int r = 0;
			int x = i;
			for (int b = 0; b < bits; b++)
			{
				r = (r << 1) | (x & 1);
				x >>= 1;
			}
			_rev[i] = r;
		}
		_cos = new float[n / 2];
		_sin = new float[n / 2];
		for (int j = 0; j < n / 2; j++)
		{
			_cos[j] = (float)Math.Cos(Math.PI * 2.0 * (double)j / (double)n);
			_sin[j] = (float)Math.Sin(Math.PI * 2.0 * (double)j / (double)n);
		}
	}

	public void Transform(float[] re, float[] im, bool inverse)
	{
		int n = N;
		for (int i = 0; i < n; i++)
		{
			int j = _rev[i];
			if (j > i)
			{
				ref float reference = ref re[i];
				ref float reference2 = ref re[j];
				float num = re[j];
				float num2 = re[i];
				reference = num;
				reference2 = num2;
				reference = ref im[i];
				ref float reference3 = ref im[j];
				num2 = im[j];
				num = im[i];
				reference = num2;
				reference3 = num;
			}
		}
		float sign = (inverse ? 1f : (-1f));
		for (int size = 2; size <= n; size <<= 1)
		{
			int half = size >> 1;
			int step = n / size;
			for (int start = 0; start < n; start += size)
			{
				int k = 0;
				int t = 0;
				while (k < half)
				{
					float wr = _cos[t];
					float wi = sign * _sin[t];
					int a = start + k;
					int b = a + half;
					float xr = re[b] * wr - im[b] * wi;
					float xi = re[b] * wi + im[b] * wr;
					re[b] = re[a] - xr;
					im[b] = im[a] - xi;
					re[a] += xr;
					im[a] += xi;
					k++;
					t += step;
				}
			}
		}
	}
}
