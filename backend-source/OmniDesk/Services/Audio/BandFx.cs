using System;

namespace OmniDesk.Services.Audio;

internal sealed class BandFx : Effect
{
	private readonly Biquad[] _hp = new Biquad[4]
	{
		new Biquad(),
		new Biquad(),
		new Biquad(),
		new Biquad()
	};

	private readonly Biquad[] _lp = new Biquad[4]
	{
		new Biquad(),
		new Biquad(),
		new Biquad(),
		new Biquad()
	};

	private readonly Biquad _res = new Biquad();

	private int _n = 2;

	private bool _useRes;

	public override void Configure(Func<string, double> p, Func<string, string> s)
	{
		_n = (int)Math.Clamp(p("steep"), 1.0, 4.0);
		double lo = p("low");
		double hi = Math.Max(p("high"), lo * 1.2);
		Biquad[] hp = _hp;
		foreach (Biquad b in hp)
		{
			b.Set(Biquad.Kind.HighPass, lo);
		}
		Biquad[] lp = _lp;
		foreach (Biquad b2 in lp)
		{
			b2.Set(Biquad.Kind.LowPass, hi);
		}
		_useRes = p("resonance") > 0.1;
		_res.Set(Biquad.Kind.Peak, Math.Sqrt(lo * hi), 2.0, p("resonance"));
	}

	public override void Process(Span<float> x)
	{
		for (int i = 0; i < _n; i++)
		{
			_hp[i].Process(x);
			_lp[i].Process(x);
		}
		if (_useRes)
		{
			_res.Process(x);
		}
	}
}
