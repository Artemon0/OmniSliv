using System;

namespace OmniDesk.Services.Audio;

internal sealed class GainFx : Effect
{
	private float _g = 1f;

	public override void Configure(Func<string, double> p, Func<string, string> s)
	{
		_g = Dsp.DbToLin(p("gain"));
	}

	public override void Process(Span<float> x)
	{
		for (int i = 0; i < x.Length; i++)
		{
			x[i] *= _g;
		}
	}
}
