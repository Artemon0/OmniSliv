using System;

namespace OmniDesk.Services.Audio;

internal sealed class CrushFx : Effect
{
	private float _levels;

	private float _mix;

	private float _hold;

	private double _step;

	private double _acc;

	public override void Configure(Func<string, double> p, Func<string, string> s)
	{
		_levels = (float)Math.Pow(2.0, Math.Clamp(p("bits"), 2.0, 16.0) - 1.0);
		_step = Math.Clamp(p("rate"), 500.0, 48000.0) / 48000.0;
		_mix = (float)(p("mix") / 100.0);
	}

	public override void Process(Span<float> x)
	{
		for (int i = 0; i < x.Length; i++)
		{
			_acc += _step;
			if (_acc >= 1.0)
			{
				_acc--;
				_hold = MathF.Round(x[i] * _levels) / _levels;
			}
			x[i] = x[i] * (1f - _mix) + _hold * _mix;
		}
	}
}
