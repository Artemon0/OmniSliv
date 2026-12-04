using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace OmniDesk.Services.Messenger;

public sealed class Session
{
	private const int MaxSkip = 2000;

	private static readonly byte[] Zero32 = new byte[32];

	public string Peer { get; set; } = "";

	public string BaseKey { get; set; } = "";

	public byte[] Ad { get; set; } = Array.Empty<byte>();

	public byte[] Rk { get; set; } = Array.Empty<byte>();

	public byte[] DhsPriv { get; set; } = Array.Empty<byte>();

	public byte[] DhsPub { get; set; } = Array.Empty<byte>();

	public byte[]? Dhr { get; set; }

	public byte[]? Cks { get; set; }

	public byte[]? Ckr { get; set; }

	public int Ns { get; set; }

	public int Nr { get; set; }

	public int Pn { get; set; }

	public Dictionary<string, byte[]> Skipped { get; set; } = new Dictionary<string, byte[]>();

	public PreHeader? Pre { get; set; }

	public long Created { get; set; }

	private static byte[] Sk(params byte[][] parts)
	{
		List<byte> ikm = new List<byte>(Enumerable.Repeat(byte.MaxValue, 32));
		foreach (byte[] p in parts)
		{
			ikm.AddRange(p);
		}
		byte[] arr = ikm.ToArray();
		byte[] sk = MsgCrypto.Hkdf(arr, Zero32, "OmniMsg-PQXDH-v1", 32);
		CryptographicOperations.ZeroMemory(arr);
		return sk;
	}

	public static Session Initiate(Identity me, PeerBundle b)
	{
		MsgCrypto.KeyPair ek = MsgCrypto.NewDh();
		byte[] dh1 = MsgCrypto.Dh(me.DhPriv, b.Spk);
		byte[] dh2 = MsgCrypto.Dh(ek.Priv, b.Ikd);
		byte[] dh3 = MsgCrypto.Dh(ek.Priv, b.Spk);
		byte[] dh4 = ((b.Opk != null) ? MsgCrypto.Dh(ek.Priv, b.Opk) : Array.Empty<byte>());
		(byte[] Ct, byte[] Ss) tuple = MsgCrypto.Encaps(b.Pq);
		byte[] ct = tuple.Ct;
		byte[] ss = tuple.Ss;
		byte[] sk = Sk(dh1, dh2, dh3, dh4, ss);
		Session session = new Session();
		session.Peer = b.Id;
		session.BaseKey = MsgCrypto.B64(ek.Pub);
		byte[] signPub = me.SignPub;
		byte[] sign = b.Sign;
		int num = 0;
		byte[] array = new byte[signPub.Length + sign.Length];
		ReadOnlySpan<byte> readOnlySpan = new ReadOnlySpan<byte>(signPub);
		readOnlySpan.CopyTo(new Span<byte>(array).Slice(num, readOnlySpan.Length));
		num += readOnlySpan.Length;
		ReadOnlySpan<byte> readOnlySpan2 = new ReadOnlySpan<byte>(sign);
		readOnlySpan2.CopyTo(new Span<byte>(array).Slice(num, readOnlySpan2.Length));
		num += readOnlySpan2.Length;
		session.Ad = array;
		session.Created = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
		session.Pre = new PreHeader
		{
			Sign = me.SignPub,
			Ikd = me.DhPub,
			IkdSig = me.DhSig,
			Ek = ek.Pub,
			Spk = b.SpkId,
			Opk = b.OpkId,
			Pq = b.PqId,
			PqCt = ct
		};
		Session s = session;
		MsgCrypto.KeyPair dhs = MsgCrypto.NewDh();
		s.DhsPriv = dhs.Priv;
		s.DhsPub = dhs.Pub;
		s.Dhr = b.Spk;
		(s.Rk, s.Cks) = KdfRk(sk, MsgCrypto.Dh(s.DhsPriv, b.Spk));
		return s;
	}

