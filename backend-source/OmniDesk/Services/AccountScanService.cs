using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using MailKit;
using MailKit.Net.Imap;
using MailKit.Search;
using MailKit.Security;
using Microsoft.Data.Sqlite;
using MimeKit;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class AccountScanService
{
	public sealed class Mailbox
	{
		public string Id { get; set; } = "";

		public string Email { get; set; } = "";

		public string Host { get; set; } = "";

		public int Port { get; set; } = 993;

		public string User { get; set; } = "";

		public long AddedAt { get; set; }

		public long? LastScan { get; set; }

		public long Messages { get; set; }

		public string? Error { get; set; }

		public Dictionary<string, FolderState> Folders { get; set; } = new Dictionary<string, FolderState>();
	}

	public sealed class FolderState
	{
		public uint UidValidity { get; set; }

		public uint LastUid { get; set; }
	}

	public sealed class MailHit
	{
		public string S { get; set; } = "";

		public long At { get; set; }

		public string C { get; set; } = "";
	}

	public sealed class MailStats
	{
		public int Total { get; set; }

		public int Reg { get; set; }

		public int Security { get; set; }

		public int Orders { get; set; }

		public int News { get; set; }

		public long First { get; set; }

		public long Last { get; set; }

		public long? FirstReg { get; set; }

		public string? Unsubscribe { get; set; }

		public Dictionary<string, int> Names { get; set; } = new Dictionary<string, int>();

		public List<string> Senders { get; set; } = new List<string>();

		public List<string> To { get; set; } = new List<string>();

		public List<MailHit> Recent { get; set; } = new List<MailHit>();

		public List<MailHit> Key { get; set; } = new List<MailHit>();
	}

	public sealed class BrowserLogin
	{
		public string Browser { get; set; } = "";

		public string Profile { get; set; } = "";

		public string User { get; set; } = "";

		public string Origin { get; set; } = "";

		public long? Created { get; set; }

		public long? LastUsed { get; set; }

		public int Times { get; set; }

		public bool Never { get; set; }
	}

	public sealed class Visits
	{
		public long Count { get; set; }

		public long Last { get; set; }

		public int LoginPages { get; set; }

		public List<string> Oauth { get; set; } = new List<string>();

		public List<string> Browsers { get; set; } = new List<string>();
	}

	public sealed class Service
	{
		public string Status { get; set; } = "";

		public string Note { get; set; } = "";

		public long? MarkedAt { get; set; }

		public Dictionary<string, MailStats> Mail { get; set; } = new Dictionary<string, MailStats>();

		public List<BrowserLogin> Logins { get; set; } = new List<BrowserLogin>();
	}

	public sealed class BrowserSource
	{
		public string Browser { get; set; } = "";

		public string Profile { get; set; } = "";

		public int Logins { get; set; }

		public int Sites { get; set; }

		public string? Error { get; set; }
	}

	private sealed class Data
	{
		public List<Mailbox> Mailboxes { get; set; } = new List<Mailbox>();

		public Dictionary<string, Service> Services { get; set; } = new Dictionary<string, Service>();

		public Dictionary<string, Visits> Visits { get; set; } = new Dictionary<string, Visits>();

		public List<BrowserSource> Browsers { get; set; } = new List<BrowserSource>();

		public long? BrowsersAt { get; set; }
	}

	public sealed class ScanState
	{
		public bool Running { get; set; }

		public string Phase { get; set; } = "";

		public string Label { get; set; } = "";

		public long Done { get; set; }

		public long Total { get; set; }

		public string? Error { get; set; }

		public long? FinishedAt { get; set; }
	}

	public sealed record AddMailboxBody(string Email, string? Host, int? Port, string? User, string Password, bool Remember = true, bool Scan = true);

	public sealed record ScanBody(List<string>? Mailboxes, bool Browsers = true, bool Full = false, string? Password = null);

	public sealed record MarkBody(string? Status, string? Note);

	internal sealed record Jdm(string Name, string? Url, string? Difficulty, string? Notes, string? Email, string? EmailSubject = null, string? EmailBody = null);

	internal sealed record DeletionContext(string Domain, string Name, string Status, List<string> Logins, List<string> Emails, Jdm? Jdm);

	private sealed class VisitAcc
	{
		public long Count;

		public long Last;

		public int LoginPages;

		public HashSet<string> Oauth = new HashSet<string>();

		public HashSet<string> Browsers = new HashSet<string>();
	}

	private readonly string _dir;

	private readonly string _file;

	private readonly object _lock = new object();

	private readonly EventHub _hub;

	private readonly SecretStore _secrets;

	private readonly Dictionary<string, string> _sessionPasswords = new Dictionary<string, string>();

	private Data _data;

	private ScanState _state = new ScanState();

	private CancellationTokenSource? _cts;

	private long _lastProgress;

	private Dictionary<string, Jdm>? _jdm;

	private bool _jdmLoading;

	private static readonly Regex SkipFolderRx = new Regex("(^|/|\\.)(spam|junk|bulk|спам|нежелательн|sent|отправленн|drafts?|черновик|outbox|исходящ|templates?|шаблон)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly Regex RegRx = new Regex("welcome|добро пожаловать|приветствуем|рады видеть|confirm (your )?(e-?mail|account|registration|address|subscription)|подтверд|подтвержд|verify (your )?(e-?mail|account|address|identity)|e-?mail verification|activate (your )?account|активац|активируй|регистрац|registration|you('ve| have)? registered|sign[- ]?up|account (was |has been |is )?(created|ready)|created an account|(аккаунт|профиль|учётная запись|учетная запись) (создан|зарегистр|готов)|thanks? (you )?for (joining|signing|registering|creating)|спасибо за (регистрацию|подписку)|your new account|новый аккаунт|complete your (profile|registration)|get started with", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly Regex SecurityRx = new Regex("new (sign[- ]?in|login|device)|вход в (аккаунт|учетн|учётн|систему|профиль|личный кабинет)|выполнен вход|новый вход|sign[- ]?in (attempt|alert|from|to)|log[- ]?in (attempt|alert|from)|security (alert|notice|code|notification)|оповещение (о )?безопасн|уведомление безопасн|password (reset|change|recovery|was changed)|reset (your )?password|сброс(а)? пароля|смен(а|ы|ить) пароль|изменени[ея] пароля|восстановлени[ея] (пароля|доступа)|verification code|код (подтверждения|для входа|доступа|входа|безопасности|верификации)|one[- ]time (code|password|passcode)|одноразов|login code|2fa|two[- ]factor|двухфактор|двухэтап|confirm (your )?(login|sign[- ]?in)|unusual (activity|sign)|подозрительн|доступ к (аккаунту|учетной|учётной)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly Regex OrderRx = new Regex("\\border\\b|заказ|receipt|\\bчек\\b|квитанц|invoice|сч[её]т[- ]фактур|сч[её]т (№|#|на оплату)|payment|оплат|плат[её]ж|purchase|покупк|subscription (renew|confirm|activ)|подписк[аи] (оформлен|продлен|продлён|активир)|renewal|продлени|free trial|пробн(ый|ого) период|your plan|тариф|billing|refund|возврат средств", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly HashSet<string> FreeMail = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		"gmail.com", "googlemail.com", "yandex.ru", "ya.ru", "yandex.com", "yandex.by", "yandex.kz", "yandex.ua", "mail.ru", "inbox.ru",
		"list.ru", "bk.ru", "internet.ru", "rambler.ru", "lenta.ru", "ro.ru", "autorambler.ru", "myrambler.ru", "outlook.com", "hotmail.com",
		"live.com", "msn.com", "icloud.com", "me.com", "mac.com", "yahoo.com", "ymail.com", "aol.com", "gmx.com", "gmx.de",
		"gmx.net", "web.de", "proton.me", "protonmail.com", "pm.me", "tutanota.com", "tuta.io", "zoho.com", "mail.com", "qq.com",
		"163.com", "ukr.net", "i.ua", "meta.ua", "mail.ua", "tut.by"
	};

	private static readonly Regex RobotLocalRx = new Regex("^(no-?reply|noreply|do-?not-?reply|robot|security|notifications?|accounts?|devnull|passport)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly HashSet<string> SecondLevel = new HashSet<string>
	{
		"co", "com", "net", "org", "gov", "edu", "ac", "gob", "or", "ne",
		"go", "nic", "mil", "ltd", "plc", "sch", "msk", "spb", "biz", "info",
		"nov", "kiev", "kh"
	};

	private static readonly HashSet<string> PrivateSuffix = new HashSet<string>
	{
		"github.io", "gitlab.io", "blogspot.com", "herokuapp.com", "vercel.app", "netlify.app", "web.app", "firebaseapp.com", "pages.dev", "appspot.com",
		"azurewebsites.net", "cloudfront.net", "myshopify.com", "tilda.ws", "narod.ru", "ucoz.ru", "wixsite.com", "notion.site", "substack.com", "itch.io",
		"tumblr.com"
	};

	private static readonly string[] LoginFiles = new string[3] { "Login Data", "Login Data For Account", "Ya Passman Data" };

	private static readonly Regex LoginPathRx = new Regex("(^|/)(login|log-in|logon|signin|sign-in|sign_in|signup|sign-up|sign_up|register|registration|join|auth|authorize|oauth2?|sso|account/(create|new|register)|create-account|users/sign_in|accounts/login)(/|$|\\.|\\?|#)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly Regex RedirectRx = new Regex("(?:redirect_uri|redirect_url|return_to|returnto|openid\\.return_to|return_url|origin|continue|redirect)=(https?://[^&\\s#]+|storagerelay://https?/[^?&/\\s]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private const string JdmUrl = "https://raw.githubusercontent.com/jdm-contrib/jdm/master/_data/sites.json";

	private static long Now => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

	internal DeletionContext Context(string domain)
	{
		domain = domain.Trim().ToLowerInvariant();
		EnsureJdm();
		lock (_lock)
		{
			_data.Services.TryGetValue(domain, out Service svc);
			Dictionary<string, string> mailEmails = _data.Mailboxes.ToDictionary((Mailbox m) => m.Id, (Mailbox m) => m.Email);
			MailStats mail = ((svc == null) ? null : Merge((from kv in svc.Mail
				where mailEmails.ContainsKey(kv.Key)
				select kv.Value).ToList()));
			Jdm jdm = ((_jdm != null && _jdm.TryGetValue(domain, out Jdm j)) ? j : null);
			List<string> logins = (from l in svc?.Logins ?? new List<BrowserLogin>()
				select l.User into u
				where !string.IsNullOrWhiteSpace(u)
				select u).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
			List<string> emails = new List<string>();
			foreach (string e in (mail?.To ?? new List<string>()).Concat(((svc != null) ? (from kv in svc.Mail
				where kv.Value.Total > 0 && mailEmails.ContainsKey(kv.Key)
				select mailEmails[kv.Key]) : null) ?? Array.Empty<string>()).Concat(logins.Where((string l) => l.Contains('@'))))
			{
				if (!emails.Contains(e, StringComparer.OrdinalIgnoreCase))
				{
					emails.Add(e);
				}
			}
			return new DeletionContext(domain, jdm?.Name ?? NameOf(mail, domain), svc?.Status ?? "", logins, emails, jdm);
		}
	}

	public AccountScanService(AppPaths paths, EventHub hub, SecretStore secrets)
	{
		_hub = hub;
		_secrets = secrets;
		_dir = paths.Sub("accounts");
		_file = Path.Combine(_dir, "data.json");
		_data = Load();
	}

	private Data Load()
	{
		try
		{
			if (File.Exists(_file))
			{
				return JsonSerializer.Deserialize<Data>(File.ReadAllText(_file), Json.Options) ?? new Data();
			}
		}
		catch (Exception ex)
		{
			Log.Error("Аккаунты: повреждён data.json", ex);
		}
		return new Data();
	}

	private void Save()
	{
		string json;
		lock (_lock)
		{
			json = JsonSerializer.Serialize(_data, Json.Options);
		}
		string tmp = _file + ".tmp";
		File.WriteAllText(tmp, json);
		File.Move(tmp, _file, overwrite: true);
	}

	private static string SecretKey(string id)
	{
		return "accounts.imap." + id;
	}

	public ScanState State()
	{
		lock (_lock)
		{
			return Clone(_state);
		}
	}

	private static ScanState Clone(ScanState s)
	{
		return new ScanState
		{
			Running = s.Running,
			Phase = s.Phase,
			Label = s.Label,
			Done = s.Done,
			Total = s.Total,
			Error = s.Error,
			FinishedAt = s.FinishedAt
		};
	}

	public object Overview()
	{
		EnsureJdm();
		lock (_lock)
		{
			Dictionary<string, string> mailEmails = _data.Mailboxes.ToDictionary((Mailbox m) => m.Id, (Mailbox m) => m.Email);
			HashSet<string> keys = new HashSet<string>(_data.Services.Keys);
			foreach (var (d, v) in _data.Visits)
			{
				if (v.LoginPages > 0 || v.Oauth.Count > 0)
				{
					keys.Add(d);
				}
			}
			List<object> list = new List<object>(keys.Count);
			foreach (string domain in keys)
			{
				_data.Services.TryGetValue(domain, out Service svc);
				_data.Visits.TryGetValue(domain, out Visits vis);
				MailStats mail = ((svc == null) ? null : Merge((from kv in svc.Mail
					where mailEmails.ContainsKey(kv.Key)
					select kv.Value).ToList()));
				List<BrowserLogin> logins = svc?.Logins ?? new List<BrowserLogin>();
				if ((mail?.Total ?? 0) > 0 || logins.Count > 0 || (vis != null && (vis.LoginPages > 0 || vis.Oauth.Count > 0)) || !string.IsNullOrEmpty(svc?.Status))
				{
					Jdm jdm = ((_jdm != null && _jdm.TryGetValue(domain, out Jdm j)) ? j : null);
					string conf;
					if (logins.Any((BrowserLogin l) => !l.Never) || (mail?.Reg ?? 0) > 0 || (mail?.Security ?? 0) > 0 || (vis?.Oauth.Count ?? 0) > 0)
					{
						conf = "sure";
					}
					else
					{
						conf = (((mail?.Orders ?? 0) > 0 || logins.Count > 0 || (vis?.LoginPages ?? 0) > 0 || (mail?.Total ?? 0) >= 3) ? "likely" : "maybe");
					}
					List<long> times = new List<long>();
					if (mail != null && mail.First > 0)
					{
						times.Add(mail.First);
					}
					times.AddRange(from l in logins
						where l.Created > 0
						select l.Created.Value);
					List<long> lasts = new List<long>();
					if (mail != null && mail.Last > 0)
					{
						lasts.Add(mail.Last);
					}
					lasts.AddRange(from l in logins
						where l.LastUsed > 0
						select l.LastUsed.Value);
					if (vis != null && vis.Last > 0)
					{
						lasts.Add(vis.Last);
					}
					list.Add(new
					{
						domain = domain,
						name = (jdm?.Name ?? NameOf(mail, domain)),
						status = (svc?.Status ?? ""),
						note = (svc?.Note ?? ""),
						markedAt = svc?.MarkedAt,
						confidence = conf,
						first = ((times.Count > 0) ? new long?(times.Min()) : ((long?)null)),
						last = ((lasts.Count > 0) ? new long?(lasts.Max()) : ((long?)null)),
						mail = ((mail == null || mail.Total == 0) ? null : new
						{
							Total = mail.Total,
							Reg = mail.Reg,
							Security = mail.Security,
							Orders = mail.Orders,
							News = mail.News,
							First = mail.First,
							Last = mail.Last,
							FirstReg = mail.FirstReg,
							Unsubscribe = mail.Unsubscribe,
							Senders = mail.Senders,
							To = mail.To,
							recent = mail.Recent.OrderByDescending((MailHit r) => r.At),
							key = mail.Key.OrderBy((MailHit r) => r.At),
							mailboxes = from kv in svc.Mail
								where kv.Value.Total > 0 && mailEmails.ContainsKey(kv.Key)
								select mailEmails[kv.Key]
						}),
						logins = logins,
						visits = vis,
						deletion = ((jdm == null) ? null : new { jdm.Url, jdm.Difficulty, jdm.Notes, jdm.Email, jdm.EmailSubject, jdm.EmailBody })
					});
				}
			}
			return new
			{
				services = list,
				mailboxes = _data.Mailboxes.Select((Mailbox m) => new
				{
					Id = m.Id,
					Email = m.Email,
					Host = m.Host,
					Port = m.Port,
					User = m.User,
					AddedAt = m.AddedAt,
					LastScan = m.LastScan,
					Messages = m.Messages,
					Error = m.Error,
					remembered = _secrets.Has(SecretKey(m.Id)),
					session = _sessionPasswords.ContainsKey(m.Id)
				}),
				browsers = _data.Browsers,
				browsersAt = _data.BrowsersAt,
				scan = Clone(_state),
				deletionDb = (_jdm != null)
			};
		}
	}

	private static MailStats? Merge(List<MailStats> parts)
	{
		if (parts.Count == 0)
		{
			return null;
		}
		if (parts.Count == 1)
		{
			return parts[0];
		}
		MailStats m = new MailStats();
		foreach (MailStats p in parts)
		{
			m.Total += p.Total;
			m.Reg += p.Reg;
			m.Security += p.Security;
			m.Orders += p.Orders;
			m.News += p.News;
			if (p.First > 0 && (m.First == 0L || p.First < m.First))
			{
				m.First = p.First;
			}
			if (p.Last > m.Last)
			{
				m.Last = p.Last;
				m.Unsubscribe = p.Unsubscribe ?? m.Unsubscribe;
			}
			long? firstReg = p.FirstReg;
			if (firstReg.HasValue)
			{
				long fr = firstReg.GetValueOrDefault();
				if (!m.FirstReg.HasValue || fr < m.FirstReg)
				{
					m.FirstReg = fr;
				}
			}
			foreach (var (k, v) in p.Names)
			{
				m.Names[k] = m.Names.GetValueOrDefault(k) + v;
			}
			foreach (string s in p.Senders)
			{
				AddCapped(m.Senders, s, 5);
			}
			foreach (string s2 in p.To)
			{
				AddCapped(m.To, s2, 5);
			}
			foreach (MailHit r in p.Recent)
			{
				KeepLatest(m.Recent, r, 6);
			}
			foreach (MailHit r2 in p.Key)
			{
				KeepEarliest(m.Key, r2, 4);
			}
		}
		return m;
	}

	private static string NameOf(MailStats? mail, string domain)
	{
		if (mail != null)
		{
			string best = (from kv in mail.Names
				orderby kv.Value descending
				select kv.Key).FirstOrDefault();
			if (!string.IsNullOrWhiteSpace(best))
			{
				return best;
			}
		}
		string label = domain.Split('.')[0];
		if (label.Length <= 0)
		{
			return domain;
		}
		ReadOnlySpan<char> readOnlySpan = new ReadOnlySpan<char>(char.ToUpperInvariant(label[0]));
		string text = label;
		return string.Concat(readOnlySpan, text.Substring(1, text.Length - 1));
	}

	public object Mark(string domain, MarkBody b)
	{
		domain = domain.Trim().ToLowerInvariant();
		if (domain.Length == 0 || domain.Length > 200)
		{
			throw new ApiException("Неверный домен");
		}
		string[] allowed = new string[5] { "", "keep", "delete", "deleted", "ignored" };
		lock (_lock)
		{
			Service service3;
			if (!_data.Services.TryGetValue(domain, out Service s))
			{
				Service service = (_data.Services[domain] = new Service());
				service3 = service;
			}
			else
			{
				service3 = s;
			}
			Service svc = service3;
			if (b.Status != null)
			{
				if (!allowed.Contains(b.Status))
				{
					throw new ApiException("Неизвестный статус");
				}
				svc.Status = b.Status;
				svc.MarkedAt = ((b.Status == "") ? ((long?)null) : new long?(Now));
			}
			if (b.Note != null)
			{
				svc.Note = ((b.Note.Length > 2000) ? b.Note.Substring(0, 2000) : b.Note);
			}
		}
		Save();
		return new
		{
			ok = true
		};
	}

	public void RemoveMailbox(string id)
	{
		lock (_lock)
		{
			if (_data.Mailboxes.RemoveAll((Mailbox m) => m.Id == id) == 0)
			{
				throw new ApiException("Ящик не найден", 404);
			}
			foreach (Service s in _data.Services.Values)
			{
				s.Mail.Remove(id);
			}
			Prune();
			_sessionPasswords.Remove(id);
		}
		_secrets.Set(SecretKey(id), null);
		Save();
		_hub.Publish("accounts.changed");
	}

	public void Wipe()
	{
		if (_state.Running)
		{
			throw new ApiException("Дождитесь окончания сканирования", 409);
		}
		lock (_lock)
		{
			foreach (Mailbox m in _data.Mailboxes)
			{
				_secrets.Set(SecretKey(m.Id), null);
			}
			_sessionPasswords.Clear();
			_data = new Data();
		}
		Save();
		_hub.Publish("accounts.changed");
	}

	private void Prune()
	{
		foreach (var (d, s) in _data.Services.ToList())
		{
			if (s.Mail.Values.All((MailStats m) => m.Total == 0) && s.Logins.Count == 0 && string.IsNullOrEmpty(s.Status) && string.IsNullOrEmpty(s.Note))
			{
				_data.Services.Remove(d);
			}
		}
	}

	public async Task<object> AddMailbox(AddMailboxBody b, CancellationToken ct)
	{
		string email = (b.Email ?? "").Trim();
		if (!Regex.IsMatch(email, "^[^@\\s]+@[^@\\s]+\\.[^@\\s]+$"))
		{
			throw new ApiException("Введите адрес почты целиком, например name@gmail.com");
		}
		if (string.IsNullOrEmpty(b.Password))
		{
			throw new ApiException("Введите пароль приложения");
		}
		string host = (b.Host ?? "").Trim();
		if (host.Length == 0)
		{
			throw new ApiException("Укажите IMAP-сервер");
		}
		Mailbox mailbox = new Mailbox
		{
			Email = email,
			Host = host
		};
		int? port = b.Port;
		int port2;
		if (port.HasValue)
		{
			int valueOrDefault = port.GetValueOrDefault();
			if (valueOrDefault > 0 && valueOrDefault < 65536)
			{
				port2 = b.Port.Value;
				goto IL_012c;
			}
		}
		port2 = 993;
		goto IL_012c;
		IL_012c:
		mailbox.Port = port2;
		mailbox.User = (string.IsNullOrWhiteSpace(b.User) ? email : b.User.Trim());
		mailbox.AddedAt = Now;
		Mailbox mb = mailbox;
		using (ImapClient client = await Connect(mb, b.Password, ct))
		{
			await client.DisconnectAsync(quit: true, ct);
		}
		lock (_lock)
		{
			Mailbox old = _data.Mailboxes.FirstOrDefault((Mailbox m) => m.Email.Equals(email, StringComparison.OrdinalIgnoreCase));
			if (old != null)
			{
				old.Host = mb.Host;
				old.Port = mb.Port;
				old.User = mb.User;
				old.Error = null;
				mb = old;
			}
			else
			{
				mb.Id = DocStore.NewId();
				_data.Mailboxes.Add(mb);
			}
			_sessionPasswords[mb.Id] = b.Password;
		}
		_secrets.Set(SecretKey(mb.Id), b.Remember ? b.Password : null);
		Save();
		_hub.Publish("accounts.changed");
		if (b.Scan && !_state.Running)
		{
			Scan(new ScanBody(new List<string>(1) { mb.Id }, Browsers: false));
		}
		return new
		{
			id = mb.Id,
			email = mb.Email
		};
	}

	public ScanState Scan(ScanBody b)
	{
		List<Mailbox> boxes;
		lock (_lock)
		{
			if (_state.Running)
			{
				throw new ApiException("Сканирование уже идёт", 409);
			}
			boxes = ((b.Mailboxes == null) ? _data.Mailboxes.ToList() : _data.Mailboxes.Where((Mailbox m) => b.Mailboxes.Contains(m.Id)).ToList());
			if (b.Password != null && boxes.Count == 1)
			{
				_sessionPasswords[boxes[0].Id] = b.Password;
			}
			_state = new ScanState
			{
				Running = true,
				Phase = "start",
				Label = "Подготовка…"
			};
			_cts = new CancellationTokenSource();
		}
		CancellationToken ct = _cts.Token;
		Task.Run(async () =>
		{
			List<string> errors = new List<string>();
			try
			{
				foreach (Mailbox mb in boxes)
				{
					ct.ThrowIfCancellationRequested();
					try
					{
						await ScanMailbox(mb, b.Full, ct);
					}
					catch (OperationCanceledException)
					{
						throw;
					}
					catch (Exception ex2)
					{
						string msg = ((ex2 is ApiException) ? ex2.Message : FriendlyImapError(ex2, mb));
						if (!(ex2 is ApiException))
						{
							Log.Error("Аккаунты: почта " + mb.Email, ex2);
						}
						lock (_lock)
						{
							mb.Error = msg;
						}
						errors.Add(mb.Email + ": " + msg);
					}
					Save();
				}
				if (b.Browsers)
				{
					ct.ThrowIfCancellationRequested();
					try
					{
						ScanBrowsers(ct);
					}
					catch (OperationCanceledException)
					{
						throw;
					}
					catch (Exception ex4)
					{
						Log.Error("Аккаунты: браузеры", ex4);
						errors.Add("Браузеры: " + ex4.Message);
					}
					Save();
				}
				lock (_lock)
				{
					_state.Running = false;
					_state.Phase = "done";
					_state.Label = "Готово";
					_state.Error = ((errors.Count > 0) ? string.Join("\n", errors) : null);
					_state.FinishedAt = Now;
				}
			}
			catch (OperationCanceledException)
			{
				Save();
				lock (_lock)
				{
					_state.Running = false;
					_state.Phase = "cancelled";
					_state.Label = "Остановлено";
					_state.FinishedAt = Now;
				}
			}
			catch (Exception ex6)
			{
				Log.Error("Аккаунты: сканирование", ex6);
				lock (_lock)
				{
					_state.Running = false;
					_state.Phase = "error";
					_state.Error = ex6.Message;
					_state.FinishedAt = Now;
				}
			}
			_hub.Publish("accounts.progress", State());
			_hub.Publish("accounts.changed");
		});
		return State();
	}

	public void Cancel()
	{
		_cts?.Cancel();
	}

	private void Progress(string phase, string label, long done, long total, bool force = false)
	{
		lock (_lock)
		{
			_state.Phase = phase;
			_state.Label = label;
			_state.Done = done;
			_state.Total = total;
		}
		long now = Environment.TickCount64;
		if (force || now - _lastProgress >= 300)
		{
			_lastProgress = now;
			_hub.Publish("accounts.progress", State());
		}
	}

	private static string FriendlyImapError(Exception ex, Mailbox mb)
	{
		if (!(ex is AuthenticationException a))
		{
			if (ex is SocketException || ex is ImapProtocolException || ex is IOException)
			{
				return $"Не удалось подключиться к {mb.Host}:{mb.Port} — {Http.Trim(ex.Message, 160)}";
			}
			if (!(ex is SslHandshakeException))
			{
				if (ex is TimeoutException)
				{
					return "Сервер " + mb.Host + " не отвечает.";
				}
				return Http.Trim(ex.Message, 200);
			}
			return $"Ошибка TLS при подключении к {mb.Host}:{mb.Port}. Проверьте порт (обычно 993).";
		}
		if (a.Message.Contains("Application-specific", StringComparison.OrdinalIgnoreCase) || a.Message.Contains("app password", StringComparison.OrdinalIgnoreCase))
		{
			return "Нужен пароль приложения, а не обычный пароль от почты (включите двухэтапную проверку и создайте пароль приложения).";
		}
		AuthenticationException a2 = a;
		return "Почта не пустила: неверный пароль приложения или выключен доступ по IMAP. Ответ сервера: " + Http.Trim(a2.Message, 160);
	}

	private static async Task<ImapClient> Connect(Mailbox mb, string password, CancellationToken ct)
	{
		ImapClient client = new ImapClient
		{
			Timeout = 120000
		};
		bool flag;
		switch (mb.Host)
		{
		case "127.0.0.1":
		case "localhost":
		case "::1":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (flag)
		{
			client.ServerCertificateValidationCallback = (object _, X509Certificate? _, X509Chain? _, SslPolicyErrors _) => true;
		}
		try
		{
			await client.ConnectAsync(mb.Host, mb.Port, SecureSocketOptions.Auto, ct);
			await client.AuthenticateAsync(mb.User, password, ct);
			return client;
		}
		catch (Exception ex) when (!(ex is OperationCanceledException))
		{
			client.Dispose();
			throw new ApiException(FriendlyImapError(ex, mb));
		}
	}

	private static async Task<List<IMailFolder>> PickFolders(ImapClient client, CancellationToken ct)
	{
		if (client.Capabilities.HasFlag(ImapCapabilities.SpecialUse) || client.Capabilities.HasFlag(ImapCapabilities.XList))
		{
			try
			{
				IMailFolder all = client.GetFolder(SpecialFolder.All);
				if (all != null)
				{
					return new List<IMailFolder>(1) { all };
				}
			}
			catch (NotSupportedException)
			{
			}
		}
		List<IMailFolder> result = new List<IMailFolder> { client.Inbox };
		FolderNamespace ns = ((client.PersonalNamespaces.Count > 0) ? client.PersonalNamespaces[0] : null);
		if (ns == null)
		{
			return result;
		}
		foreach (IMailFolder f in await client.GetFoldersAsync(ns, StatusItems.None, subscribedOnly: false, ct))
		{
			if (f != client.Inbox && !f.FullName.Equals("INBOX", StringComparison.OrdinalIgnoreCase) && (f.Attributes & (FolderAttributes.NoSelect | FolderAttributes.NonExistent | FolderAttributes.All | FolderAttributes.Drafts | FolderAttributes.Flagged | FolderAttributes.Junk | FolderAttributes.Sent)) == 0 && ((f.Attributes & FolderAttributes.Trash) != 0 || !SkipFolderRx.IsMatch(f.FullName)))
			{
				result.Add(f);
			}
		}
		return result;
	}

	private async Task ScanMailbox(Mailbox mb, bool full, CancellationToken ct)
	{
		string password;
		lock (_lock)
		{
			password = _sessionPasswords.GetValueOrDefault(mb.Id);
		}
		if (password == null)
		{
			password = _secrets.Get(SecretKey(mb.Id));
		}
		if (string.IsNullOrEmpty(password))
		{
			throw new ApiException("Пароль не сохранён — введите его снова, чтобы просканировать ящик.");
		}
		Progress("mail", mb.Email + ": подключение…", 0L, 0L, force: true);
		using ImapClient client = await Connect(mb, password, ct);
		List<IMailFolder> folders = await PickFolders(client, ct);
		List<(IMailFolder F, uint From)> opened = new List<(IMailFolder, uint)>();
		foreach (IMailFolder f in folders)
		{
			ct.ThrowIfCancellationRequested();
			try
			{
				await f.OpenAsync(FolderAccess.ReadOnly, ct);
			}
			catch (Exception ex) when (!(ex is OperationCanceledException))
			{
				Log.Info("Аккаунты: папка " + f.FullName + " не открылась: " + ex.Message);
				continue;
			}
			FolderState st;
			lock (_lock)
			{
				st = mb.Folders.GetValueOrDefault(f.FullName);
			}
			if (st != null && st.UidValidity != f.UidValidity)
			{
				full = true;
			}
			opened.Add((f, st?.LastUid ?? 0));
			await f.CloseAsync(expunge: false, ct);
		}
		if (full)
		{
			lock (_lock)
			{
				foreach (Service s in _data.Services.Values)
				{
					s.Mail.Remove(mb.Id);
				}
				mb.Folders.Clear();
				mb.Messages = 0L;
			}
		}
		List<(IMailFolder F, IList<UniqueId> Uids)> work = new List<(IMailFolder, IList<UniqueId>)>();
		long total = 0L;
		foreach (var item in opened)
		{
			IMailFolder f = item.F;
			uint last = item.From;
			ct.ThrowIfCancellationRequested();
			Progress("mail", mb.Email + ": папка " + f.Name + "…", 0L, 0L, force: true);
			await f.OpenAsync(FolderAccess.ReadOnly, ct);
			uint from = ((!full) ? last : 0u);
			IList<UniqueId> list;
			if (f.Count == 0)
			{
				list = new List<UniqueId>();
			}
			else
			{
				IList<UniqueId> list2 = ((from != 0) ? (await f.SearchAsync(SearchQuery.Uids(new UniqueIdRange(new UniqueId(f.UidValidity, from + 1), UniqueId.MaxValue)), ct)).Where((UniqueId u) => u.Id > from).ToList() : (await f.SearchAsync(SearchQuery.All, ct)));
				list = list2;
			}
			IList<UniqueId> uids = list;
			lock (_lock)
			{
				mb.Folders[f.FullName] = new FolderState
				{
					UidValidity = f.UidValidity,
					LastUid = Math.Max(from, mb.Folders.GetValueOrDefault(f.FullName)?.LastUid ?? 0)
				};
			}
			if (uids.Count > 0)
			{
				work.Add((f, uids));
				total += uids.Count;
			}
			await f.CloseAsync(expunge: false, ct);
		}
		HashSet<string> own = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		lock (_lock)
		{
			foreach (Mailbox m in _data.Mailboxes)
			{
				own.Add(m.Email);
			}
		}
		FetchRequest request = new FetchRequest(MessageSummaryItems.Envelope | MessageSummaryItems.InternalDate | MessageSummaryItems.UniqueId)
		{
			Headers = new HeaderSet(new _003C_003Ez__ReadOnlySingleElementList<HeaderId>(HeaderId.ListUnsubscribe))
		};
		long done = 0L;
		foreach (var (f, uids2) in work)
		{
			await f.OpenAsync(FolderAccess.ReadOnly, ct);
			for (int i = 0; i < uids2.Count; i += 500)
			{
				ct.ThrowIfCancellationRequested();
				List<UniqueId> chunk = uids2.Skip(i).Take(500).ToList();
				IList<IMessageSummary> items = await f.FetchAsync(chunk, request, ct);
				lock (_lock)
				{
					foreach (IMessageSummary it in items)
					{
						Ingest(mb.Id, it, own);
					}
					uint max = chunk.Max((UniqueId u) => u.Id);
					FolderState st2 = mb.Folders[f.FullName];
					if (max > st2.LastUid)
					{
						st2.LastUid = max;
					}
					mb.Messages += items.Count;
				}
				done += chunk.Count;
				Progress("mail", mb.Email + ": читаю заголовки писем", done, total);
			}
			await f.CloseAsync(expunge: false, ct);
			Save();
		}
		await client.DisconnectAsync(quit: true, ct);
		lock (_lock)
		{
			mb.LastScan = Now;
			mb.Error = null;
		}
	}

	private static string Classify(string subject, bool newsletter)
	{
		if (SecurityRx.IsMatch(subject))
		{
			return "security";
		}
		if (RegRx.IsMatch(subject))
		{
			return "reg";
		}
		if (OrderRx.IsMatch(subject))
		{
			return "order";
		}
		if (!newsletter)
		{
			return "other";
		}
		return "news";
	}

	private void Ingest(string mailboxId, IMessageSummary it, HashSet<string> own)
	{
		Envelope env = it.Envelope;
		if (env == null)
		{
			return;
		}
		MailboxAddress from = env.From.Mailboxes.FirstOrDefault() ?? env.Sender.Mailboxes.FirstOrDefault();
		string addr = from?.Address?.Trim().ToLowerInvariant();
		if (string.IsNullOrEmpty(addr))
		{
			return;
		}
		int at = addr.LastIndexOf('@');
		if (at <= 0 || at == addr.Length - 1)
		{
			return;
		}
		string text = addr;
		int num = at + 1;
		string host = text.Substring(num, text.Length - num);
		string local = addr.Substring(0, at);
		if (own.Contains(addr) || (FreeMail.Contains(host) && !RobotLocalRx.IsMatch(local)))
		{
			return;
		}
		string domain = Registrable(host);
		if (domain == null)
		{
			return;
		}
		string subject = (env.Subject ?? "").Trim();
		string unsub = it.Headers?[HeaderId.ListUnsubscribe];
		string cat = Classify(subject, !string.IsNullOrEmpty(unsub));
		long when = (env.Date ?? it.InternalDate)?.ToUnixTimeMilliseconds() ?? 0;
		if (when > Now + 172800000)
		{
			when = it.InternalDate?.ToUnixTimeMilliseconds() ?? 0;
		}
		if (!_data.Services.TryGetValue(domain, out Service svc))
		{
			svc = (_data.Services[domain] = new Service());
		}
		if (!svc.Mail.TryGetValue(mailboxId, out MailStats ms))
		{
			ms = (svc.Mail[mailboxId] = new MailStats());
		}
		ms.Total++;
		switch (cat)
		{
		case "reg":
			ms.Reg++;
			if (when > 0 && (!ms.FirstReg.HasValue || when < ms.FirstReg))
			{
				ms.FirstReg = when;
			}
			break;
		case "security":
			ms.Security++;
			break;
		case "order":
			ms.Orders++;
			break;
		case "news":
			ms.News++;
			break;
		}
		if (when > 0 && (ms.First == 0L || when < ms.First))
		{
			ms.First = when;
		}
		if (when >= ms.Last)
		{
			ms.Last = when;
			string u = ParseUnsubscribe(unsub);
			if (u != null)
			{
				ms.Unsubscribe = u;
			}
		}
		string name = CleanName(from.Name);
		if (name != null && (ms.Names.ContainsKey(name) || ms.Names.Count < 8))
		{
			ms.Names[name] = ms.Names.GetValueOrDefault(name) + 1;
		}
		AddCapped(ms.Senders, addr, 5);
		foreach (MailboxAddress to in env.To.Mailboxes.Concat(env.Cc.Mailboxes))
		{
			string ta = to.Address?.ToLowerInvariant();
			if (!string.IsNullOrEmpty(ta) && !own.Contains(ta) && ta.Length < 120)
			{
				AddCapped(ms.To, ta, 5);
			}
		}
		MailHit hit = new MailHit
		{
			S = ((subject.Length > 160) ? (subject.Substring(0, 160) + "…") : subject),
			At = when,
			C = cat
		};
		KeepLatest(ms.Recent, hit, 6);
		if ((cat == "reg" || cat == "security") ? true : false)
		{
			KeepEarliest(ms.Key, hit, 4);
		}
	}

	private static string? CleanName(string? n)
	{
		if (string.IsNullOrWhiteSpace(n))
		{
			return null;
		}
		n = n.Trim().Trim(new char[3] { '"', '\'', ' ' });
		int via = n.IndexOf(" via ", StringComparison.OrdinalIgnoreCase);
		if (via > 0)
		{
			n = n.Substring(0, via);
		}
		if (n.Contains('@') || n.Length < 2 || n.Length > 48)
		{
			return null;
		}
		if (Regex.IsMatch(n, "^(no-?reply|noreply|info|support|team|admin|notifications?)$", RegexOptions.IgnoreCase))
		{
			return null;
		}
		return n;
	}

	private static string? ParseUnsubscribe(string? header)
	{
		if (string.IsNullOrEmpty(header))
		{
			return null;
		}
		string mailto = null;
		foreach (Match m in Regex.Matches(header, "<([^>]+)>"))
		{
			string v = m.Groups[1].Value.Trim();
			if (v.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || v.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
			{
				return (v.Length > 1000) ? null : v;
			}
			if (v.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) && mailto == null)
			{
				mailto = v;
			}
		}
		if (mailto == null || mailto.Length >= 500)
		{
			return null;
		}
		return mailto;
	}

	private static void AddCapped(List<string> list, string v, int cap)
	{
		if (list.Count < cap && !list.Contains(v))
		{
			list.Add(v);
		}
	}

	private static void KeepLatest(List<MailHit> list, MailHit h, int cap)
	{
		if (list.Count < cap)
		{
			list.Add(h);
			return;
		}
		MailHit min = list.MinBy((MailHit x) => x.At);
		if (h.At > min.At)
		{
			list.Remove(min);
			list.Add(h);
		}
	}

	private static void KeepEarliest(List<MailHit> list, MailHit h, int cap)
	{
		if (list.Count < cap)
		{
			list.Add(h);
			return;
		}
		MailHit max = list.MaxBy((MailHit x) => x.At);
		if (h.At < max.At)
		{
			list.Remove(max);
			list.Add(h);
		}
	}

	public static string? Registrable(string host)
	{
		host = host.Trim().TrimEnd('.').ToLowerInvariant();
		if (host.StartsWith("www."))
		{
			string text = host;
			host = text.Substring(4, text.Length - 4);
		}
		if (host.Length == 0 || host == "localhost" || IPAddress.TryParse(host, out IPAddress _) || !host.Contains('.'))
		{
			return null;
		}
		string[] p = host.Split('.');
		if (p.Any((string x) => x.Length == 0))
		{
			return null;
		}
		if (p.Length >= 3 && PrivateSuffix.Contains(p[^2] + "." + p[^1]))
		{
			return string.Join('.', p[^3..]);
		}
		if (p.Length >= 3 && p[^1].Length == 2 && SecondLevel.Contains(p[^2]))
		{
			return string.Join('.', p[^3..]);
		}
		return p[^2] + "." + p[^1];
	}

	internal static List<(string Name, string Root)> ChromiumRoots()
	{
		string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
		string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
		int num = 9;
		List<(string, string)> list = new List<(string, string)>(num);
		CollectionsMarshal.SetCount(list, num);
		Span<(string, string)> span = CollectionsMarshal.AsSpan(list);
		int num2 = 0;
		span[num2] = ("Google Chrome", Path.Combine(local, "Google\\Chrome\\User Data"));
		num2++;
		span[num2] = ("Microsoft Edge", Path.Combine(local, "Microsoft\\Edge\\User Data"));
		num2++;
		span[num2] = ("Яндекс Браузер", Path.Combine(local, "Yandex\\YandexBrowser\\User Data"));
		num2++;
		span[num2] = ("Brave", Path.Combine(local, "BraveSoftware\\Brave-Browser\\User Data"));
		num2++;
		span[num2] = ("Vivaldi", Path.Combine(local, "Vivaldi\\User Data"));
		num2++;
		span[num2] = ("Chromium", Path.Combine(local, "Chromium\\User Data"));
		num2++;
		span[num2] = ("Atom", Path.Combine(local, "Mail.Ru\\Atom\\User Data"));
		num2++;
		span[num2] = ("Opera", Path.Combine(roaming, "Opera Software\\Opera Stable"));
		num2++;
		span[num2] = ("Opera GX", Path.Combine(roaming, "Opera Software\\Opera GX Stable"));
		return list;
	}

	private void ScanBrowsers(CancellationToken ct)
	{
		Progress("browsers", "Ищу браузеры…", 0L, 0L, force: true);
		List<(string, string, string, bool)> profiles = new List<(string, string, string, bool)>();
		foreach (var item in ChromiumRoots())
		{
			var (name, root) = item;
			if (!Directory.Exists(root))
			{
				continue;
			}
			Dictionary<string, string> names = ProfileNames(root);
			if (File.Exists(Path.Combine(root, "History")) || LoginFiles.Any((string f) => File.Exists(Path.Combine(root, f))))
			{
				profiles.Add((name, "", root, false));
			}
			foreach (string dir in Directory.EnumerateDirectories(root))
			{
				string dn = Path.GetFileName(dir);
				if ((!(dn != "Default") || dn.StartsWith("Profile ")) && (File.Exists(Path.Combine(dir, "History")) || LoginFiles.Any((string f) => File.Exists(Path.Combine(dir, f)))))
				{
					profiles.Add((name, names.GetValueOrDefault(dn) ?? dn, dir, false));
				}
			}
		}
		string ff = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Mozilla\\Firefox\\Profiles");
		if (Directory.Exists(ff))
		{
			foreach (string dir2 in Directory.EnumerateDirectories(ff))
			{
				if (File.Exists(Path.Combine(dir2, "places.sqlite")) || File.Exists(Path.Combine(dir2, "logins.json")))
				{
					profiles.Add(("Firefox", Path.GetFileName(dir2).Split('.').Last(), dir2, true));
				}
			}
		}
		Dictionary<string, List<BrowserLogin>> logins = new Dictionary<string, List<BrowserLogin>>();
		Dictionary<string, VisitAcc> visits = new Dictionary<string, VisitAcc>();
		List<BrowserSource> sources = new List<BrowserSource>();
		int i = 0;
		foreach (var (browser, prof, dir3, firefox) in profiles)
		{
			ct.ThrowIfCancellationRequested();
			Progress("browsers", browser + ((prof.Length > 0) ? (" · " + prof) : ""), i++, profiles.Count, force: true);
			BrowserSource src = new BrowserSource
			{
				Browser = browser,
				Profile = prof
			};
			string label = ((prof.Length > 0) ? prof : "");
			try
			{
				List<BrowserLogin> found = (firefox ? FirefoxLogins(dir3) : ChromiumLogins(dir3));
				foreach (BrowserLogin l in found)
				{
					string d = OriginDomain(l.Origin);
					if (d != null)
					{
						l.Browser = browser;
						l.Profile = label;
						if (!logins.TryGetValue(d, out var ll))
						{
							ll = (logins[d] = new List<BrowserLogin>());
						}
						if (!ll.Any((BrowserLogin x) => x.Browser == l.Browser && x.Profile == l.Profile && x.User == l.User && x.Origin == l.Origin))
						{
							ll.Add(l);
						}
						src.Logins++;
					}
				}
			}
			catch (Exception ex)
			{
				src.Error = "Сохранённые входы: " + ex.Message;
				Log.Info($"Аккаунты: входы {browser} {dir3}: {ex.Message}");
			}
			try
			{
				string hist = (firefox ? Path.Combine(dir3, "places.sqlite") : Path.Combine(dir3, "History"));
				if (File.Exists(hist))
				{
					src.Sites = ReadHistory(hist, firefox, browser, visits, ct);
				}
			}
			catch (OperationCanceledException)
			{
				throw;
			}
			catch (Exception ex3)
			{
				src.Error = ((src.Error == null) ? "" : (src.Error + "; ")) + "История: " + ex3.Message;
				Log.Info($"Аккаунты: история {browser} {dir3}: {ex3.Message}");
			}
			sources.Add(src);
		}
		lock (_lock)
		{
			foreach (Service s in _data.Services.Values)
			{
				s.Logins.Clear();
			}
			foreach (var (d2, ll2) in logins)
			{
				if (!_data.Services.TryGetValue(d2, out Service svc))
				{
					svc = (_data.Services[d2] = new Service());
				}
				svc.Logins = ll2.OrderByDescending((BrowserLogin x) => x.LastUsed ?? x.Created.GetValueOrDefault()).Take(20).ToList();
			}
			_data.Visits = visits.ToDictionary((KeyValuePair<string, VisitAcc> kv) => kv.Key, (KeyValuePair<string, VisitAcc> kv) => new Visits
			{
				Count = kv.Value.Count,
				Last = kv.Value.Last,
				LoginPages = kv.Value.LoginPages,
				Oauth = kv.Value.Oauth.OrderBy((string x) => x).ToList(),
				Browsers = kv.Value.Browsers.OrderBy((string x) => x).ToList()
			});
			_data.Browsers = sources;
			_data.BrowsersAt = Now;
			Prune();
		}
		Progress("browsers", "Браузеры просмотрены", profiles.Count, profiles.Count, force: true);
	}

	internal static Dictionary<string, string> ProfileNames(string root)
	{
		Dictionary<string, string> r = new Dictionary<string, string>();
		try
		{
			string ls = Path.Combine(root, "Local State");
			if (!File.Exists(ls))
			{
				return r;
			}
			using FileStream fs = new FileStream(ls, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
			if (JsonNode.Parse(fs)?["profile"]?["info_cache"] is JsonObject cache)
			{
				foreach (var (k, jsonNode2) in cache)
				{
					string n = jsonNode2?["name"]?.GetValue<string>();
					if (n != null && n.Length > 0)
					{
						r[k] = n;
					}
				}
			}
		}
		catch
		{
		}
		return r;
	}

	private static string? OriginDomain(string origin)
	{
		if (!Uri.TryCreate(origin, UriKind.Absolute, out Uri u) || (u.Scheme != "https" && u.Scheme != "http"))
		{
			return null;
		}
		return Registrable(u.Host);
	}

	private static long? ChromeTime(long v)
	{
		if (v > 0)
		{
			return v / 1000 - 11644473600000L;
		}
		return null;
	}

	private static T WithDbCopy<T>(string src, Func<SqliteConnection, T> fn)
	{
		string dir = Path.Combine(Path.GetTempPath(), "omnidesk-accounts", Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(dir);
		try
		{
			string dst = Path.Combine(dir, "db.sqlite");
			CopyShared(src, dst);
			if (File.Exists(src + "-wal"))
			{
				CopyShared(src + "-wal", dst + "-wal");
			}
			using SqliteConnection con = new SqliteConnection(new SqliteConnectionStringBuilder
			{
				DataSource = dst,
				Mode = SqliteOpenMode.ReadWrite,
				Pooling = false
			}.ToString());
			con.Open();
			return fn(con);
		}
		finally
		{
			try
			{
				Directory.Delete(dir, recursive: true);
			}
			catch
			{
			}
		}
	}

	private static void CopyShared(string from, string to)
	{
		using FileStream i = new FileStream(from, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
		using FileStream o = File.Create(to);
		i.CopyTo(o);
	}

	private static HashSet<string> Columns(SqliteConnection con, string table)
	{
		HashSet<string> cols = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		using SqliteCommand cmd = con.CreateCommand();
		cmd.CommandText = "PRAGMA table_info(" + table + ")";
		using SqliteDataReader r = cmd.ExecuteReader();
		while (r.Read())
		{
			cols.Add(r.GetString(1));
		}
		return cols;
	}

	private static List<BrowserLogin> ChromiumLogins(string dir)
	{
		List<BrowserLogin> result = new List<BrowserLogin>();
		string[] loginFiles = LoginFiles;
		foreach (string file in loginFiles)
		{
			string path = Path.Combine(dir, file);
			if (!File.Exists(path))
			{
				continue;
			}
			result.AddRange(WithDbCopy(path, (Func<SqliteConnection, List<BrowserLogin>>)((SqliteConnection con) =>
			{
				List<BrowserLogin> list = new List<BrowserLogin>();
				HashSet<string> cols = Columns(con, "logins");
				if (!cols.Contains("origin_url"))
				{
					return list;
				}
				using (SqliteCommand sqliteCommand = con.CreateCommand())
				{
					sqliteCommand.CommandText = $"SELECT origin_url, {Col("username_value", "''")}, {Col("date_created", "0")}, {Col("date_last_used", "0")}, {Col("times_used", "0")}, {Col("blacklisted_by_user", "0")} FROM logins";
					using SqliteDataReader sqliteDataReader = sqliteCommand.ExecuteReader();
					while (sqliteDataReader.Read())
					{
						string origin = (sqliteDataReader.IsDBNull(0) ? "" : sqliteDataReader.GetString(0));
						list.Add(new BrowserLogin
						{
							Origin = origin,
							User = (sqliteDataReader.IsDBNull(1) ? "" : sqliteDataReader.GetString(1)),
							Created = ChromeTime(sqliteDataReader.IsDBNull(2) ? 0 : sqliteDataReader.GetInt64(2)),
							LastUsed = ChromeTime(sqliteDataReader.IsDBNull(3) ? 0 : sqliteDataReader.GetInt64(3)),
							Times = (int)((!sqliteDataReader.IsDBNull(4)) ? Math.Min(2147483647L, sqliteDataReader.GetInt64(4)) : 0),
							Never = (!sqliteDataReader.IsDBNull(5) && sqliteDataReader.GetInt64(5) != 0)
						});
					}
					return list;
				}
				string Col(string c, string def)
				{
					if (!cols.Contains(c))
					{
						return def;
					}
					return c;
				}
			})));
		}
		return result;
	}

	private static List<BrowserLogin> FirefoxLogins(string dir)
	{
		string path = Path.Combine(dir, "logins.json");
		List<BrowserLogin> result = new List<BrowserLogin>();
		if (!File.Exists(path))
		{
			return result;
		}
		using FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
		if (!(JsonNode.Parse(fs)?["logins"] is JsonArray arr))
		{
			return result;
		}
		foreach (JsonNode l in arr)
		{
			string host = l?["hostname"]?.GetValue<string>();
			if (!string.IsNullOrEmpty(host))
			{
				result.Add(new BrowserLogin
				{
					Origin = host,
					Created = l?["timeCreated"]?.GetValue<long>(),
					LastUsed = l?["timeLastUsed"]?.GetValue<long>(),
					Times = (int)(l?["timesUsed"]?.GetValue<long>()).GetValueOrDefault()
				});
			}
		}
		return result;
	}

	private static string? IdpOf(string host, string path)
	{
		host = host.ToLowerInvariant();
		path = path.ToLowerInvariant();
		switch (host)
		{
		case "accounts.google.com":
			return "Google";
		case "oauth.vk.com":
		case "id.vk.com":
		case "id.vk.ru":
			return "VK ID";
		case "oauth.yandex.ru":
		case "oauth.yandex.com":
		case "passport.yandex.ru":
			if (path.Contains("auth"))
			{
				return "Яндекс ID";
			}
			break;
		case "appleid.apple.com":
			if (path.Contains("auth"))
			{
				return "Apple";
			}
			break;
		case "facebook.com":
		case "www.facebook.com":
		case "m.facebook.com":
			if (path.Contains("oauth"))
			{
				return "Facebook";
			}
			break;
		case "github.com":
			if (path.Contains("/login/oauth"))
			{
				return "GitHub";
			}
			break;
		case "discord.com":
			if (path.Contains("oauth2"))
			{
				return "Discord";
			}
			break;
		case "steamcommunity.com":
			if (path.Contains("/openid"))
			{
				return "Steam";
			}
			break;
		case "login.live.com":
		case "login.microsoftonline.com":
			if (path.Contains("oauth") || path.Contains("authorize"))
			{
				return "Microsoft";
			}
			break;
		case "oauth.telegram.org":
			return "Telegram";
		case "api.x.com":
		case "api.twitter.com":
		case "twitter.com":
		case "x.com":
			if (path.Contains("oauth"))
			{
				return "X (Twitter)";
			}
			break;
		case "id.twitch.tv":
			if (path.Contains("oauth"))
			{
				return "Twitch";
			}
			break;
		case "connect.ok.ru":
			return "Одноклассники";
		case "o2.mail.ru":
		case "oauth.mail.ru":
			return "Mail.ru";
		case "online.sberbank.ru":
		case "id.sber.ru":
			if (path.Contains("auth"))
			{
				return "Сбер ID";
			}
			break;
		case "id.tbank.ru":
		case "id.tinkoff.ru":
			return "T-ID";
		case "gosuslugi.ru":
		case "esia.gosuslugi.ru":
			if (path.Contains("auth"))
			{
				return "Госуслуги";
			}
			break;
		}
		return null;
	}

	private static int ReadHistory(string path, bool firefox, string browser, Dictionary<string, VisitAcc> visits, CancellationToken ct)
	{
		return WithDbCopy(path, (SqliteConnection con) =>
		{
			using SqliteCommand sqliteCommand = con.CreateCommand();
			sqliteCommand.CommandText = (firefox ? "SELECT url, visit_count, last_visit_date FROM moz_places WHERE visit_count > 0" : "SELECT url, visit_count, last_visit_time FROM urls");
			using SqliteDataReader sqliteDataReader = sqliteCommand.ExecuteReader();
			HashSet<string> hashSet = new HashSet<string>();
			long num = 0L;
			while (sqliteDataReader.Read())
			{
				if ((++num & 0xFFF) == 0L)
				{
					ct.ThrowIfCancellationRequested();
				}
				string text = (sqliteDataReader.IsDBNull(0) ? null : sqliteDataReader.GetString(0));
				if (text != null && text.Length <= 8000 && Uri.TryCreate(text, UriKind.Absolute, out Uri result) && (!(result.Scheme != "https") || !(result.Scheme != "http")))
				{
					string text2 = Registrable(result.Host);
					if (text2 != null)
					{
						long num2 = (sqliteDataReader.IsDBNull(1) ? 0 : sqliteDataReader.GetInt64(1));
						long num3 = (sqliteDataReader.IsDBNull(2) ? 0 : sqliteDataReader.GetInt64(2));
						long num4 = ((!firefox) ? ChromeTime(num3).GetValueOrDefault() : ((num3 > 0) ? (num3 / 1000) : 0));
						if (!visits.TryGetValue(text2, out VisitAcc value))
						{
							value = (visits[text2] = new VisitAcc());
						}
						value.Count += num2;
						if (num4 > value.Last)
						{
							value.Last = num4;
						}
						value.Browsers.Add(browser);
						hashSet.Add(text2);
						string text3 = IdpOf(result.Host, result.AbsolutePath);
						if (text3 != null)
						{
							string text4 = text;
							for (int i = 0; i < 4; i++)
							{
								string text5 = Uri.UnescapeDataString(text4);
								if (text5 == text4)
								{
									break;
								}
								text4 = text5;
							}
							foreach (Match match in RedirectRx.Matches(text4))
							{
								string value2 = match.Groups[1].Value;
								string text6 = null;
								Uri result2;
								if (value2.StartsWith("storagerelay://", StringComparison.OrdinalIgnoreCase))
								{
									text6 = value2.Split('/').ElementAtOrDefault(3);
								}
								else if (Uri.TryCreate(value2, UriKind.Absolute, out result2))
								{
									text6 = result2.Host;
								}
								string text7 = ((text6 == null) ? null : Registrable(text6));
								if (text7 != null && !(text7 == text2) && !IsIdpDomain(text7))
								{
									if (!visits.TryGetValue(text7, out VisitAcc value3))
									{
										value3 = (visits[text7] = new VisitAcc());
									}
									value3.Oauth.Add(text3);
									if (num4 > value3.Last)
									{
										value3.Last = num4;
									}
									value3.Browsers.Add(browser);
								}
							}
						}
						else if (LoginPathRx.IsMatch(result.AbsolutePath) || LoginPathRx.IsMatch(result.Fragment))
						{
							value.LoginPages++;
						}
					}
				}
			}
			return hashSet.Count;
		});
	}

	private static bool IsIdpDomain(string d)
	{
		switch (d)
		{
		case "google.com":
		case "yandex.com":
		case "github.com":
		case "tinkoff.ru":
		case "ok.ru":
		case "vk.ru":
		case "x.com":
		case "apple.com":
		case "twitch.tv":
		case "yandex.ru":
		case "facebook.com":
		case "gosuslugi.ru":
		case "telegram.org":
		case "discord.com":
		case "sberbank.ru":
		case "twitter.com":
		case "live.com":
		case "tbank.ru":
		case "mail.ru":
		case "sber.ru":
		case "vk.com":
		case "steamcommunity.com":
		case "microsoftonline.com":
			return true;
		default:
			return false;
		}
	}

	private void EnsureJdm()
	{
		string file = Path.Combine(_dir, "jdm.json");
		if (_jdm == null && File.Exists(file))
		{
			try
			{
				_jdm = ParseJdm(File.ReadAllText(file));
			}
			catch (Exception ex)
			{
				Log.Error("Аккаунты: jdm.json", ex);
			}
		}
		if ((File.Exists(file) && !(DateTime.UtcNow - File.GetLastWriteTimeUtc(file) > TimeSpan.FromDays(7))) || _jdmLoading)
		{
			return;
		}
		_jdmLoading = true;
		Task.Run(async () =>
		{
			_ = 1;
			try
			{
				string text = await Http.Client.GetStringAsync("https://raw.githubusercontent.com/jdm-contrib/jdm/master/_data/sites.json");
				Dictionary<string, Jdm> parsed = ParseJdm(text);
				if (parsed.Count > 100)
				{
					await File.WriteAllTextAsync(file, text);
					lock (_lock)
					{
						_jdm = parsed;
					}
					_hub.Publish("accounts.changed");
				}
			}
			catch (Exception ex2)
			{
				Log.Info("Аккаунты: справочник удаления не загрузился: " + ex2.Message);
			}
			finally
			{
				_jdmLoading = false;
			}
		});
	}

	private static Dictionary<string, Jdm> ParseJdm(string text)
	{
		Dictionary<string, Jdm> map = new Dictionary<string, Jdm>();
		if (!(JsonNode.Parse(text) is JsonArray arr))
		{
			return map;
		}
		foreach (JsonNode n in arr)
		{
			if (!(n is JsonObject o))
			{
				continue;
			}
			string name = o.Str("name");
			if (string.IsNullOrEmpty(name))
			{
				continue;
			}
			string url = o.Str("url");
			Jdm e = new Jdm(name, url, o.Str("difficulty"), o.Str("notes_ru") ?? o.Str("notes"), o.Str("email"), o.Str("email_subject"), o.Str("email_body"));
			JsonArray obj = o["domains"] as JsonArray;
			List<string> domains = ((obj != null) ? (from x in obj
				select x?.GetValue<string>() into x
				where !string.IsNullOrEmpty(x)
				select Registrable(x)).ToList() : null) ?? new List<string>();
			if (domains.Count == 0 && url != null && Uri.TryCreate(url, UriKind.Absolute, out Uri u))
			{
				domains.Add(Registrable(u.Host));
			}
			foreach (string d in domains)
			{
				if (d != null)
				{
					map.TryAdd(d, e);
				}
			}
		}
		return map;
	}
}
