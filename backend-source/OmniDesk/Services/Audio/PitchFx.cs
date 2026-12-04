using System;

namespace OmniDesk.Services.Audio;

internal sealed class PitchFx : Effect
{
	private PitchShifter _ps = new PitchShifter();

	private int _quality = 1;

	public override int Latency => _ps.Latency;

	public override void Configure(Func<string, double> p, Func<string, string> s)
	{
		int q = (int)Math.Clamp(p("quality"), 0.0, 2.0);
		if (q != _quality)
		{
			_quality = q;
			_ps = q switch
			{
				0 => new PitchShifter(1024, 4), 
				2 => new PitchShifter(2048), 
				_ => new PitchShifter(), 
			};
		}
		_ps.Pitch = Math.Pow(2.0, p("semitones") / 12.0);
		_ps.Formant = Math.Pow(2.0, p("formant") / 12.0);
		_ps.Mode = (int)p("mode");
		_ps.Mix = p("mix") / 100.0;
	}

	public override void Process(Span<float> x)
	{
		_ps.Process(x);
	}
}
