using System;

namespace OmniDesk.Services.Audio;

internal sealed class RingFx : Effect
{
	private double _phase;

	private double _inc;

	private float _mix;

	public override void Configure(Func<string, double> p, Func<string, string> s)
	{
		_inc = Math.PI * 2.0 * p("freq") / 48000.0;
		_mix = (float)(p("mix") / 100.0);
	}

	public override void Process(Span<float> x)
	{
		for (int i = 0; i < x.Length; i++)
		{
			float m = (float)Math.Sin(_phase);
			_phase += _inc;
			if (_phase > Math.PI * 2.0)
			{
				_phase -= Math.PI * 2.0;
			}
			x[i] = x[i] * (1f - _mix) + x[i] * m * _mix;
		}
	}
}
