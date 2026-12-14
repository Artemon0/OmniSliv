using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Hashing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using OmniDesk.Core;
using OmniDesk.Linux;
using Windows.Foundation;
using Windows.Media;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace OmniDesk.Services;

public sealed class MediaSessionService(EventHub hub, SettingsService settings, HotkeyService hotkeys, IconService icons) : IHostedService
{
	private sealed class Src
	{
		public required string Id;

		public required string App;

		public GlobalSystemMediaTransportControlsSession? Session;

		public Delegate[] Handlers = Array.Empty<Delegate>();

		public string Title = "";

		public string Artist = "";

		public string Album = "";

		public string Status = "closed";

		public bool CanPlay;

		public bool CanPause;

		public bool CanNext;

		public bool CanPrev;

		public bool CanSeek;

		public bool CanStop;

		public double Position;

		public double Duration;

		public double Rate = 1.0;

		public long PositionAt;

		public bool Video;

		public double Volume = 1.0;

		public string? Owner;

		public bool Muted;

		public byte[]? Thumb;

		public string ThumbType = "image/png";

		public string? ThumbVer;

		public long PlayingSince;

		public long LastPlayed;

		public long FirstSeen;

		public long GoneAt;

		public bool Playing => Status == "playing";
	}

	private sealed record AppKey(HashSet<string> Names, string? PkgName, string? PkgHash);

	public const string Internal = "omnidesk";

	private const int GhostMs = 4000;

	private readonly object _gate = new object();

	private readonly Dictionary<string, Src> _srcs = new Dictionary<string, Src>();

	private GlobalSystemMediaTransportControlsSessionManager? _mgr;

	private MediaConfig _cfg = new MediaConfig();

	private Timer? _tick;

	private Timer? _debounce;

	private Timer? _volTick;

	private Dictionary<string, VolInfo> _vol = new Dictionary<string, VolInfo>();

	private VolInfo? _master;

	private string _volJson = "";

	private readonly object _volGate = new object();

	private readonly YandexMusicBridge _ym = new YandexMusicBridge();

	private string _lastJson = "";

	private (string Id, long At)? _override;

	private string _lastTrackKey = "";

	private long _osdUntil;

	private string _osdAction = "";

	private int _autoTick;

	private string? _internalPath;

	private static readonly Dictionary<string, AppKey> AppKeys = new Dictionary<string, AppKey>(StringComparer.OrdinalIgnoreCase);

	private static readonly (string Match, string Name, string? Process)[] KnownApps = new (string, string, string)[38]
	{
		("spotify", "Spotify", "Spotify"),
		("yandex.music", "Яндекс Музыка", "Яндекс Музыка"),
		("yandexmusic", "Яндекс Музыка", "Яндекс Музыка"),
		("ru.yandex.desktop.music", "Яндекс Музыка", "Яндекс Музыка"),
		("яндекс музыка", "Яндекс Музыка", null),
		("vk.music", "VK Музыка", null),
		("vkmusic", "VK Музыка", null),
		("vk messenger", "VK Мессенджер", null),
		("vk.com", "VK", null),
		("yandex", "Яндекс Браузер", "browser"),
		("chrome", "Google Chrome", "chrome"),
		("msedge", "Microsoft Edge", "msedge"),
		("308046b0af4a39cb", "Firefox", "firefox"),
		("firefox", "Firefox", "firefox"),
		("opera", "Opera", "opera"),
		("vivaldi", "Vivaldi", "vivaldi"),
		("brave", "Brave", "brave"),
		("arc", "Arc", null),
		("telegram", "Telegram", "Telegram"),
		("discord", "Discord", "Discord"),
		("aimp", "AIMP", "AIMP"),
		("foobar2000", "foobar2000", "foobar2000"),
		("vlc", "VLC", "vlc"),
		("microsoft.zunemusic", "Медиаплеер Windows", null),
		("microsoft.zunevideo", "Кино и ТВ", null),
		("applemusic", "Apple Music", null),
		("itunes", "iTunes", "iTunes"),
		("deezer", "Deezer", null),
		("tidal", "TIDAL", "TIDAL"),
		("soundcloud", "SoundCloud", null),
		("youtube-music", "YouTube Music", null),
		("youtube music", "YouTube Music", null),
		("potplayer", "PotPlayer", null),
		("mpc-hc", "MPC-HC", null),
		("winamp", "Winamp", "winamp"),
		("musicbee", "MusicBee", "MusicBee"),
		("plex", "Plex", null),
		("steam", "Steam", "steam")
	};

	private static readonly string[] Browsers = new string[9] { "chrome", "msedge", "308046b0af4a39cb", "firefox", "opera", "vivaldi", "brave", "yandex", "arc" };

	private static readonly Dictionary<string, string?> ExeCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	public MediaConfig Config => _cfg;

	public string? Error { get; private set; }

	private static long Now()
	{
		return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
	}

	public Task StartAsync(CancellationToken ct)
	{
		LoadConfig();
		settings.Changed += (JsonObject _) =>
		{
			LoadConfig();
			Schedule();
		};
		hotkeys.Triggered += OnHotkey;
		_tick = new Timer((object? _) =>
		{
			Tick();
		}, null, 1000, 1000);
		if (!Os.IsWindows) return Task.CompletedTask;
		_volTick = new Timer((object? _) =>
		{
			PollVolume();
		}, null, 1500, 500);
		Task.Run(async () =>
		{
			try
			{
				GlobalSystemMediaTransportControlsSessionManager mgr = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
				mgr.SessionsChanged += (GlobalSystemMediaTransportControlsSessionManager _, SessionsChangedEventArgs _) =>
				{
					Sync();
				};
				mgr.CurrentSessionChanged += (GlobalSystemMediaTransportControlsSessionManager _, CurrentSessionChangedEventArgs _) =>
				{
					Schedule();
				};
				_mgr = mgr;
				Sync();
			}
			catch (Exception ex)
			{
				Error = (Os.IsWindows ? "Windows не дала доступ к медиасеансам: " : "Плееры Linux (MPRIS) недоступны: ") + ex.Message;
				Log.Error("Медиасеансы Windows недоступны", ex);
			}
		});
		return Task.CompletedTask;
	}

	public Task StopAsync(CancellationToken ct)
	{
		_tick?.Dispose();
		_debounce?.Dispose();
		_volTick?.Dispose();
		return Task.CompletedTask;
	}

