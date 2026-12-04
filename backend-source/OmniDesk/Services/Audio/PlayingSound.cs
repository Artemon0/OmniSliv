using System;

namespace OmniDesk.Services.Audio;

public sealed class PlayingSound
{
	public required string SoundId;

	public required float[] Data;

	public int Start;

	public int End;

	public float GainMic;

	public float GainMe;

	public bool ToMic;

	public bool ToMe;

	public bool Queued;

	public int PosMic;

	public int PosMe;

	public long StartedAt = Environment.TickCount64;

	public volatile bool Stopped;

	public bool Done
	{
		get
		{
			if (!Stopped)
			{
				if (!ToMic || PosMic >= End)
				{
					if (ToMe)
					{
						return PosMe >= End;
					}
					return true;
				}
				return false;
			}
			return true;
		}
	}

	public double DurationMs => (double)(End - Start) * 1000.0 / 48000.0;
}
