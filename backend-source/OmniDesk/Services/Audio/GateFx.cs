using System;

namespace OmniDesk.Services.Audio;

internal sealed class GateFx : Effect
{
	private float _thr;

	private float _range;

	private float _env;

	private float _gain = 1f;

	private float _att;

	private float _rel;

	private float _envRel;

	private int _hold;

	private int _holdLeft;

	public override void Configure(Func<string, double> p, Func<string, string> s)
	{
		_thr = Dsp.DbToLin(p("threshold"));
		_range = Dsp.DbToLin(p("range"));
		_att = Dsp.Coef(p("attack"));
		_rel = Dsp.Coef(p("release"));
		_hold = Dsp.Ms(p("hold"));
		_envRel = Dsp.Coef(20.0);
	}

	public override void Process(Span<float> x)
	{
		for (int i = 0; i < x.Length; i++)
		{
			float a = Math.Abs(x[i]);
			_env = ((a > _env) ? a : (_env * _envRel + a * (1f - _envRel)));
			float target;
			if (_env >= _thr)
			{
				_holdLeft = _hold;
				target = 1f;
			}
			else if (_holdLeft > 0)
			{
				_holdLeft--;
				target = 1f;
			}
			else
			{
				target = _range;
			}
			float c = ((target > _gain) ? _att : _rel);
			_gain = target + (_gain - target) * c;
			x[i] *= _gain;
		}
	}
}