	private void LoadConfig()
	{
		try
		{
			JsonNode? jsonNode = settings.At("media");
			_cfg = ((jsonNode != null) ? jsonNode.Deserialize<MediaConfig>(Json.Options) : null) ?? new MediaConfig();
		}
		catch (Exception ex)
		{
			Log.Error("settings.media", ex);
			_cfg = new MediaConfig();
		}
		SyncHotkeys();
	}

	private void SyncHotkeys()
	{
		List<KeyValuePair<string, string>> list = new List<KeyValuePair<string, string>>();
		foreach (var (k, v) in _cfg.Hotkeys)
		{
			if (!string.IsNullOrWhiteSpace(v))
			{
				list.Add(new KeyValuePair<string, string>("media." + k, v));
			}
		}
		if (_cfg.InterceptKeys)
		{
			list.Add(new KeyValuePair<string, string>("media.key.toggle", "MediaPlayPause"));
			list.Add(new KeyValuePair<string, string>("media.key.next", "MediaNext"));
			list.Add(new KeyValuePair<string, string>("media.key.prev", "MediaPrev"));
			list.Add(new KeyValuePair<string, string>("media.key.stop", "MediaStop"));
		}
		hotkeys.SetExtra("media", list);
	}

	private static bool IsSelf(string app)
	{
		return app.Contains("omnidesk", StringComparison.OrdinalIgnoreCase);
	}

	private void Sync()
	{
		if (_mgr == null)
		{
			return;
		}
		IReadOnlyList<GlobalSystemMediaTransportControlsSession> sessions;
		try
		{
			sessions = _mgr.GetSessions();
		}
		catch (Exception ex)
		{
			Log.Error("GetSessions", ex);
			return;
		}
		List<Src> fresh = new List<Src>();
		List<string> newApps = new List<string>();
		lock (_gate)
		{
			HashSet<string> alive = new HashSet<string>();
			Dictionary<string, int> counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
			foreach (GlobalSystemMediaTransportControlsSession ses in sessions)
			{
				string app;
				try
				{
					app = ses.SourceAppUserModelId ?? "";
				}
				catch
				{
					continue;
				}
				if (!string.IsNullOrEmpty(app) && !IsSelf(app))
				{
					int num = (counts[app] = counts.GetValueOrDefault(app) + 1);
					int n = num;
					string id = ((n == 1) ? app : $"{app}#{n}");
					alive.Add(id);
					if (_srcs.TryGetValue(id, out Src known))
					{
						known.GoneAt = 0L;
					}
					if (!_srcs.TryGetValue(id, out Src s))
					{
						s = new Src
						{
							Id = id,
							App = app,
							FirstSeen = Now()
						};
						_srcs[id] = s;
						newApps.Add(app);
					}
					if ((object)s.Session != ses)
					{
						Detach(s);
						Attach(s, ses);
						fresh.Add(s);
					}
				}
			}
			long now = Now();
			foreach (string gone in _srcs.Keys.Where((string k) => k != "omnidesk" && !alive.Contains(k)).ToList())
			{
				Src g = _srcs[gone];
				if (g.GoneAt == 0L)
				{
					g.GoneAt = now;
					Detach(g);
					Task.Delay(4200).ContinueWith((Task _) =>
					{
						Sync();
					});
				}
				else if (now - g.GoneAt >= 4000)
				{
					_srcs.Remove(gone);
					if (_override?.Id == gone)
					{
						_override = null;
					}
				}
			}
		}
		foreach (Src s2 in fresh)
		{
			RefreshAll(s2);
		}
		RememberApps(newApps);
		Schedule();
	}

	private void Attach(Src s, GlobalSystemMediaTransportControlsSession ses)
	{
		s.Session = ses;
		TypedEventHandler<GlobalSystemMediaTransportControlsSession, MediaPropertiesChangedEventArgs> props = (GlobalSystemMediaTransportControlsSession _, MediaPropertiesChangedEventArgs _) =>
		{
			RefreshProps(s);
		};
		TypedEventHandler<GlobalSystemMediaTransportControlsSession, PlaybackInfoChangedEventArgs> play = (GlobalSystemMediaTransportControlsSession _, PlaybackInfoChangedEventArgs _) =>
		{
			RefreshPlayback(s);
			RefreshTimeline(s);
			Schedule();
		};
		TypedEventHandler<GlobalSystemMediaTransportControlsSession, TimelinePropertiesChangedEventArgs> time = (GlobalSystemMediaTransportControlsSession _, TimelinePropertiesChangedEventArgs _) =>
		{
			RefreshTimeline(s);
			Schedule();
		};
		try
		{
			ses.MediaPropertiesChanged += props;
			ses.PlaybackInfoChanged += play;
			ses.TimelinePropertiesChanged += time;
			s.Handlers = new Delegate[3] { props, play, time };
		}
		catch (Exception ex)
		{
			Log.Error("Подписка на медиасеанс", ex);
		}
	}

	private static void Detach(Src s)
	{
		GlobalSystemMediaTransportControlsSession ses = s.Session;
		if ((object)ses != null && s.Handlers.Length == 3)
		{
			try
			{
				ses.MediaPropertiesChanged -= (TypedEventHandler<GlobalSystemMediaTransportControlsSession, MediaPropertiesChangedEventArgs>)s.Handlers[0];
				ses.PlaybackInfoChanged -= (TypedEventHandler<GlobalSystemMediaTransportControlsSession, PlaybackInfoChangedEventArgs>)s.Handlers[1];
				ses.TimelinePropertiesChanged -= (TypedEventHandler<GlobalSystemMediaTransportControlsSession, TimelinePropertiesChangedEventArgs>)s.Handlers[2];
			}
			catch
			{
			}
			s.Handlers = Array.Empty<Delegate>();
			s.Session = null;
		}
	}

	private async Task RefreshAll(Src s)
	{
		RefreshPlayback(s);
		RefreshTimeline(s);
		await RefreshProps(s);
	}

