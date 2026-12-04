using System;

namespace OmniDesk.Services.Audio;

public abstract class Effect
{
	public virtual int Latency => 0;

	public abstract void Process(Span<float> x);

	public abstract void Configure(Func<string, double> p, Func<string, string> s);
}
