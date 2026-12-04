using System.Security.Cryptography;
using System.Text.Json.Nodes;

namespace OmniDesk.Services.Messenger;

public sealed record PeerBundle(string Id, byte[] Sign, byte[] Ikd, byte[] IkdSig, long SpkId, byte[] Spk, long PqId, byte[] Pq, long? OpkId, byte[]? Opk)
{
	public static PeerBundle Parse(string expectedId, JsonNode r)
	{
		byte[] sign = MsgCrypto.UnB64((string?)r["sign"]);
		byte[] bundle = MsgCrypto.UnB64((string?)r["bundle"]);
		byte[] sig = MsgCrypto.UnB64((string?)r["sig"]);
		if (MsgCrypto.IdOf(sign) != expectedId)
		{
			throw new CryptographicException("Ключ собеседника не соответствует его ID — возможна подмена");
		}
		if (!MsgCrypto.Verify(sign, bundle, sig))
		{
			throw new CryptographicException("Подпись ключей собеседника неверна — возможна подмена");
		}
		JsonNode b = JsonNode.Parse(bundle);
		if ((string?)b["id"] != expectedId)
		{
			throw new CryptographicException("Набор ключей выписан на другой ID");
		}
		byte[] ikd = MsgCrypto.UnB64((string?)b["ikd"]);
		byte[] ikdSig = MsgCrypto.UnB64((string?)b["ikdSig"]);
		if (!Identity.CheckDh(sign, ikd, ikdSig))
		{
			throw new CryptographicException("Ключ обмена собеседника не подписан его ключом");
		}
		JsonNode opk = r["opk"];
		return new PeerBundle(expectedId, sign, ikd, ikdSig, (long)b["spk"]["id"], MsgCrypto.UnB64((string?)b["spk"]["pub"]), (long)b["pq"]["id"], MsgCrypto.UnB64((string?)b["pq"]["pub"]), (opk == null) ? ((long?)null) : new long?((long)opk["kid"]), (opk == null) ? null : MsgCrypto.UnB64((string?)opk["pub"]));
	}
}