	private async Task RefreshProps(Src s)
	{
		GlobalSystemMediaTransportControlsSession ses = s.Session;
		if (ses == null)
		{
			return;
		}
		try
		{
			GlobalSystemMediaTransportControlsSessionMediaProperties p = await ses.TryGetMediaPropertiesAsync();
			if (p == null)
			{
				return;
			}
			byte[] thumb = null;
			string type = "image/png";
			if (p.Thumbnail != null)
			{
				try
				{
					using IRandomAccessStreamWithContentType ras = await p.Thumbnail.OpenReadAsync();
					if (!string.IsNullOrEmpty(ras.ContentType))
					{
						type = ras.ContentType;
					}
					await using Stream st = ras.AsStreamForRead();
					using MemoryStream ms = new MemoryStream();
					await st.CopyToAsync(ms);
					thumb = ((ms.Length > 0) ? ms.ToArray() : null);
				}
				catch
				{
				}
			}
			lock (_gate)
			{
				s.Title = p.Title ?? "";
				s.Artist = (string.IsNullOrEmpty(p.Artist) ? (p.AlbumArtist ?? "") : p.Artist);
				s.Album = p.AlbumTitle ?? "";
				s.Thumb = thumb;
				s.ThumbType = type;
				s.ThumbVer = ((thumb == null) ? null : Convert.ToHexString(XxHash64.Hash(thumb)).Substring(0, 12).ToLowerInvariant());
			}
			Schedule();
		}
		catch (Exception ex)
		{
			Log.Error("Медиасвойства " + s.App, ex);
		}
	}

	private void RefreshPlayback(Src s)
	{
		GlobalSystemMediaTransportControlsSession ses = s.Session;
		if (ses == null)
		{
			return;
		}
		try
		{
			GlobalSystemMediaTransportControlsSessionPlaybackInfo pi = ses.GetPlaybackInfo();
			if (pi == null)
			{
				return;
			}
			GlobalSystemMediaTransportControlsSessionPlaybackControls c = pi.Controls;
			lock (_gate)
			{
				s.Status = pi.PlaybackStatus switch
				{
					GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing => "playing", 
					GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused => "paused", 
					GlobalSystemMediaTransportControlsSessionPlaybackStatus.Stopped => "stopped", 
					GlobalSystemMediaTransportControlsSessionPlaybackStatus.Changing => "changing", 
					GlobalSystemMediaTransportControlsSessionPlaybackStatus.Opened => "opened", 
					_ => "closed", 
				};
				s.CanPlay = c.IsPlayEnabled;
				s.CanPause = c.IsPauseEnabled;
				s.CanNext = c.IsNextEnabled;
				s.CanPrev = c.IsPreviousEnabled;
				s.CanStop = c.IsStopEnabled;
				s.CanSeek = c.IsPlaybackPositionEnabled;
				double? playbackRate = pi.PlaybackRate;
				double rate;
				if (playbackRate.HasValue)
				{
					double r = playbackRate.GetValueOrDefault();
					if (r > 0.0)
					{
						rate = r;
						goto IL_0124;
					}
				}
				rate = 1.0;
				goto IL_0124;
				IL_0124:
				s.Rate = rate;
				s.Video = pi.PlaybackType == MediaPlaybackType.Video;
				UpdatePlayed(s, Now());
			}
		}
		catch (Exception ex)
		{
			Log.Error("Состояние воспроизведения " + s.App, ex);
		}
	}

	private void RefreshTimeline(Src s)
	{
		GlobalSystemMediaTransportControlsSession ses = s.Session;
		if (ses == null)
		{
			return;
		}
		try
		{
			GlobalSystemMediaTransportControlsSessionTimelineProperties tl = ses.GetTimelineProperties();
			if (tl == null)
			{
				return;
			}
			lock (_gate)
			{
				s.Duration = Math.Max(0.0, (tl.EndTime - tl.StartTime).TotalSeconds);
				s.Position = Math.Max(0.0, (tl.Position - tl.StartTime).TotalSeconds);
				if (s.Duration > 0.0 && s.Position > s.Duration)
				{
					s.Position = s.Duration;
				}
				s.PositionAt = ((tl.LastUpdatedTime.Year > 2000) ? tl.LastUpdatedTime.ToUnixTimeMilliseconds() : Now());
				if (s.PositionAt > Now())
				{
					s.PositionAt = Now();
				}
			}
		}
		catch (Exception ex)
		{
			Log.Error("Позиция " + s.App, ex);
		}
	}

	private void UpdatePlayed(Src s, long now)
	{
		if (!s.Playing)
		{
			s.PlayingSince = 0L;
			return;
		}
		if (s.PlayingSince == 0L)
		{
			s.PlayingSince = now;
		}
		if ((double)(now - s.PlayingSince) >= _cfg.BlipSeconds * 1000.0)
		{
			s.LastPlayed = now;
		}
	}

	private int _readingPlayers;

	private void PollPlayers()
	{
		if (Interlocked.Exchange(ref _readingPlayers, 1) != 0) return;
		try
		{
			var tracks = Mpris.Read();
			lock (_gate)
			{
				foreach (var id in _srcs.Keys.Where(k => k.StartsWith(Mpris.Prefix, StringComparison.Ordinal) && !tracks.Any(t => t.Id == k)).ToArray())
					_srcs.Remove(id);
				long now = Now();
				foreach (var t in tracks)
				{
					if (!_srcs.TryGetValue(t.Id, out var s))
						_srcs[t.Id] = s = new Src { Id = t.Id, App = t.Id[Mpris.Prefix.Length..].Split('.')[0], FirstSeen = now };
					s.Status = t.State;
					s.Title = t.Title;
					s.Artist = t.Artist;
					s.Album = t.Album;
					s.Position = t.Position;
					s.PositionAt = now;
					s.Duration = t.Duration;
					s.CanPlay = t.Play;
					s.CanPause = t.Pause;
					s.CanNext = t.Next;
					s.CanPrev = t.Previous;
					s.CanStop = true;
					s.CanSeek = t.Seek;
					UpdatePlayed(s, now);
				}
			}
			Schedule();
		}
		catch (Exception ex) { Log.Error("MPRIS", ex); }
		finally { Volatile.Write(ref _readingPlayers, 0); }
	}

