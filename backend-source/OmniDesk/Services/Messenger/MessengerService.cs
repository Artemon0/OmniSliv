using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using OmniDesk.Core;

namespace OmniDesk.Services.Messenger;

public sealed class MessengerService(EventHub hub, AppPaths paths, SecretStore secrets) : IHostedService
{
	private sealed class CallState
	{
		public string Id = "";

		public string Peer = "";

		public bool Outgoing;

		public bool Video;

		public string Phase = "calling";

		public long Started;

		public long Answered;

		public long Connected;

		public long LastPing;

		public bool PeerRinging;

		public bool OfferSent;

		public JsonObject? Offer;

		public readonly List<JsonNode> Ice = new List<JsonNode>();

		public string? Quality;
	}

	private sealed record RoomInfo(string Id, string Title, string Kind, string About, bool CanPost, List<long>? Pins = null, long RVer = 0L, bool CanPin = false);

	public sealed class RoomPerson
	{
		public string Name { get; set; } = "";

		public string? Avatar { get; set; }

		public long? Num { get; set; }

		public bool Admin { get; set; }

		public long Fetched { get; set; }
	}

	private sealed class RelayError(string message, int status) : Exception(message)
	{
		public int Status { get; } = status;
	}

	private const int RingMs = 45000;

	private const int ConnectMs = 30000;

	private const int WindowGoneMs = 20000;

	private CallState? _call;

	private JsonObject? _turnCache;

	private DateTime _turnExp;

	private const long OnlineWindowMs = 150000L;

	private readonly Dictionary<string, long> _onlineUntil = new Dictionary<string, long>();

	private Timer? _presenceTimer;

	private long _contactsSavedAt;

	public const long MaxRoomFile = 5242880L;

	private List<RoomInfo> _rooms = new List<RoomInfo>();

	private bool _roomAdmin;

	private Dictionary<string, RoomPerson>? _people;

	private readonly HashSet<string> _peopleLoading = new HashSet<string>();

	private DateTime _roomsSynced;

	private int _roomsSyncing;

	private const int MaxText = 16000;

	private const long MaxFile = 5242880L;

	private const long AutoDownload = 26214400L;

	private readonly MsgVault _vault = new MsgVault(paths.Sub("messenger"));

