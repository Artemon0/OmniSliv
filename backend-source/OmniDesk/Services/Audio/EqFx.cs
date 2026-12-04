using System;

namespace OmniDesk.Services.Audio;

internal sealed class EqFx : Effect
{
	private readonly Biquad _hp = new Biquad();

	private readonly Biquad _low = new Biquad();

	private readonly Biquad _mid = new Biquad();

	private readonly Biquad _high = new Biquad();

	private readonly Biquad _lp = new Biquad();

	private bool _useLp;

	public override void Configure(Func<string, double> p, Func<string, string> s)
	{
		_hp.Set(Biquad.Kind.HighPass, p("hp"));
		_low.Set(Biquad.Kind.LowShelf, p("lowFreq"), 0.707, p("lowGain"));
		_mid.Set(Biquad.Kind.Peak, p("midFreq"), p("midQ"), p("midGain"));
		_high.Set(Biquad.Kind.HighShelf, p("highFreq"), 0.707, p("highGain"));
		_useLp = p("lp") < 19900.0;
		_lp.Set(Biquad.Kind.LowPass, p("lp"));
	}

	public override void Process(Span<float> x)
	{
		_hp.Process(x);
		_low.Process(x);
		_mid.Process(x);
		_high.Process(x);
		if (_useLp)
		{
			_lp.Process(x);
		}
	}
}
