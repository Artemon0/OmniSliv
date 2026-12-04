using System;

namespace OmniDesk.Services.Audio;

internal sealed class LimiterFx : Effect
{
	private float _ceil;

	private float _rel;

	private float _env;

	public override void Configure(Func<string, double> p, Func<string, string> s)
	{
		_ceil = Dsp.DbToLin(p("ceiling"));
		_rel = Dsp.Coef(p("release"));
	}

	public override void Process(Span<float> x)
	{
		for (int i = 0; i < x.Length; i++)
		{
			float a = Math.Abs(x[i]);
			_env = ((a > _env) ? a : (_env * _rel + a * (1f - _rel)));
			if (_env > _ceil)
			{
				x[i] *= _ceil / _env;
			}
		}
	}
}