	private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);

	private readonly SemaphoreSlim _flushLock = new SemaphoreSlim(1, 1);

	private readonly HttpClient _http = OmniServer.CreateClient(TimeSpan.FromMinutes(5L));

	private Identity? _me;

	private PreKeys _pk = new PreKeys();

	private MsgProfile _profile = new MsgProfile();

	private MsgConfig _cfg = new MsgConfig();

	private Dictionary<string, MsgContact> _contacts = new Dictionary<string, MsgContact>();

	private Dictionary<string, MsgGroup> _groups = new Dictionary<string, MsgGroup>();

	private Dictionary<string, MsgChat> _chats = new Dictionary<string, MsgChat>();

	private List<OutItem> _outbox = new List<OutItem>();

	private Dictionary<string, long> _exp = new Dictionary<string, long>();

	private string? _token;

	private DateTime _tokenExp;

	private CancellationTokenSource? _netCts;

	private Timer? _timer;

	private volatile bool _online;

	private string? _netError;

	private string? _broken;

	private readonly Dictionary<string, DateTime> _typingSent = new Dictionary<string, DateTime>();

	private Task? _opening;

	private volatile bool _flushAgain;

	private Dictionary<string, RoomPerson> People
	{
		get
		{
			Dictionary<string, RoomPerson> dictionary = _people;
			if (dictionary == null)
			{
				Dictionary<string, RoomPerson>? obj = _vault.Get<Dictionary<string, RoomPerson>>("rpeople") ?? new Dictionary<string, RoomPerson>();
				Dictionary<string, RoomPerson> dictionary2 = obj;
				_people = obj;
				dictionary = dictionary2;
			}
			return dictionary;
		}
	}

	private string Base => _cfg.Server.TrimEnd('/');

	private static long Now => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

	private static long NowMs => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

	private object? CallDto(CallState? c)
	{
		if (c == null)
		{
			return null;
		}
		MsgContact ct = _contacts.GetValueOrDefault(c.Peer);
		return new
		{
			id = c.Id,
			peer = c.Peer,
			chat = "u_" + c.Peer,
			title = ((ct != null) ? DisplayName(ct) : MsgCrypto.PrettyId(c.Peer).Substring(0, 9)),
			avatar = ct?.Avatar,
			verified = (ct?.Verified ?? false),
			outgoing = c.Outgoing,
			video = c.Video,
			phase = c.Phase,
			started = c.Started,
			answered = c.Answered,
			connected = c.Connected,
			peerRinging = c.PeerRinging,
			offer = (c.Outgoing ? null : c.Offer),
			ice = c.Ice,
			now = NowMs
		};
	}

	private void PublishCall(string ev, object? extra = null)
	{
		hub.Publish("msg.call", new
		{
			ev = ev,
			call = CallDto(_call),
			extra = extra
		});
	}

	public async Task<object> CallGet()
	{
		await _gate.WaitAsync();
		try
		{
			return new
			{
				call = CallDto(_call)
			};
		}
		finally
		{
			_gate.Release();
		}
	}

	public async Task<object> CallTurn()
	{
		if (_turnCache == null || _turnExp < DateTime.UtcNow)
		{
			JsonNode r;
			try
			{
				r = await Api(HttpMethod.Get, "/v1/turn", null, CancellationToken.None);
			}
			catch (RelayError relayError)
			{
				throw new ApiException((relayError.Status == 503) ? "На сервере мессенджера звонки пока не включены" : relayError.Message);
			}
			catch (HttpRequestException)
			{
				throw new ApiException("Нет связи с сервером мессенджера");
			}
			JsonArray obj = r?["urls"] as JsonArray;
			List<string> urls = ((obj != null) ? (from u in obj.Select((JsonNode x) => (string?)x).OfType<string>()
				where u.StartsWith("turn:") || u.StartsWith("turns:")
				select u).ToList() : null) ?? new List<string>();
			if (urls.Count == 0)
			{
				throw new ApiException("Сервер не выдал адрес для звонков");
			}
			_turnCache = new JsonObject { ["iceServers"] = new JsonArray((JsonNode)new JsonObject
			{
				["urls"] = new JsonArray(((IEnumerable<string>)urls).Select((Func<string, JsonNode>)((string u) => u)).ToArray()),
				["username"] = (string?)r["username"],
				["credential"] = (string?)r["credential"]
			}) };
			_turnExp = DateTime.UtcNow.AddSeconds(Math.Max(600L, (((long?)r["ttl"]) ?? 3600) - 3600));
		}
		return _turnCache;
	}

	public async Task<object> CallStart(string peer, bool video)
	{
		await _gate.WaitAsync();
		try
		{
			RequireOpen();
			if (_call != null)
			{
				throw new ApiException((_call.Peer == peer) ? "Звонок уже идёт" : "Сначала завершите текущий звонок");
			}
			if (!_contacts.TryGetValue(peer, out MsgContact c) || c.State != "contact")
			{
				throw new ApiException("Позвонить можно только контакту");
			}
			if (!_online)
			{
				throw new ApiException("Нет связи с сервером мессенджера");
			}
			_call = new CallState
			{
				Id = Convert.ToHexString(MsgCrypto.Random(16)).ToLowerInvariant(),
				Peer = peer,
				Outgoing = true,
				Video = video,
				Phase = "calling",
				Started = NowMs,
				LastPing = NowMs
			};
			PublishCall("open");
			return new
			{
				call = CallDto(_call)
			};
		}
		finally
		{
			_gate.Release();
		}
	}

	public async Task<object> CallSignal(string cid, string op, JsonNode b)
	{
		await _gate.WaitAsync();
		try
		{
			CallState c = _call;
			if (c == null || c.Id != cid)
			{
				throw new ApiException("Звонок уже завершён", 409);
			}
			JsonObject body = new JsonObject
			{
				["cid"] = cid,
				["op"] = op
			};
			switch (op)
			{
			case "offer":
				if (c.Outgoing)
				{
					body["sdp"] = Clip((string?)b["sdp"], 60000);
					body["video"] = c.Video;
					body["ts"] = NowMs;
					c.OfferSent = true;
					break;
				}
				goto default;
			case "answer":
				if (!c.Outgoing && c.Answered > 0)
				{
					body["sdp"] = Clip((string?)b["sdp"], 60000);
					break;
				}
				goto default;
			case "sdp":
				body["type"] = (((string?)b["type"] == "answer") ? "answer" : "offer");
				body["sdp"] = Clip((string?)b["sdp"], 60000);
				break;
			case "ice":
			{
				JsonArray obj = b["c"] as JsonArray;
				body["c"] = new JsonArray(((obj != null) ? (from x in obj.Take(30).Select((Func<JsonNode, JsonNode>)((JsonNode x) => CleanCandidate(x)))
					where x != null
					select x).ToArray() : null) ?? Array.Empty<JsonNode>());
				break;
			}
			default:
				throw new ApiException("Неверный сигнал");
			}
			if (b["fp"] is JsonValue fp)
			{
				body["fp"] = Clip((string?)(JsonNode?)fp, 200);
			}
			Queue(c.Peer, Payload("call", null, body), null, null, ephemeral: true);
		}
		finally
		{
			_gate.Release();
		}
		Flush();
		return new
		{
			ok = true
		};
	}

	private static JsonObject? CleanCandidate(JsonNode? x)
	{
		string cand = (string?)x?["candidate"];
		if (cand == null || cand.Length > 500 || !cand.Contains(" typ relay"))
		{
			return null;
		}
		cand = Regex.Replace(cand, " raddr \\S+ rport \\d+", " raddr 0.0.0.0 rport 0");
		return new JsonObject
		{
			["candidate"] = cand,
			["sdpMid"] = Clip((string?)x["sdpMid"], 16),
			["sdpMLineIndex"] = ((int?)x["sdpMLineIndex"]).GetValueOrDefault()
		};
	}

	public async Task<object> CallAccept(string cid)
	{
		await _gate.WaitAsync();
		try
		{
			CallState c = _call;
			if (c == null || c.Id != cid || c.Outgoing)
			{
				throw new ApiException("Звонок уже завершён", 409);
			}
			if (c.Answered == 0L)
			{
				c.Answered = NowMs;
				c.Phase = "connecting";
				c.LastPing = NowMs;
			}
			PublishCall("state");
			return new
			{
				call = CallDto(c)
			};
		}
		finally
		{
			_gate.Release();
		}
	}

	public async Task<object> CallPing(string cid, bool connected, string? quality)
	{
		await _gate.WaitAsync();
		try
		{
			CallState c = _call;
			if (c == null || c.Id != cid)
			{
				return new
				{
					ended = true
				};
			}
			c.LastPing = NowMs;
			bool flag;
			switch (quality)
			{
			case "good":
			case "fair":
			case "poor":
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (flag)
			{
				c.Quality = quality;
			}
			if (connected && c.Connected == 0L && (c.Answered > 0 || c.Outgoing))
			{
				c.Connected = NowMs;
				if (c.Answered == 0L)
				{
					c.Answered = c.Connected;
				}
				c.Phase = "active";
				PublishCall("state");
			}
			return new
			{
				ended = false
			};
		}
		finally
		{
			_gate.Release();
		}
	}

	public async Task<object> CallEnd(string cid, string? reason)
	{
		await _gate.WaitAsync();
		try
		{
			if (_call == null || _call.Id != cid)
			{
				return new
				{
					ok = true
				};
			}
			bool flag;
			switch (reason)
			{
			case "decline":
			case "failed":
			case "mismatch":
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			string r = (flag ? reason : "hangup");
			EndCallLocked(r, send: true, byPeer: false);
		}
		finally
		{
			_gate.Release();
		}
		Flush();
		return new
		{
			ok = true
		};
	}

	private void OnCall(string from, MsgContact contact, JsonNode p)
	{
		string cid = CleanId((string?)p["cid"]);
		string op = (string?)p["op"];
		if (cid == null || op == null)
		{
			return;
		}
		CallState c = _call;
		bool mine = c != null && c.Id == cid && c.Peer == from;
		switch (op)
		{
		case "offer":
		{
			if (mine)
			{
				break;
			}
			long ts = ((long?)p["ts"]).GetValueOrDefault();
			bool video = p["video"]?.GetValue<bool>() ?? false;
			if (contact.State != "contact")
			{
				Queue(from, Payload("call", null, new JsonObject
				{
					["cid"] = cid,
					["op"] = "end",
					["reason"] = "denied"
				}), null, null, ephemeral: true);
			}
			else
			{
				if (_vault.GetMsg<Msg>("u_" + from, cid) != null)
				{
					break;
				}
				if (ts < NowMs - 45000 + 5000 || ts > NowMs + 300000)
				{
					LogCall(new CallState
					{
						Id = cid,
						Peer = from,
						Outgoing = false,
						Video = video,
						Started = Math.Min(ts, NowMs)
					}, "missed", 0L);
					break;
				}
				if (c != null)
				{
					Queue(from, Payload("call", null, new JsonObject
					{
						["cid"] = cid,
						["op"] = "end",
						["reason"] = "busy"
					}), null, null, ephemeral: true);
					LogCall(new CallState
					{
						Id = cid,
						Peer = from,
						Outgoing = false,
						Video = video,
						Started = NowMs
					}, "missed", 0L);
					break;
				}
				_call = new CallState
				{
					Id = cid,
					Peer = from,
					Outgoing = false,
					Video = video,
					Phase = "ringing",
					Started = NowMs,
					Offer = new JsonObject
					{
						["sdp"] = Clip((string?)p["sdp"], 60000),
						["fp"] = Clip((string?)p["fp"], 200)
					}
				};
				Queue(from, Payload("call", null, new JsonObject
				{
					["cid"] = cid,
					["op"] = "ring"
				}), null, null, ephemeral: true);
				Flush();
				PublishCall("open");
				if (_cfg.Notify != "off")
				{
					bool anon = _cfg.Notify == "none";
					string who = DisplayName(contact);
					hub.Notify(anon ? "Мессенджер" : who, video ? "Входящий видеозвонок" : "Входящий звонок", "messenger", "info", new
					{
						chat = "u_" + from,
						im = true,
						call = true,
						inApp = false,
						name = (anon ? null : who),
						avatar = (anon ? null : contact.Avatar),
						seed = (anon ? null : contact.Id)
					});
				}
			}
			break;
		}
		case "ring":
			if (mine && c.Outgoing && !c.PeerRinging)
			{
				c.PeerRinging = true;
				PublishCall("state");
			}
			break;
		case "answer":
			if (mine && c.Outgoing && c.Answered <= 0)
			{
				c.Answered = NowMs;
				c.Phase = "connecting";
				PublishCall("signal", new
				{
					op = op,
					sdp = (string?)p["sdp"],
					fp = (string?)p["fp"]
				});
				PublishCall("state");
			}
			break;
		case "ice":
		{
			if (!mine)
			{
				break;
			}
			JsonArray obj = p["c"] as JsonArray;
			List<JsonObject> list = ((obj != null) ? obj.Take(30).Select(CleanCandidate).OfType<JsonObject>()
				.ToList() : null) ?? new List<JsonObject>();
			if (list.Count == 0)
			{
				break;
			}
			if (c.Ice.Count < 200)
			{
				c.Ice.AddRange(list.Select((JsonObject x) => x.DeepClone()));
			}
			PublishCall("signal", new
			{
				op = op,
				c = list
			});
			break;
		}
		case "sdp":
			if (mine)
			{
				PublishCall("signal", new
				{
					op = op,
					type = (((string?)p["type"] == "answer") ? "answer" : "offer"),
					sdp = (string?)p["sdp"]
				});
			}
			break;
		case "end":
			if (mine)
			{
				string r = (string?)p["reason"];
				bool flag;
				switch (r)
				{
				case "decline":
				case "busy":
				case "timeout":
				case "denied":
				case "failed":
				case "mismatch":
					flag = true;
					break;
				default:
					flag = false;
					break;
				}
				EndCallLocked(flag ? r : "hangup", send: false, byPeer: true);
			}
			break;
		}
	}

	private void EndCallLocked(string reason, bool send, bool byPeer)
	{
		CallState c = _call;
		if (c == null)
		{
			return;
		}
		_call = null;
		if (send)
		{
			Queue(c.Peer, Payload("call", null, new JsonObject
			{
				["cid"] = c.Id,
				["op"] = "end",
				["reason"] = reason
			}), null, null, ephemeral: true);
		}
		long dur = 0L;
		string result;
		if (c.Connected > 0)
		{
			result = "ok";
			dur = Math.Max(0L, (NowMs - c.Connected) / 1000);
		}
		else if (c.Outgoing)
		{
			string text;
			switch (reason)
			{
			case "busy":
				text = "busy";
				break;
			case "decline":
				text = "declined";
				break;
			case "timeout":
				text = "noanswer";
				break;
			case "denied":
				text = "denied";
				break;
			case "failed":
			case "mismatch":
				text = "failed";
				break;
			default:
				text = ((c.Answered > 0) ? "failed" : "cancelled");
				break;
			}
			result = text;
		}
		else if (c.Answered > 0)
		{
			result = "failed";
		}
		else
		{
			result = ((byPeer || reason == "timeout") ? "missed" : "declined");
		}
		if (reason == "mismatch")
		{
			result = "mismatch";
		}
		LogCall(c, result, dur);
		hub.Publish("msg.call", new
		{
			ev = "ended",
			call = (object)null,
			extra = new
			{
				cid = c.Id,
				reason = reason,
				result = result,
				byPeer = byPeer
			}
		});
	}

	private void LogCall(CallState c, string result, long dur)
	{
		string chat = "u_" + c.Peer;
		if (_vault.GetMsg<Msg>(chat, c.Id) == null)
		{
			MsgChat meta = Chat(chat);
			bool missed = result == "missed";
			Msg m = new Msg
			{
				Id = c.Id,
				Chat = chat,
				From = (c.Outgoing ? "" : c.Peer),
				Ts = ((c.Started > 0) ? c.Started : NowMs),
				Status = (missed ? "new" : (c.Outgoing ? "sent" : "read")),
				Kind = "call",
				Call = new MsgCall
				{
					Dir = (c.Outgoing ? "out" : "in"),
					Video = c.Video,
					Dur = dur,
					Result = result
				},
				Expires = ((meta.Ttl > 0) ? (NowMs + (long)meta.Ttl * 1000L) : 0)
			};
			m.Text = CallText(m.Call);
			_vault.PutMsg(chat, m.Id, m);
			if (m.Expires > 0)
			{
				_exp[chat + "|" + m.Id] = m.Expires;
				_vault.Put("exp", _exp);
			}
			if (missed)
			{
				meta.Unread++;
			}
			meta.LastText = "\ud83d\udcde " + m.Text;
			meta.LastTs = Math.Max(meta.LastTs, m.Ts);
			SaveChats();
			hub.Publish("msg.message", new
			{
				chat = chat,
				message = m
			});
			hub.Publish("msg.chats");
			if (missed && _cfg.Notify != "off" && _contacts.TryGetValue(c.Peer, out MsgContact ct))
			{
				bool anon = _cfg.Notify == "none";
				hub.Notify(anon ? "Мессенджер" : DisplayName(ct), c.Video ? "Пропущенный видеозвонок" : "Пропущенный звонок", "messenger", "info", new
				{
					chat = chat,
					im = true,
					inApp = _cfg.InApp,
					name = (anon ? null : DisplayName(ct)),
					avatar = (anon ? null : ct.Avatar),
					seed = (anon ? null : ct.Id)
				});
			}
		}
	}

	private static string CallText(MsgCall k)
	{
		string what = (k.Video ? "видеозвонок" : "звонок");
		return k.Result switch
		{
			"ok" => $"{((k.Dir == "out") ? "Исходящий" : "Входящий")} {what}, {DurText(k.Dur)}", 
			"missed" => "Пропущенный " + what, 
			"declined" => (k.Dir == "out") ? ("Собеседник отклонил " + what) : ("Отклонённый " + what), 
			"busy" => "Собеседник занят", 
			"noanswer" => "Нет ответа", 
			"cancelled" => "Отменённый " + what, 
			"denied" => "Собеседник не принимает звонки от вас", 
			"mismatch" => "Звонок прерван: ключи шифрования не совпали", 
			_ => "Не удалось соединиться", 
		};
	}

	private static string DurText(long s)
	{
		if (s >= 3600)
		{
			return $"{s / 3600}:{s / 60 % 60:00}:{s % 60:00}";
		}
		return $"{s / 60}:{s % 60:00}";
	}

	private async Task CallTick()
	{
		if (_call == null)
		{
			return;
		}
		bool flush = false;
		await _gate.WaitAsync();
		try
		{
			CallState c = _call;
			if (c == null)
			{
				return;
			}
			long now = NowMs;
			if (!_vault.Unlocked)
			{
				_call = null;
				hub.Publish("msg.call", new
				{
					ev = "ended",
					call = (object)null,
					extra = new
					{
						cid = c.Id,
						reason = "locked"
					}
				});
				return;
			}
			if (c.Answered == 0L && now - c.Started > 45000)
			{
				EndCallLocked("timeout", send: true, byPeer: false);
				flush = true;
			}
			else if (c.Answered > 0 && c.Connected == 0L && now - c.Answered > 30000)
			{
				EndCallLocked("failed", send: true, byPeer: false);
				flush = true;
			}
			else if (c.Phase != "ringing" && c.LastPing > 0 && now - c.LastPing > 20000)
			{
				EndCallLocked("failed", send: true, byPeer: false);
				flush = true;
			}
		}
		finally
		{
			_gate.Release();
		}
		if (flush)
		{
			Flush();
		}
	}

	private static string? CleanEmoji(string? e)
	{
		if (e != null)
		{
			int length = e.Length;
			if (length > 0 && length <= 16 && !e.Any(char.IsLetterOrDigit) && !e.Any(char.IsWhiteSpace) && !e.Any(char.IsControl))
			{
				return e;
			}
		}
		return null;
	}

	public async Task<object> React(string chat, string id, string emoji, bool on)
	{
		string e = CleanEmoji(emoji) ?? throw new ApiException("Неверная реакция");
		if (IsRoom(chat))
		{
			return await ReactRoom(chat, id, e, on);
		}
		await _gate.WaitAsync();
		Msg m;
		try
		{
			RequireOpen();
			m = _vault.GetMsg<Msg>(chat, id) ?? throw new ApiException("Сообщение не найдено", 404);
			if (m.Kind != "msg")
			{
				throw new ApiException("На служебные сообщения реакции не ставятся");
			}
			ApplyReaction(m, "", e, on);
			_vault.PutMsg(chat, id, m);
			object obj;
			if (!chat.StartsWith("g_"))
			{
				obj = null;
			}
			else
			{
				obj = chat.Substring(2, chat.Length - 2);
			}
			string gid = (string)obj;
			foreach (string r in Recipients(chat))
			{
				Queue(r, Payload("react", gid, new JsonObject
				{
					["id"] = id,
					["e"] = e,
					["on"] = on
				}));
			}
		}
		finally
		{
			_gate.Release();
		}
		hub.Publish("msg.update", new
		{
			chat = chat,
			message = m
		});
		Flush();
		return m;
	}

	private static void ApplyReaction(Msg m, string who, string e, bool on)
	{
		if (m.Reactions == null)
		{
			Dictionary<string, List<string>> dictionary = (m.Reactions = new Dictionary<string, List<string>>());
		}
		foreach (List<string> list in m.Reactions.Values)
		{
			list.Remove(who);
		}
		if (on)
		{
			if (!m.Reactions.TryGetValue(e, out List<string> l))
			{
				l = (m.Reactions[e] = new List<string>());
			}
			l.Add(who);
		}
		foreach (string k in (from kv in m.Reactions
			where kv.Value.Count == 0
			select kv.Key).ToList())
		{
			m.Reactions.Remove(k);
		}
		if (m.Reactions.Count == 0)
		{
			m.Reactions = null;
		}
	}

	private void OnReact(string chat, string from, JsonNode p)
	{
		string id = CleanId((string?)p["id"]);
		string e = CleanEmoji((string?)p["e"]);
		if (id == null || e == null)
		{
			return;
		}
		Msg m = _vault.GetMsg<Msg>(chat, id);
		if (m != null && !(m.Kind != "msg"))
		{
			Dictionary<string, List<string>> reactions = m.Reactions;
			if (reactions == null || reactions.Count < 20 || m.Reactions.ContainsKey(e))
			{
				ApplyReaction(m, from, e, p["on"]?.GetValue<bool>() ?? true);
				_vault.PutMsg(chat, id, m);
				hub.Publish("msg.update", new
				{
					chat = chat,
					message = m
				});
			}
		}
	}

	public async Task<object> PinMessage(string chat, string id, bool on)
	{
		if (IsRoom(chat))
		{
			return await PinRoom(chat, id, on);
		}
		await _gate.WaitAsync();
		try
		{
			RequireOpen();
			Msg m = _vault.GetMsg<Msg>(chat, id) ?? throw new ApiException("Сообщение не найдено", 404);
			SetPin(Chat(chat), m.Id, on);
			SaveChats();
			AddSys(chat, on ? ("Вы закрепили сообщение «" + Short(m) + "»") : ("Вы открепили сообщение «" + Short(m) + "»"));
			object obj;
			if (!chat.StartsWith("g_"))
			{
				obj = null;
			}
			else
			{
				obj = chat.Substring(2, chat.Length - 2);
			}
			string gid = (string)obj;
			foreach (string r in Recipients(chat))
			{
				Queue(r, Payload("pin", gid, new JsonObject
				{
					["id"] = id,
					["on"] = on
				}));
			}
		}
		finally
		{
			_gate.Release();
		}
		hub.Publish("msg.chats");
		Flush();
		return new
		{
			ok = true
		};
	}

	private static void SetPin(MsgChat meta, string id, bool on)
	{
		meta.Pins.Remove(id);
		if (on)
		{
			meta.Pins.Add(id);
		}
		if (meta.Pins.Count > 50)
		{
			meta.Pins.RemoveAt(0);
		}
	}

	private static string Short(Msg m)
	{
		string t;
		if (m.Text.Length > 0)
		{
			t = m.Text;
		}
		else if (m.Atts.Count <= 0)
		{
			t = "сообщение";
		}
		else
		{
			t = (m.Atts[0].Voice ? "голосовое" : m.Atts[0].Name);
		}
		t = t.ReplaceLineEndings(" ");
		if (t.Length <= 40)
		{
			return t;
		}
		return t.Substring(0, 40) + "…";
	}

	private void OnPin(string chat, string from, MsgContact contact, JsonNode p)
	{
		string id = CleanId((string?)p["id"]);
		if (id != null)
		{
			Msg m = _vault.GetMsg<Msg>(chat, id);
			bool on = p["on"]?.GetValue<bool>() ?? true;
			SetPin(Chat(chat), id, on);
			SaveChats();
			AddSys(chat, $"{DisplayName(contact)} {(on ? "закрепил(а)" : "открепил(а)")} сообщение{((m != null) ? (" «" + Short(m) + "»") : "")}");
			hub.Publish("msg.chats");
		}
	}

	public async Task<object> Search(string chat, string q, int limit)
	{
		q = (q ?? "").Trim();
		if (q.Length == 0)
		{
			return new
			{
				results = Array.Empty<object>()
			};
		}
		await _gate.WaitAsync();
		try
		{
			RequireOpen();
			var list = (from m in (from m in _vault.Msgs<Msg>(chat)
					where m.Kind == "msg" && (m.Text.Contains(q, StringComparison.CurrentCultureIgnoreCase) || m.Atts.Any((MsgAtt a) => !a.Voice && a.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase)))
					orderby m.Ts descending
					select m).Take(Math.Clamp(limit, 1, 500))
				select new
				{
					Id = m.Id,
					From = m.From,
					Ts = m.Ts,
					text = ((m.Text.Length > 300) ? m.Text.Substring(0, 300) : m.Text),
					file = m.Atts.FirstOrDefault()?.Name
				}).ToList();
			return new
			{
				results = list
			};
		}
		finally
		{
			_gate.Release();
		}
	}

	public async Task<object> OpenDirect(string peer)
	{
		await _gate.WaitAsync();
		try
		{
			RequireOpen();
			if (peer == _me.Id)
			{
				throw new ApiException("Это вы");
			}
			if (!_contacts.TryGetValue(peer, out MsgContact c))
			{
				throw new ApiException("Собеседник не найден — добавьте его по ID", 404);
			}
			if (c.State == "blocked")
			{
				throw new ApiException("Контакт заблокирован");
			}
			MsgChat meta = Chat("u_" + peer);
			if (meta.LastTs == 0L)
			{
				meta.LastTs = NowMs;
			}
			SaveChats();
		}
		finally
		{
			_gate.Release();
		}
		hub.Publish("msg.chats");
		return new
		{
			chat = "u_" + peer
		};
	}

	private void Touch(MsgContact c)
	{
		bool was = IsOnline(c.Id);
		_onlineUntil[c.Id] = NowMs + 150000;
		c.Seen = NowMs;
		if (NowMs - _contactsSavedAt > 300000)
		{
			_contactsSavedAt = NowMs;
			SaveContacts();
		}
		if (!was)
		{
			hub.Publish("msg.presence", PresenceDto(c));
		}
	}

	private void OnPresence(MsgContact c, JsonNode p)
	{
		c.HidesOnline = p["hide"]?.GetValue<bool>() ?? false;
		JsonNode? jsonNode = p["on"];
		if (jsonNode != null && !jsonNode.GetValue<bool>())
		{
			_onlineUntil.Remove(c.Id);
			c.Seen = NowMs;
			SaveContacts();
		}
		hub.Publish("msg.presence", PresenceDto(c));
	}

	private bool IsOnline(string id)
	{
		if (_onlineUntil.TryGetValue(id, out var u))
		{
			return u > NowMs;
		}
		return false;
	}

	private object PresenceDto(MsgContact c)
	{
		return new
		{
			peer = c.Id,
			online = IsOnline(c.Id),
			seen = ((c.HidesOnline || !_cfg.ShowOnline || c.Seen == 0L) ? ((long?)null) : new long?(c.Seen)),
			recently = (c.HidesOnline || !_cfg.ShowOnline)
		};
	}

	private void StartPresence()
	{
		if (_presenceTimer == null)
		{
			_presenceTimer = new Timer((object? _) =>
			{
				_ = PresenceTick();
			}, null, TimeSpan.FromSeconds(3L), TimeSpan.FromSeconds(60L));
		}
	}

	private async Task PresenceTick()
	{
		if (!_online || !_vault.Unlocked)
		{
			return;
		}
		await _gate.WaitAsync();
		try
		{
			if (_me == null)
			{
				return;
			}
			JsonObject body = (_cfg.ShowOnline ? new JsonObject { ["on"] = true } : null);
			if (body == null)
			{
				return;
			}
			foreach (MsgContact c in _contacts.Values.Where((MsgContact msgContact) => msgContact.State == "contact"))
			{
				Queue(c.Id, Payload("presence", null, (JsonObject)body.DeepClone()), null, null, ephemeral: true);
			}
		}
		catch
		{
		}
		finally
		{
			_gate.Release();
		}
		Flush();
	}

	private void BroadcastVisibility()
	{
		foreach (MsgContact c in _contacts.Values.Where((MsgContact msgContact) => msgContact.State == "contact"))
		{
			Queue(c.Id, Payload("presence", null, new JsonObject
			{
				["on"] = _cfg.ShowOnline,
				["hide"] = !_cfg.ShowOnline
			}), null, null, ephemeral: true);
		}
	}

	private static bool IsRoom(string chat)
	{
		return chat.StartsWith("r_");
	}

	private static string PostId(long seq)
	{
		return "p" + seq;
	}

	private static long? SeqOf(string? id)
	{
		if (id != null && id.StartsWith('p'))
		{
			if (long.TryParse(id.Substring(1, id.Length - 1), out var s))
			{
				return s;
			}
		}
		return null;
	}

	private async Task<string?> ResolveNum(string code)
	{
		string digits = new string(code.Where(char.IsDigit).ToArray());
		if (digits.Length < 4 || digits.Length > 10 || code.Any((char ch) => char.IsLetter(ch)))
		{
			return null;
		}
		try
		{
			return (string?)(await Api(HttpMethod.Get, "/v1/num/" + digits, null, CancellationToken.None))?["id"];
		}
		catch (RelayError relayError) when (relayError.Status == 404)
		{
			throw new ApiException("Пользователь с таким ID не найден", 404);
		}
		catch (HttpRequestException)
		{
			throw new ApiException("Нет связи с сервером мессенджера");
		}
	}

	private void SetMyNum(long? num)
	{
		if (num.HasValue && num != _cfg.MyNum)
		{
			_cfg.MyNum = num;
			_vault.Put("config", _cfg);
			hub.Publish("msg.state", StateDto());
		}
	}

	private void RoomsTick()
	{
		if (!_online || _me == null || !_vault.Unlocked || DateTime.UtcNow - _roomsSynced < TimeSpan.FromMinutes(5L) || Interlocked.Exchange(ref _roomsSyncing, 1) == 1)
		{
			return;
		}
		Task.Run(async () =>
		{
			try
			{
				await SyncRooms(CancellationToken.None);
			}
			catch (Exception ex)
			{
				Log.Info("Мессенджер: общие комнаты: " + ex.Message);
			}
			finally
			{
				Interlocked.Exchange(ref _roomsSyncing, 0);
			}
		});
	}

	private async Task SyncRooms(CancellationToken ct)
	{
		_roomsSynced = DateTime.UtcNow;
		if (_cfg.PubShared)
		{
			try
			{
				await Api(HttpMethod.Put, "/v1/pub", new
				{
					name = _profile.Name,
					avatar = _profile.Avatar
				}, ct);
			}
			catch (RelayError)
			{
			}
		}
		JsonNode info = await Api(HttpMethod.Get, "/v1/rooms", null, ct);
		_roomAdmin = info != null && info["admin"]?.GetValue<bool>() == true;
		_rooms = ((info?["rooms"] as JsonArray) ?? new JsonArray()).Select((JsonNode r) => new RoomInfo((string?)r["id"], ((string?)r["title"]) ?? "", ((string?)r["kind"]) ?? "group", ((string?)r["about"]) ?? "", r["canPost"]?.GetValue<bool>() ?? false, (r["pins"] is JsonArray source) ? source.Select((JsonNode x) => (long?)x).OfType<long>().ToList() : null, ((long?)r["rver"]).GetValueOrDefault(), r["canPin"]?.GetValue<bool>() ?? false)).ToList();
		foreach (RoomInfo room in _rooms)
		{
			string chat = "r_" + room.Id;
			await _gate.WaitAsync(ct);
			long after;
			bool first;
			try
			{
				MsgChat meta = Chat(chat);
				meta.Pinned = true;
				after = _cfg.RoomSeq.GetValueOrDefault(room.Id);
				first = !_cfg.RoomInit.Contains(room.Id);
				SaveChats();
			}
			finally
			{
				_gate.Release();
			}
			if (first)
			{
				JsonNode n = await Api(HttpMethod.Get, "/v1/rooms/" + room.Id + "/posts?limit=100", null, ct);
				await StorePosts(room.Id, n?["posts"] as JsonArray, initial: true);
				await _gate.WaitAsync(ct);
				try
				{
					_cfg.RoomInit.Add(room.Id);
					_vault.Put("config", _cfg);
				}
				finally
				{
					_gate.Release();
				}
			}
			else
			{
				for (int i = 0; i < 20; i++)
				{
					JsonNode n2 = await Api(HttpMethod.Get, $"/v1/rooms/{room.Id}/posts?after={after}&limit=200", null, ct);
					JsonArray posts = n2?["posts"] as JsonArray;
					foreach (JsonNode d in (n2?["deleted"] as JsonArray) ?? new JsonArray())
					{
						await RemovePost(room.Id, (long)d);
					}
					await StorePosts(room.Id, posts, initial: false, notify: false);
					if (posts == null || posts.Count < 200)
					{
						break;
					}
					after = (long)posts[posts.Count - 1]["seq"];
				}
			}
			if (room.Pins != null)
			{
				await SetRoomPins(room.Id, room.Pins);
			}
			long known = _cfg.RoomRVer.GetValueOrDefault(room.Id);
			if (room.RVer > known)
			{
				JsonNode n3 = await Api(HttpMethod.Get, $"/v1/rooms/{room.Id}/reacts?since={known}", null, ct);
				if (n3?["posts"] is JsonObject changed)
				{
					await ApplyRoomReacts(room.Id, changed);
				}
				await _gate.WaitAsync(ct);
				try
				{
					_cfg.RoomRVer[room.Id] = ((long?)n3?["ver"]) ?? room.RVer;
					_vault.Put("config", _cfg);
				}
				finally
				{
					_gate.Release();
				}
			}
		}
		hub.Publish("msg.chats");
	}

	private async Task ApplyRoomReacts(string room, JsonObject bySeq)
	{
		string chat = "r_" + room;
		List<Msg> changed = new List<Msg>();
		await _gate.WaitAsync();
		try
		{
			if (_me == null || !_vault.Unlocked)
			{
				return;
			}
			foreach (var (k, v) in bySeq)
			{
				if (long.TryParse(k, out var seq))
				{
					Msg m = _vault.GetMsg<Msg>(chat, PostId(seq));
					if (m != null)
					{
						m.Reactions = RoomReacts(v as JsonObject);
						_vault.PutMsg(chat, m.Id, m);
						changed.Add(m);
					}
				}
			}
		}
		finally
		{
			_gate.Release();
		}
		foreach (Msg m2 in changed)
		{
			hub.Publish("msg.update", new
			{
				chat = chat,
				message = m2
			});
		}
	}

	private Dictionary<string, List<string>>? RoomReacts(JsonObject? o)
	{
		if (o == null)
		{
			return null;
		}
		Dictionary<string, List<string>> map = new Dictionary<string, List<string>>();
		foreach (var (e, who) in o)
		{
			if (CleanEmoji(e) != null && who is JsonArray arr)
			{
				List<string> list = (from a in arr.Select((JsonNode x) => (string?)x).OfType<string>()
					select (!(a == _me?.Id)) ? a : "").Distinct().ToList();
				if (list.Count > 0)
				{
					map[e] = list;
				}
				if (map.Count >= 20)
				{
					break;
				}
			}
		}
		if (map.Count <= 0)
		{
			return null;
		}
		return map;
	}

	private async Task SetRoomPins(string room, List<long> pins)
	{
		string chat = "r_" + room;
		List<string> ids = pins.Select(PostId).ToList();
		await _gate.WaitAsync();
		try
		{
			if (_me == null || !_vault.Unlocked)
			{
				return;
			}
			MsgChat meta = Chat(chat);
			if (meta.Pins.SequenceEqual(ids))
			{
				return;
			}
			meta.Pins = ids;
			SaveChats();
		}
		finally
		{
			_gate.Release();
		}
		if (pins.Count > 0 && _vault.GetMsg<Msg>(chat, PostId(pins.Min())) == null)
		{
			try
			{
				await StorePosts(room, (await Api(HttpMethod.Get, $"/v1/rooms/{room}/posts?before={pins.Min() + 1}&limit=1", null, CancellationToken.None))?["posts"] as JsonArray, initial: true);
			}
			catch (Exception ex) when ((ex is RelayError || ex is HttpRequestException) ? true : false)
			{
			}
		}
		hub.Publish("msg.chats");
	}

	private async Task<object> ReactRoom(string chat, string id, string emoji, bool on)
	{
		long seq = SeqOf(id) ?? throw new ApiException("Сообщение не найдено", 404);
		if (!_online)
		{
			throw new ApiException("Нет связи с сервером мессенджера");
		}
		JsonNode res;
		try
		{
			MessengerService messengerService = this;
			HttpMethod post = HttpMethod.Post;
			DefaultInterpolatedStringHandler defaultInterpolatedStringHandler = new DefaultInterpolatedStringHandler(23, 2);
			defaultInterpolatedStringHandler.AppendLiteral("/v1/rooms/");
			defaultInterpolatedStringHandler.AppendFormatted(chat.Substring(2, chat.Length - 2));
			defaultInterpolatedStringHandler.AppendLiteral("/posts/");
			defaultInterpolatedStringHandler.AppendFormatted(seq);
			defaultInterpolatedStringHandler.AppendLiteral("/react");
			res = await messengerService.Api(post, defaultInterpolatedStringHandler.ToStringAndClear(), new { emoji, on }, CancellationToken.None);
		}
		catch (RelayError relayError)
		{
			throw new ApiException((relayError.Status == 404 && relayError.Message.StartsWith("Сервер ответил")) ? "Сервер мессенджера ещё не обновлён — реакции в общих чатах появятся после обновления" : relayError.Message, relayError.Status);
		}
		await _gate.WaitAsync();
		Msg m;
		try
		{
			m = _vault.GetMsg<Msg>(chat, id) ?? throw new ApiException("Сообщение не найдено", 404);
			m.Reactions = RoomReacts(res?["reacts"] as JsonObject);
			_vault.PutMsg(chat, id, m);
		}
		finally
		{
			_gate.Release();
		}
		hub.Publish("msg.update", new
		{
			chat = chat,
			message = m
		});
		return m;
	}

	private async Task<object> PinRoom(string chat, string id, bool on)
	{
		long seq = SeqOf(id) ?? throw new ApiException("Сообщение не найдено", 404);
		if (!_roomAdmin)
		{
			throw new ApiException("Закреплять сообщения в общих чатах могут только администраторы", 403);
		}
		JsonNode res;
		string text;
		try
		{
			MessengerService messengerService = this;
			HttpMethod post = HttpMethod.Post;
			DefaultInterpolatedStringHandler defaultInterpolatedStringHandler = new DefaultInterpolatedStringHandler(16, 2);
			defaultInterpolatedStringHandler.AppendLiteral("/v1/rooms/");
			text = chat;
			defaultInterpolatedStringHandler.AppendFormatted(text.Substring(2, text.Length - 2));
			defaultInterpolatedStringHandler.AppendLiteral("/pins/");
			defaultInterpolatedStringHandler.AppendFormatted(seq);
			res = await messengerService.Api(post, defaultInterpolatedStringHandler.ToStringAndClear(), new { on }, CancellationToken.None);
		}
		catch (RelayError relayError)
		{
			throw new ApiException((relayError.Status == 404 && relayError.Message.StartsWith("Сервер ответил")) ? "Сервер мессенджера ещё не обновлён — закрепы в общих чатах появятся после обновления" : relayError.Message, relayError.Status);
		}
		MessengerService messengerService2 = this;
		text = chat;
		await messengerService2.SetRoomPins(text.Substring(2, text.Length - 2), ((res?["pins"] as JsonArray) ?? new JsonArray()).Select((JsonNode x) => (long?)x).OfType<long>().ToList());
		return new
		{
			ok = true
		};
	}

	private async Task StorePosts(string room, JsonArray? posts, bool initial, bool notify = true)
	{
		if (posts == null || posts.Count == 0)
		{
			return;
		}
		string chat = "r_" + room;
		List<Msg> fresh = new List<Msg>();
		await _gate.WaitAsync();
		try
		{
			if (_me == null || !_vault.Unlocked)
			{
				return;
			}
			MsgChat meta = Chat(chat);
			meta.Pinned = true;
			foreach (JsonNode p in posts)
			{
				if (p == null)
				{
					continue;
				}
				long seq = (long)p["seq"];
				string id = PostId(seq);
				if (_vault.GetMsg<Msg>(chat, id) != null)
				{
					continue;
				}
				string author = ((string?)p["author"]) ?? "";
				bool mine = author == _me.Id;
				Msg msg = new Msg();
				msg.Id = id;
				msg.Chat = chat;
				msg.From = (mine ? "" : author);
				msg.Text = ((string?)p["text"]) ?? "";
				msg.Ts = ((long?)p["ts"]) ?? NowMs;
				Msg msg2 = msg;
				string status;
				if (mine)
				{
					status = "sent";
				}
				else
				{
					status = (initial ? "read" : "new");
				}
				msg2.Status = status;
				JsonNode rp = p["reply"];
				msg.Reply = ((rp != null) ? PostId((long)rp) : null);
				msg.Reactions = RoomReacts(p["reacts"] as JsonObject);
				Msg m = msg;
				foreach (JsonNode a in (p["atts"] as JsonArray) ?? new JsonArray())
				{
					m.Atts.Add(new MsgAtt
					{
						Name = CleanFileName((string?)a["name"]),
						Size = ((long?)a["size"]).GetValueOrDefault(),
						Mime = CleanMime((string?)a["mime"]),
						Blob = (string?)a["blob"],
						Voice = (a["voice"]?.GetValue<bool>() ?? false),
						Duration = ((double?)a["duration"]).GetValueOrDefault()
					});
				}
				_vault.PutMsg(chat, id, m);
				if (!mine)
				{
					RoomPerson person = People.GetValueOrDefault(author) ?? new RoomPerson();
					string nm = (string?)p["name"];
					if (!string.IsNullOrWhiteSpace(nm))
					{
						person.Name = nm;
					}
					person.Num = ((long?)p["num"]) ?? person.Num;
					People[author] = person;
				}
				if (m.Ts >= meta.LastTs || meta.LastText.Length == 0)
				{
					meta.LastTs = m.Ts;
					meta.LastText = (mine ? "Вы: " : "") + Preview(m);
				}
				if (!mine && !initial)
				{
					meta.Unread++;
					fresh.Add(m);
				}
				_cfg.RoomSeq[room] = Math.Max(_cfg.RoomSeq.GetValueOrDefault(room), seq);
			}
			_vault.Put("config", _cfg);
			_vault.Put("rpeople", People);
			SaveChats();
		}
		finally
		{
			_gate.Release();
		}
		foreach (Msg m2 in fresh)
		{
			hub.Publish("msg.new", new
			{
				chat = chat,
				message = m2
			});
		}
		if (notify)
		{
			foreach (Msg m3 in fresh.TakeLast(3))
			{
				NotifyRoom(room, m3);
			}
		}
		foreach (Msg m4 in fresh)
		{
			AutoFetchRoom(chat, m4);
		}
		if (!initial)
		{
			hub.Publish("msg.chats");
		}
		LoadPeople((from text in posts.Select((JsonNode jsonNode) => (string?)jsonNode?["author"]).OfType<string>()
			where text != _me?.Id
			select text).Distinct().ToList());
	}

	private async Task AutoFetchRoom(string chat, Msg m)
	{
		for (int i = 0; i < m.Atts.Count; i++)
		{
			if (m.Atts[i].Size <= 5242880)
			{
				await Download(chat, m.Id, i);
			}
		}
	}

	private async Task RemovePost(string room, long seq)
	{
		string chat = "r_" + room;
		string id = PostId(seq);
		await _gate.WaitAsync();
		try
		{
			Msg m = _vault.GetMsg<Msg>(chat, id);
			if (m == null)
			{
				return;
			}
			DeleteLocal(chat, m);
		}
		finally
		{
			_gate.Release();
		}
		hub.Publish("msg.deleted", new
		{
			chat = chat,
			ids = new string[1] { id }
		});
	}

	private async Task OnRoomEvent(JsonNode n)
	{
		string room = (string?)n["room"];
		bool flag = room == null;
		bool flag2 = flag;
		if (!flag2)
		{
			bool flag3 = _rooms.All((RoomInfo r) => r.Id != room);
			bool flag4 = flag3;
			if (flag4)
			{
				string text = room;
				bool flag5 = ((text == "news" || text == "talk") ? true : false);
				flag4 = !flag5;
			}
			flag2 = flag4;
		}
		if (flag2)
		{
			return;
		}
		if (n["post"] is JsonObject post)
		{
			await StorePosts(room, new JsonArray(post.DeepClone()), initial: false);
			return;
		}
		JsonNode d = n["del"];
		if (d != null)
		{
			await RemovePost(room, (long)d);
			return;
		}
		if (n["react"] is JsonObject rx)
		{
			long? num = (long?)rx["seq"];
			if (num.HasValue)
			{
				long rs = num.GetValueOrDefault();
				await ApplyRoomReacts(room, new JsonObject { [rs.ToString()] = rx["reacts"]?.DeepClone() ?? new JsonObject() });
				return;
			}
		}
		if (n["pins"] is JsonArray pins)
		{
			await SetRoomPins(room, pins.Select((JsonNode x) => (long?)x).OfType<long>().ToList());
		}
	}

	private async Task LoadPeople(List<string> ids)
	{
		foreach (string id in ids)
		{
			if ((People.TryGetValue(id, out RoomPerson p) && NowMs - p.Fetched < 21600000) || !_peopleLoading.Add(id))
			{
				continue;
			}
			try
			{
				JsonNode n = await Api(HttpMethod.Get, "/v1/pub/" + id, null, CancellationToken.None);
				await _gate.WaitAsync();
				try
				{
					RoomPerson person = People.GetValueOrDefault(id) ?? new RoomPerson();
					string nm = (string?)n?["name"];
					if (!string.IsNullOrWhiteSpace(nm))
					{
						person.Name = nm;
					}
					person.Avatar = CleanAvatar((string?)n?["avatar"]);
					person.Num = ((long?)n?["num"]) ?? person.Num;
					person.Admin = n != null && n["admin"]?.GetValue<bool>() == true;
					person.Fetched = NowMs;
					People[id] = person;
					_vault.Put("rpeople", People);
				}
				finally
				{
					_gate.Release();
				}
			}
			catch (Exception ex) when ((ex is RelayError || ex is HttpRequestException || ex is TaskCanceledException) ? true : false)
			{
			}
			finally
			{
				_peopleLoading.Remove(id);
			}
		}
		if (ids.Count > 0)
		{
			hub.Publish("msg.chats");
		}
	}

	private void NotifyRoom(string room, Msg m)
	{
		if (!(_cfg.Notify == "off"))
		{
			RoomInfo r = _rooms.FirstOrDefault((RoomInfo x) => x.Id == room);
			RoomPerson person = People.GetValueOrDefault(m.From);
			string n = person?.Name;
			object obj;
			if (n == null || n.Length <= 0)
			{
				long? num = person?.Num;
				obj = ((!num.HasValue) ? "Участник" : ("ID " + num.GetValueOrDefault()));
			}
			else
			{
				obj = n;
			}
			string who = (string)obj;
			bool anon = _cfg.Notify == "none";
			string title;
			if (anon)
			{
				title = "Мессенджер";
			}
			else
			{
				title = ((r?.Kind == "channel") ? r.Title : (who + " · " + (r?.Title ?? "Обсуждения")));
			}
			string body = ((_cfg.Notify == "full") ? Preview(m) : "Новое сообщение");
			EventHub eventHub = hub;
			string title2 = title;
			string body2 = body;
			string chat = m.Chat;
			bool inApp = _cfg.InApp;
			string name;
			if (anon)
			{
				name = null;
			}
			else
			{
				name = ((r?.Kind == "channel") ? r.Title : who);
			}
			eventHub.Notify(title2, body2, "messenger", "info", new
			{
				chat = chat,
				im = true,
				inApp = inApp,
				name = name,
				group = ((anon || r?.Kind == "channel") ? null : r?.Title),
				avatar = ((anon || r?.Kind == "channel") ? null : person?.Avatar),
				seed = m.From
			});
		}
	}

	private object? RoomChatDto(MsgChat m)
	{
		RoomInfo room = _rooms.FirstOrDefault((RoomInfo r) => "r_" + r.Id == m.Id);
		string id = m.Id;
		string id2 = id.Substring(2, id.Length - 2);
		string title = room?.Title ?? ((id2 == "news") ? "OmniDesk — новости" : "Обсуждения");
		string kind = room?.Kind ?? ((id2 == "news") ? "channel" : "group");
		List<string> authors = (from x in _vault.Msgs<Msg>(m.Id)
			where x.From != ""
			select x.From).Distinct().ToList();
		return new
		{
			id = m.Id,
			kind = kind,
			peer = (string)null,
			title = title,
			avatar = (string)null,
			unread = m.Unread,
			lastText = m.LastText,
			lastTs = m.LastTs,
			ttl = 0,
			pinned = true,
			state = "member",
			verified = false,
			bio = (room?.About ?? ""),
			members = authors.Select((string a) =>
			{
				RoomPerson valueOrDefault = People.GetValueOrDefault(a);
				string text = valueOrDefault?.Name;
				object name;
				if (text == null || text.Length <= 0)
				{
					long? num = valueOrDefault?.Num;
					name = ((!num.HasValue) ? "Участник" : ("ID " + num.GetValueOrDefault()));
				}
				else
				{
					name = text;
				}
				return new
				{
					id = a,
					name = (string)name,
					avatar = valueOrDefault?.Avatar,
					admin = (valueOrDefault?.Admin ?? false),
					contact = false,
					num = valueOrDefault?.Num
				};
			}).Append(new
			{
				id = _me.Id,
				name = _profile.Name + " (вы)",
				avatar = _profile.Avatar,
				admin = _roomAdmin,
				contact = true,
				num = _cfg.MyNum
			}).ToList(),
			isAdmin = _roomAdmin,
			room = true,
			official = true,
			canPost = (room?.CanPost ?? (kind != "channel")),
			pins = m.Pins,
			canPin = _roomAdmin,
			canReact = true
		};
	}

	private async Task<object> SendRoom(string chat, string text, List<(MsgAtt Att, byte[] Plain)> atts, string? replyId)
	{
		string room = chat.Substring(2, chat.Length - 2);
		RoomInfo r = _rooms.FirstOrDefault((RoomInfo x) => x.Id == room);
		if (r != null && !r.CanPost)
		{
			throw new ApiException("Писать в канал могут только администраторы");
		}
		if (!_online)
		{
			throw new ApiException("Нет связи с сервером мессенджера");
		}
		if (!_cfg.PubShared)
		{
			await Api(HttpMethod.Put, "/v1/pub", new
			{
				name = _profile.Name,
				avatar = _profile.Avatar
			}, CancellationToken.None);
			await _gate.WaitAsync();
			try
			{
				_cfg.PubShared = true;
				_vault.Put("config", _cfg);
			}
			finally
			{
				_gate.Release();
			}
		}
		JsonArray list = new JsonArray();
		foreach (var (att, plain) in atts)
		{
			if ((long)plain.Length > 5242880L)
			{
				throw new ApiException("«" + att.Name + "» больше 5 МБ");
			}
			using ByteArrayContent content = new ByteArrayContent(plain);
			if (_token == null || _tokenExp < DateTime.UtcNow)
			{
				await Auth(CancellationToken.None);
			}
			using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, Base + "/v1/rooms/blobs")
			{
				Content = content
			};
			req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
			using HttpResponseMessage res = await _http.SendAsync(req);
			JsonNode rn = JsonNode.Parse(await res.Content.ReadAsStringAsync());
			if (!res.IsSuccessStatusCode)
			{
				throw new ApiException(((string?)rn?["error"]) ?? "Не удалось загрузить файл");
			}
			list.Add(new JsonObject
			{
				["blob"] = (string?)rn["id"],
				["name"] = att.Name,
				["mime"] = att.Mime,
				["voice"] = (att.Voice ? ((JsonNode)true) : null),
				["duration"] = ((att.Duration > 0.0) ? ((JsonNode)att.Duration) : null)
			});
		}
		JsonNode post;
		try
		{
			post = await Api(HttpMethod.Post, "/v1/rooms/" + room + "/posts", new
			{
				text = text,
				atts = list,
				reply = SeqOf(replyId)
			}, CancellationToken.None);
		}
		catch (RelayError relayError)
		{
			throw new ApiException(relayError.Message, relayError.Status);
		}
		await StorePosts(room, new JsonArray(post.DeepClone()), initial: false, notify: false);
		string id = PostId((long)post["seq"]);
		await _gate.WaitAsync();
		Msg m;
		try
		{
			m = _vault.GetMsg<Msg>(chat, id);
			if (m != null)
			{
				for (int i = 0; i < m.Atts.Count && i < atts.Count; i++)
				{
					m.Atts[i].File = _vault.SaveFile(atts[i].Plain);
					m.Atts[i].State = "ok";
				}
				_vault.PutMsg(chat, id, m);
			}
		}
		finally
		{
			_gate.Release();
		}
		hub.Publish("msg.chats");
		return m ?? throw new ApiException("Сообщение не сохранилось");
	}

	private async Task<object> DeleteRoomMessages(string chat, List<string> ids, bool everyone)
	{
		string room = chat.Substring(2, chat.Length - 2);
		List<string> gone = new List<string>();
		foreach (string id in ids)
		{
			long? seq = SeqOf(id);
			if (!seq.HasValue)
			{
				continue;
			}
			if (everyone)
			{
				try
				{
					await Api(HttpMethod.Delete, $"/v1/rooms/{room}/posts/{seq}", null, CancellationToken.None);
				}
				catch (RelayError relayError)
				{
					throw new ApiException(relayError.Message, relayError.Status);
				}
			}
			await RemovePost(room, seq.Value);
			gone.Add(id);
		}
		return new
		{
			ok = true,
			deleted = gone.Count
		};
	}

	private async Task FetchOlderRoom(string chat, long beforeTs)
	{
		string room = chat.Substring(2, chat.Length - 2);
		await _gate.WaitAsync();
		long? minSeq;
		try
		{
			minSeq = (from m in _vault.Msgs<Msg>(chat)
				select SeqOf(m.Id) into s
				where s.HasValue
				select s).Min();
		}
		finally
		{
			_gate.Release();
		}
		if (!minSeq.HasValue)
		{
			return;
		}
		long ms = minSeq.GetValueOrDefault();
		if (ms <= 1)
		{
			return;
		}
		try
		{
			await StorePosts(room, (await Api(HttpMethod.Get, $"/v1/rooms/{room}/posts?before={ms}&limit=100", null, CancellationToken.None))?["posts"] as JsonArray, initial: true);
		}
		catch (Exception ex) when ((ex is RelayError || ex is HttpRequestException) ? true : false)
		{
		}
	}

	public Task StartAsync(CancellationToken ct)
	{
		_opening = Task.Run(() =>
		{
			try
			{
				if (_vault.Exists && _vault.TryUnlockAuto())
				{
					AfterOpen();
					StartNet();
				}
			}
			catch (Exception ex)
			{
				Log.Error("Мессенджер: не удалось открыть хранилище", ex);
			}
		});
		_timer = new Timer((object? _) =>
		{
			_ = Tick();
		}, null, TimeSpan.FromSeconds(5L), TimeSpan.FromSeconds(5L));
		return Task.CompletedTask;
	}

	private void WaitOpen()
	{
		try
		{
			_opening?.Wait(5000);
		}
		catch
		{
		}
	}

	public Task StopAsync(CancellationToken ct)
	{
		_timer?.Dispose();
		_netCts?.Cancel();
		return Task.CompletedTask;
	}

	private void LoadState()
	{
		_me = _vault.Get<Identity>("identity");
		_pk = _vault.Get<PreKeys>("prekeys") ?? new PreKeys();
		_profile = _vault.Get<MsgProfile>("profile") ?? new MsgProfile();
		_cfg = _vault.Get<MsgConfig>("config") ?? new MsgConfig();
		_contacts = _vault.Get<Dictionary<string, MsgContact>>("contacts") ?? new Dictionary<string, MsgContact>();
		_groups = _vault.Get<Dictionary<string, MsgGroup>>("groups") ?? new Dictionary<string, MsgGroup>();
		_chats = _vault.Get<Dictionary<string, MsgChat>>("chats") ?? new Dictionary<string, MsgChat>();
		_outbox = _vault.Get<List<OutItem>>("outbox") ?? new List<OutItem>();
		_exp = _vault.Get<Dictionary<string, long>>("exp") ?? new Dictionary<string, long>();
	}

	private void AfterOpen()
	{
		try
		{
			LoadState();
		}
		catch (Exception ex)
		{
			Log.Error("Мессенджер: хранилище открылось, но аккаунт не читается", ex);
			_me = null;
		}
		if (_me != null)
		{
			_broken = null;
			return;
		}
		Log.Info("Мессенджер: в хранилище нет читаемого аккаунта — закрываю его, файлы не трогаю");
		_vault.Lock();
		_broken = "Переписку на этом компьютере не удаётся открыть: ключ и файлы мессенджера от разных копий. Так бывает после восстановления из бекапа или переноса не всех файлов. Ничего не удалено.";
	}

	public async Task<object> Reopen()
	{
		await _gate.WaitAsync();
		try
		{
			_broken = null;
			if (_vault.Exists && _vault.TryUnlockAuto())
			{
				AfterOpen();
			}
		}
		finally
		{
			_gate.Release();
		}
		StartNet();
		hub.Publish("msg.state", StateDto());
		return StateDto();
	}

	public async Task<object> SetAside()
	{
		await _gate.WaitAsync();
		string aside;
		try
		{
			if (_broken == null && _me != null)
			{
				throw new ApiException("Мессенджер открыт — откладывать нечего");
			}
			StopNet();
			_vault.Lock();
			string dir = paths.Sub("messenger");
			aside = Path.Combine(Path.GetDirectoryName(dir), $"messenger-broken-{DateTime.Now:yyyyMMdd-HHmmss}");
			Directory.Move(dir, aside);
			Directory.CreateDirectory(dir);
			_broken = null;
			_me = null;
			_profile = new MsgProfile();
			_cfg = new MsgConfig();
			_contacts = new Dictionary<string, MsgContact>();
			_groups = new Dictionary<string, MsgGroup>();
			_chats = new Dictionary<string, MsgChat>();
			_outbox = new List<OutItem>();
			_exp = new Dictionary<string, long>();
		}
		catch (IOException ex)
		{
			throw new ApiException("Не удалось переложить файлы мессенджера: " + ex.Message);
		}
		finally
		{
			_gate.Release();
		}
		Log.Info("Мессенджер: нечитаемая переписка отложена в " + aside);
		hub.Publish("msg.state", StateDto());
		return new
		{
			ok = true,
			folder = aside
		};
	}

	private void SaveContacts()
	{
		_vault.Put("contacts", _contacts);
	}

	private void SaveGroups()
	{
		_vault.Put("groups", _groups);
	}

	private void SaveChats()
	{
		_vault.Put("chats", _chats);
	}

	private void SaveOutbox()
	{
		_vault.Put("outbox", _outbox);
	}

	private void StartNet()
	{
		_netCts?.Cancel();
		if (_me != null)
		{
			_netCts = new CancellationTokenSource();
			CancellationToken ct = _netCts.Token;
			Task.Run(() => NetLoop(ct));
		}
	}

	private void StopNet()
	{
		_netCts?.Cancel();
		_netCts = null;
		_token = null;
		SetOnline(on: false, null);
	}

	private void SetOnline(bool on, string? error)
	{
		bool changed = _online != on || _netError != error;
		_online = on;
		_netError = error;
		if (on)
		{
			StartPresence();
		}
		if (changed)
		{
			hub.Publish("msg.state", StateDto());
		}
	}

	public object State()
	{
		WaitOpen();
		return StateDto();
	}

	private object StateDto()
	{
		return new
		{
			exists = _vault.Exists,
			locked = (_vault.Exists && !_vault.Unlocked && _broken == null),
			broken = _broken,
			mode = (_vault.Exists ? _vault.Mode : "none"),
			online = _online,
			error = _netError,
			me = ((_me == null || !_vault.Unlocked) ? null : new
			{
				id = _me.Id,
				pretty = MsgCrypto.PrettyId(_me.Id),
				num = _cfg.MyNum,
				name = _profile.Name,
				bio = _profile.Bio,
				avatar = _profile.Avatar
			}),
			config = (_vault.Unlocked ? new
			{
				server = _cfg.Server,
				notify = _cfg.Notify,
				inApp = _cfg.InApp,
				showOnline = _cfg.ShowOnline,
				defaultServer = MsgConfig.DefaultServer
			} : null),
			outbox = (_vault.Unlocked ? Enumerable.Count(_outbox, (OutItem o) => !o.Ephemeral) : 0)
		};
	}

	public async Task<object> Setup(string name, string? password)
	{
		name = CleanName(name);
		if (name.Length == 0)
		{
			throw new ApiException("Укажите имя");
		}
		if (!string.IsNullOrEmpty(password) && password.Length < 8)
		{
			throw new ApiException("Пароль — минимум 8 символов");
		}
		await _gate.WaitAsync();
		try
		{
			if (_vault.Exists)
			{
				throw new ApiException("Аккаунт уже создан");
			}
			_vault.Create(password);
			_me = Identity.Create();
			_pk = new PreKeys();
			_pk.Rotate();
			_profile = new MsgProfile
			{
				Name = name
			};
			_cfg = new MsgConfig();
			_vault.Put("identity", _me);
			_vault.Put("prekeys", _pk);
			_vault.Put("profile", _profile);
			_vault.Put("config", _cfg);
			_contacts = new Dictionary<string, MsgContact>();
			_groups = new Dictionary<string, MsgGroup>();
			_chats = new Dictionary<string, MsgChat>();
			_outbox = new List<OutItem>();
			_exp = new Dictionary<string, long>();
		}
		finally
		{
			_gate.Release();
		}
		StartNet();
		hub.Publish("msg.state", StateDto());
		return StateDto();
	}

	public async Task<object> Unlock(string password)
	{
		WaitOpen();
		await _gate.WaitAsync();
		try
		{
			if (!_vault.Exists)
			{
				throw new ApiException("Аккаунта нет");
			}
			try
			{
				_vault.Unlock(password ?? "");
			}
			catch (UnauthorizedAccessException)
			{
				await Task.Delay(800);
				throw new ApiException("Неверный пароль", 403);
			}
			AfterOpen();
		}
		finally
		{
			_gate.Release();
		}
		StartNet();
		hub.Publish("msg.state", StateDto());
		return StateDto();
	}

	public async Task<object> Lock()
	{
		await _gate.WaitAsync();
		try
		{
			if (_vault.Mode != "password")
			{
				throw new ApiException("Сначала задайте пароль — без него блокировать нечем");
			}
			StopNet();
			_vault.Lock();
			_me = null;
			_contacts = new Dictionary<string, MsgContact>();
			_groups = new Dictionary<string, MsgGroup>();
			_chats = new Dictionary<string, MsgChat>();
			_outbox = new List<OutItem>();
			_exp = new Dictionary<string, long>();
		}
		finally
		{
			_gate.Release();
		}
		hub.Publish("msg.state", StateDto());
		return StateDto();
	}

	public async Task<object> SetPassword(string? password)
	{
		if (!string.IsNullOrEmpty(password) && password.Length < 8)
		{
			throw new ApiException("Пароль — минимум 8 символов");
		}
		await _gate.WaitAsync();
		try
		{
			RequireOpen();
			_vault.Rewrap(string.IsNullOrEmpty(password) ? null : password);
		}
		finally
		{
			_gate.Release();
		}
		hub.Publish("msg.state", StateDto());
		return StateDto();
	}

	public async Task<object> Wipe()
	{
		await _gate.WaitAsync();
		try
		{
			if (_vault.Unlocked && _me != null)
			{
				try
				{
					await Api(HttpMethod.Delete, "/v1/account", null, CancellationToken.None);
				}
				catch (Exception ex)
				{
					Log.Info("Мессенджер: сервер не подтвердил удаление аккаунта: " + ex.Message);
				}
			}
			StopNet();
			_vault.Wipe();
			_me = null;
			_profile = new MsgProfile();
			_cfg = new MsgConfig();
			_contacts = new Dictionary<string, MsgContact>();
			_groups = new Dictionary<string, MsgGroup>();
			_chats = new Dictionary<string, MsgChat>();
			_outbox = new List<OutItem>();
			_exp = new Dictionary<string, long>();
		}
		finally
		{
			_gate.Release();
		}
		hub.Publish("msg.state", StateDto());
		return StateDto();
	}

	public async Task<object> SetProfile(JsonNode b)
	{
		await _gate.WaitAsync();
		try
		{
			RequireOpen();
			if (b["name"] != null)
			{
				string n = CleanName((string?)b["name"]);
				if (n.Length == 0)
				{
					throw new ApiException("Имя не может быть пустым");
				}
				_profile.Name = n;
			}
			if (b["bio"] != null)
			{
				_profile.Bio = Clip((string?)b["bio"], 300);
			}
			if (b["avatar"] != null || b.AsObject().ContainsKey("avatar"))
			{
				_profile.Avatar = CleanAvatar((string?)b["avatar"]);
			}
			_vault.Put("profile", _profile);
			List<string> targets = (from text in (from c in _contacts.Values
					where c.State == "contact"
					select c.Id).Concat(_groups.Values.Where((MsgGroup g) => !g.Left).SelectMany((MsgGroup g) => g.Members))
				where text != _me.Id
				select text).Distinct().ToList();
			foreach (string id in targets)
			{
				Queue(id, ProfilePayload(request: false));
			}
		}
		finally
		{
			_gate.Release();
		}
		Flush();
		if (_online && _cfg.PubShared)
		{
			Task.Run(async () =>
			{
				try
				{
					await Api(HttpMethod.Put, "/v1/pub", new
					{
						name = _profile.Name,
						avatar = _profile.Avatar
					}, CancellationToken.None);
				}
				catch
				{
				}
			});
		}
		hub.Publish("msg.state", StateDto());
		return StateDto();
	}

	public async Task<object> SetConfig(JsonNode b)
	{
		await _gate.WaitAsync();
		try
		{
			RequireOpen();
			bool restart = false;
			JsonNode sv = b["server"];
			if (sv != null)
			{
				string s = (((string?)sv) ?? "").Trim().TrimEnd('/');
				if (s.Length == 0)
				{
					s = MsgConfig.DefaultServer;
				}
				if (!Uri.TryCreate(s, UriKind.Absolute, out Uri u) || (u.Scheme != "https" && (!(u.Scheme == "http") || !u.IsLoopback)))
				{
					throw new ApiException("Адрес сервера должен начинаться с https:// (http — только для 127.0.0.1)");
				}
				if (s != _cfg.Server)
				{
					_cfg.Server = s;
					_cfg.KeysUploadedTo = null;
					restart = true;
				}
			}
			string nt = (string?)b["notify"];
			bool flag = nt != null;
			bool flag2 = flag;
			if (flag2)
			{
				bool flag3;
				switch (nt)
				{
				case "off":
				case "none":
				case "name":
				case "full":
					flag3 = true;
					break;
				default:
					flag3 = false;
					break;
				}
				flag2 = flag3;
			}
			if (flag2)
			{
				_cfg.Notify = nt;
			}
			if (b["inApp"] != null)
			{
				_cfg.InApp = b.Bool("inApp");
			}
			if (b["showOnline"] != null && b.Bool("showOnline") != _cfg.ShowOnline)
			{
				_cfg.ShowOnline = b.Bool("showOnline");
				BroadcastVisibility();
				Flush();
			}
			_vault.Put("config", _cfg);
			if (restart)
			{
				StopNet();
				StartNet();
			}
		}
		finally
		{
			_gate.Release();
		}
		hub.Publish("msg.state", StateDto());
		return StateDto();
	}

	private void RequireOpen()
	{
		if (!_vault.Exists)
		{
			throw new ApiException("Сначала создайте аккаунт мессенджера", 409);
		}
		if (_broken != null)
		{
			throw new ApiException(_broken, 409);
		}
		if (!_vault.Unlocked || _me == null)
		{
			throw new ApiException("Мессенджер заблокирован — введите пароль", 423);
		}
	}

	private async Task<JsonNode?> Api(HttpMethod method, string path, object? body, CancellationToken ct, bool retry = true)
	{
		if (_token == null || _tokenExp < DateTime.UtcNow)
		{
			await Auth(ct);
		}
		using HttpRequestMessage req = new HttpRequestMessage(method, Base + path);
		req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
		if (body != null)
		{
			req.Content = JsonContent.Create(body);
		}
		using HttpResponseMessage res = await _http.SendAsync(req, ct);
		if ((res.StatusCode == HttpStatusCode.Unauthorized) & retry)
		{
			_token = null;
			return await Api(method, path, body, ct, retry: false);
		}
		string text = await res.Content.ReadAsStringAsync(ct);
		JsonNode node = null;
		try
		{
			node = ((text.Length > 0) ? JsonNode.Parse(text) : null);
		}
		catch (JsonException)
		{
		}
		if (!res.IsSuccessStatusCode)
		{
			throw new RelayError(((string?)node?["error"]) ?? $"Сервер ответил {(int)res.StatusCode}", (int)res.StatusCode);
		}
		return node;
	}

	private async Task Auth(CancellationToken ct)
	{
		Identity me = _me ?? throw new ApiException("Нет аккаунта");
		using HttpResponseMessage r1 = await _http.PostAsync(Base + "/v1/auth/challenge", JsonContent.Create(new { }), ct);
		if (!r1.IsSuccessStatusCode)
		{
			throw new RelayError($"Сервер мессенджера недоступен ({(int)r1.StatusCode})", (int)r1.StatusCode);
		}
		string nonce = (string?)(await r1.Content.ReadFromJsonAsync<JsonNode>(ct))["nonce"];
		byte[] sig = MsgCrypto.Sign(me.SignPriv, Encoding.UTF8.GetBytes("OmniMsg-auth-v1|" + me.Id + "|" + nonce));
		using HttpResponseMessage r2 = await _http.PostAsync(Base + "/v1/auth", JsonContent.Create(new
		{
			id = me.Id,
			nonce = nonce,
			sig = MsgCrypto.B64(sig),
			sign = MsgCrypto.B64(me.SignPub),
			lic = secrets.Get("license.token")
		}), ct);
		JsonNode n2 = await r2.Content.ReadFromJsonAsync<JsonNode>(ct);
		if (!r2.IsSuccessStatusCode)
		{
			throw new RelayError(((string?)n2?["error"]) ?? "Вход на сервер не удался", (int)r2.StatusCode);
		}
		_token = (string?)n2["token"];
		_tokenExp = DateTime.UtcNow.AddSeconds((long)n2["expiresIn"] - 300);
		SetMyNum((long?)n2["num"]);
	}

	private async Task SyncKeys(CancellationToken ct)
	{
		byte[] bundle = null;
		List<(long, byte[])> fresh = null;
		await _gate.WaitAsync(ct);
		try
		{
			if (_pk.Rotate() || _cfg.KeysUploadedTo != _cfg.Server)
			{
				bundle = _pk.Bundle(_me);
			}
			_vault.Put("prekeys", _pk);
		}
		finally
		{
			_gate.Release();
		}
		if (bundle != null)
		{
			bool replace = _cfg.KeysUploadedTo != _cfg.Server;
			await Api(HttpMethod.Put, "/v1/keys", new
			{
				bundle = MsgCrypto.B64(bundle),
				sig = MsgCrypto.B64(MsgCrypto.Sign(_me.SignPriv, bundle))
			}, ct);
			if (replace)
			{
				await _gate.WaitAsync(ct);
				try
				{
					_pk.Opks.Clear();
					fresh = _pk.NewOpks(100);
					_vault.Put("prekeys", _pk);
				}
				finally
				{
					_gate.Release();
				}
				await Api(HttpMethod.Put, "/v1/keys", new
				{
					opks = fresh.Select(((long, byte[]) o) => new
					{
						kid = o.Item1,
						pub = MsgCrypto.B64(o.Item2)
					}),
					replace = true
				}, ct);
				_cfg.KeysUploadedTo = _cfg.Server;
				_vault.Put("config", _cfg);
			}
		}
		long count = (long)(await Api(HttpMethod.Get, "/v1/keys/count", null, ct))["opks"];
		if (count < 30)
		{
			await _gate.WaitAsync(ct);
			try
			{
				fresh = _pk.NewOpks(100);
				_vault.Put("prekeys", _pk);
			}
			finally
			{
				_gate.Release();
			}
			await Api(HttpMethod.Put, "/v1/keys", new
			{
				opks = fresh.Select(((long, byte[]) o) => new
				{
					kid = o.Item1,
					pub = MsgCrypto.B64(o.Item2)
				})
			}, ct);
		}
	}

	private async Task NetLoop(CancellationToken ct)
	{
		TimeSpan delay = TimeSpan.FromSeconds(2L);
		while (!ct.IsCancellationRequested)
		{
			try
			{
				await Auth(ct);
				await SyncKeys(ct);
				using ClientWebSocket ws = new ClientWebSocket();
				ws.Options.KeepAliveInterval = TimeSpan.FromSeconds(25L);
				ws.Options.RemoteCertificateValidationCallback = OmniServer.ValidateCertificate;
				string wsUrl = Regex.Replace(Base, "^http", "ws") + "/v1/ws?token=" + Uri.EscapeDataString(_token);
				await ws.ConnectAsync(new Uri(wsUrl), ct);
				SetOnline(on: true, null);
				delay = TimeSpan.FromSeconds(2L);
				Flush();
				Task.Run(async () =>
				{
					try
					{
						await SyncRooms(ct);
					}
					catch (Exception ex6) when (!(ex6 is OperationCanceledException))
					{
						Log.Info("Мессенджер: общие комнаты: " + ex6.Message);
					}
				});
				HashSet<long> seen = new HashSet<long>();
				byte[] buf = new byte[65536];
				DateTime lastKeys = DateTime.UtcNow;
				while (ws.State == WebSocketState.Open && !ct.IsCancellationRequested)
				{
					using MemoryStream ms = new MemoryStream();
					WebSocketReceiveResult r;
					do
					{
						r = await ws.ReceiveAsync(buf, ct);
						if (r.MessageType == WebSocketMessageType.Close)
						{
							break;
						}
						ms.Write(buf, 0, r.Count);
					}
					while (!r.EndOfMessage);
					if (r.MessageType == WebSocketMessageType.Close)
					{
						break;
					}
					JsonNode n = JsonNode.Parse(ms.ToArray());
					JsonNode sq = n?["seq"];
					if (sq != null)
					{
						long seq = (long)sq;
						if (seen.Add(seq))
						{
							try
							{
								await Receive(MsgCrypto.UnB64((string?)n["data"]));
							}
							catch (Exception ex)
							{
								Log.Info($"Мессенджер: конверт #{seq} отброшен: {ex.Message}");
							}
						}
						await ws.SendAsync(Encoding.UTF8.GetBytes($"{{\"ack\":[{seq}]}}"), WebSocketMessageType.Text, endOfMessage: true, ct);
						Flush();
					}
					else if (n?["room"] != null)
					{
						try
						{
							await OnRoomEvent(n);
						}
						catch (Exception ex2)
						{
							Log.Info("Мессенджер: событие комнаты: " + ex2.Message);
						}
					}
					if (DateTime.UtcNow - lastKeys > TimeSpan.FromHours(1))
					{
						lastKeys = DateTime.UtcNow;
						SyncKeys(ct);
					}
					continue;
				}
				SetOnline(on: false, "Соединение с сервером прервано");
			}
			catch (OperationCanceledException) when (ct.IsCancellationRequested)
			{
				break;
			}
			catch (Exception ex4)
			{
				bool flag = ((ex4 is HttpRequestException || ex4 is WebSocketException || ex4 is TaskCanceledException) ? true : false);
				SetOnline(on: false, flag ? "Нет связи с сервером мессенджера" : ex4.Message);
				if ((!(ex4 is HttpRequestException) && !(ex4 is WebSocketException)) || 1 == 0)
				{
					Log.Info("Мессенджер: " + ex4.Message);
				}
			}
			try
			{
				await Task.Delay(delay, ct);
			}
			catch (OperationCanceledException)
			{
				break;
			}
			delay = TimeSpan.FromSeconds(Math.Min(delay.TotalSeconds * 2.0, 60.0));
		}
	}

	private async Task<PeerBundle> FetchBundle(string peer)
	{
		return PeerBundle.Parse(peer, await Api(HttpMethod.Get, "/v1/keys/" + peer, null, CancellationToken.None));
	}

	private void Queue(string to, JsonObject payload, string? msgId = null, string? chat = null, bool ephemeral = false)
	{
		if (!(to == _me.Id))
		{
			_outbox.Add(new OutItem
			{
				To = to,
				Payload = payload.ToJsonString(),
				MsgId = msgId,
				Chat = chat,
				Ephemeral = ephemeral
			});
			if (!ephemeral)
			{
				SaveOutbox();
			}
		}
	}

	public async Task Flush()
	{
		if (!_online || !_vault.Unlocked)
		{
			return;
		}
		if (!(await _flushLock.WaitAsync(0)))
		{
			_flushAgain = true;
			return;
		}
		try
		{
			JsonArray results;
			do
			{
				_flushAgain = false;
				List<(OutItem Item, byte[] Env)> batch = new List<(OutItem, byte[])>();
				HashSet<(string Chat, string Id)> changed = new HashSet<(string, string)>();
				await _gate.WaitAsync();
				try
				{
					if (_me == null)
					{
						return;
					}
					foreach (OutItem it in _outbox.Take(100).ToList())
					{
						try
						{
							List<(OutItem Item, byte[] Env)> list = batch;
							OutItem item = it;
							list.Add((item, await Encrypt(it.To, it.Payload)));
						}
						catch (RelayError relayError) when (relayError.Status == 404)
						{
							_outbox.Remove(it);
							if (it.MsgId != null && it.Chat != null)
							{
								SetStatus(it.Chat, it.MsgId, "failed");
								changed.Add((it.Chat, it.MsgId));
							}
						}
						catch (CryptographicException ex)
						{
							Log.Info("Мессенджер: не удалось зашифровать для " + it.To + ": " + ex.Message);
							_outbox.Remove(it);
							if (it.MsgId != null && it.Chat != null)
							{
								SetStatus(it.Chat, it.MsgId, "failed");
								changed.Add((it.Chat, it.MsgId));
							}
						}
					}
					SaveOutbox();
				}
				finally
				{
					_gate.Release();
				}
				foreach (var c in changed)
				{
					PublishMsg(c.Chat, c.Id);
				}
				if (batch.Count == 0)
				{
					break;
				}
				JsonNode res;
				try
				{
					res = await Api(HttpMethod.Post, "/v1/send", new
					{
						messages = batch.Select(((OutItem Item, byte[] Env) b) => new
						{
							to = b.Item.To,
							data = MsgCrypto.B64(b.Env)
						})
					}, CancellationToken.None);
				}
				catch (Exception ex2) when ((ex2 is HttpRequestException || ex2 is TaskCanceledException || ex2 is RelayError) ? true : false)
				{
					await _gate.WaitAsync();
					try
					{
						_outbox.RemoveAll((OutItem o) => o.Ephemeral);
						SaveOutbox();
					}
					finally
					{
						_gate.Release();
					}
					Log.Info("Мессенджер: отправка отложена: " + ex2.Message);
					break;
				}
				results = res?["results"] as JsonArray;
				changed.Clear();
				await _gate.WaitAsync();
				try
				{
					for (int i = 0; i < batch.Count; i++)
					{
						OutItem it2 = batch[i].Item;
						string r = ((string?)results?[i]) ?? "ok";
						if (!(r == "full"))
						{
							_outbox.Remove(it2);
							if (it2.MsgId != null && it2.Chat != null)
							{
								SetStatus(it2.Chat, it2.MsgId, (r == "ok") ? "sent" : "failed");
								changed.Add((it2.Chat, it2.MsgId));
							}
						}
					}
					SaveOutbox();
				}
				finally
				{
					_gate.Release();
				}
				foreach (var c2 in changed)
				{
					PublishMsg(c2.Chat, c2.Id);
				}
			}
			while (!(results?.Any((JsonNode jsonNode) => (string?)jsonNode == "full") ?? false) && (_outbox.Count > 0 || _flushAgain));
		}
		finally
		{
			_flushLock.Release();
		}
		hub.Publish("msg.state", StateDto());
	}

	private async Task<byte[]> Encrypt(string peer, string payload)
	{
		List<Session> sessions = _vault.Get<List<Session>>("s:" + peer) ?? new List<Session>();
		MsgContact c = _contacts.GetValueOrDefault(peer);
		if (sessions.Count == 0)
		{
			PeerBundle b = await FetchBundle(peer);
			sessions.Insert(0, Session.Initiate(_me, b));
			c = EnsurePeer(peer, b.Sign, b.Ikd);
		}
		if (c?.Ikd == null)
		{
			PeerBundle b2 = await FetchBundle(peer);
			c = EnsurePeer(peer, b2.Sign, b2.Ikd);
		}
		JsonObject inner = sessions[0].Encrypt(_me.Id, Encoding.UTF8.GetBytes(payload));
		_vault.Put("s:" + peer, sessions);
		return SealedSender.Seal(c.Ikd, Encoding.UTF8.GetBytes(inner.ToJsonString()));
	}

	private MsgContact EnsurePeer(string id, byte[]? sign, byte[]? ikd)
	{
		if (!_contacts.TryGetValue(id, out MsgContact c))
		{
			c = new MsgContact
			{
				Id = id,
				State = "known",
				Added = Now
			};
			_contacts[id] = c;
		}
		if (sign != null && MsgCrypto.IdOf(sign) == id)
		{
			c.Sign = sign;
		}
		if (ikd != null && c.Sign != null)
		{
			c.Ikd = ikd;
		}
		SaveContacts();
		return c;
	}

	private async Task Receive(byte[] env)
	{
		await _gate.WaitAsync();
		try
		{
			if (_me == null)
			{
				return;
			}
			JsonNode inner = JsonNode.Parse(SealedSender.Open(_me, env));
			string from = ((string?)inner["from"]) ?? "";
			if (MsgCrypto.NormalizeId(from) != from || from == _me.Id)
			{
				throw new CryptographicException("Неверный отправитель");
			}
			if (_contacts.TryGetValue(from, out MsgContact bc) && bc.State == "blocked")
			{
				return;
			}
			List<Session> sessions = _vault.Get<List<Session>>("s:" + from) ?? new List<Session>();
			Session next = null;
			byte[] plain = null;
			JsonNode preNode = inner["pre"];
			if (preNode != null)
			{
				PreHeader pre = preNode.Deserialize<PreHeader>(MsgJson.Options);
				Session existing = sessions.FirstOrDefault((Session session) => session.BaseKey == MsgCrypto.B64(pre.Ek));
				if (existing == null)
				{
					Session fresh = Session.Accept(_me, _pk, from, pre);
					(Session, byte[]) tuple = Session.Decrypt(fresh, inner);
					next = tuple.Item1;
					plain = tuple.Item2;
					long? opk = pre.Opk;
					if (opk.HasValue)
					{
						long kid = opk.GetValueOrDefault();
						_pk.Opks.Remove(kid);
						_vault.Put("prekeys", _pk);
					}
					EnsurePeer(from, pre.Sign, pre.Ikd);
				}
			}
			if (plain == null)
			{
				foreach (Session s in sessions)
				{
					try
					{
						(next, plain) = Session.Decrypt(s, inner);
					}
					catch (CryptographicException)
					{
						continue;
					}
					break;
				}
			}
			if (plain == null || next == null)
			{
				throw new CryptographicException("Не удалось расшифровать (нет подходящей сессии)");
			}
			sessions.RemoveAll((Session session) => session.BaseKey == next.BaseKey);
			sessions.Insert(0, next);
			if (sessions.Count > 4)
			{
				sessions.RemoveRange(4, sessions.Count - 4);
			}
			_vault.Put("s:" + from, sessions);
			JsonNode payload = JsonNode.Parse(plain);
			Dispatch(from, payload);
		}
		finally
		{
			_gate.Release();
		}
	}

	private void Dispatch(string from, JsonNode p)
	{
		string t = (string?)p["t"];
		string gid = (string?)p["gid"];
		MsgGroup group = null;
		if (gid != null && !(t == "group") && (!_groups.TryGetValue(gid, out group) || group.Left || !group.Members.Contains(from)))
		{
			return;
		}
		string chat = ((group != null) ? ("g_" + gid) : ("u_" + from));
		MsgContact contact = EnsurePeer(from, null, null);
		if (!(t != "presence"))
		{
			JsonNode? jsonNode = p["on"];
			if (jsonNode != null && !jsonNode.GetValue<bool>())
			{
				goto IL_00b0;
			}
		}
		Touch(contact);
		goto IL_00b0;
		IL_00b0:
		if (t == null)
		{
			return;
		}
		switch (t.Length)
		{
		case 3:
			switch (t[0])
			{
			case 'm':
			{
				if (!(t == "msg"))
				{
					break;
				}
				if (group == null && contact.State == "known")
				{
					contact.State = "request";
					SaveContacts();
				}
				string id3 = CleanId((string?)p["id"]);
				if (id3 == null || _vault.GetMsg<Msg>(chat, id3) != null)
				{
					break;
				}
				int ttl = ((int?)p["ttl"]).GetValueOrDefault();
				long ts = ((long?)p["ts"]) ?? NowMs;
				if (ts > NowMs + 300000 || ts < NowMs - 7776000000L)
				{
					ts = NowMs;
				}
				Msg msg = new Msg();
				msg.Id = id3;
				msg.Chat = chat;
				msg.From = from;
				msg.Text = Clip((string?)p["text"], 16000);
				msg.Ts = ts;
				msg.Status = "new";
				msg.Reply = CleanId((string?)p["reply"]);
				msg.Expires = ((ttl > 0) ? (NowMs + (long)Math.Clamp(ttl, 5, 2678400) * 1000L) : 0);
				JsonArray obj2 = p["atts"] as JsonArray;
				msg.Atts = ((obj2 != null) ? (from jsonNode3 in obj2.Take(20)
					select new MsgAtt
					{
						Name = CleanFileName((string?)jsonNode3["name"]),
						Size = ((long?)jsonNode3["size"]).GetValueOrDefault(),
						Mime = CleanMime((string?)jsonNode3["mime"]),
						Blob = CleanHex((string?)jsonNode3["blob"]),
						Key = (string?)jsonNode3["key"],
						Sha = (string?)jsonNode3["sha"],
						State = "remote",
						Voice = (jsonNode3["voice"]?.GetValue<bool>() ?? false),
						Duration = ((double?)jsonNode3["duration"]).GetValueOrDefault()
					}).ToList() : null) ?? new List<MsgAtt>();
				Msg m3 = msg;
				_vault.PutMsg(chat, id3, m3);
				if (m3.Expires > 0)
				{
					_exp[chat + "|" + id3] = m3.Expires;
					_vault.Put("exp", _exp);
				}
				MsgChat meta = Chat(chat);
				meta.Unread++;
				meta.LastText = Preview(m3);
				meta.LastTs = Math.Max(meta.LastTs, ts);
				SaveChats();
				Queue(from, Payload("rcpt", gid, new JsonObject
				{
					["ids"] = new JsonArray((JsonNode?)id3),
					["k"] = "d"
				}));
				hub.Publish("msg.message", new
				{
					chat = chat,
					message = m3
				});
				hub.Publish("msg.chats");
				NotifyNew(contact, group, m3);
				{
					foreach (var (a, i) in m3.Atts.Select((MsgAtt item, int item2) => (a: item, i: item2)))
					{
						if (a.Size <= 26214400 && a.Blob != null)
						{
							Download(chat, id3, i);
						}
					}
					break;
				}
			}
			case 'd':
			{
				if (!(t == "del"))
				{
					break;
				}
				JsonArray obj3 = p["ids"] as JsonArray;
				List<string> ids = ((obj3 != null) ? obj3.Select((JsonNode x) => CleanId((string?)x)).OfType<string>().Take(500)
					.ToList() : null) ?? new List<string>();
				List<string> gone = new List<string>();
				foreach (string id4 in ids)
				{
					Msg m4 = _vault.GetMsg<Msg>(chat, id4);
					if (m4 != null && !(m4.From != from))
					{
						DeleteLocal(chat, m4);
						gone.Add(id4);
					}
				}
				if (gone.Count > 0)
				{
					hub.Publish("msg.deleted", new
					{
						chat = chat,
						ids = gone
					});
				}
				break;
			}
			case 'p':
				if (t == "pin")
				{
					OnPin(chat, from, contact, p);
				}
				break;
			case 't':
				if (t == "ttl")
				{
					int v = Math.Clamp(((int?)p["v"]).GetValueOrDefault(), 0, 2678400);
					Chat(chat).Ttl = v;
					SaveChats();
					AddSys(chat, DisplayName(contact) + ": " + ((v == 0) ? "исчезающие сообщения выключены" : ("сообщения исчезают через " + TtlText(v))));
					hub.Publish("msg.chats");
				}
				break;
			}
			break;
		case 4:
			switch (t[0])
			{
			case 'e':
				if (t == "edit")
				{
					string id2 = CleanId((string?)p["id"]);
					Msg m2 = ((id2 == null) ? null : _vault.GetMsg<Msg>(chat, id2));
					if (m2 != null && !(m2.From != from))
					{
						m2.Text = Clip((string?)p["text"], 16000);
						m2.Edited = true;
						_vault.PutMsg(chat, m2.Id, m2);
						hub.Publish("msg.update", new
						{
							chat = chat,
							message = m2
						});
					}
				}
				break;
			case 'r':
			{
				if (!(t == "rcpt"))
				{
					break;
				}
				string k = (((string?)p["k"] == "r") ? "read" : "delivered");
				JsonArray obj = p["ids"] as JsonArray;
				{
					foreach (string id in ((obj != null) ? obj.Select((JsonNode x) => CleanId((string?)x)).OfType<string>().Take(500) : null) ?? Array.Empty<string>())
					{
						Msg m = _vault.GetMsg<Msg>(chat, id);
						if (m != null && !(m.From != "") && Rank(k) > Rank(m.Status))
						{
							m.Status = k;
							_vault.PutMsg(chat, id, m);
							hub.Publish("msg.update", new
							{
								chat = chat,
								message = m
							});
						}
					}
					break;
				}
			}
			case 'c':
				if (t == "call" && group == null)
				{
					OnCall(from, contact, p);
				}
				break;
			}
			break;
		case 5:
			switch (t[0])
			{
			case 'r':
				if (t == "react")
				{
					OnReact(chat, from, p);
				}
				break;
			case 'g':
				if (t == "group")
				{
					OnGroup(from, p);
				}
				break;
			}
			break;
		case 6:
			switch (t[0])
			{
			case 't':
				if (t == "typing" && _chats.ContainsKey(chat))
				{
					hub.Publish("msg.typing", new
					{
						chat = chat,
						from = from,
						name = DisplayName(contact)
					});
				}
				break;
			case 'g':
				if (t == "gleave" && group != null)
				{
					group.Members.Remove(from);
					group.Admins.Remove(from);
					if (group.Admins.Count == 0 && group.Members.Count > 0)
					{
						group.Admins.Add(group.Members.Min());
					}
					SaveGroups();
					AddSys(chat, DisplayName(contact) + " вышел(а) из группы");
					hub.Publish("msg.chats");
				}
				break;
			}
			break;
		case 7:
		{
			if (!(t == "profile"))
			{
				break;
			}
			contact.Name = CleanName((string?)p["name"]);
			contact.Bio = Clip((string?)p["bio"], 300);
			contact.Avatar = CleanAvatar((string?)p["avatar"]);
			long? num = (long?)p["num"];
			if (num.HasValue)
			{
				long pn = num.GetValueOrDefault();
				if (pn > 0)
				{
					contact.Num = pn;
				}
			}
			JsonNode? jsonNode2 = p["req"];
			if (jsonNode2 != null && jsonNode2.GetValue<bool>() && contact.State == "known")
			{
				contact.State = "request";
				Chat("u_" + from).LastTs = NowMs;
				SaveChats();
				hub.Notify("Мессенджер", DisplayName(contact) + " хочет добавить вас в контакты", "messenger");
			}
			SaveContacts();
			hub.Publish("msg.chats");
			break;
		}
		case 8:
			if (t == "presence")
			{
				OnPresence(contact, p);
			}
			break;
		}
	}

	private void OnGroup(string from, JsonNode p)
	{
		string gid = CleanHex((string?)p["gid"]);
		if (gid == null)
		{
			return;
		}
		JsonArray obj = p["members"] as JsonArray;
		List<string> members = ((obj != null) ? obj.Select((JsonNode x) => MsgCrypto.NormalizeId((string?)x)).OfType<string>().Distinct()
			.Take(200)
			.ToList() : null) ?? new List<string>();
		JsonArray obj2 = p["admins"] as JsonArray;
		List<string> admins = ((obj2 != null) ? obj2.Select((JsonNode x) => MsgCrypto.NormalizeId((string?)x)).OfType<string>().Where(members.Contains)
			.Distinct()
			.ToList() : null) ?? new List<string>();
		string name = Clip((string?)p["name"], 80);
		string chat = "g_" + gid;
		string fromName = DisplayName(EnsurePeer(from, null, null));
		if (!_groups.TryGetValue(gid, out MsgGroup g))
		{
			if (!admins.Contains(from) || !members.Contains(_me.Id))
			{
				return;
			}
			g = new MsgGroup
			{
				Id = gid,
				Name = ((name.Length > 0) ? name : "Группа"),
				Members = members,
				Admins = admins
			};
			_groups[gid] = g;
			SaveGroups();
			MsgChat meta = Chat(chat);
			meta.LastTs = NowMs;
			SaveChats();
			AddSys(chat, fromName + " добавил(а) вас в группу «" + g.Name + "»");
			foreach (string m in members.Where((string text) => text != _me.Id && (!_contacts.TryGetValue(text, out MsgContact value) || value.State != "contact")))
			{
				EnsurePeer(m, null, null);
				Queue(m, ProfilePayload(request: false));
			}
			hub.Notify("Мессенджер", "Вас добавили в группу «" + g.Name + "»", "messenger");
		}
		else
		{
			if (!g.Admins.Contains(from))
			{
				return;
			}
			List<string> added = members.Except(g.Members).ToList();
			List<string> removed = g.Members.Except(members).ToList();
			if (name.Length > 0 && name != g.Name)
			{
				AddSys(chat, fromName + " переименовал(а) группу в «" + name + "»");
				g.Name = name;
			}
			g.Members = members;
			g.Admins = ((admins.Count > 0) ? admins : g.Admins);
			foreach (string a in added.Where((string text) => text != _me.Id))
			{
				EnsurePeer(a, null, null);
				AddSys(chat, fromName + " добавил(а) " + DisplayName(_contacts[a]));
				if (!_contacts.TryGetValue(a, out MsgContact c) || c.State != "contact")
				{
					Queue(a, ProfilePayload(request: false));
				}
			}
			foreach (string r in removed)
			{
				AddSys(chat, (r == _me.Id) ? (fromName + " исключил(а) вас из группы") : (fromName + " исключил(а) " + DisplayName(EnsurePeer(r, null, null))));
			}
			if (!members.Contains(_me.Id))
			{
				g.Left = true;
			}
			SaveGroups();
		}
		hub.Publish("msg.chats");
	}

	private void NotifyNew(MsgContact c, MsgGroup? g, Msg m)
	{
		if (!(_cfg.Notify == "off"))
		{
			string who = DisplayName(c);
			bool anon = _cfg.Notify == "none";
			string title;
			if (anon)
			{
				title = "Мессенджер";
			}
			else
			{
				title = ((g != null) ? (who + " · " + g.Name) : who);
			}
			string body = ((_cfg.Notify == "full") ? Preview(m) : "Новое сообщение");
			hub.Notify(title, body, "messenger", "info", new
			{
				chat = m.Chat,
				im = true,
				inApp = _cfg.InApp,
				name = (anon ? null : who),
				group = (anon ? null : g?.Name),
				avatar = (anon ? null : c.Avatar),
				seed = (anon ? null : c.Id)
			});
		}
	}

	public async Task<object> Chats()
	{
		await _gate.WaitAsync();
		try
		{
			RequireOpen();
			return (from m in _chats.Values
				where ChatDto(m) != null
				orderby IsRoom(m.Id) descending, m.Id != "r_news", m.Pinned descending, m.LastTs descending
				select m).Select(ChatDto).ToList();
		}
		finally
		{
			_gate.Release();
		}
	}

	private object? ChatDto(MsgChat m)
	{
		if (IsRoom(m.Id))
		{
			if (_me != null)
			{
				return RoomChatDto(m);
			}
			return null;
		}
		string id;
		if (m.Id.StartsWith("u_"))
		{
			Dictionary<string, MsgContact> contacts = _contacts;
			id = m.Id;
			MsgContact c = contacts.GetValueOrDefault(id.Substring(2, id.Length - 2));
			if (c == null)
			{
				return null;
			}
			return new
			{
				id = m.Id,
				kind = "direct",
				peer = c.Id,
				num = c.Num,
				title = DisplayName(c),
				avatar = c.Avatar,
				unread = m.Unread,
				lastText = m.LastText,
				lastTs = m.LastTs,
				ttl = m.Ttl,
				pinned = m.Pinned,
				state = c.State,
				verified = c.Verified,
				bio = c.Bio,
				pins = m.Pins,
				presence = PresenceDto(c)
			};
		}
		Dictionary<string, MsgGroup> groups = _groups;
		id = m.Id;
		MsgGroup g = groups.GetValueOrDefault(id.Substring(2, id.Length - 2));
		if (g == null)
		{
			return null;
		}
		return new
		{
			id = m.Id,
			kind = "group",
			peer = (string)null,
			title = g.Name,
			avatar = (string)null,
			unread = m.Unread,
			lastText = m.LastText,
			lastTs = m.LastTs,
			ttl = m.Ttl,
			pinned = m.Pinned,
			state = (g.Left ? "left" : "member"),
			verified = false,
			bio = $"{g.Members.Count} участн.",
			pins = m.Pins,
			members = g.Members.Select((string text) => (!(text == _me.Id)) ? new
			{
				id = text,
				name = DisplayName(EnsurePeer(text, null, null)),
				avatar = _contacts[text].Avatar,
				admin = g.Admins.Contains(text),
				contact = (_contacts[text].State == "contact")
			} : new
			{
				id = text,
				name = _profile.Name + " (вы)",
				avatar = _profile.Avatar,
				admin = g.Admins.Contains(text),
				contact = true
			}).ToList(),
			isAdmin = g.Admins.Contains(_me.Id)
		};
	}

	public async Task<object> Messages(string chat, int limit, long? before)
	{
		if (IsRoom(chat) && before.HasValue)
		{
			long bt = before.GetValueOrDefault();
			await FetchOlderRoom(chat, bt);
		}
		await _gate.WaitAsync();
		try
		{
			RequireOpen();
			List<Msg> all = (from m in _vault.Msgs<Msg>(chat)
				orderby m.Ts
				select m).ToList();
			IEnumerable<Msg> source;
			if (before.HasValue)
			{
				long b = before.GetValueOrDefault();
				source = all.Where((Msg m) => m.Ts < b);
			}
			else
			{
				IEnumerable<Msg> enumerable = all;
				source = enumerable;
			}
			List<Msg> slice = source.TakeLast(Math.Clamp(limit, 1, 500)).ToList();
			bool more = all.Count > 0 && slice.Count > 0 && all[0].Ts < slice[0].Ts;
			if (IsRoom(chat) && slice.Count > 0)
			{
				long? num = SeqOf(slice[0].Id);
				if (num.HasValue && num.GetValueOrDefault() > 1)
				{
					more = true;
				}
			}
			return new
			{
				messages = slice,
				more = more
			};
		}
		finally
		{
			_gate.Release();
		}
	}

	public async Task<object> Send(string chat, JsonNode b)
	{
		string text = Clip((string?)b["text"], 16000).Trim();
		JsonArray obj = b["files"] as JsonArray;
		List<string> files = ((obj != null) ? obj.Select((JsonNode jsonNode) => (string?)jsonNode).OfType<string>().ToList() : null) ?? new List<string>();
		JsonArray inline = b["inline"] as JsonArray;
		if (text.Length == 0 && files.Count == 0 && (inline == null || inline.Count == 0))
		{
			throw new ApiException("Пустое сообщение");
		}
		List<string> recipients = new List<string>();
		await _gate.WaitAsync();
		try
		{
			RequireOpen();
			if (!IsRoom(chat))
			{
				recipients = Recipients(chat);
			}
		}
		finally
		{
			_gate.Release();
		}
		List<(MsgAtt Att, byte[] Plain)> atts = new List<(MsgAtt, byte[])>();
		foreach (string f in files)
		{
			FileInfo fi = new FileInfo(f);
			if (!fi.Exists)
			{
				throw new ApiException("Файл не найден: " + f);
			}
			if (fi.Length > 5242880)
			{
				throw new ApiException("«" + fi.Name + "» больше 5 МБ — так много отправить нельзя");
			}
			List<(MsgAtt Att, byte[] Plain)> list = atts;
			MsgAtt item = new MsgAtt
			{
				Name = CleanFileName(fi.Name),
				Size = fi.Length,
				Mime = MimeOf(fi.Name)
			};
			list.Add((item, await File.ReadAllBytesAsync(f)));
		}
		foreach (JsonNode x in inline ?? new JsonArray())
		{
			byte[] data = MsgCrypto.UnB64((string?)x["data"]);
			bool isVoice = x["voice"]?.GetValue<bool>() ?? false;
			if (data.Length == 0)
			{
				throw new ApiException(isVoice ? "Голосовое пустое: микрофон не записал звук. Выберите другой микрофон (правый клик по кнопке микрофона)" : "Вложение пустое");
			}
			if ((long)data.Length > 5242880L)
			{
				throw new ApiException($"Вложение весит {(double)data.Length / 1048576.0:0.#} МБ, а отправить можно до 5 МБ");
			}
			atts.Add((new MsgAtt
			{
				Name = CleanFileName((string?)x["name"]),
				Size = data.Length,
				Mime = CleanMime((string?)x["mime"]),
				Voice = (x["voice"]?.GetValue<bool>() ?? false),
				Duration = ((double?)x["duration"]).GetValueOrDefault()
			}, data));
		}
		if (IsRoom(chat))
		{
			return await SendRoom(chat, text, atts, (string?)b["reply"]);
		}
		if (atts.Count > 0 && !_online)
		{
			throw new ApiException("Файлы можно отправить только при связи с сервером");
		}
		foreach (var item2 in atts)
		{
			MsgAtt item = item2.Att;
			byte[] plain = item2.Plain;
			byte[] key = MsgCrypto.Random(32);
			byte[] enc = MsgCrypto.Seal(key, plain);
			using ByteArrayContent content = new ByteArrayContent(enc);
			if (_token == null || _tokenExp < DateTime.UtcNow)
			{
				await Auth(CancellationToken.None);
			}
			using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, Base + "/v1/blobs")
			{
				Content = content
			};
			req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
			using HttpResponseMessage res = await _http.SendAsync(req);
			JsonNode rn = JsonNode.Parse(await res.Content.ReadAsStringAsync());
			if (!res.IsSuccessStatusCode)
			{
				throw new ApiException(((string?)rn?["error"]) ?? "Не удалось загрузить файл");
			}
			item.Blob = (string?)rn["id"];
			item.Key = MsgCrypto.B64(key);
			item.Sha = MsgCrypto.B64(SHA256.HashData(plain));
		}
		await _gate.WaitAsync();
		Msg m;
		try
		{
			RequireOpen();
			MsgChat meta = Chat(chat);
			m = new Msg
			{
				Id = Convert.ToHexString(MsgCrypto.Random(16)).ToLowerInvariant(),
				Chat = chat,
				From = "",
				Text = text,
				Ts = NowMs,
				Status = "queued",
				Reply = CleanId((string?)b["reply"]),
				Expires = ((meta.Ttl > 0) ? (NowMs + (long)meta.Ttl * 1000L) : 0)
			};
			foreach (var item3 in atts)
			{
				MsgAtt att = item3.Att;
				byte[] plain2 = item3.Plain;
				att.File = _vault.SaveFile(plain2);
				att.State = "ok";
				m.Atts.Add(att);
			}
			MessengerService messengerService = this;
			object gid;
			if (!chat.StartsWith("g_"))
			{
				gid = null;
			}
			else
			{
				string text2 = chat;
				gid = text2.Substring(2, text2.Length - 2);
			}
			JsonObject payload = messengerService.Payload("msg", (string?)gid, new JsonObject
			{
				["id"] = m.Id,
				["ts"] = m.Ts,
				["text"] = text,
				["reply"] = m.Reply,
				["ttl"] = ((meta.Ttl > 0) ? ((JsonNode)meta.Ttl) : null),
				["atts"] = ((m.Atts.Count == 0) ? null : new JsonArray(((IEnumerable<MsgAtt>)m.Atts).Select((Func<MsgAtt, JsonNode>)((MsgAtt a) => new JsonObject
				{
					["name"] = a.Name,
					["size"] = a.Size,
					["mime"] = a.Mime,
					["blob"] = a.Blob,
					["key"] = a.Key,
					["sha"] = a.Sha,
					["voice"] = (a.Voice ? ((JsonNode)true) : null),
					["duration"] = ((a.Duration > 0.0) ? ((JsonNode)a.Duration) : null)
				})).ToArray()))
			});
			_vault.PutMsg(chat, m.Id, m);
			if (m.Expires > 0)
			{
				_exp[chat + "|" + m.Id] = m.Expires;
				_vault.Put("exp", _exp);
			}
			meta.LastText = Preview(m);
			meta.LastTs = m.Ts;
			SaveChats();
			if (chat.StartsWith("u_"))
			{
				Dictionary<string, MsgContact> contacts = _contacts;
				string text2 = chat;
				if (contacts.TryGetValue(text2.Substring(2, text2.Length - 2), out MsgContact c) && c.State == "request")
				{
					AcceptLocked(c);
				}
			}
			foreach (string r in recipients)
			{
				Queue(r, (JsonObject)payload.DeepClone(), m.Id, chat);
			}
			if (recipients.Count == 0)
			{
				m.Status = "sent";
			}
		}
		finally
		{
			_gate.Release();
		}
		hub.Publish("msg.chats");
		Flush();
		return m;
	}

	private List<string> Recipients(string chat)
	{
		if (chat.StartsWith("u_"))
		{
			Dictionary<string, MsgContact> contacts = _contacts;
			string text = chat;
			MsgContact c = contacts.GetValueOrDefault(text.Substring(2, text.Length - 2)) ?? throw new ApiException("Чат не найден", 404);
			if (c.State == "blocked")
			{
				throw new ApiException("Контакт заблокирован");
			}
			int num = 1;
			List<string> list = new List<string>(num);
			CollectionsMarshal.SetCount(list, num);
			Span<string> span = CollectionsMarshal.AsSpan(list);
			int index = 0;
			span[index] = c.Id;
			return list;
		}
		if (chat.StartsWith("g_"))
		{
			Dictionary<string, MsgGroup> groups = _groups;
			string text = chat;
			if (groups.TryGetValue(text.Substring(2, text.Length - 2), out MsgGroup g))
			{
				if (g.Left)
				{
					throw new ApiException("Вы больше не участник этой группы");
				}
				return g.Members.Where((string x) => x != _me.Id && (!_contacts.TryGetValue(x, out MsgContact value) || !(value.State == "blocked"))).ToList();
			}
		}
		throw new ApiException("Чат не найден", 404);
	}

	public async Task<object> Read(string chat)
	{
		await _gate.WaitAsync();
		try
		{
			RequireOpen();
			if (!_chats.TryGetValue(chat, out MsgChat meta))
			{
				return new
				{
					ok = true
				};
			}
			meta.Unread = 0;
			SaveChats();
			object obj;
			string key;
			if (!chat.StartsWith("g_"))
			{
				obj = null;
			}
			else
			{
				key = chat;
				obj = key.Substring(2, key.Length - 2);
			}
			string gid = (string)obj;
			Dictionary<string, JsonArray> bySender = new Dictionary<string, JsonArray>();
			foreach (Msg m in from msg in _vault.Msgs<Msg>(chat)
				where msg.From != "" && msg.Status == "new"
				select msg)
			{
				m.Status = "read";
				_vault.PutMsg(chat, m.Id, m);
				if (!bySender.TryGetValue(m.From, out var arr))
				{
					arr = (bySender[m.From] = new JsonArray());
				}
				arr.Add(m.Id);
			}
			if (!IsRoom(chat))
			{
				foreach (KeyValuePair<string, JsonArray> item in bySender)
				{
					item.Deconstruct(out key, out var value);
					string to = key;
					JsonArray ids = value;
					Queue(to, Payload("rcpt", gid, new JsonObject
					{
						["ids"] = ids,
						["k"] = "r"
					}));
				}
			}
		}
		finally
		{
			_gate.Release();
		}
		hub.Publish("msg.chats");
		Flush();
		return new
		{
			ok = true
		};
	}

	public async Task Typing(string chat)
	{
		await _gate.WaitAsync();
		try
		{
			RequireOpen();
			if (!_online || IsRoom(chat) || (_typingSent.TryGetValue(chat, out var last) && DateTime.UtcNow - last < TimeSpan.FromSeconds(4L)))
			{
				return;
			}
			_typingSent[chat] = DateTime.UtcNow;
			object obj;
			if (!chat.StartsWith("g_"))
			{
				obj = null;
			}
			else
			{
				obj = chat.Substring(2, chat.Length - 2);
			}
			string gid = (string)obj;
			foreach (string r in Recipients(chat))
			{
				Queue(r, Payload("typing", gid, new JsonObject()), null, null, ephemeral: true);
			}
		}
		finally
		{
			_gate.Release();
		}
		Flush();
	}

	public async Task<object> SetTtl(string chat, int seconds)
	{
		seconds = Math.Clamp(seconds, 0, 2678400);
		if (IsRoom(chat))
		{
			throw new ApiException("В общих чатах исчезающие сообщения не включаются");
		}
		await _gate.WaitAsync();
		try
		{
			RequireOpen();
			List<string> rec = Recipients(chat);
			Chat(chat).Ttl = seconds;
			SaveChats();
			AddSys(chat, (seconds == 0) ? "Вы выключили исчезающие сообщения" : ("Вы включили исчезающие сообщения: " + TtlText(seconds)));
			object obj;
			if (!chat.StartsWith("g_"))
			{
				obj = null;
			}
			else
			{
				obj = chat.Substring(2, chat.Length - 2);
			}
			string gid = (string)obj;
			foreach (string r in rec)
			{
				Queue(r, Payload("ttl", gid, new JsonObject { ["v"] = seconds }));
			}
		}
		finally
		{
			_gate.Release();
		}
		hub.Publish("msg.chats");
		Flush();
		return new
		{
			ok = true
		};
	}

	public async Task<object> SetPinned(string chat, bool pinned)
	{
		await _gate.WaitAsync();
		try
		{
			RequireOpen();
			Chat(chat).Pinned = pinned;
			SaveChats();
		}
		finally
		{
			_gate.Release();
		}
		hub.Publish("msg.chats");
		return new
		{
			ok = true
		};
	}

	public async Task<object> DeleteMessages(string chat, List<string> ids, bool everyone)
	{
		if (IsRoom(chat))
		{
			return await DeleteRoomMessages(chat, ids, everyone);
		}
		await _gate.WaitAsync();
		List<string> gone = new List<string>();
		try
		{
			RequireOpen();
			JsonArray mine = new JsonArray();
			foreach (string id in ids.Select(CleanId).OfType<string>())
			{
				Msg m = _vault.GetMsg<Msg>(chat, id);
				if (m != null)
				{
					if (everyone && m.From == "")
					{
						mine.Add(id);
					}
					DeleteLocal(chat, m);
					gone.Add(id);
				}
			}
			if (everyone && mine.Count > 0)
			{
				object obj;
				if (!chat.StartsWith("g_"))
				{
					obj = null;
				}
				else
				{
					obj = chat.Substring(2, chat.Length - 2);
				}
				string gid = (string)obj;
				foreach (string r in Recipients(chat))
				{
					Queue(r, Payload("del", gid, new JsonObject { ["ids"] = mine.DeepClone() }));
				}
			}
		}
		finally
		{
			_gate.Release();
		}
		hub.Publish("msg.deleted", new
		{
			chat = chat,
			ids = gone
		});
		Flush();
		return new
		{
			ok = true,
			deleted = gone.Count
		};
	}

	public async Task<object> Edit(string chat, string id, string text)
	{
		text = Clip(text, 16000).Trim();
		if (text.Length == 0)
		{
			throw new ApiException("Пустой текст");
		}
		if (IsRoom(chat))
		{
			throw new ApiException("В общих чатах сообщения не редактируются — удалите и отправьте заново");
		}
		await _gate.WaitAsync();
		Msg m;
		try
		{
			RequireOpen();
			m = _vault.GetMsg<Msg>(chat, id) ?? throw new ApiException("Сообщение не найдено", 404);
			if (m.From != "")
			{
				throw new ApiException("Можно править только свои сообщения");
			}
			m.Text = text;
			m.Edited = true;
			_vault.PutMsg(chat, id, m);
			object obj;
			if (!chat.StartsWith("g_"))
			{
				obj = null;
			}
			else
			{
				obj = chat.Substring(2, chat.Length - 2);
			}
			string gid = (string)obj;
			foreach (string r in Recipients(chat))
			{
				Queue(r, Payload("edit", gid, new JsonObject
				{
					["id"] = id,
					["text"] = text
				}));
			}
		}
		finally
		{
			_gate.Release();
		}
		hub.Publish("msg.update", new
		{
			chat = chat,
			message = m
		});
		Flush();
		return m;
	}

	public async Task<object> ClearChat(string chat, bool remove)
	{
		if (remove && IsRoom(chat))
		{
			throw new ApiException("Официальные чаты закреплены у всех — их нельзя удалить");
		}
		await _gate.WaitAsync();
		try
		{
			RequireOpen();
			foreach (Msg m in _vault.Msgs<Msg>(chat))
			{
				foreach (MsgAtt a in m.Atts)
				{
					_vault.DeleteFile(a.File);
				}
			}
			_vault.DelChat(chat);
			foreach (string k in _exp.Keys.Where((string text2) => text2.StartsWith(chat + "|")).ToList())
			{
				_exp.Remove(k);
			}
			_vault.Put("exp", _exp);
			MsgChat meta;
			if (remove)
			{
				if (chat.StartsWith("g_"))
				{
					Dictionary<string, MsgGroup> groups = _groups;
					string text = chat;
					if (groups.TryGetValue(text.Substring(2, text.Length - 2), out MsgGroup g))
					{
						if (!g.Left)
						{
							foreach (string r in g.Members.Where((string x) => x != _me.Id))
							{
								Queue(r, Payload("gleave", g.Id, new JsonObject()));
							}
						}
						_groups.Remove(g.Id);
						SaveGroups();
					}
				}
				_chats.Remove(chat);
			}
			else if (_chats.TryGetValue(chat, out meta))
			{
				meta.LastText = "";
				meta.Unread = 0;
			}
			SaveChats();
		}
		finally
		{
			_gate.Release();
		}
		hub.Publish("msg.chats");
		Flush();
		return new
		{
			ok = true
		};
	}

	private async Task Download(string chat, string id, int idx)
	{
		await _gate.WaitAsync();
		MsgAtt att;
		try
		{
			Msg m = _vault.GetMsg<Msg>(chat, id);
			if (m == null || idx >= m.Atts.Count)
			{
				return;
			}
			att = m.Atts[idx];
			string state = att.State;
			bool flag = ((state == "ok" || state == "loading") ? true : false);
			if (flag || att.Blob == null || (att.Key == null && !IsRoom(chat)))
			{
				return;
			}
			att.State = "loading";
			_vault.PutMsg(chat, id, m);
			hub.Publish("msg.update", new
			{
				chat = chat,
				message = m
			});
		}
		finally
		{
			_gate.Release();
		}
		string file = null;
		string state2;
		try
		{
			if (_token == null || _tokenExp < DateTime.UtcNow)
			{
				await Auth(CancellationToken.None);
			}
			using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, Base + (IsRoom(chat) ? "/v1/rooms/blobs/" : "/v1/blobs/") + att.Blob);
			req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
			using HttpResponseMessage res = await _http.SendAsync(req);
			if (!res.IsSuccessStatusCode)
			{
				throw new IOException((res.StatusCode == HttpStatusCode.NotFound) ? "файл удалён с сервера" : $"код {(int)res.StatusCode}");
			}
			byte[] enc = await res.Content.ReadAsByteArrayAsync();
			byte[] plain = (IsRoom(chat) ? enc : MsgCrypto.Open(MsgCrypto.UnB64(att.Key), enc));
			if (att.Sha != null && MsgCrypto.B64(SHA256.HashData(plain)) != att.Sha)
			{
				throw new CryptographicException("контрольная сумма не совпала");
			}
			file = _vault.SaveFile(plain);
			state2 = "ok";
		}
		catch (Exception ex)
		{
			Log.Info("Мессенджер: вложение не скачано: " + ex.Message);
			state2 = "error";
		}
		await _gate.WaitAsync();
		try
		{
			Msg m2 = _vault.GetMsg<Msg>(chat, id);
			if (m2 == null || idx >= m2.Atts.Count)
			{
				_vault.DeleteFile(file);
				return;
			}
			m2.Atts[idx].State = state2;
			m2.Atts[idx].File = file;
			_vault.PutMsg(chat, id, m2);
			hub.Publish("msg.update", new
			{
				chat = chat,
				message = m2
			});
		}
		finally
		{
			_gate.Release();
		}
	}

	public async Task<object> FetchAttachment(string chat, string id, int idx)
	{
		await _gate.WaitAsync();
		try
		{
			RequireOpen();
			Msg m = _vault.GetMsg<Msg>(chat, id) ?? throw new ApiException("Сообщение не найдено", 404);
			if (idx < 0 || idx >= m.Atts.Count)
			{
				throw new ApiException("Вложение не найдено", 404);
			}
			if (m.Atts[idx].State == "error")
			{
				m.Atts[idx].State = "remote";
				_vault.PutMsg(chat, id, m);
			}
		}
		finally
		{
			_gate.Release();
		}
		await Download(chat, id, idx);
		return new
		{
			ok = true
		};
	}

	public async Task<(byte[] Data, MsgAtt Att)> ReadAttachment(string chat, string id, int idx)
	{
		await _gate.WaitAsync();
		try
		{
			RequireOpen();
			Msg m = _vault.GetMsg<Msg>(chat, id) ?? throw new ApiException("Сообщение не найдено", 404);
			if (idx < 0 || idx >= m.Atts.Count || m.Atts[idx].File == null)
			{
				throw new ApiException("Файл ещё не загружен", 404);
			}
			return (Data: _vault.ReadFile(m.Atts[idx].File), Att: m.Atts[idx]);
		}
		finally
		{
			_gate.Release();
		}
	}

	public async Task<object> SaveAttachment(string chat, string id, int idx, string? dir)
	{
		(byte[], MsgAtt) tuple = await ReadAttachment(chat, id, idx);
		byte[] data = tuple.Item1;
		MsgAtt att = tuple.Item2;
		string folder = ((!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir)) ? dir : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"));
		Directory.CreateDirectory(folder);
		string name = ((att.Name.Length > 0) ? att.Name : "file");
		string path = Path.Combine(folder, name);
		int i = 1;
		while (File.Exists(path))
		{
			path = Path.Combine(folder, $"{Path.GetFileNameWithoutExtension(name)} ({i}){Path.GetExtension(name)}");
			i++;
		}
		await File.WriteAllBytesAsync(path, data);
		return new { path };
	}

	public async Task<object> Contacts()
	{
		await _gate.WaitAsync();
		try
		{
			RequireOpen();
			return (from c in _contacts.Values.Where((MsgContact c) =>
				{
					switch (c.State)
					{
					case "contact":
					case "request":
					case "blocked":
						return true;
					default:
						return false;
					}
				}).OrderBy((MsgContact c) => DisplayName(c), StringComparer.CurrentCultureIgnoreCase)
				select new
				{
					id = c.Id,
					pretty = MsgCrypto.PrettyId(c.Id),
					num = c.Num,
					name = DisplayName(c),
					profileName = c.Name,
					alias = c.Alias,
					bio = c.Bio,
					avatar = c.Avatar,
					state = c.State,
					verified = c.Verified
				}).ToList();
		}
		finally
		{
			_gate.Release();
		}
	}

	public async Task<object> AddContact(string code, string? alias)
	{
		long? num = null;
		string id = MsgCrypto.NormalizeId(code);
		if (id == null)
		{
			id = (await ResolveNum(code)) ?? throw new ApiException("Введите ID собеседника — несколько цифр, например 482913");
			num = long.Parse(new string(code.Where(char.IsDigit).ToArray()));
		}
		await _gate.WaitAsync();
		try
		{
			RequireOpen();
			if (id == _me.Id)
			{
				throw new ApiException("Это ваш собственный код");
			}
		}
		finally
		{
			_gate.Release();
		}
		PeerBundle b;
		try
		{
			b = await FetchBundle(id);
		}
		catch (RelayError relayError) when (relayError.Status == 404)
		{
			throw new ApiException("Пользователь с таким кодом не найден", 404);
		}
		catch (HttpRequestException)
		{
			throw new ApiException("Нет связи с сервером мессенджера");
		}
		await _gate.WaitAsync();
		try
		{
			MsgContact c = EnsurePeer(id, b.Sign, b.Ikd);
			if (num.HasValue)
			{
				c.Num = num;
			}
			if (!string.IsNullOrWhiteSpace(alias))
			{
				c.Alias = CleanName(alias);
			}
			c.State = "contact";
			SaveContacts();
			List<Session> sessions = _vault.Get<List<Session>>("s:" + id) ?? new List<Session>();
			if (sessions.Count == 0)
			{
				sessions.Add(Session.Initiate(_me, b));
				_vault.Put("s:" + id, sessions);
			}
			MsgChat meta = Chat("u_" + id);
			meta.LastTs = NowMs;
			SaveChats();
			Queue(id, ProfilePayload(request: true));
		}
		finally
		{
			_gate.Release();
		}
		hub.Publish("msg.chats");
		Flush();
		return new
		{
			chat = "u_" + id
		};
	}

	public async Task<object> UpdateContact(string id, JsonNode b)
	{
		await _gate.WaitAsync();
		try
		{
			RequireOpen();
			MsgContact c = _contacts.GetValueOrDefault(id) ?? throw new ApiException("Контакт не найден", 404);
			if (b["alias"] != null)
			{
				c.Alias = CleanName((string?)b["alias"]);
			}
			if (b["verified"] != null)
			{
				c.Verified = b.Bool("verified");
			}
			switch ((string?)b["action"])
			{
			case "accept":
				AcceptLocked(c);
				break;
			case "block":
				c.State = "blocked";
				break;
			case "unblock":
				c.State = "contact";
				break;
			}
			SaveContacts();
		}
		finally
		{
			_gate.Release();
		}
		hub.Publish("msg.chats");
		Flush();
		return new
		{
			ok = true
		};
	}

	private void AcceptLocked(MsgContact c)
	{
		if (!(c.State == "contact"))
		{
			c.State = "contact";
			SaveContacts();
			Queue(c.Id, ProfilePayload(request: false));
		}
	}

	public async Task<object> RemoveContact(string id)
	{
		await _gate.WaitAsync();
		try
		{
			RequireOpen();
			string chat = "u_" + id;
			foreach (Msg m in _vault.Msgs<Msg>(chat))
			{
				foreach (MsgAtt a in m.Atts)
				{
					_vault.DeleteFile(a.File);
				}
			}
			_vault.DelChat(chat);
			_chats.Remove(chat);
			SaveChats();
			if (_groups.Values.Any((MsgGroup g) => !g.Left && g.Members.Contains(id)))
			{
				if (_contacts.TryGetValue(id, out MsgContact c))
				{
					c.State = "known";
				}
			}
			else
			{
				_contacts.Remove(id);
				_vault.Del("s:" + id);
			}
			SaveContacts();
		}
		finally
		{
			_gate.Release();
		}
		hub.Publish("msg.chats");
		return new
		{
			ok = true
		};
	}

	public async Task<object> Safety(string id)
	{
		await _gate.WaitAsync();
		try
		{
			RequireOpen();
			MsgContact c = _contacts.GetValueOrDefault(id) ?? throw new ApiException("Контакт не найден", 404);
			if (c.Sign != null)
			{
				return new
				{
					number = MsgCrypto.SafetyNumber(_me.SignPub, c.Sign),
					verified = c.Verified,
					id = MsgCrypto.PrettyId(c.Id)
				};
			}
		}
		finally
		{
			_gate.Release();
		}
		PeerBundle b = await FetchBundle(id);
		await _gate.WaitAsync();
		try
		{
			MsgContact c2 = EnsurePeer(id, b.Sign, b.Ikd);
			return new
			{
				number = MsgCrypto.SafetyNumber(_me.SignPub, c2.Sign),
				verified = c2.Verified,
				id = MsgCrypto.PrettyId(c2.Id)
			};
		}
		finally
		{
			_gate.Release();
		}
	}

	public async Task<object> CreateGroup(string name, List<string> members)
	{
		name = Clip(name, 80).Trim();
		if (name.Length == 0)
		{
			throw new ApiException("Укажите название группы");
		}
		await _gate.WaitAsync();
		string gid;
		try
		{
			RequireOpen();
			List<string> ids = (from x in members.Select(MsgCrypto.NormalizeId).OfType<string>()
				where x != _me.Id && _contacts.TryGetValue(x, out MsgContact value) && value.State == "contact"
				select x).Distinct().ToList();
			if (ids.Count == 0)
			{
				throw new ApiException("Добавьте в группу хотя бы один контакт");
			}
			gid = Convert.ToHexString(MsgCrypto.Random(16)).ToLowerInvariant();
			MsgGroup msgGroup = new MsgGroup
			{
				Id = gid,
				Name = name
			};
			string id = _me.Id;
			List<string> list = ids;
			List<string> list2 = new List<string>(1 + list.Count);
			list2.Add(id);
			list2.AddRange(list);
			msgGroup.Members = list2;
			msgGroup.Admins = new List<string>(1) { _me.Id };
			MsgGroup g = msgGroup;
			_groups[gid] = g;
			SaveGroups();
			Chat("g_" + gid).LastTs = NowMs;
			SaveChats();
			AddSys("g_" + gid, "Вы создали группу «" + name + "»");
			foreach (string r in ids)
			{
				Queue(r, GroupPayload(g));
			}
		}
		finally
		{
			_gate.Release();
		}
		hub.Publish("msg.chats");
		Flush();
		return new
		{
			chat = "g_" + gid
		};
	}

	public async Task<object> UpdateGroup(string gid, JsonNode b)
	{
		await _gate.WaitAsync();
		try
		{
			RequireOpen();
			MsgGroup g = _groups.GetValueOrDefault(gid) ?? throw new ApiException("Группа не найдена", 404);
			if (g.Left)
			{
				throw new ApiException("Вы не участник группы");
			}
			if (!g.Admins.Contains(_me.Id))
			{
				throw new ApiException("Менять группу может только администратор");
			}
			List<string> old = g.Members.ToList();
			string chat = "g_" + gid;
			string n = (string?)b["name"];
			if (n != null)
			{
				string nn = Clip(n, 80).Trim();
				if (nn != null && nn.Length > 0 && nn != g.Name)
				{
					g.Name = nn;
					AddSys(chat, "Вы переименовали группу в «" + nn + "»");
				}
			}
			JsonArray obj = b["add"] as JsonArray;
			foreach (string a in ((obj != null) ? obj.Select((JsonNode x) => MsgCrypto.NormalizeId((string?)x)).OfType<string>() : null) ?? Array.Empty<string>())
			{
				if (!g.Members.Contains(a) && _contacts.TryGetValue(a, out MsgContact c) && c.State == "contact")
				{
					g.Members.Add(a);
					AddSys(chat, "Вы добавили " + DisplayName(c));
				}
			}
			JsonArray obj2 = b["remove"] as JsonArray;
			foreach (string r in ((obj2 != null) ? obj2.Select((JsonNode x) => MsgCrypto.NormalizeId((string?)x)).OfType<string>() : null) ?? Array.Empty<string>())
			{
				if (r != _me.Id && g.Members.Remove(r))
				{
					g.Admins.Remove(r);
					AddSys(chat, "Вы исключили " + DisplayName(EnsurePeer(r, null, null)));
				}
			}
			string adm = (string?)b["admin"];
			if (adm != null)
			{
				string ad = MsgCrypto.NormalizeId(adm);
				if (ad != null && g.Members.Contains(ad) && !g.Admins.Contains(ad))
				{
					g.Admins.Add(ad);
				}
			}
			SaveGroups();
			foreach (string r2 in from x in old.Union(g.Members)
				where x != _me.Id
				select x)
			{
				Queue(r2, GroupPayload(g));
			}
		}
		finally
		{
			_gate.Release();
		}
		hub.Publish("msg.chats");
		Flush();
		return new
		{
			ok = true
		};
	}

	private async Task Tick()
	{
		RoomsTick();
		try
		{
			await CallTick();
		}
		catch (Exception ex)
		{
			Log.Error("Мессенджер: звонок", ex);
		}
		if (!_vault.Unlocked || _exp.Count == 0)
		{
			return;
		}
		long now = NowMs;
		if (!_exp.Values.Any((long v) => v <= now))
		{
			return;
		}
		List<(string Chat, string Id)> gone = new List<(string, string)>();
		await _gate.WaitAsync();
		try
		{
			if (!_vault.Unlocked)
			{
				return;
			}
			foreach (KeyValuePair<string, long> item in _exp.Where((KeyValuePair<string, long> x) => x.Value <= now).ToList())
			{
				item.Deconstruct(out var key, out var _);
				string k = key;
				_exp.Remove(k);
				int i = k.IndexOf('|');
				string chat = k.Substring(0, i);
				key = k;
				int num = i + 1;
				string id = key.Substring(num, key.Length - num);
				Msg m = _vault.GetMsg<Msg>(chat, id);
				if (m != null)
				{
					DeleteLocal(chat, m);
				}
				gone.Add((chat, id));
			}
			_vault.Put("exp", _exp);
		}
		catch (Exception ex2)
		{
			Log.Error("Мессенджер: таймер", ex2);
		}
		finally
		{
			_gate.Release();
		}
		foreach (IGrouping<string, (string, string)> g in from x in gone
			group x by x.Chat)
		{
			hub.Publish("msg.deleted", new
			{
				chat = g.Key,
				ids = g.Select(((string Chat, string Id) x) => x.Id).ToList()
			});
		}
	}

	private MsgChat Chat(string id)
	{
		if (!_chats.TryGetValue(id, out MsgChat c))
		{
			Dictionary<string, MsgChat> chats = _chats;
			MsgChat msgChat = new MsgChat
			{
				Id = id,
				LastTs = NowMs
			};
			c = msgChat;
			chats[id] = msgChat;
		}
		return c;
	}

	private void AddSys(string chat, string text)
	{
		Msg m = new Msg
		{
			Id = Convert.ToHexString(MsgCrypto.Random(16)).ToLowerInvariant(),
			Chat = chat,
			From = "",
			Text = text,
			Ts = NowMs,
			Status = "sent",
			Kind = "sys"
		};
		Chat(chat);
		_vault.PutMsg(chat, m.Id, m);
		hub.Publish("msg.message", new
		{
			chat = chat,
			message = m
		});
	}

	private void DeleteLocal(string chat, Msg m)
	{
		foreach (MsgAtt a in m.Atts)
		{
			_vault.DeleteFile(a.File);
		}
		_vault.DelMsg(chat, m.Id);
		if (_exp.Remove(chat + "|" + m.Id))
		{
			_vault.Put("exp", _exp);
		}
	}

	private void SetStatus(string chat, string id, string status)
	{
		Msg m = _vault.GetMsg<Msg>(chat, id);
		if (m != null && ((status == "failed") ? (m.Status == "queued") : (Rank(status) > Rank(m.Status))))
		{
			m.Status = status;
			_vault.PutMsg(chat, id, m);
		}
	}

	private void PublishMsg(string chat, string id)
	{
		try
		{
			Msg m = _vault.GetMsg<Msg>(chat, id);
			if (m != null)
			{
				hub.Publish("msg.update", new
				{
					chat = chat,
					message = m
				});
			}
		}
		catch
		{
		}
	}

	private static int Rank(string s)
	{
		return s switch
		{
			"queued" => 0, 
			"failed" => 0, 
			"sent" => 1, 
			"delivered" => 2, 
			"read" => 3, 
			_ => 0, 
		};
	}

	private JsonObject Payload(string t, string? gid, JsonObject body)
	{
		body["t"] = t;
		if (gid != null)
		{
			body["gid"] = gid;
		}
		return body;
	}

	private JsonObject ProfilePayload(bool request)
	{
		return new JsonObject
		{
			["t"] = "profile",
			["name"] = _profile.Name,
			["bio"] = _profile.Bio,
			["avatar"] = _profile.Avatar,
			["num"] = _cfg.MyNum,
			["req"] = (request ? ((JsonNode)true) : null)
		};
	}

	private static JsonObject GroupPayload(MsgGroup g)
	{
		return new JsonObject
		{
			["t"] = "group",
			["gid"] = g.Id,
			["name"] = g.Name,
			["members"] = new JsonArray(((IEnumerable<string>)g.Members).Select((Func<string, JsonNode>)((string x) => x)).ToArray()),
			["admins"] = new JsonArray(((IEnumerable<string>)g.Admins).Select((Func<string, JsonNode>)((string x) => x)).ToArray())
		};
	}

	private string DisplayName(MsgContact c)
	{
		if (c.Alias.Length <= 0)
		{
			if (c.Name.Length <= 0)
			{
				long? num = c.Num;
				if (!num.HasValue)
				{
					return MsgCrypto.PrettyId(c.Id).Substring(0, 9) + "…";
				}
				return "ID " + num.GetValueOrDefault();
			}
			return c.Name;
		}
		return c.Alias;
	}

	private static string Preview(Msg m)
	{
		if (m.Text.Length > 0)
		{
			if (m.Text.Length <= 120)
			{
				return m.Text;
			}
			return m.Text.Substring(0, 120) + "…";
		}
		MsgAtt a = m.Atts.FirstOrDefault();
		if (a == null)
		{
			return "";
		}
		if (!a.Voice)
		{
			if (!a.Mime.StartsWith("image/"))
			{
				if (!a.Mime.StartsWith("video/"))
				{
					return "\ud83d\udcce " + a.Name;
				}
				return "\ud83c\udfac Видео";
			}
			return "\ud83d\uddbc Фото";
		}
		return "\ud83c\udfa4 Голосовое сообщение";
	}

	private static string TtlText(int s)
	{
		if (s < 3600)
		{
			if (s < 60)
			{
				return $"{s} с";
			}
			return $"{s / 60} мин";
		}
		if (s < 86400)
		{
			return $"{s / 3600} ч";
		}
		return $"{s / 86400} дн";
	}

	private static string Clip(string? s, int max)
	{
		if (s != null)
		{
			if (s.Length <= max)
			{
				return s;
			}
			return s.Substring(0, max);
		}
		return "";
	}

	private static string CleanName(string? s)
	{
		s = Regex.Replace(s ?? "", "[\\p{C}]", "").Trim();
		if (s.Length <= 64)
		{
			return s;
		}
		return s.Substring(0, 64);
	}

	private static string? CleanAvatar(string? s)
	{
		if (s == null || s.Length > 400000 || !Regex.IsMatch(s, "^data:image/(png|jpeg|webp);base64,[A-Za-z0-9+/=]+$"))
		{
			return null;
		}
		return s;
	}

	private static string? CleanId(string? s)
	{
		if (s == null || s.Length != 32 || !s.All(Uri.IsHexDigit))
		{
			return null;
		}
		return s.ToLowerInvariant();
	}

	private static string? CleanHex(string? s)
	{
		return CleanId(s);
	}

	private static string CleanFileName(string? s)
	{
		s = Path.GetFileName(s ?? "");
		char[] invalidFileNameChars = Path.GetInvalidFileNameChars();
		foreach (char c in invalidFileNameChars)
		{
			s = s.Replace(c, '_');
		}
		s = s.Trim().TrimStart('.');
		if (s.Length == 0)
		{
			s = "file";
		}
		if (s.Length <= 150)
		{
			return s;
		}
		return s.Substring(0, 150);
	}

	private static string CleanMime(string? s)
	{
		if (s == null || !Regex.IsMatch(s, "^[a-z]+/[a-z0-9.+\\-]{1,80}(;\\s*codecs=[a-z0-9.,\\-]+)?$"))
		{
			return "application/octet-stream";
		}
		return s;
	}

	private static string MimeOf(string name)
	{
		string text = Path.GetExtension(name).ToLowerInvariant();
		if (text != null)
		{
			int length = text.Length;
			if (length == 4)
			{
				switch (text[2])
				{
				case 'p':
					break;
				case 'n':
					if (!(text == ".png"))
					{
						goto IL_02ad;
					}
					return "image/png";
				case 'i':
					goto IL_010d;
				case 'm':
					if (!(text == ".bmp"))
					{
						goto IL_02ad;
					}
					return "image/bmp";
				case 'o':
					if (!(text == ".mov"))
					{
						goto IL_02ad;
					}
					return "video/quicktime";
				case 'k':
					if (!(text == ".mkv"))
					{
						goto IL_02ad;
					}
					return "video/x-matroska";
				case 'g':
					if (!(text == ".ogg"))
					{
						goto IL_02ad;
					}
					return "audio/ogg";
				case 'a':
					if (!(text == ".wav"))
					{
						goto IL_02ad;
					}
					return "audio/wav";
				case '4':
					if (!(text == ".m4a"))
					{
						goto IL_02ad;
					}
					return "audio/mp4";
				case 'd':
					if (!(text == ".pdf"))
					{
						goto IL_02ad;
					}
					return "application/pdf";
				case 'x':
					if (!(text == ".txt"))
					{
						goto IL_02ad;
					}
					return "text/plain";
				default:
					goto IL_02ad;
				}
				switch (text)
				{
				case ".jpg":
					break;
				case ".mp4":
					return "video/mp4";
				case ".mp3":
					return "audio/mpeg";
				default:
					goto IL_02ad;
				}
				goto IL_0222;
			}
			if (length == 5)
			{
				char c = text[4];
				if ((uint)c <= 103u)
				{
					if (c != 'c')
					{
						if (c == 'g' && text == ".jpeg")
						{
							goto IL_0222;
						}
					}
					else if (text == ".flac")
					{
						return "audio/flac";
					}
				}
				else
				{
					switch (c)
					{
					case 'p':
						if (!(text == ".webp"))
						{
							break;
						}
						return "image/webp";
					case 'm':
						if (!(text == ".webm"))
						{
							break;
						}
						return "video/webm";
					}
				}
			}
		}
		goto IL_02ad;
		IL_0222:
		return "image/jpeg";
		IL_010d:
		if (!(text == ".gif"))
		{
			if (!(text == ".zip"))
			{
				goto IL_02ad;
			}
			return "application/zip";
		}
		return "image/gif";
		IL_02ad:
		return "application/octet-stream";
	}
}
