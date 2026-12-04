using System;

namespace OmniDesk.Services.Audio;

public static class Dsp
{
	public const int Rate = 48000;

	public static float DbToLin(double db)
	{
		return (float)Math.Pow(10.0, db / 20.0);
	}

	public static double LinToDb(double lin)
	{
		if (!(lin <= 1E-09))
		{
			return 20.0 * Math.Log10(lin);
		}
		return -180.0;
	}

	public static int Ms(double ms)
	{
		return Math.Max(1, (int)(ms * 48000.0 / 1000.0));
	}

	public static float Coef(double ms)
	{
		if (!(ms <= 0.0))
		{
			return (float)Math.Exp(-1.0 / (Math.Max(ms, 0.01) * 48000.0 / 1000.0));
		}
		return 0f;
	}
}
