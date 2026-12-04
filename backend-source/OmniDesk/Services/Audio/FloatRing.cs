using System;

namespace OmniDesk.Services.Audio;

public sealed class FloatRing(int capacity)
{
	private readonly float[] _buf = new float[capacity];

	private int _r;

	private int _count;

	private readonly object _lock = new object();

	public int Count
	{
		get
		{
			lock (_lock)
			{
				return _count;
			}
		}
	}

	public void Write(ReadOnlySpan<float> src)
	{
		lock (_lock)
		{
			ReadOnlySpan<float> readOnlySpan = src;
			for (int i = 0; i < readOnlySpan.Length; i++)
			{
				float x = readOnlySpan[i];
				int w = _r + _count;
				if (w >= _buf.Length)
				{
					w -= _buf.Length;
				}
				_buf[w] = x;
				if (_count < _buf.Length)
				{
					_count++;
				}
				else if (++_r >= _buf.Length)
				{
					_r = 0;
				}
			}
		}
	}

	public int Read(Span<float> dst)
	{
		lock (_lock)
		{
			int n = Math.Min(dst.Length, _count);
			for (int i = 0; i < n; i++)
			{
				dst[i] = _buf[_r];
				if (++_r >= _buf.Length)
				{
					_r = 0;
				}
			}
			_count -= n;
			return n;
		}
	}

	public void Trim(int keep)
	{
		lock (_lock)
		{
			if (_count > keep)
			{
				int drop = _count - keep;
				_r = (_r + drop) % _buf.Length;
				_count = keep;
			}
		}
	}

	public void Clear()
	{
		lock (_lock)
		{
			_r = 0;
			_count = 0;
		}
	}
}