	public static Session Accept(Identity me, PreKeys pk, string peerId, PreHeader h)
	{
		if (MsgCrypto.IdOf(h.Sign) != peerId)
		{
			throw new CryptographicException("Ключ отправителя не соответствует его ID");
		}
		if (!Identity.CheckDh(h.Sign, h.Ikd, h.IkdSig))
		{
			throw new CryptographicException("Ключ обмена отправителя не подписан");
		}
		if (!pk.Spks.TryGetValue(h.Spk, out PreKeys.Entry spk))
		{
			throw new CryptographicException("Предварительный ключ устарел");
		}
		if (!pk.Pqs.TryGetValue(h.Pq, out PreKeys.Entry pq))
		{
			throw new CryptographicException("Пост-квантовый ключ устарел");
		}
		byte[] dh4 = Array.Empty<byte>();
		long? opk = h.Opk;
		if (opk.HasValue)
		{
			long opkId = opk.GetValueOrDefault();
			if (!pk.Opks.TryGetValue(opkId, out byte[] opk2))
			{
				throw new CryptographicException("Одноразовый ключ уже использован");
			}
			dh4 = MsgCrypto.Dh(opk2, h.Ek);
		}
		byte[] sk = Sk(MsgCrypto.Dh(spk.Priv, h.Ikd), MsgCrypto.Dh(me.DhPriv, h.Ek), MsgCrypto.Dh(spk.Priv, h.Ek), dh4, MsgCrypto.Decaps(pq.Priv, h.PqCt));
		Session session = new Session();
		session.Peer = peerId;
		session.BaseKey = MsgCrypto.B64(h.Ek);
		byte[] sign = h.Sign;
		byte[] signPub = me.SignPub;
		int num = 0;
		byte[] array = new byte[sign.Length + signPub.Length];
		ReadOnlySpan<byte> readOnlySpan = new ReadOnlySpan<byte>(sign);
		readOnlySpan.CopyTo(new Span<byte>(array).Slice(num, readOnlySpan.Length));
		num += readOnlySpan.Length;
		ReadOnlySpan<byte> readOnlySpan2 = new ReadOnlySpan<byte>(signPub);
		readOnlySpan2.CopyTo(new Span<byte>(array).Slice(num, readOnlySpan2.Length));
		num += readOnlySpan2.Length;
		session.Ad = array;
		session.Rk = sk;
		session.DhsPriv = spk.Priv;
		session.DhsPub = spk.Pub;
		session.Created = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
		return session;
	}

	private static (byte[] Rk, byte[] Ck) KdfRk(byte[] rk, byte[] dh)
	{
		byte[] o = MsgCrypto.Hkdf(dh, rk, "OmniMsg-RK", 64);
		return (Rk: o[..32], Ck: o[32..]);
	}

	private static (byte[] Mk, byte[] Ck) KdfCk(byte[] ck)
	{
		return (Mk: MsgCrypto.Hmac(ck, new byte[1] { 1 }), Ck: MsgCrypto.Hmac(ck, new byte[1] { 2 }));
	}

	private static byte[] HeaderBytes(byte[] dh, int pn, int n)
	{
		byte[] b = new byte[dh.Length + 8];
		dh.CopyTo(b, 0);
		BitConverter.TryWriteBytes(b.AsSpan(dh.Length), pn);
		BitConverter.TryWriteBytes(b.AsSpan(dh.Length + 4), n);
		return b;
	}

	public JsonObject Encrypt(string fromId, byte[] plain)
	{
		if (Cks == null)
		{
			throw new InvalidOperationException("Сессия ещё не готова к отправке");
		}
		(byte[] Mk, byte[] Ck) tuple = KdfCk(Cks);
		byte[] mk = tuple.Mk;
		byte[] ck = tuple.Ck;
		Cks = ck;
		byte[] hdr = HeaderBytes(DhsPub, Pn, Ns);
		byte[] plain2 = MsgCrypto.Pad(plain);
		byte[] ad = Ad;
		byte[] array = hdr;
		int num = 0;
		byte[] array2 = new byte[ad.Length + array.Length];
		ReadOnlySpan<byte> readOnlySpan = new ReadOnlySpan<byte>(ad);
		readOnlySpan.CopyTo(new Span<byte>(array2).Slice(num, readOnlySpan.Length));
		num += readOnlySpan.Length;
		ReadOnlySpan<byte> readOnlySpan2 = new ReadOnlySpan<byte>(array);
		readOnlySpan2.CopyTo(new Span<byte>(array2).Slice(num, readOnlySpan2.Length));
		num += readOnlySpan2.Length;
		byte[] c = MsgCrypto.SealWith(mk, "OmniMsg-MK", plain2, array2);
		CryptographicOperations.ZeroMemory(mk);
		JsonObject o = new JsonObject
		{
			["from"] = fromId,
			["dh"] = MsgCrypto.B64(DhsPub),
			["pn"] = Pn,
			["n"] = Ns,
			["c"] = MsgCrypto.B64(c)
		};
		if (Pre != null)
		{
			o["pre"] = JsonSerializer.SerializeToNode(Pre, MsgJson.Options);
		}
		Ns++;
		return o;
	}

