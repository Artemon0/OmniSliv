using System;

namespace OmniDesk.Services.Audio;

internal sealed class NoiseFx : Effect
{
	private readonly Random _rng = new Random();

	private float _level;

	private float _b0;

	private float _b1;

	private float _b2;

	private float _env;

	private int _color;

	private bool _gated;

	public override void Configure(Func<string, double> p, Func<string, string> s)
	{
		_level = Dsp.DbToLin(p("level"));
		_color = (int)p("color");
		_gated = p("gated") >= 0.5;
	}

	public override void Process(Span<float> x)
	{
		for (int i = 0; i < x.Length; i++)
		{
			float a = Math.Abs(x[i]);
			_env = ((a > _env) ? (_env + (a - _env) * 0.01f) : (_env * 0.9995f));
			float w = (float)(_rng.NextDouble() * 2.0 - 1.0);
			float n;
			if (_color == 1)
			{
				_b0 = 0.99765f * _b0 + w * 0.099046f;
				_b1 = 0.963f * _b1 + w * 0.2965164f;
				_b2 = 0.57f * _b2 + w * 1.0526913f;
				n = (_b0 + _b1 + _b2 + w * 0.1848f) * 0.2f;
			}
			else if (_color != 2)
			{
				n = w;
			}
			else
			{
				n = ((_rng.NextDouble() < 0.0015) ? (w * 6f) : (w * 0.25f));
			}
			float g = (_gated ? Math.Min(1f, _env * 30f) : 1f);
			x[i] += n * _level * g;
		}
	}
}
