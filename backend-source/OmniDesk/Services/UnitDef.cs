using System;

namespace OmniDesk.Services;

public sealed record UnitDef(string Category, double Factor, double Offset = 0.0, Func<double, double>? To = null, Func<double, double>? From = null)
{
	public double ToBase(double v)
	{
		if (To == null)
		{
			return v * Factor + Offset;
		}
		return To(v);
	}

	public double FromBase(double v)
	{
		if (From == null)
		{
			return (v - Offset) / Factor;
		}
		return From(v);
	}
}