	public static (Session Next, byte[] Plain) Decrypt(Session cur, JsonNode m)
	{
		Session s = cur.Clone();
		byte[] dh = MsgCrypto.UnB64((string?)m["dh"]);
		int pn = (int)m["pn"];
		int n = (int)m["n"];
		byte[] c = MsgCrypto.UnB64((string?)m["c"]);
		byte[] ad = s.Ad;
		byte[] array = HeaderBytes(dh, pn, n);
		int num = 0;
		byte[] array2 = new byte[ad.Length + array.Length];
		ReadOnlySpan<byte> readOnlySpan = new ReadOnlySpan<byte>(ad);
		readOnlySpan.CopyTo(new Span<byte>(array2).Slice(num, readOnlySpan.Length));
		num += readOnlySpan.Length;
		ReadOnlySpan<byte> readOnlySpan2 = new ReadOnlySpan<byte>(array);
		readOnlySpan2.CopyTo(new Span<byte>(array2).Slice(num, readOnlySpan2.Length));
		num += readOnlySpan2.Length;
		byte[] ad2 = array2;
		string skKey = $"{MsgCrypto.B64(dh)}:{n}";
		if (s.Skipped.Remove(skKey, out byte[] smk))
		{
			return (Next: s, Plain: MsgCrypto.Unpad(MsgCrypto.OpenWith(smk, "OmniMsg-MK", c, ad2)));
		}
		if (s.Dhr == null || !((ReadOnlySpan<byte>)s.Dhr.AsSpan()).SequenceEqual((ReadOnlySpan<byte>)dh))
		{
			s.SkipTo(pn);
			s.Pn = s.Ns;
			s.Ns = 0;
			s.Nr = 0;
			s.Dhr = dh;
			Session session = s;
			(byte[], byte[]) tuple = KdfRk(s.Rk, MsgCrypto.Dh(s.DhsPriv, dh));
			s.Rk = tuple.Item1;
			session.Ckr = tuple.Item2;
			MsgCrypto.KeyPair nd = MsgCrypto.NewDh();
			s.DhsPriv = nd.Priv;
			s.DhsPub = nd.Pub;
			(s.Rk, s.Cks) = KdfRk(s.Rk, MsgCrypto.Dh(s.DhsPriv, dh));
		}
		s.SkipTo(n);
		(byte[] Mk, byte[] Ck) tuple3 = KdfCk(s.Ckr);
		byte[] mk = tuple3.Mk;
		byte[] ck = tuple3.Ck;
		s.Ckr = ck;
		s.Nr++;
		byte[] plain = MsgCrypto.Unpad(MsgCrypto.OpenWith(mk, "OmniMsg-MK", c, ad2));
		CryptographicOperations.ZeroMemory(mk);
		s.Pre = null;
		return (Next: s, Plain: plain);
	}

	private void SkipTo(int until)
	{
		if (Ckr != null)
		{
			if (until - Nr > 2000)
			{
				throw new CryptographicException("Слишком много пропущенных сообщений");
			}
			while (Nr < until)
			{
				(byte[] Mk, byte[] Ck) tuple = KdfCk(Ckr);
				byte[] mk = tuple.Mk;
				byte[] ck = tuple.Ck;
				Ckr = ck;
				Skipped[$"{MsgCrypto.B64(Dhr)}:{Nr}"] = mk;
				Nr++;
			}
			while (Skipped.Count > 2000)
			{
				Skipped.Remove(Skipped.Keys.First());
			}
		}
	}

	public Session Clone()
	{
		return JsonSerializer.Deserialize<Session>(JsonSerializer.SerializeToUtf8Bytes(this, MsgJson.Options), MsgJson.Options);
	}
}
