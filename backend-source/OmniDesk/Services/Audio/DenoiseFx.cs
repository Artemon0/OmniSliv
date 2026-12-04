using System;

namespace OmniDesk.Services.Audio;

internal sealed class DenoiseFx : Effect
{
	private readonly SpectralDenoiser _d = new SpectralDenoiser();

	public override int Latency => 256;

	public override void Configure(Func<string, double> p, Func<string, string> s)
	{
		_d.Amount = (float)(p("amount") / 100.0);
		_d.Floor = Dsp.DbToLin(p("floor"));
	}

	public override void Process(Span<float> x)
	{
		_d.Process(x);
	}
}
