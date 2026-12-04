using System;

namespace OmniDesk.Services.Audio;

internal sealed class CompressorFx : Effect
{
	private float _thr;

	private float _ratio;

	private float _knee;

	private float _makeup;

	private float _att;

	private float _rel;

	private float _envDb = -120f;

	public override void Configure(Func<string, double> p, Func<string, string> s)
	{
		_thr = (float)p("threshold");
		_ratio = (float)Math.Max(1.0, p("ratio"));
		_knee = (float)p("knee");
		_makeup = Dsp.DbToLin(p("makeup"));
		_att = Dsp.Coef(p("attack"));
		_rel = Dsp.Coef(p("release"));
	}

	public override void Process(Span<float> x)
	{
		for (int i = 0; i < x.Length; i++)
		{
			float db = (float)Dsp.LinToDb((double)Math.Abs(x[i]) + 1E-09);
			float c = ((db > _envDb) ? _att : _rel);
			_envDb = db + (_envDb - db) * c;
			float over = _envDb - _thr;
			float red;
			if (!(_knee > 0f) || !(over > (0f - _knee) / 2f) || !(over < _knee / 2f))
			{
				red = ((over > 0f) ? (over * (1f / _ratio - 1f)) : 0f);
			}
			else
			{
				red = (1f / _ratio - 1f) * (over + _knee / 2f) * (over + _knee / 2f) / (2f * _knee);
			}
			x[i] *= Dsp.DbToLin(red) * _makeup;
		}
	}
}
