using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Http.Generated;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class ShareService(EventHub hub, NetworkService net) : IAsyncDisposable
{
	private sealed record Item(string Id, string Path, string Name, long Size, bool IsDir, long AddedAt);

	public sealed record StartOptions(string? Ip = null, string? UploadDir = null, bool AllowUpload = true, int IdleMinutes = 30);

	public sealed record ShareAddress(string Ip, string Adapter, string Type, bool Virtual, bool Primary);

	public const string FirewallRule = "OmniSliv QR Share";

	private const int PreferredPort = 48080;

	private readonly SemaphoreSlim _lifecycle = new SemaphoreSlim(1, 1);

	private readonly object _gate = new object();

	private readonly List<Item> _items = new List<Item>();

	private readonly List<Dictionary<string, object?>> _log = new List<Dictionary<string, object>>();

	private WebApplication? _app;

	private Timer? _idleTimer;

	private string _token = "";

	private string? _ip;

	private int _port;

	private string _text = "";

	private string _uploadDir = DefaultUploadDir();

	private bool _allowUpload = true;

	private int _idleMinutes = 30;

	private long _lastActivity;

	private long _startedAt;

	private bool? _firewall;

	private static readonly FileExtensionContentTypeProvider Types = new FileExtensionContentTypeProvider();

	public string? Url
	{
		get
		{
			if (_app != null)
			{
				return $"http://{_ip}:{_port}/{_token}";
			}
			return null;
		}
	}

	private static string DefaultUploadDir()
	{
		return Path.Combine(Native.Downloads(), "OmniSliv");
	}

	private static long Now()
	{
		return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
	}

	public List<ShareAddress> Addresses()
	{
		return (from x in (from a in net.Adapters()
				where a.Up && a.Ipv4.Count > 0
				select a).SelectMany((NetworkService.AdapterInfo a) => from c in a.Ipv4
				where !c.StartsWith("169.254.")
				select (a: a, ip: c.Substring(0, c.IndexOf('/'))))
			orderby x.a.Primary descending, x.a.Virtual
			select new ShareAddress(x.ip, x.a.Name, x.a.Type, x.a.Virtual, x.a.Primary)).ToList();
	}

	public object State()
	{
		lock (_gate)
		{
			return new
			{
				running = (_app != null),
				url = Url,
				ip = _ip,
				port = _port,
				addresses = Addresses(),
				items = _items.Select((Item i) => new
				{
					id = i.Id,
					name = i.Name,
					path = i.Path,
					size = i.Size,
					isDir = i.IsDir
				}).ToList(),
				text = _text,
				uploadDir = _uploadDir,
				allowUpload = _allowUpload,
				idleMinutes = _idleMinutes,
				startedAt = _startedAt,
				lastActivity = _lastActivity,
				log = _log.TakeLast(60).Reverse().ToList(),
				firewall = _firewall
			};
		}
	}

	private void Changed()
	{
		hub.Publish("share.state", State());
	}

	private void Event(string kind, Dictionary<string, object?> data)
	{
		data["kind"] = kind;
		data["at"] = Now();
		lock (_gate)
		{
			_log.Add(data);
			if (_log.Count > 200)
			{
				_log.RemoveRange(0, _log.Count - 200);
			}
		}
		hub.Publish("share.event", data);
	}

	private void Touch()
	{
		Interlocked.Exchange(ref _lastActivity, Now());
	}

	public object AddItems(List<string> paths)
	{
		lock (_gate)
		{
			foreach (string raw in paths)
			{
				string p = FileSystemService.CheckPath(raw);
				if (_items.Any((Item i) => string.Equals(i.Path, p, StringComparison.OrdinalIgnoreCase)))
				{
					continue;
				}
				if (File.Exists(p))
				{
					_items.Add(new Item(DocStore.NewId(), p, Path.GetFileName(p), new FileInfo(p).Length, IsDir: false, Now()));
					continue;
				}
				if (Directory.Exists(p))
				{
					List<Item> items = _items;
					string id = DocStore.NewId();
					string path = p;
					string n = Path.GetFileName(p.TrimEnd('\\'));
					items.Add(new Item(id, path, (n != null && n.Length > 0) ? n : p, -1L, IsDir: true, Now()));
					continue;
				}
				throw new ApiException("Не найдено: " + p, 404);
			}
		}
		Changed();
		return State();
	}

	public object RemoveItem(string id)
	{
		lock (_gate)
		{
			_items.RemoveAll((Item i) => i.Id == id);
		}
		Changed();
		return State();
	}

	public object ClearItems()
	{
		lock (_gate)
		{
			_items.Clear();
		}
		Changed();
		return State();
	}

	public object SetText(string? text)
	{
		lock (_gate)
		{
			_text = (((text ?? "").Length > 100000) ? text.Substring(0, 100000) : (text ?? ""));
		}
		Changed();
		return State();
	}

	public object Configure(StartOptions o)
	{
		lock (_gate)
		{
			if (!string.IsNullOrWhiteSpace(o.UploadDir))
			{
				_uploadDir = FileSystemService.CheckPath(o.UploadDir);
			}
			_allowUpload = o.AllowUpload;
			_idleMinutes = Math.Clamp(o.IdleMinutes, 0, 1440);
		}
		Changed();
		return State();
	}

	public async Task<object> Start(StartOptions o)
	{
		await _lifecycle.WaitAsync();
		try
		{
			if (_app != null)
			{
				await StopCore("restart");
			}
			List<ShareAddress> addresses = Addresses();
			string ipText = o.Ip ?? addresses.FirstOrDefault()?.Ip ?? throw new ApiException("Компьютер не подключён к локальной сети");
			if (!IPAddress.TryParse(ipText, out IPAddress ip))
			{
				throw new ApiException("Неверный адрес");
			}
			Configure(o);
			string token = Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).ToLowerInvariant();
			WebApplication app;
			try
			{
				app = await Launch(ip, 48080, token);
			}
			catch (IOException)
			{
				app = await Launch(ip, 0, token);
			}
			catch (SocketException)
			{
				app = await Launch(ip, 0, token);
			}
			string addr = app.Urls.FirstOrDefault() ?? "";
			lock (_gate)
			{
				_app = app;
				_token = token;
				_ip = ip.ToString();
				_port = (Uri.TryCreate(addr, UriKind.Absolute, out Uri u) ? u.Port : 48080);
				_startedAt = Now();
				_lastActivity = _startedAt;
			}
			_idleTimer = new Timer((object? _) =>
			{
				CheckIdle();
			}, null, TimeSpan.FromSeconds(30L), TimeSpan.FromSeconds(30L));
			_firewall = await HasFirewallRule();
			Log.Info("Передача по QR: сервер " + Url);
			Changed();
			return State();
		}
		finally
		{
			_lifecycle.Release();
		}
	}

	public async Task<object> Stop()
	{
		await _lifecycle.WaitAsync();
		try
		{
			await StopCore("user");
		}
		finally
		{
			_lifecycle.Release();
		}
		return State();
	}

	private async Task StopCore(string reason)
	{
		WebApplication app = _app;
		_idleTimer?.Dispose();
		_idleTimer = null;
		lock (_gate)
		{
			_app = null;
			_token = "";
		}
		if (app != null)
		{
			try
			{
				await app.StopAsync(TimeSpan.FromSeconds(3L));
			}
			catch
			{
			}
			try
			{
				await app.DisposeAsync();
			}
			catch
			{
			}
			Log.Info("Передача по QR: сервер остановлен (" + reason + ")");
			if (reason == "idle")
			{
				hub.Notify("Передача по QR", "Сервер выключен после простоя", "share");
			}
		}
		Changed();
	}

	private void CheckIdle()
	{
		if (_app == null || _idleMinutes <= 0 || Now() - Interlocked.Read(in _lastActivity) < (long)_idleMinutes * 60000L)
		{
			return;
		}
		Task.Run(async () =>
		{
			await _lifecycle.WaitAsync();
			try
			{
				if (_app != null)
				{
					await StopCore("idle");
				}
			}
			finally
			{
				_lifecycle.Release();
			}
		});
	}

	public async ValueTask DisposeAsync()
	{
		if (_app != null)
		{
			await StopCore("shutdown");
		}
	}

	private async Task<WebApplication> Launch(IPAddress ip, int port, string token)
	{
		WebApplicationBuilder b = WebApplication.CreateBuilder(new WebApplicationOptions
		{
			ContentRootPath = AppContext.BaseDirectory,
			ApplicationName = "OmniDesk.Share"
		});
		b.Logging.ClearProviders();
		b.WebHost.ConfigureKestrel((KestrelServerOptions k) =>
		{
			k.Listen(ip, port);
			k.AddServerHeader = false;
			k.Limits.MaxRequestBodySize = null;
		});
		b.Services.ConfigureHttpJsonOptions((JsonOptions o) =>
		{
			o.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
		});
		WebApplication app = b.Build();
		app.Use(async (HttpContext ctx, Func<Task> next) =>
		{
			ctx.Response.Headers["Cache-Control"] = "no-store";
			ctx.Response.Headers["X-Robots-Tag"] = "noindex";
			Touch();
			try
			{
				await next();
			}
			catch (OperationCanceledException)
			{
			}
			catch (Exception ex2) when (!ctx.Response.HasStarted)
			{
				ctx.Response.StatusCode = ((ex2 is ApiException a) ? a.Status : 500);
				await ctx.Response.WriteAsJsonAsync(new
				{
					error = ex2.Message
				});
			}
		});
		RouteGroupBuilder g = app.MapGroup("/" + token);
		g.MapGet454("", (Func<HttpContext, IResult>)((HttpContext ctx) =>
		{
			Event("visit", new Dictionary<string, object>
			{
				["from"] = Remote(ctx),
				["device"] = Device(ctx.Request.Headers.UserAgent.ToString())
			});
			return Results.Content("<!doctype html>\n<html lang=\"ru\">\n<head>\n<meta charset=\"utf-8\">\n<meta name=\"viewport\" content=\"width=device-width, initial-scale=1, viewport-fit=cover\">\n<meta name=\"color-scheme\" content=\"dark light\">\n<title>OmniDesk — передача файлов</title>\n<style>\n  :root { --bg:#0e1016; --panel:#171a23; --panel2:#1f2330; --text:#eef0f6; --dim:#9aa1b2; --accent:#7c5cff; --ok:#22c55e; --err:#ef4444; --border:#2a2f3d; }\n  @media (prefers-color-scheme: light) { :root { --bg:#f4f5f9; --panel:#fff; --panel2:#eef0f5; --text:#1b1e27; --dim:#5f6677; --border:#e1e4ec; } }\n  * { box-sizing: border-box; }\n  body { margin:0; font:15px/1.45 system-ui,-apple-system,\"Segoe UI\",Roboto,sans-serif; background:var(--bg); color:var(--text); padding:16px 14px 40px; padding-bottom:calc(40px + env(safe-area-inset-bottom)); }\n  .wrap { max-width:680px; margin:0 auto; display:flex; flex-direction:column; gap:14px; }\n  header { display:flex; align-items:center; gap:12px; }\n  .logo { width:40px; height:40px; border-radius:12px; background:linear-gradient(135deg,var(--accent),#3b82f6); display:grid; place-items:center; color:#fff; font-weight:800; font-size:18px; flex:none; }\n  h1 { font-size:18px; margin:0; } .sub { color:var(--dim); font-size:13px; }\n  .card { background:var(--panel); border:1px solid var(--border); border-radius:16px; padding:14px; }\n  h2 { font-size:15px; margin:0 0 10px; display:flex; align-items:center; gap:8px; }\n  .file { display:flex; align-items:center; gap:10px; padding:10px 0; border-top:1px solid var(--border); }\n  .file:first-of-type { border-top:0; }\n  .ic { width:38px; height:38px; border-radius:10px; background:var(--panel2); display:grid; place-items:center; font-size:19px; flex:none; }\n  .meta { flex:1; min-width:0; } .name { overflow:hidden; text-overflow:ellipsis; white-space:nowrap; font-weight:550; } .size { color:var(--dim); font-size:12.5px; }\n  .btn { appearance:none; border:0; border-radius:11px; padding:10px 14px; font:inherit; font-weight:600; cursor:pointer; background:var(--panel2); color:var(--text); text-decoration:none; display:inline-flex; align-items:center; justify-content:center; gap:6px; }\n  .btn.pri { background:var(--accent); color:#fff; } .btn.sm { padding:8px 11px; font-size:13.5px; }\n  .btn:disabled { opacity:.5; }\n  .row { display:flex; gap:8px; flex-wrap:wrap; } .grow { flex:1; }\n  .empty { color:var(--dim); text-align:center; padding:14px 0 6px; }\n  .drop { border:2px dashed var(--border); border-radius:14px; padding:18px; text-align:center; color:var(--dim); }\n  .drop.over { border-color:var(--accent); color:var(--text); }\n  .up { padding:8px 0; border-top:1px solid var(--border); font-size:13.5px; } .up:first-child { border-top:0; }\n  .bar { height:6px; border-radius:6px; background:var(--panel2); overflow:hidden; margin-top:6px; } .bar > i { display:block; height:100%; width:0; background:var(--accent); transition:width .2s; }\n  .up.done .bar > i { background:var(--ok); } .up.fail .bar > i { background:var(--err); }\n  textarea { width:100%; min-height:90px; resize:vertical; border-radius:12px; border:1px solid var(--border); background:var(--panel2); color:var(--text); font:inherit; padding:10px; }\n  .pc-text { white-space:pre-wrap; word-break:break-word; background:var(--panel2); border-radius:12px; padding:10px; max-height:240px; overflow:auto; font-size:14px; }\n  .toast { position:fixed; left:50%; bottom:calc(18px + env(safe-area-inset-bottom)); transform:translateX(-50%); background:var(--text); color:var(--bg); padding:10px 16px; border-radius:12px; font-weight:600; opacity:0; transition:opacity .2s; pointer-events:none; max-width:90vw; }\n  .toast.show { opacity:.95; }\n  .off { text-align:center; padding:40px 10px; color:var(--dim); }\n</style>\n</head>\n<body>\n<div class=\"wrap\">\n  <header><div class=\"logo\">O</div><div><h1 id=\"pc\">OmniDesk</h1><div class=\"sub\">Передача файлов по локальной сети</div></div></header>\n  <div class=\"card\"><h2>\ud83d\udce5 С компьютера</h2><div id=\"files\"><div class=\"empty\">Загрузка…</div></div><div class=\"row\" id=\"allrow\" style=\"margin-top:10px;display:none\"><a class=\"btn sm\" id=\"all\" href=\"#\">⬇ Скачать всё (ZIP)</a></div></div>\n  <div class=\"card\" id=\"pctextCard\" style=\"display:none\"><h2>\ud83d\udccb Текст с компьютера</h2><div class=\"pc-text\" id=\"pctext\"></div><div class=\"row\" style=\"margin-top:10px\"><button class=\"btn sm\" id=\"copy\">Копировать</button></div></div>\n  <div class=\"card\" id=\"upCard\" style=\"display:none\"><h2>\ud83d\udce4 На компьютер</h2>\n    <div class=\"drop\" id=\"drop\">Выберите файлы — они сохранятся на компьютере\n      <div class=\"row\" style=\"justify-content:center;margin-top:12px\">\n        <label class=\"btn pri\">Выбрать файлы<input id=\"pick\" type=\"file\" multiple hidden></label>\n        <label class=\"btn\">\ud83d\udcf7 Снять<input id=\"cam\" type=\"file\" accept=\"image/*,video/*\" capture=\"environment\" hidden></label>\n      </div>\n    </div>\n    <div id=\"ups\" style=\"margin-top:8px\"></div>\n  </div>\n  <div class=\"card\"><h2>\ud83d\udcac Отправить текст</h2><textarea id=\"txt\" placeholder=\"Ссылка, заметка, код — появится на компьютере\"></textarea><div class=\"row\" style=\"margin-top:10px\"><button class=\"btn pri grow\" id=\"send\">Отправить</button></div></div>\n</div>\n<div class=\"toast\" id=\"toast\"></div>\n<script>\nconst base = location.pathname.replace(/\\/+$/, '');\nconst $ = (id) => document.getElementById(id);\nlet state = null, lastJson = '';\nconst fmt = (n) => n < 0 ? 'папка' : n < 1024 ? n + ' Б' : n < 1048576 ? (n / 1024).toFixed(1) + ' КБ' : n < 1073741824 ? (n / 1048576).toFixed(1) + ' МБ' : (n / 1073741824).toFixed(2) + ' ГБ';\nconst esc = (s) => String(s).replace(/[&<>\"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '\"': '&quot;', \"'\": '&#39;' })[c]);\nfunction kind(name, dir) {\n  if (dir) return '\ud83d\udcc1';\n  const e = name.split('.').pop().toLowerCase();\n  if (['jpg','jpeg','png','gif','webp','heic','bmp','svg','avif'].includes(e)) return '\ud83d\uddbc\ufe0f';\n  if (['mp4','mov','mkv','webm','avi','m4v'].includes(e)) return '\ud83c\udfac';\n  if (['mp3','flac','wav','ogg','m4a','aac','opus'].includes(e)) return '\ud83c\udfb5';\n  if (['zip','rar','7z','tar','gz'].includes(e)) return '\ud83d\udddc\ufe0f';\n  if (['pdf'].includes(e)) return '\ud83d\udcd5';\n  if (['apk'].includes(e)) return '\ud83e\udd16';\n  if (['doc','docx','txt','md','rtf','odt'].includes(e)) return '\ud83d\udcdd';\n  if (['xls','xlsx','csv'].includes(e)) return '\ud83d\udcca';\n  return '\ud83d\udcc4';\n}\nfunction toast(t) { const el = $('toast'); el.textContent = t; el.classList.add('show'); clearTimeout(toast.t); toast.t = setTimeout(() => el.classList.remove('show'), 2200); }\nasync function load() {\n  try {\n    const r = await fetch(base + '/api/state', { cache: 'no-store' });\n    if (!r.ok) throw new Error(r.status);\n    const json = await r.text();\n    if (json === lastJson) return;\n    lastJson = json; state = JSON.parse(json); render();\n  } catch (e) {\n    document.querySelector('.wrap').innerHTML = '<div class=\"card off\"><h2 style=\"justify-content:center\">Сервер выключен</h2>Включите передачу в OmniDesk на компьютере и отсканируйте QR-код заново.</div>';\n    clearInterval(timer);\n  }\n}\nfunction render() {\n  $('pc').textContent = state.pc;\n  document.title = 'OmniDesk — ' + state.pc;\n  const f = $('files');\n  f.innerHTML = state.items.length ? state.items.map((i) => `<div class=\"file\"><div class=\"ic\">${kind(i.name, i.isDir)}</div><div class=\"meta\"><div class=\"name\">${esc(i.name)}</div><div class=\"size\">${i.isDir ? 'папка — скачается ZIP-архивом' : fmt(i.size)}</div></div>\n    ${i.isDir ? '' : `<a class=\"btn sm\" href=\"${base}/f/${i.id}\" target=\"_blank\" rel=\"noopener\">Открыть</a>`}<a class=\"btn sm pri\" href=\"${base}/f/${i.id}?dl=1\" download>⬇</a></div>`).join('')\n    : '<div class=\"empty\">Компьютер пока ничего не выложил</div>';\n  $('allrow').style.display = state.items.length > 1 ? '' : 'none';\n  $('all').href = base + '/all.zip';\n  $('upCard').style.display = state.allowUpload ? '' : 'none';\n  $('pctextCard').style.display = state.text ? '' : 'none';\n  $('pctext').textContent = state.text || '';\n}\n$('copy').onclick = async () => {\n  const text = state?.text || '';\n  try { await navigator.clipboard.writeText(text); toast('Скопировано'); return; } catch {}\n  const ta = document.createElement('textarea'); ta.value = text; document.body.append(ta); ta.select();\n  try { document.execCommand('copy'); toast('Скопировано'); } catch { toast('Выделите текст и скопируйте'); }\n  ta.remove();\n};\n$('send').onclick = async () => {\n  const text = $('txt').value.trim();\n  if (!text) return toast('Введите текст');\n  $('send').disabled = true;\n  try {\n    const r = await fetch(base + '/text', { method: 'POST', body: text, headers: { 'Content-Type': 'text/plain; charset=utf-8' } });\n    if (!r.ok) throw new Error((await r.json().catch(() => ({}))).error || r.status);\n    $('txt').value = ''; toast('Отправлено на компьютер');\n  } catch (e) { toast('Ошибка: ' + e.message); }\n  $('send').disabled = false;\n};\nconst queue = []; let busy = false;\nfunction addFiles(list) { for (const f of list) queue.push(f); pump(); }\nfunction pump() {\n  if (busy || !queue.length) return;\n  busy = true;\n  const file = queue.shift();\n  const row = document.createElement('div'); row.className = 'up';\n  row.innerHTML = `<div class=\"name\">${esc(file.name)}</div><div class=\"size\"><span class=\"st\">0%</span> · ${fmt(file.size)}</div><div class=\"bar\"><i></i></div>`;\n  $('ups').prepend(row);\n  const bar = row.querySelector('i'), st = row.querySelector('.st');\n  const xhr = new XMLHttpRequest();\n  const t0 = Date.now();\n  xhr.open('PUT', base + '/upload?name=' + encodeURIComponent(file.name));\n  xhr.upload.onprogress = (e) => { if (!e.lengthComputable) return; const p = e.loaded / e.total * 100; bar.style.width = p + '%'; const sp = e.loaded / Math.max(0.2, (Date.now() - t0) / 1000); st.textContent = `${p.toFixed(0)}% · ${fmt(sp)}/с`; };\n  xhr.onload = () => { const ok = xhr.status >= 200 && xhr.status < 300; row.classList.add(ok ? 'done' : 'fail'); bar.style.width = '100%';\n    let msg = ''; try { msg = JSON.parse(xhr.responseText).error || ''; } catch {}\n    st.textContent = ok ? '✓ сохранён на компьютере' : 'ошибка ' + (msg || xhr.status); busy = false; pump(); };\n  xhr.onerror = () => { row.classList.add('fail'); st.textContent = 'ошибка сети'; busy = false; pump(); };\n  xhr.send(file);\n}\n$('pick').onchange = (e) => { addFiles(e.target.files); e.target.value = ''; };\n$('cam').onchange = (e) => { addFiles(e.target.files); e.target.value = ''; };\nconst drop = $('drop');\ndrop.ondragover = (e) => { e.preventDefault(); drop.classList.add('over'); };\ndrop.ondragleave = () => drop.classList.remove('over');\ndrop.ondrop = (e) => { e.preventDefault(); drop.classList.remove('over'); addFiles(e.dataTransfer.files); };\nconst timer = setInterval(() => { if (!document.hidden) load(); }, 3000);\nload();\n</script>\n</body>\n</html>", "text/html; charset=utf-8");
		}));
		g.MapGet453("/api/state", (Func<IResult>)(() =>
		{
			lock (_gate)
			{
				return Results.Json(new
				{
					pc = Environment.MachineName,
					allowUpload = _allowUpload,
					text = _text,
					items = _items.Select((Item i) => new
					{
						id = i.Id,
						name = i.Name,
						size = i.Size,
						isDir = i.IsDir
					}).ToList()
				});
			}
		}));
		g.MapGet("/f/{id}", (string id, string? dl, HttpContext ctx) =>
		{
			if (dl is null or "0") return Download(id, false, ctx);
			if (dl == "1") return Download(id, true, ctx);
			return bool.TryParse(dl, out bool download)
				? Download(id, download, ctx)
				: Task.FromResult(Results.BadRequest());
		});
		g.MapGet461("/all.zip", (Func<HttpContext, Task<IResult>>)((HttpContext ctx) => Zip(ctx, ItemsSnapshot(), Environment.MachineName + ".zip")));
		g.MapPut507("/upload", (Func<string, HttpContext, Task<IResult>>)((string name, HttpContext ctx) => Upload(name, ctx)));
		g.MapPost460("/text", (Func<HttpContext, Task<IResult>>)(async (HttpContext ctx) =>
		{
			using StreamReader r = new StreamReader(ctx.Request.Body, Encoding.UTF8);
			string text = await r.ReadToEndAsync(ctx.RequestAborted);
			if (text.Length > 100000)
			{
				text = text.Substring(0, 100000);
			}
			if (string.IsNullOrWhiteSpace(text))
			{
				return Results.BadRequest(new
				{
					error = "Пустой текст"
				});
			}
			Event("text", new Dictionary<string, object>
			{
				["text"] = text,
				["from"] = Remote(ctx)
			});
			hub.Notify("Текст с телефона — скопирован", (text.Length > 120) ? (text.Substring(0, 120) + "…") : text, "share", "info", new
			{
				shareText = text
			});
			return Results.Ok(new
			{
				ok = true
			});
		}));
		await app.StartAsync();
		return app;
	}

	private List<Item> ItemsSnapshot()
	{
		lock (_gate)
		{
			return _items.ToList();
		}
	}

	private static string Remote(HttpContext ctx)
	{
		return ctx.Connection.RemoteIpAddress?.MapToIPv4().ToString() ?? "";
	}

	internal static string Device(string ua)
	{
		if (ua.Contains("iPhone"))
		{
			return "iPhone";
		}
		if (ua.Contains("iPad"))
		{
			return "iPad";
		}
		if (ua.Contains("Android"))
		{
			Match m = Regex.Match(ua, "Android [\\d.]+; ([^;)]+)");
			if (!m.Success || !(m.Groups[1].Value != "K"))
			{
				return "Android";
			}
			return "Android (" + m.Groups[1].Value.Trim() + ")";
		}
		if (ua.Contains("Windows"))
		{
			return "Windows";
		}
		if (ua.Contains("Mac OS"))
		{
			return "Mac";
		}
		if (ua.Contains("Linux"))
		{
			return "Linux";
		}
		return "Браузер";
	}

	private async Task<IResult> Download(string id, bool attachment, HttpContext ctx)
	{
		Item item = ItemsSnapshot().FirstOrDefault((Item i) => i.Id == id);
		if (item == null)
		{
			return Results.NotFound(new
			{
				error = "Файл больше не раздаётся"
			});
		}
		if (item.IsDir)
		{
			return await Zip(ctx, new List<Item>(1) { item }, item.Name + ".zip");
		}
		if (!File.Exists(item.Path))
		{
			return Results.NotFound(new
			{
				error = "Файл удалён с компьютера"
			});
		}
		string range = ctx.Request.Headers.Range.ToString();
		if (string.IsNullOrEmpty(range) || range.StartsWith("bytes=0-"))
		{
			Event("download", new Dictionary<string, object>
			{
				["name"] = item.Name,
				["size"] = item.Size,
				["from"] = Remote(ctx),
				["device"] = Device(ctx.Request.Headers.UserAgent.ToString())
			});
		}
		if (!Types.TryGetContentType(item.Path, out string type))
		{
			type = "application/octet-stream";
		}
		return Results.File(item.Path, type, attachment ? item.Name : null, null, null, enableRangeProcessing: true);
	}

	private async Task<IResult> Zip(HttpContext ctx, List<Item> items, string name)
	{
		if (items.Count == 0)
		{
			return Results.NotFound(new
			{
				error = "Нет файлов"
			});
		}
		Event("download", new Dictionary<string, object>
		{
			["name"] = name,
			["size"] = null,
			["from"] = Remote(ctx),
			["device"] = Device(ctx.Request.Headers.UserAgent.ToString())
		});
		ctx.Response.ContentType = "application/zip";
		ctx.Response.Headers.ContentDisposition = "attachment; filename=\"" + Ascii(name) + "\"; filename*=UTF-8''" + Uri.EscapeDataString(name);
		ctx.Features.Get<IHttpBodyControlFeature>().AllowSynchronousIO = true;
		using ZipArchive zip = new ZipArchive(ctx.Response.Body, ZipArchiveMode.Create, leaveOpen: true);
		foreach (Item it in items)
		{
			if (!it.IsDir)
			{
				if (File.Exists(it.Path))
				{
					zip.CreateEntryFromFile(it.Path, it.Name, CompressionLevel.NoCompression);
				}
			}
			else
			{
				if (!Directory.Exists(it.Path))
				{
					continue;
				}
				foreach (string f in Directory.EnumerateFiles(it.Path, "*", new EnumerationOptions
				{
					RecurseSubdirectories = true,
					IgnoreInaccessible = true
				}))
				{
					ctx.RequestAborted.ThrowIfCancellationRequested();
					Touch();
					try
					{
						zip.CreateEntryFromFile(f, Path.Combine(it.Name, Path.GetRelativePath(it.Path, f)).Replace('\\', '/'), CompressionLevel.NoCompression);
					}
					catch (IOException)
					{
					}
					catch (UnauthorizedAccessException)
					{
					}
				}
			}
		}
		return Results.Empty;
	}

	private static string Ascii(string s)
	{
		return new string(s.Select((char c) => (c >= '\u0080' || c == '"' || c == '\\') ? '_' : c).ToArray());
	}

	private async Task<IResult> Upload(string name, HttpContext ctx)
	{
		if (!_allowUpload)
		{
			return Results.Json(new
			{
				error = "Приём файлов выключен на компьютере"
			}, (JsonSerializerOptions?)null, (string?)null, (int?)403);
		}
		string clean = string.Concat(from c in Path.GetFileName(name.Replace('/', '\\'))
			select (!Path.GetInvalidFileNameChars().Contains(c)) ? c : '_').Trim().TrimEnd('.');
		if (string.IsNullOrEmpty(clean))
		{
			clean = $"file-{DateTime.Now:yyyyMMdd-HHmmss}";
		}
		if (clean.Length > 180)
		{
			clean = clean.Substring(0, 120) + Path.GetExtension(clean);
		}
		string dir = _uploadDir;
		Directory.CreateDirectory(dir);
		string dest = Unique(Path.Combine(dir, clean));
		string part = dest + ".part";
		long? total = ctx.Request.ContentLength;
		string from = Remote(ctx);
		long received = 0L;
		long lastReport = 0L;
		try
		{
			await using (FileStream fs = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 1048576, useAsync: true))
			{
				byte[] buf = new byte[262144];
				while (true)
				{
					int num;
					int n = (num = await ctx.Request.Body.ReadAsync(buf, ctx.RequestAborted));
					if (num <= 0)
					{
						break;
					}
					await fs.WriteAsync(buf.AsMemory(0, n), ctx.RequestAborted);
					received += n;
					long now = Now();
					if (now - lastReport > 300)
					{
						lastReport = now;
						Touch();
						hub.Publish("share.progress", new
						{
							name = clean,
							received = received,
							total = total,
							from = from
						});
					}
				}
			}
			if (total.HasValue)
			{
				long t = total.GetValueOrDefault();
				if (received < t)
				{
					throw new IOException("Передача прервалась");
				}
			}
			File.Move(part, dest, overwrite: false);
		}
		catch
		{
			try
			{
				File.Delete(part);
			}
			catch
			{
			}
			hub.Publish("share.progress", new
			{
				name = clean,
				received = received,
				total = total,
				from = from,
				failed = true
			});
			throw;
		}
		hub.Publish("share.progress", new
		{
			name = clean,
			received = received,
			total = total,
			from = from,
			done = true
		});
		Event("upload", new Dictionary<string, object>
		{
			["name"] = Path.GetFileName(dest),
			["path"] = dest,
			["size"] = received,
			["from"] = from,
			["device"] = Device(ctx.Request.Headers.UserAgent.ToString())
		});
		hub.Notify("Файл с телефона", Path.GetFileName(dest) + " — сохранён в " + dir, "share", "success", new
		{
			sharePath = dest
		});
		return Results.Ok(new
		{
			ok = true,
			name = Path.GetFileName(dest),
			size = received
		});
	}

	private static string Unique(string path)
	{
		if (!File.Exists(path) && !File.Exists(path + ".part"))
		{
			return path;
		}
		string dir = Path.GetDirectoryName(path);
		string stem = Path.GetFileNameWithoutExtension(path);
		string ext = Path.GetExtension(path);
		int i = 1;
		string p;
		while (true)
		{
			p = Path.Combine(dir, $"{stem} ({i}){ext}");
			if (!File.Exists(p) && !File.Exists(p + ".part"))
			{
				break;
			}
			i++;
		}
		return p;
	}

	public static async Task<bool> HasFirewallRule()
	{
		try
		{
			return await Task.Run(() => FirewallState().Allowed);
		}
		catch (Exception ex)
		{
			Log.Info("Брандмауэр: правила не прочитаны (" + ex.Message + ")");
			try
			{
				var (exit, _) = await Task.Run(() => Shell.Run("netsh", "advfirewall firewall show rule name=\"OmniDesk QR Share\"", 10000));
				return exit == 0;
			}
			catch
			{
				return false;
			}
		}
	}

	public static (bool Allowed, bool Blocked) FirewallState()
	{
		string exe = Environment.ProcessPath ?? "";
		dynamic pol = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2", throwOnError: true));
		int current = pol.CurrentProfileTypes;
		bool anyOn = false;
		int[] array = new int[3] { 1, 2, 4 };
		foreach (int p in array)
		{
			if ((current & p) != 0 && (bool)pol.FirewallEnabled[p])
			{
				anyOn = true;
			}
		}
		if (!anyOn)
		{
			return (Allowed: true, Blocked: false);
		}
		bool allow = false;
		bool block = false;
		foreach (dynamic r in pol.Rules)
		{
			try
			{
				if (!(bool)r.Enabled || (int)r.Direction != 1)
				{
					continue;
				}
				string app = r.ApplicationName;
				if (app == null || !string.Equals(Path.GetFullPath(Environment.ExpandEnvironmentVariables(app)), exe, StringComparison.OrdinalIgnoreCase) || ((int)r.Profiles & current) == 0)
				{
					continue;
				}
				int proto = r.Protocol;
				if ((proto == 6 || proto == 256) ? true : false)
				{
					if ((int)r.Action == 0)
					{
						block = true;
					}
					else
					{
						allow = true;
					}
				}
			}
			catch
			{
			}
		}
		return (Allowed: allow && !block, Blocked: block);
	}

	public async Task<object> AllowFirewall()
	{
		string exe = Environment.ProcessPath ?? throw new ApiException("Не удалось определить путь программы");
		string args = $"/c netsh advfirewall firewall delete rule name=all dir=in program=\"{exe}\" >nul 2>&1 & netsh advfirewall firewall delete rule name=\"{"OmniDesk QR Share"}\" >nul 2>&1 & netsh advfirewall firewall add rule name=\"{"OmniDesk QR Share"}\" dir=in action=allow program=\"{exe}\" enable=yes profile=any";
		int code = await Shell.RunElevated("cmd.exe", args, 30000);
		_firewall = await HasFirewallRule();
		if (_firewall != true)
		{
			throw new ApiException($"Не удалось добавить правило брандмауэра (код {code})");
		}
		Changed();
		return State();
	}
}
