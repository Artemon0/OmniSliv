using System;

namespace OmniDesk.Services.Audio;

internal sealed class EchoFx : Effect
{
	private readonly DelayLine _d = new DelayLine(Dsp.Ms(1600.0));

	private readonly Biquad _tone = new Biquad();

	private double _time;

	private float _fb;

	private float _mix;

	public override void Configure(Func<string, double> p, Func<string, string> s)
	{
		_time = p("time") * 48000.0 / 1000.0;
		_fb = (float)(p("feedback") / 100.0);
		_mix = (float)(p("mix") / 100.0);
		_tone.Set(Biquad.Kind.LowPass, p("tone"));
	}

	public override void Process(Span<float> x)
	{
		for (int i = 0; i < x.Length; i++)
		{
			float wet = _d.Read(_time);
			_d.Write(x[i] + _tone.Tick(wet) * _fb);
			x[i] += wet * _mix;
		}
	}
}
