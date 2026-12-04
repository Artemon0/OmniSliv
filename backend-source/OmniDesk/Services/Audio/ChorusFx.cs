using System;

namespace OmniDesk.Services.Audio;

internal sealed class ChorusFx : Effect
{
	private readonly DelayLine _d = new DelayLine(Dsp.Ms(60.0));

	private double _phase;

	private double _inc;

	private double _depth;

	private double _delay;

	private int _voices = 2;

	private float _mix;

	public override void Configure(Func<string, double> p, Func<string, string> s)
	{
		_inc = Math.PI * 2.0 * p("rate") / 48000.0;
		_depth = p("depth") * 48000.0 / 1000.0;
		_delay = p("delay") * 48000.0 / 1000.0;
		_voices = (int)Math.Clamp(p("voices"), 1.0, 4.0);
		_mix = (float)(p("mix") / 100.0);
	}

	public override void Process(Span<float> x)
	{
		for (int i = 0; i < x.Length; i++)
		{
			_d.Write(x[i]);
			float wet = 0f;
			for (int v = 0; v < _voices; v++)
			{
				wet += _d.Read(_delay + _depth * (1.0 + Math.Sin(_phase + (double)v * (Math.PI * 2.0) / (double)_voices)) * 0.5 + (double)(v * 37));
			}
			wet /= (float)_voices;
			_phase += _inc;
			if (_phase > Math.PI * 2.0)
			{
				_phase -= Math.PI * 2.0;
			}
			x[i] = x[i] * (1f - _mix * 0.5f) + wet * _mix;
		}
	}
}