	private void Tick()
	{
		bool changed = false;
		lock (_gate)
		{
			string before = ResolveLocked();
			long now = Now();
			foreach (Src s in _srcs.Values)
			{
				UpdatePlayed(s, now);
			}
			changed = ResolveLocked() != before;
		}
		if (changed)
		{
			Schedule();
		}
		if (Os.IsLinux)
		{
			if (++_autoTick % 2 == 1 && Os.Has("busctl") && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS")))
				PollPlayers();
			return;
		}
		if (!_cfg.AppVolume || !_cfg.YandexAuto || ++_autoTick % 3 != 0)
		{
			return;
		}
		bool playing;
		lock (_gate)
		{
			playing = _srcs.Values.Any((Src x) => YandexMusicBridge.Is(x.App) && x.Playing);
		}
		Task.Run(() => _ym.AutoConnect(playing));
	}

	private void RememberApps(List<string> apps)
	{
		if (apps.Count == 0)
		{
			return;
		}
		JsonObject seen = (settings.At("media.seen") as JsonObject) ?? new JsonObject();
		JsonObject patch = new JsonObject();
		foreach (string a in apps.Distinct())
		{
			if (!seen.ContainsKey(a))
			{
				patch[a] = FriendlyName(a);
			}
		}
		if (patch.Count == 0)
		{
			return;
		}
		Task.Run(() =>
		{
			try
			{
				settings.Patch(new JsonObject { ["media"] = new JsonObject { ["seen"] = patch } });
			}
			catch (Exception ex)
			{
				Log.Error("settings.media.seen", ex);
			}
		});
	}

	private async Task LoadInternalCover(string path)
	{
		byte[] png = null;
		string type = "image/png";
		try
		{
			string ext = Path.GetExtension(path).ToLowerInvariant();
			bool flag;
			switch (ext)
			{
			case ".jpg":
			case ".jpeg":
			case ".png":
			case ".webp":
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (flag)
			{
				byte[] array = await File.ReadAllBytesAsync(path);
				string text;
				if (ext == ".png")
				{
					text = "image/png";
				}
				else
				{
					text = ((ext == ".webp") ? "image/webp" : "image/jpeg");
				}
				type = text;
				png = array;
			}
			else
			{
				(byte[], string)? tuple = CoverArt.Read(path);
				if (tuple.HasValue)
				{
					(byte[], string) art = tuple.GetValueOrDefault();
					byte[] item = art.Item1;
					string item2 = art.Item2;
					type = item2;
					png = item;
				}
				else
				{
					png = await icons.Thumbnail(path);
				}
			}
		}
		catch
		{
		}
		lock (_gate)
		{
			if (_internalPath != path || !_srcs.TryGetValue("omnidesk", out Src s))
			{
				return;
			}
			s.Thumb = png;
			s.ThumbType = type;
			s.ThumbVer = ((png == null) ? null : Convert.ToHexString(XxHash64.Hash(png)).Substring(0, 12).ToLowerInvariant());
		}
		Schedule();
	}

	public void SetInternal(InternalPlayerState st)
	{
		bool significant = false;
		lock (_gate)
		{
			if (!st.HasTrack || !_cfg.IncludeOmni)
			{
				significant = _srcs.Remove("omnidesk");
			}
			else
			{
				long now = Now();
				if (!_srcs.TryGetValue("omnidesk", out Src s))
				{
					s = new Src
					{
						Id = "omnidesk",
						App = "OmniDesk",
						FirstSeen = now,
						CanPlay = true,
						CanPause = true,
						CanNext = true,
						CanPrev = true,
						CanSeek = true,
						CanStop = true
					};
					_srcs["omnidesk"] = s;
					significant = true;
				}
				string status = (st.Playing ? "playing" : "paused");
				double expected = s.Position + (s.Playing ? ((double)(now - s.PositionAt) / 1000.0 * s.Rate) : 0.0);
				significant |= s.Status != status || s.Title != (st.Title ?? "") || s.Artist != (st.Artist ?? "") || Math.Abs(expected - st.Position) > 1.5 || Math.Abs(s.Duration - st.Duration) > 0.5;
				s.Status = status;
				s.Title = st.Title ?? "";
				s.Artist = st.Artist ?? "";
				s.Album = "";
				s.Position = st.Position;
				s.PositionAt = now;
				s.Duration = st.Duration;
				s.Rate = ((st.Rate > 0.0) ? st.Rate : 1.0);
				s.Video = st.Video;
				significant |= Math.Abs(s.Volume - st.Volume) > 0.001 || s.Muted != st.Muted;
				s.Volume = Math.Clamp(st.Volume, 0.0, 1.0);
				s.Muted = st.Muted;
				s.Owner = st.Owner;
				string coverKey = st.Cover ?? st.Path;
				if (coverKey != _internalPath)
				{
					_internalPath = coverKey;
					s.Thumb = null;
					s.ThumbVer = null;
					significant = true;
					if (coverKey != null && File.Exists(coverKey))
					{
						LoadInternalCover(coverKey);
					}
				}
				UpdatePlayed(s, now);
			}
		}
		if (significant)
		{
			Schedule();
		}
	}

	private string? SystemCurrentId()
	{
		if (Os.IsLinux) return _srcs.Values.FirstOrDefault(s => s.Playing)?.Id;
		try
		{
			GlobalSystemMediaTransportControlsSession cur = _mgr?.GetCurrentSession();
			if (cur == null)
			{
				return null;
			}
			string app = cur.SourceAppUserModelId;
			return _srcs.Values.FirstOrDefault((Src s) => (object)s.Session == cur)?.Id ?? _srcs.Values.FirstOrDefault((Src s) => s.App == app)?.Id;
		}
		catch
		{
			return null;
		}
	}

	private static bool Same(string? a, string? b)
	{
		if (a != null && b != null)
		{
			return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	private string? ResolveLocked()
	{
		MediaConfig c = _cfg;
		List<Src> avail = _srcs.Values.Where((Src src) => !c.Ignore.Any((string i) => Same(i, src.App))).ToList();
		(string, long)? tuple = _override;
		if (tuple.HasValue)
		{
			(string Id, long At) o = tuple.GetValueOrDefault();
			if (c.Mode != "pinned")
			{
				Src ov = avail.FirstOrDefault((Src src) => src.Id == o.Id);
				if (ov != null && (c.Mode != "smart" || !avail.Any((Src src) => src.Id != ov.Id && src.LastPlayed > o.At)))
				{
					return ov.Id;
				}
			}
		}
		switch (c.Mode)
		{
		case "system":
			return SystemPick();
		case "pinned":
		{
			Src p = Find(c.Pinned);
			if (p != null)
			{
				return p.Id;
			}
			break;
		}
		case "priority":
			foreach (string app in c.Priority)
			{
				Src s = Find(app);
				if (s != null)
				{
					return s.Id;
				}
			}
			break;
		default:
			return Smart();
		}
		string fallback = c.Fallback;
		if (!(fallback == "none"))
		{
			if (fallback == "system")
			{
				return SystemPick();
			}
			return Smart();
		}
		return null;
		Src? Find(string? b)
		{
			return avail.FirstOrDefault((Src src) => Same(src.App, b) || Same(src.Id, b));
		}
		string? Smart()
		{
			string text = (from src2 in avail
				where src2.LastPlayed > 0
				orderby src2.LastPlayed descending
				select src2).FirstOrDefault()?.Id;
			if (text == null)
			{
				text = avail.FirstOrDefault((Src src2) => src2.Playing)?.Id;
				if (text == null)
				{
					text = SystemPick();
					if (text == null)
					{
						Src? src = avail.OrderByDescending((Src src2) => src2.FirstSeen).FirstOrDefault();
						if (src == null)
						{
							return null;
						}
						text = src.Id;
					}
				}
			}
			return text;
		}
		string? SystemPick()
		{
			string id = SystemCurrentId();
			if (id != null && avail.Any((Src src) => src.Id == id))
			{
				return id;
			}
			return avail.FirstOrDefault((Src src) => src.Playing)?.Id;
		}
	}

	public string? Target()
	{
		lock (_gate)
		{
			return ResolveLocked();
		}
	}

	public object Select(string id)
	{
		string app;
		lock (_gate)
		{
			if (!_srcs.TryGetValue(id, out Src s))
			{
				throw new ApiException("Источник больше не играет", 404);
			}
			app = s.App;
			if (_cfg.Mode != "pinned")
			{
				_override = (id, Now());
			}
		}
		if (_cfg.Mode == "pinned")
		{
			settings.Patch(new JsonObject { ["media"] = new JsonObject { ["pinned"] = app } });
		}
		Schedule();
		return State();
	}

	public string? Cycle()
	{
		string next;
		lock (_gate)
		{
			List<Src> list = (from s in _srcs.Values
				where !_cfg.Ignore.Any((string a) => Same(a, s.App))
				orderby s.FirstSeen, s.Id
				select s).ToList();
			if (list.Count == 0)
			{
				return null;
			}
			string cur = ResolveLocked();
			int i = list.FindIndex((Src s) => s.Id == cur);
			next = list[(i + 1) % list.Count].Id;
		}
		Select(next);
		return next;
	}

	public async Task<bool> Command(string? id, string cmd, double? value = null)
	{
		Src s;
		lock (_gate)
		{
			if (id == null)
			{
				id = ResolveLocked();
			}
			if (id == null || !_srcs.TryGetValue(id, out s))
			{
				return false;
			}
		}
		if (s.Id == "omnidesk")
		{
			double? v = value;
			if (cmd == "seekBy")
			{
				v = Interp(s) + (value ?? ((double)_cfg.SeekStep));
				cmd = "seek";
			}
			hub.Publish("media.internal", new
			{
				cmd = cmd,
				value = v,
				owner = s.Owner
			});
			return true;
		}
		if (Os.IsLinux)
		{
			double seconds = value ?? _cfg.SeekStep;
			if (cmd == "seek") seconds -= Interp(s);
			return await Task.Run(() => Mpris.Command(s.Id, cmd, seconds));
		}
		GlobalSystemMediaTransportControlsSession ses = s.Session;
		if (ses == null)
		{
			return false;
		}
		try
		{
			switch (cmd)
			{
			case "toggle":
				return await ses.TryTogglePlayPauseAsync();
			case "play":
				return await ses.TryPlayAsync();
			case "pause":
				return await ses.TryPauseAsync();
			case "next":
				return await ses.TrySkipNextAsync();
			case "prev":
				return await ses.TrySkipPreviousAsync();
			case "stop":
				return await ses.TryStopAsync();
			case "seekBy":
			case "seek":
			{
				GlobalSystemMediaTransportControlsSessionTimelineProperties tl = ses.GetTimelineProperties();
				double target;
				lock (_gate)
				{
					target = ((cmd == "seek") ? value.GetValueOrDefault() : (Interp(s) + (value ?? ((double)_cfg.SeekStep))));
				}
				target = Math.Clamp(target, 0.0, Math.Max(0.0, (tl.EndTime - tl.StartTime).TotalSeconds));
				return await ses.TryChangePlaybackPositionAsync((tl.StartTime + TimeSpan.FromSeconds(target)).Ticks);
			}
			default:
				throw new ApiException("Неизвестная команда: " + cmd);
			}
		}
		catch (ApiException)
		{
			throw;
		}
		catch (Exception ex2)
		{
			Log.Error("Медиа " + cmd + " → " + s.App, ex2);
			return false;
		}
	}

	private static double Interp(Src s)
	{
		return s.Position + (s.Playing ? ((double)(Now() - s.PositionAt) / 1000.0 * s.Rate) : 0.0);
	}

	private void OnHotkey(string id, bool down)
	{
		if (!down || !id.StartsWith("media."))
		{
			return;
		}
		string text2;
		if (!id.StartsWith("media.key."))
		{
			string text = id;
			text2 = text.Substring(6, text.Length - 6);
		}
		else
		{
			string text = id;
			text2 = text.Substring(10, text.Length - 10);
		}
		string action = text2;
		Task.Run(async () =>
		{
			_ = 2;
			try
			{
				string text3 = action;
				if (text3 != null)
				{
					string action2;
					bool flag;
					switch (text3.Length)
					{
					default:
						return;
					case 4:
						switch (text3[1])
						{
						case 'e':
							break;
						case 'r':
							goto IL_00fb;
						case 't':
							goto IL_0110;
						case 'h':
							if (text3 == "show")
							{
								Osd("show", 0, force: true);
							}
							return;
						case 'u':
							goto IL_013a;
						default:
							return;
						}
						if (!(text3 == "next"))
						{
							return;
						}
						goto IL_0225;
					case 7:
						switch (text3[0])
						{
						default:
							return;
						case 's':
							if (text3 == "seekFwd")
							{
								await Command(null, "seekBy", _cfg.SeekStep);
							}
							return;
						case 'v':
							break;
						}
						if (!(text3 == "volDown"))
						{
							return;
						}
						break;
					case 5:
						switch (text3[0])
						{
						default:
							return;
						case 'c':
							if (text3 == "cycle")
							{
								Cycle();
								Osd("cycle", 50);
							}
							return;
						case 'v':
							break;
						}
						if (!(text3 == "volUp"))
						{
							return;
						}
						break;
					case 6:
						if (!(text3 == "toggle"))
						{
							return;
						}
						goto IL_0225;
					case 8:
						{
							if (text3 == "seekBack")
							{
								await Command(null, "seekBy", -_cfg.SeekStep);
							}
							return;
						}
						IL_0110:
						if (!(text3 == "stop"))
						{
							return;
						}
						goto IL_0225;
						IL_00fb:
						if (!(text3 == "prev"))
						{
							return;
						}
						goto IL_0225;
						IL_0225:
						await Command(null, action);
						action2 = action;
						text3 = action;
						flag = ((text3 == "next" || text3 == "prev") ? true : false);
						Osd(action2, flag ? 900 : 350);
						return;
						IL_013a:
						if (!(text3 == "mute"))
						{
							return;
						}
						break;
					}
					MediaSessionService mediaSessionService = this;
					double? delta = ((action == "mute") ? ((double?)null) : new double?((action == "volUp") ? _cfg.VolumeStep : (-_cfg.VolumeStep)));
					flag = action == "mute";
					mediaSessionService.SetVolume(null, null, delta, null, flag);
					Osd("volume", 0);
				}
			}
			catch (Exception ex)
			{
				Log.Error("Медиа: " + id, ex);
			}
		});
	}

	private void Osd(string action, int delayMs, bool force = false)
	{
		if (_cfg.Osd || force)
		{
			_osdAction = action;
			Interlocked.Exchange(ref _osdUntil, Now() + delayMs + 1500);
			Task.Delay(delayMs).ContinueWith((Task _) =>
			{
				PublishOsd(action);
			});
		}
	}

	private void PublishOsd(string action)
	{
		object data;
		lock (_gate)
		{
			string id = ResolveLocked();
			Src s = ((id != null) ? _srcs.GetValueOrDefault(id) : null);
			data = new
			{
				action = action,
				id = id,
				app = ((s == null) ? null : NameOf(s.App)),
				title = s?.Title,
				artist = s?.Artist,
				playing = (s?.Playing ?? false),
				thumb = s?.ThumbVer,
				position = ((s == null) ? 0.0 : Interp(s)),
				duration = (s?.Duration ?? 0.0),
				empty = (s == null),
				busy = UserBusy(),
				volume = ((id != null) ? _vol.GetValueOrDefault(id) : null)
			};
		}
		hub.Publish("media.osd", data);
	}

	[DllImport("shell32.dll")]
	private static extern int SHQueryUserNotificationState(out int state);

	private static bool UserBusy()
	{
		try
		{
			bool flag = SHQueryUserNotificationState(out var st) == 0;
			bool flag2 = flag;
			if (flag2)
			{
				bool flag3 = (uint)(st - 1) <= 3u;
				flag2 = flag3;
			}
			return flag2;
		}
		catch
		{
			return false;
		}
	}

	private static AppKey KeyOf(string app)
	{
		lock (AppKeys)
		{
			if (AppKeys.TryGetValue(app, out AppKey k))
			{
				return k;
			}
			HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			string pkgName = null;
			string pkgHash = null;
			if (app.Contains('\\'))
			{
				names.Add(Path.GetFileNameWithoutExtension(app));
			}
			else if (app.Contains('!'))
			{
				string fam = app.Substring(0, app.IndexOf('!'));
				int us = fam.LastIndexOf('_');
				if (us > 0)
				{
					pkgName = fam.Substring(0, us);
					string text = fam;
					int num = us + 1;
					pkgHash = text.Substring(num, text.Length - num);
				}
			}
			else
			{
				names.Add(app);
				names.Add(Path.GetFileNameWithoutExtension(app));
			}
			string low = app.ToLowerInvariant();
			(string, string, string)[] knownApps = KnownApps;
			for (int i = 0; i < knownApps.Length; i++)
			{
				(string, string, string) known = knownApps[i];
				if (low.Contains(known.Item1))
				{
					if (known.Item3 != null)
					{
						names.Add(known.Item3);
					}
					break;
				}
			}
			if (!app.Contains('\\'))
			{
				string[] array = app.Split('.', '!', '_', ' ', '/');
				foreach (string t in array)
				{
					if (t.Length >= 4 && !t.All(char.IsAsciiHexDigit) && !t.All(char.IsDigit))
					{
						names.Add(t);
					}
				}
			}
			names.Remove("");
			k = new AppKey(names, pkgName, pkgHash);
			AppKeys[app] = k;
			return k;
		}
	}

	private static bool Matches(AppKey k, CoreAudio.Session a)
	{
		if (!(a.Exe != "") || !k.Names.Contains(a.Exe))
		{
			if (k.PkgName != null && a.Ident.Contains(k.PkgName + "_", StringComparison.OrdinalIgnoreCase))
			{
				return a.Ident.Contains("_" + k.PkgHash, StringComparison.OrdinalIgnoreCase);
			}
			return false;
		}
		return true;
	}

	private static VolInfo AppVolume(List<CoreAudio.Session> found)
	{
		List<CoreAudio.Session> use = (found.Any((CoreAudio.Session f) => f.Active) ? found.Where((CoreAudio.Session f) => f.Active).ToList() : found);
		return new VolInfo("app", (int)Math.Round(use.Max((CoreAudio.Session f) => f.Volume) * 100f), use.All((CoreAudio.Session f) => f.Muted), found.Count);
	}

	private void PollVolume()
	{
		if (!Monitor.TryEnter(_volGate))
		{
			return;
		}
		try
		{
			PollVolumeCore();
		}
		finally
		{
			Monitor.Exit(_volGate);
		}
	}

	private void PollVolumeCore()
	{
		try
		{
			List<(string, string, double, bool)> srcs;
			lock (_gate)
			{
				srcs = _srcs.Values.Select((Src src) => (Id: src.Id, App: src.App, Volume: src.Volume, Muted: src.Muted)).ToList();
			}
			List<CoreAudio.Session> sessions = (srcs.Any(((string Id, string App, double Vol, bool Muted) tuple2) => tuple2.Id != "omnidesk") ? CoreAudio.Sessions() : new List<CoreAudio.Session>());
			(float, bool)? tuple = CoreAudio.Master();
			object obj;
			if (tuple.HasValue)
			{
				(float, bool) m = tuple.GetValueOrDefault();
				obj = new VolInfo("master", (int)Math.Round(m.Item1 * 100f), m.Item2);
			}
			else
			{
				obj = null;
			}
			VolInfo master = (VolInfo)obj;
			Dictionary<string, VolInfo> map = new Dictionary<string, VolInfo>();
			foreach (var s in srcs)
			{
				if (s.Item1 == "omnidesk")
				{
					map[s.Item1] = new VolInfo("player", (int)Math.Round(s.Item3 * 100.0), s.Item4);
					continue;
				}
				bool ym = _cfg.AppVolume && YandexMusicBridge.Is(s.Item2);
				if (ym)
				{
					(int, bool)? result = _ym.Get().GetAwaiter().GetResult();
					if (result.HasValue)
					{
						(int, bool) y = result.GetValueOrDefault();
						map[s.Item1] = new VolInfo("inapp", y.Item1, y.Item2);
						continue;
					}
				}
				AppKey key = KeyOf(s.Item2);
				List<CoreAudio.Session> found = sessions.Where((CoreAudio.Session a) => Matches(key, a)).ToList();
				VolInfo info;
				if (found.Count > 0)
				{
					info = AppVolume(found);
				}
				else
				{
					info = ((_cfg.VolumeMaster && master != null) ? master : new VolInfo("none", 0, Muted: false));
				}
				map[s.Item1] = (ym ? info with
				{
					Connect = "yandex"
				} : info);
			}
			lock (_gate)
			{
				_vol = map;
				_master = master;
			}
			string json = JsonSerializer.Serialize(new { master, map }, Json.Options);
			if (!(json == _volJson))
			{
				_volJson = json;
				hub.Publish("media.volume", VolumeState());
			}
		}
		catch (Exception ex)
		{
			Log.Error("Громкость", ex);
		}
	}

	public object VolumeState()
	{
		lock (_gate)
		{
			return new
			{
				target = ResolveLocked(),
				step = _cfg.VolumeStep,
				master = _master,
				sources = _vol
			};
		}
	}

	public VolInfo SetVolume(string? id, double? volume = null, double? delta = null, bool? muted = null, bool toggleMute = false, string? scope = null)
	{
		Src s = null;
		lock (_gate)
		{
			if (id == null)
			{
				id = ResolveLocked();
			}
			if (id != null)
			{
				_srcs.TryGetValue(id, out s);
			}
		}
		if (scope != "master" && s?.Id == "omnidesk")
		{
			double cur;
			bool mut;
			lock (_gate)
			{
				cur = s.Volume * 100.0;
				mut = s.Muted;
			}
			double v = Math.Clamp(volume ?? (cur + delta.GetValueOrDefault()), 0.0, 100.0);
			bool m = (toggleMute ? (!mut) : (muted ?? ((!mut || (!(delta > 0.0) && !(volume > 0.0))) && mut)));
			if (volume.HasValue || delta.HasValue)
			{
				hub.Publish("media.internal", new
				{
					cmd = "volume",
					value = v / 100.0,
					owner = s.Owner
				});
			}
			if (m != mut)
			{
				hub.Publish("media.internal", new
				{
					cmd = "mute",
					value = (m ? 1 : 0),
					owner = s.Owner
				});
			}
			lock (_gate)
			{
				s.Volume = v / 100.0;
				s.Muted = m;
			}
			return Refresh(id);
		}
		if (scope != "master" && s != null && _cfg.AppVolume && YandexMusicBridge.Is(s.App))
		{
			(int, bool)? result = _ym.Get().GetAwaiter().GetResult();
			if (result.HasValue)
			{
				(int, bool) y = result.GetValueOrDefault();
				bool? m2 = (toggleMute ? new bool?(!y.Item2) : muted);
				double? v2 = volume ?? ((!delta.HasValue) ? ((double?)null) : ((double)y.Item1 + delta));
				if (m2 == true)
				{
					_ym.Set(null, true).GetAwaiter().GetResult();
				}
				else
				{
					if (v2.HasValue)
					{
						double vv = v2.GetValueOrDefault();
						int iv = (int)Math.Round(Math.Clamp(vv, 0.0, 100.0));
						if (iv > 0 || !y.Item2)
						{
							_ym.Set(iv, null).GetAwaiter().GetResult();
							goto IL_03c0;
						}
					}
					if (m2 == false)
					{
						_ym.Set(null, false).GetAwaiter().GetResult();
					}
				}
				goto IL_03c0;
			}
		}
		if (scope != "master" && s != null)
		{
			AppKey key = KeyOf(s.App);
			List<CoreAudio.Session> found = (from a in CoreAudio.Sessions()
				where Matches(key, a)
				select a).ToList();
			if (found.Count > 0)
			{
				VolInfo cur2 = AppVolume(found);
				double? v3 = volume ?? ((!delta.HasValue) ? ((double?)null) : ((double)cur2.Volume + delta));
				bool? m3 = (toggleMute ? new bool?(!cur2.Muted) : (muted ?? ((cur2.Muted && (delta > 0.0 || volume > 0.0)) ? new bool?(false) : ((bool?)null))));
				Func<CoreAudio.Session, bool> match = (CoreAudio.Session a) => Matches(key, a);
				float? volume2;
				if (v3.HasValue)
				{
					double vv2 = v3.GetValueOrDefault();
					volume2 = (float)(Math.Clamp(vv2, 0.0, 100.0) / 100.0);
				}
				else
				{
					volume2 = null;
				}
				CoreAudio.Apply(match, volume2, m3);
				return Refresh(id);
			}
			if (!_cfg.VolumeMaster)
			{
				return new VolInfo("none", 0, Muted: false);
			}
		}
		(float, bool)? master = CoreAudio.Master();
		if (!master.HasValue)
		{
			return new VolInfo("none", 0, Muted: false);
		}
		double? mv = volume ?? ((!delta.HasValue) ? ((double?)null) : ((double)(master.Value.Item1 * 100f) + delta));
		bool? mm = (toggleMute ? new bool?(!master.Value.Item2) : (muted ?? ((master.Value.Item2 && (delta > 0.0 || volume > 0.0)) ? new bool?(false) : ((bool?)null))));
		float? volume3;
		if (mv.HasValue)
		{
			double x = mv.GetValueOrDefault();
			volume3 = (float)(Math.Clamp(x, 0.0, 100.0) / 100.0);
		}
		else
		{
			volume3 = null;
		}
		CoreAudio.SetMaster(volume3, mm);
		return Refresh(id ?? "");
		IL_03c0:
		return Refresh(id);
	}

	public async Task<YandexMusicBridge.ConnectResult> ConnectYandex()
	{
		YandexMusicBridge.ConnectResult r = await _ym.Connect();
		Task.Run(() =>
		{
			lock (_volGate)
			{
				PollVolumeCore();
			}
		});
		return r;
	}

	private VolInfo Refresh(string id)
	{
		lock (_volGate)
		{
			PollVolumeCore();
		}
		lock (_gate)
		{
			return _vol.GetValueOrDefault(id) ?? _master ?? new VolInfo("none", 0, Muted: false);
		}
	}

	private void Schedule()
	{
		lock (_gate)
		{
			if (_debounce == null)
			{
				_debounce = new Timer((object? _) =>
				{
					Publish();
				}, null, -1, -1);
			}
			_debounce.Change(120, -1);
		}
	}

	private void Publish()
	{
		object state = State();
		string json = JsonSerializer.Serialize(state, Json.Options);
		if (json == _lastJson)
		{
			return;
		}
		_lastJson = json;
		hub.Publish("media.state", state);
		string key;
		bool playing;
		lock (_gate)
		{
			string id = ResolveLocked();
			Src s = ((id != null) ? _srcs.GetValueOrDefault(id) : null);
			key = ((s == null) ? "" : $"{s.Id}\u0001{s.Title}\u0001{s.Artist}");
			playing = s?.Playing ?? false;
		}
		if (key != _lastTrackKey)
		{
			bool had = _lastTrackKey != "";
			_lastTrackKey = key;
			bool flag = Now() < Interlocked.Read(in _osdUntil);
			bool flag2 = flag;
			if (flag2)
			{
				string osdAction = _osdAction;
				bool flag3 = ((osdAction == "next" || osdAction == "prev") ? true : false);
				flag2 = flag3;
			}
			if (!flag2 && ((had && key != "") & playing) && _cfg.NotifyTrack)
			{
				PublishOsd("track");
			}
		}
	}

	public object State()
	{
		lock (_gate)
		{
			MediaConfig c = _cfg;
			string target = ResolveLocked();
			string sys = SystemCurrentId();
			return new
			{
				target = target,
				systemCurrent = sys,
				mode = c.Mode,
				pinned = c.Pinned,
				error = Error,
				sources = (from s in _srcs.Values
					orderby s.Id == target descending, s.Playing descending, s.LastPlayed descending, s.FirstSeen
					select new
					{
						id = s.Id,
						app = s.App,
						name = NameOf(s.App),
						title = s.Title,
						artist = s.Artist,
						album = s.Album,
						status = s.Status,
						playing = s.Playing,
						canPlay = s.CanPlay,
						canPause = s.CanPause,
						canNext = s.CanNext,
						canPrev = s.CanPrev,
						canSeek = s.CanSeek,
						canStop = s.CanStop,
						position = Math.Round(s.Position, 2),
						duration = Math.Round(s.Duration, 2),
						positionAt = s.PositionAt,
						rate = s.Rate,
						video = s.Video,
						thumb = s.ThumbVer,
						lastPlayed = s.LastPlayed,
						ignored = c.Ignore.Any((string i) => Same(i, s.App)),
						@internal = (s.Id == "omnidesk"),
						browser = IsBrowser(s.App)
					}).ToList()
			};
		}
	}

	public (byte[] Data, string Type)? Thumb(string id)
	{
		lock (_gate)
		{
			Src s;
			return (_srcs.TryGetValue(id, out s) && s.Thumb != null) ? new (byte[], string)?((s.Thumb, s.ThumbType)) : (((byte[], string)?)null);
		}
	}

	private string NameOf(string app)
	{
		if (!_cfg.Names.TryGetValue(app, out string n) || string.IsNullOrWhiteSpace(n))
		{
			return FriendlyName(app);
		}
		return n;
	}

	private static bool IsBrowser(string app)
	{
		string a = app.ToLowerInvariant();
		if (a.Contains("music"))
		{
			return false;
		}
		return Browsers.Any(a.Contains);
	}

	public static string FriendlyName(string app)
	{
		if (app == "OmniDesk")
		{
			return "OmniDesk";
		}
		string a = app.ToLowerInvariant();
		(string, string, string)[] knownApps = KnownApps;
		for (int i = 0; i < knownApps.Length; i++)
		{
			(string, string, string) k = knownApps[i];
			if (a.Contains(k.Item1))
			{
				return k.Item2;
			}
		}
		string s = app;
		if (s.Contains('!'))
		{
			string text = s;
			int num = s.IndexOf('!') + 1;
			s = text.Substring(num, text.Length - num);
		}
		s = Path.GetFileNameWithoutExtension(s.Replace('/', '\\'));
		if (s.Contains('.') && !s.Contains(' '))
		{
			string text = s;
			int num = s.LastIndexOf('.') + 1;
			s = text.Substring(num, text.Length - num);
		}
		if (!string.IsNullOrWhiteSpace(s))
		{
			return s;
		}
		return app;
	}

	private static string? ExePath(string app)
	{
		lock (ExeCache)
		{
			if (ExeCache.TryGetValue(app, out string cached) && (cached == null || File.Exists(cached)))
			{
				return cached;
			}
		}
		string found = null;
		if (app.Contains('\\') && File.Exists(app))
		{
			found = app;
		}
		else
		{
			List<string> names = new List<string>();
			if (!app.Contains('!'))
			{
				names.Add(Path.GetFileNameWithoutExtension(app));
			}
			string low = app.ToLowerInvariant();
			names.AddRange(from k in KnownApps
				where k.Process != null && low.Contains(k.Match)
				select k.Process);
			foreach (string n in names.Distinct(StringComparer.OrdinalIgnoreCase))
			{
				Process[] processesByName = Process.GetProcessesByName(n);
				foreach (Process p in processesByName)
				{
					using (p)
					{
						try
						{
							if (found == null)
							{
								found = p.MainModule?.FileName;
							}
						}
						catch
						{
						}
					}
				}
				if (found != null)
				{
					break;
				}
			}
		}
		lock (ExeCache)
		{
			ExeCache[app] = found;
			return found;
		}
	}

	public async Task<byte[]?> AppIcon(string id, int size)
	{
		string app;
		lock (_gate)
		{
			app = (_srcs.TryGetValue(id, out Src s) ? s.App : id);
		}
		if (app == "OmniDesk")
		{
			return null;
		}
		string exe = await Task.Run(() => ExePath(app));
		return (exe != null) ? (await icons.Get(exe, size)) : null;
	}
}
