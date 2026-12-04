using System;
using System.Collections.Generic;

namespace OmniDesk.Services.Audio;

public sealed class PhraseCutter(int pauseMs)
{
	public const int Rate = 16000;

	public const int Frame = 320;

	private readonly int _pauseFrames = Math.Clamp(pauseMs, 250, 2000) / 20;

	private readonly List<float> _speech = new List<float>();

	private readonly Queue<float[]> _preroll = new Queue<float[]>();

	private int _voiced;

	private int _silent;

	private bool _inSpeech;

	private float _noise = 0.003f;

	public float Level;

	public float[]? Push(float[] f)
	{
		double sum = 0.0;
		foreach (float v in f)
		{
			sum += (double)(v * v);
		}
		float rms = (Level = (float)Math.Sqrt(sum / (double)f.Length));
		float thr = Math.Max(0.008f, _noise * 3.2f);
		bool voiced = rms > thr;
		if (!_inSpeech && !voiced)
		{
			_noise = _noise * 0.98f + rms * 0.02f;
		}
		if (!_inSpeech)
		{
			_preroll.Enqueue(f);
			if (_preroll.Count > 12)
			{
				_preroll.Dequeue();
			}
			_voiced = (voiced ? (_voiced + 1) : 0);
			if (_voiced >= 3)
			{
				_inSpeech = true;
				_silent = 0;
				foreach (float[] p in _preroll)
				{
					_speech.AddRange(p);
				}
				_preroll.Clear();
			}
			return null;
		}
		_speech.AddRange(f);
		_silent = ((!voiced) ? (_silent + 1) : 0);
		if (_silent < _pauseFrames && _speech.Count < 192000)
		{
			return null;
		}
		float[] phrase = ((_speech.Count >= 9600) ? _speech.ToArray() : null);
		Reset();
		return phrase;
	}

	public void Reset()
	{
		_speech.Clear();
		_inSpeech = false;
		_voiced = 0;
		_silent = 0;
	}
}
