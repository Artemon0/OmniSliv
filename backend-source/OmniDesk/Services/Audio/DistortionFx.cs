using System;

namespace OmniDesk.Services.Audio;

internal sealed class DistortionFx : Effect
{
	private float _drive;

	private float _mix;

	private float _out;

	private int _mode;

	private readonly Biquad _tone = new Biquad();

	private readonly Biquad _dc = new Biquad();

	public override void Configure(Func<string, double> p, Func<string, string> s)
	{
		_drive = Dsp.DbToLin(p("drive"));
		_mode = (int)p("mode");
		_mix = (float)(p("mix") / 100.0);
		_out = Dsp.DbToLin(p("output"));
		_tone.Set(Biquad.Kind.LowPass, p("tone"));
		_dc.Set(Biquad.Kind.HighPass, 25.0);
	}

	public override void Process(Span<float> x)
	{
		for (int i = 0; i < x.Length; i++)
		{
			float d = x[i] * _drive;
			float y = _mode switch
			{
				1 => Math.Clamp(d, -1f, 1f), 
				2 => (float)MathF.Sign(d) * (1f - MathF.Exp((0f - MathF.Abs(d)) * 2f)), 
				3 => (d >= 0f) ? MathF.Tanh(d) : (MathF.Tanh(d * 0.6f) / 0.6f * 0.8f), 
				_ => MathF.Tanh(d), 
			};
			y = _dc.Tick(_tone.Tick(y)) * _out;
			x[i] = x[i] * (1f - _mix) + y * _mix;
		}
	}
}
