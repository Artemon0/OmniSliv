using System;
using System.Collections.Generic;
using System.Linq;
using OmniDesk.Core;

namespace OmniDesk.Services.Audio;

public sealed class EffectChain
{
	private readonly List<(string Type, bool On, Effect Fx)> _items = new List<(string, bool, Effect)>();

	private readonly object _lock = new object();

	public int Latency { get; private set; }

	public void Set(IReadOnlyList<ChainItem> chain)
	{
		lock (_lock)
		{
			if (chain.Count != _items.Count || !chain.Select((ChainItem chainItem) => chainItem.Type).SequenceEqual(_items.Select(((string Type, bool On, Effect Fx) tuple2) => tuple2.Type)))
			{
				foreach (var item in _items)
				{
					Effect fx = item.Fx;
					(fx as IDisposable)?.Dispose();
				}
				_items.Clear();
				foreach (ChainItem c in chain)
				{
					Effect fx2 = Effects.Create(c.Type);
					if (fx2 != null)
					{
						_items.Add((c.Type, c.On, fx2));
					}
					else
					{
						_items.Add((c.Type, false, new GainFx()));
					}
				}
			}
			for (int i = 0; i < chain.Count && i < _items.Count; i++)
			{
				var (num, str) = Effects.Reader(chain[i]);
				try
				{
					_items[i].Fx.Configure(num, str);
				}
				catch (Exception ex)
				{
					Log.Error("Эффект " + chain[i].Type, ex);
				}
				_items[i] = (_items[i].Type, chain[i].On, _items[i].Fx);
			}
			Latency = _items.Where(((string Type, bool On, Effect Fx) tuple2) => tuple2.On).Sum(((string Type, bool On, Effect Fx) tuple2) => tuple2.Fx.Latency);
		}
	}

	public void Process(Span<float> buf)
	{
		lock (_lock)
		{
			foreach (var item in _items)
			{
				bool on = item.On;
				Effect fx = item.Fx;
				if (on)
				{
					fx.Process(buf);
				}
			}
		}
	}
}
