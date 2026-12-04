using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace OmniDesk.Services.Messenger;

public sealed class PreKeys
{
	public sealed class Entry
	{
		public byte[] Priv { get; set; } = Array.Empty<byte>();

		public byte[] Pub { get; set; } = Array.Empty<byte>();

		public long Created { get; set; }
	}

	public long SpkId { get; set; }

	public Dictionary<long, Entry> Spks { get; set; } = new Dictionary<long, Entry>();

	public long PqId { get; set; }

	public Dictionary<long, Entry> Pqs { get; set; } = new Dictionary<long, Entry>();

	public Dictionary<long, byte[]> Opks { get; set; } = new Dictionary<long, byte[]>();

	public long NextOpk { get; set; } = 1L;

	private static long Now => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

	public bool Rotate()
	{
		bool changed = false;
		if (!Spks.TryGetValue(SpkId, out Entry cur) || Now - cur.Created > 604800)
		{
			MsgCrypto.KeyPair k = MsgCrypto.NewDh();
			SpkId = Spks.Keys.DefaultIfEmpty(0L).Max() + 1;
			Spks[SpkId] = new Entry
			{
				Priv = k.Priv,
				Pub = k.Pub,
				Created = Now
			};
			changed = true;
		}
		if (!Pqs.TryGetValue(PqId, out Entry pq) || Now - pq.Created > 604800)
		{
			MsgCrypto.KeyPair k2 = MsgCrypto.NewKem();
			PqId = Pqs.Keys.DefaultIfEmpty(0L).Max() + 1;
			Pqs[PqId] = new Entry
			{
				Priv = k2.Priv,
				Pub = k2.Pub,
				Created = Now
			};
			changed = true;
		}
		foreach (long id in (from x in Spks
			where x.Key != SpkId && Now - x.Value.Created > 3196800
			select x.Key).ToList())
		{
			Spks.Remove(id);
		}
		foreach (long id2 in (from x in Pqs
			where x.Key != PqId && Now - x.Value.Created > 3196800
			select x.Key).ToList())
		{
			Pqs.Remove(id2);
		}
		return changed;
	}

	public byte[] Bundle(Identity me)
	{
		return JsonSerializer.SerializeToUtf8Bytes(new JsonObject
		{
			["v"] = 1,
			["id"] = me.Id,
			["ikd"] = MsgCrypto.B64(me.DhPub),
			["ikdSig"] = MsgCrypto.B64(me.DhSig),
			["spk"] = new JsonObject
			{
				["id"] = SpkId,
				["pub"] = MsgCrypto.B64(Spks[SpkId].Pub)
			},
			["pq"] = new JsonObject
			{
				["id"] = PqId,
				["pub"] = MsgCrypto.B64(Pqs[PqId].Pub)
			},
			["ts"] = Now
		});
	}

	public List<(long Kid, byte[] Pub)> NewOpks(int count)
	{
		List<(long, byte[])> list = new List<(long, byte[])>();
		for (int i = 0; i < count; i++)
		{
			MsgCrypto.KeyPair k = MsgCrypto.NewDh();
			long kid = NextOpk++;
			Opks[kid] = k.Priv;
			list.Add((kid, k.Pub));
		}
		return list;
	}
}
