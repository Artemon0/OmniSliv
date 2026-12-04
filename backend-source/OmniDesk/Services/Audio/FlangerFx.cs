using System;

namespace OmniDesk.Services.Audio;

internal sealed class FlangerFx : Effect
{
	private readonly DelayLine _d = new DelayLine(Dsp.Ms(20.0));

	private double _phase;

	private double _inc;

	private double _depth;

	private float _fb;

	private float _mix;

	private float _last;

	public override void Configure(Func<string, double> p, Func<string, string> s)
	{
		_inc = Math.PI * 2.0 * p("rate") / 48000.0;
		_depth = p("depth") * 48000.0 / 1000.0;
		_fb = (float)(p("feedback") / 100.0);
		_mix = (float)(p("mix") / 100.0);
	}

	public override void Process(Span<float> x)
	{
		for (int i = 0; i < x.Length; i++)
		{
			_d.Write(x[i] + _last * _fb);
			float wet = (_last = _d.Read(1.0 + _depth * (1.0 + Math.Sin(_phase)) * 0.5 + 8.0));
			_phase += _inc;
			if (_phase > Math.PI * 2.0)
			{
				_phase -= Math.PI * 2.0;
			}
			x[i] = x[i] * (1f - _mix * 0.5f) + wet * _mix;
		}
	}
}
