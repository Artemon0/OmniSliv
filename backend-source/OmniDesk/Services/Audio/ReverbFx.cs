using System;
using System.Linq;

namespace OmniDesk.Services.Audio;

internal sealed class ReverbFx : Effect
{
	private static readonly int[] CombT = new int[8] { 1116, 1188, 1277, 1356, 1422, 1491, 1557, 1617 };

	private static readonly int[] ApT = new int[4] { 556, 441, 341, 225 };

	private readonly float[][] _comb = CombT.Select((int t) => new float[t * 48000 / 44100]).ToArray();

	private readonly int[] _ci = new int[8];

	private readonly float[] _cf = new float[8];

	private readonly float[][] _ap = ApT.Select((int t) => new float[t * 48000 / 44100]).ToArray();

	private readonly int[] _ai = new int[4];

	private readonly DelayLine _pre = new DelayLine(Dsp.Ms(210.0));

	private float _fb;

	private float _damp;

	private float _wet;

	private float _dry;

	private double _preDelay;

	public override void Configure(Func<string, double> p, Func<string, string> s)
	{
		_fb = (float)(0.7 + 0.28 * p("size") / 100.0);
		_damp = (float)(0.4 * p("damp") / 100.0);
		_wet = (float)(p("wet") / 100.0 * 3.0);
		_dry = (float)(p("dry") / 100.0);
		_preDelay = Math.Max(1.0, p("predelay") * 48000.0 / 1000.0);
	}

	public override void Process(Span<float> x)
	{
		for (int i = 0; i < x.Length; i++)
		{
			_pre.Write(x[i]);
			float input = _pre.Read(_preDelay) * 0.015f;
			float o = 0f;
			for (int c = 0; c < 8; c++)
			{
				float[] buf = _comb[c];
				float y = buf[_ci[c]];
				_cf[c] = y * (1f - _damp) + _cf[c] * _damp;
				buf[_ci[c]] = input + _cf[c] * _fb;
				if (++_ci[c] >= buf.Length)
				{
					_ci[c] = 0;
				}
				o += y;
			}
			for (int a = 0; a < 4; a++)
			{
				float[] buf2 = _ap[a];
				float b = buf2[_ai[a]];
				buf2[_ai[a]] = o + b * 0.5f;
				o = b - o;
				if (++_ai[a] >= buf2.Length)
				{
					_ai[a] = 0;
				}
			}
			x[i] = x[i] * _dry + o * _wet;
		}
	}
}
