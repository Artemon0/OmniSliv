using System;

namespace OmniDesk.Services.Audio;

internal sealed class TremoloFx : Effect
{
	private double _phase;

	private double _inc;

	private float _depth;

	public override void Configure(Func<string, double> p, Func<string, string> s)
	{
		_inc = Math.PI * 2.0 * p("rate") / 48000.0;
		_depth = (float)(p("depth") / 100.0);
	}

	public override void Process(Span<float> x)
	{
		for (int i = 0; i < x.Length; i++)
		{
			x[i] *= 1f - _depth * (float)(0.5 + 0.5 * Math.Sin(_phase));
			_phase += _inc;
			if (_phase > Math.PI * 2.0)
			{
				_phase -= Math.PI * 2.0;
			}
		}
	}
}
