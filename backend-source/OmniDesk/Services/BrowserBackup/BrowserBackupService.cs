using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Hosting;
using OmniDesk.Core;

namespace OmniDesk.Services.BrowserBackup;

public sealed class BrowserBackupService(AppPaths paths, DocStore store, SecretStore secrets, EventHub hub) : BackgroundService
{
	private sealed class Chain : IDisposable
	{
		public readonly Dictionary<string, ZipArchive> Zips = new Dictionary<string, ZipArchive>();

		public BackupManifest Manifest;

		public List<string> Missing = new List<string>();

		public void Dispose()
		{
			foreach (ZipArchive z in Zips.Values)
			{
				z.Dispose();
			}
		}
	}

	private sealed class UndoInfo
	{
		public string TargetDir { get; set; } = "";

		public string Browser { get; set; } = "";

		public long CreatedAt { get; set; }

		public List<string> Moved { get; set; } = new List<string>();

		public List<string> Created { get; set; } = new List<string>();

		public string? LocalState { get; set; }

		public List<string> Warnings { get; set; } = new List<string>();
	}

	private static class Ui
	{
		public static string Bytes(long b)
		{
			if (b < 1073741824)
			{
				if (b >= 1048576)
				{
					return $"{(double)b / 1048576.0:0.0} МБ";
				}
				return $"{(double)b / 1024.0:0} КБ";
			}
			return $"{(double)b / 1073741824.0:0.0} ГБ";
		}
	}

	private const string Col = "bbackup-history";

	private const string CfgCol = "bbackup";

	private const string SecretKey = "bbackup.password";

	private readonly object _lock = new object();

	private BackupState _state = new BackupState();

	private CancellationTokenSource? _cts;

	private long _lastPublish;

	private static readonly HashSet<string> Stored = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		".jsonlz4", ".lz4", ".mozlz4", ".png", ".jpg", ".jpeg", ".webp", ".ico", ".gif", ".zip",
		".crx", ".xpi", ".woff", ".woff2", ".mp3", ".mp4", ".webm", ".br", ".gz"
	};

	private const string Readme = "Бэкап браузеров OmniDesk (.omnibak)\r\n===================================\r\nАрхив зашифрован (AES-256-GCM, ключ из пароля через PBKDF2-SHA256). Открыть его можно в OmniDesk:\r\n«Бэкап браузеров» → «Восстановление» → выбрать файл и ввести пароль.\r\n\r\nВнутри:\r\n  index.html                      — оглавление читаемых копий\r\n  <браузер-профиль>/bookmarks.html — закладки (импорт в любой браузер: «Закладки → Импорт → HTML»)\r\n  <браузер-профиль>/tabs.html      — открытые вкладки ссылками\r\n  <браузер-профиль>/history.csv    — история\r\n  <браузер-профиль>/extensions.html — расширения со ссылками на магазин\r\n  <браузер-профиль>/files/…        — файлы профиля как есть\r\n  passwords/*.csv                 — пароли, которые вы сами экспортировали из браузера (открытым текстом!)\r\n\r\nСохранённые пароли и cookies хранятся в зашифрованных файлах браузера. Расшифровать их сможет только\r\nтот же браузер под той же учётной записью Windows. Для переноса на другой компьютер используйте\r\nэкспорт паролей в CSV из самого браузера.";

	public static string DefaultDest => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Personal), "OmniDesk", "Бэкапы браузеров");

	private static long Now => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

	private static string CurrentSid()
	{
		try
		{
			return WindowsIdentity.GetCurrent().User?.Value ?? "";
		}
		catch
		{
			return "";
		}
	}

	public object Profiles(bool sizes)
	{
		List<BrowserProfile> list = BrowserProfiles.Discover();
		if (sizes)
		{
			Parallel.ForEach(list, (BrowserProfile p) =>
			{
				p.Sizes = BrowserProfiles.Sizes(p);
				p.Total = p.Sizes.Values.Sum();
			});
		}
		return new
		{
			profiles = list,
			categories = BrowserProfiles.Categories.Select((CategoryDef c) => new { c.Id, c.Title, c.Hint, c.Secret }),
			defaultDest = DefaultDest,
			user = Environment.UserName
		};
	}

	public object Estimate(EstimateRequest r)
	{
		List<string> cats = NormCats(r.Categories);
		List<BrowserProfile> profiles = Pick(r.Profiles);
		long bytes = 0L;
		int files = 0;
		List<object> per = new List<object>();
		foreach (BrowserProfile p in profiles)
		{
			long b = 0L;
			int n = 0;
			foreach (string f in BrowserProfiles.Collect(p, cats).Keys)
			{
				try
				{
					b += new FileInfo(Path.Combine(p.Dir, f.Replace('/', '\\'))).Length;
					n++;
				}
				catch
				{
				}
			}
			per.Add(new
			{
				Key = p.Key,
				bytes = b,
				files = n,
				running = p.Running
			});
			bytes += b;
			files += n;
		}
		long free = -1L;
		try
		{
			free = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(DefaultDest))).AvailableFreeSpace;
		}
		catch
		{
		}
		return new
		{
			bytes = bytes,
			files = files,
			profiles = per,
			free = free,
			running = (from browserProfile in profiles
				where browserProfile.Running
				select browserProfile.Browser).Distinct()
		};
	}

	private static List<string> NormCats(List<string>? cats)
	{
		object source;
		if (cats != null && cats.Count != 0)
		{
			source = cats;
		}
		else
		{
			source = BrowserProfiles.Categories.Select((CategoryDef x) => x.Id);
		}
		List<string> c = ((IEnumerable<string>)source).Where(BrowserProfiles.ById.ContainsKey).Distinct().ToList();
		if (c.Count == 0)
		{
			throw new ApiException("Не выбрано ни одной категории данных");
		}
		return c;
	}

	private static List<BrowserProfile> Pick(List<string>? keys)
	{
		List<BrowserProfile> all = BrowserProfiles.Discover();
		List<BrowserProfile> r = ((keys == null || keys.Count == 0) ? all : all.Where((BrowserProfile p) => keys.Contains(p.Key)).ToList());
		if (r.Count == 0)
		{
			throw new ApiException("Профили браузеров не найдены");
		}
		return r;
	}

	private static string FolderOf(string key)
	{
		string s = key.Replace(':', '-').TrimEnd('-');
		char[] invalidFileNameChars = Path.GetInvalidFileNameChars();
		foreach (char c in invalidFileNameChars)
		{
			s = s.Replace(c, '_');
		}
		return s;
	}

	public BackupState State()
	{
		lock (_lock)
		{
			return Clone(_state);
		}
	}

	private static BackupState Clone(BackupState s)
	{
		return new BackupState
		{
			Running = s.Running,
			Phase = s.Phase,
			Label = s.Label,
			Done = s.Done,
			Total = s.Total,
			Bytes = s.Bytes,
			TotalBytes = s.TotalBytes,
			Error = s.Error,
			Result = s.Result,
			Auto = s.Auto
		};
	}

	private void Progress(Action<BackupState> fn, bool force = false)
	{
		BackupState snap;
		lock (_lock)
		{
			fn(_state);
			if (!force && Now - _lastPublish < 200)
			{
				return;
			}
			_lastPublish = Now;
			snap = Clone(_state);
		}
		hub.Publish("bbackup.progress", snap);
	}

	public object Start(BackupRequest r, bool auto = false)
	{
		if (string.IsNullOrEmpty(r.Password) || r.Password.Length < 8)
		{
			throw new ApiException("Пароль архива — минимум 8 символов");
		}
		List<string> cats = NormCats(r.Categories);
		List<BrowserProfile> profiles = Pick(r.Profiles);
		lock (_lock)
		{
			if (_state.Running)
			{
				throw new ApiException("Бэкап уже идёт");
			}
			_state = new BackupState
			{
				Running = true,
				Phase = "scan",
				Label = "Подготовка…",
				Auto = auto
			};
			_cts = new CancellationTokenSource();
		}
		CancellationToken ct = _cts.Token;
		Task.Run(() =>
		{
			try
			{
				BackupEntry entry = RunBackup(r, cats, profiles, auto, ct);
				Progress((BackupState s) =>
				{
					s.Running = false;
					s.Phase = "done";
					s.Result = entry;
					s.Label = "Готово";
				}, force: true);
				if (auto)
				{
					hub.Notify("Бэкап браузеров", (entry.Skipped > 0) ? $"Готово, но {entry.Skipped} файлов заняты браузером — закройте его для полной копии" : ("Готово: " + Ui.Bytes(entry.Size)), "browserbackup", (entry.Skipped > 0) ? "warning" : "success");
				}
				FinishConfig(auto, (entry.Skipped > 0) ? $"Готово, пропущено занятых файлов: {entry.Skipped}" : "Готово");
			}
			catch (OperationCanceledException)
			{
				Progress((BackupState s) =>
				{
					s.Running = false;
					s.Phase = "error";
					s.Error = "Отменено";
				}, force: true);
				FinishConfig(auto, "Отменено");
			}
			catch (Exception ex2)
			{
				Exception ex3 = ex2;
				Exception ex4 = ex3;
				Log.Error("Бэкап браузеров", ex4);
				Progress((BackupState s) =>
				{
					s.Running = false;
					s.Phase = "error";
					s.Error = ex4.Message;
				}, force: true);
				if (auto)
				{
					hub.Notify("Бэкап браузеров", "Ошибка: " + ex4.Message, "browserbackup", "error");
				}
				FinishConfig(auto, "Ошибка: " + ex4.Message);
			}
		});
		return new
		{
			started = true
		};
	}

	public object Cancel()
	{
		_cts?.Cancel();
		return new
		{
			ok = true
		};
	}

	private void FinishConfig(bool auto, string result)
	{
		if (auto)
		{
			BackupConfig c = Config();
			c.LastRun = Now;
			c.LastResult = result;
			store.PutAs("bbackup", "config", c);
			hub.Publish("bbackup.changed");
		}
	}

	private BackupEntry RunBackup(BackupRequest r, List<string> cats, List<BrowserProfile> profiles, bool auto, CancellationToken ct)
	{
		string dest = (string.IsNullOrWhiteSpace(r.Dest) ? DefaultDest : Shell.Expand(r.Dest));
		Directory.CreateDirectory(dest);
		string id = DocStore.NewId();
		long created = Now;
		List<string> warnings = new List<string>();
		BackupManifest baseMan = null;
		BackupEntry baseEntry = null;
		int fullEvery = Math.Max(1, Config().FullEvery);
		if (r.Incremental)
		{
			baseEntry = (from backupEntry in History()
				where backupEntry.Exists && SameDir(Path.GetDirectoryName(backupEntry.File), dest)
				orderby backupEntry.CreatedAt descending
				select backupEntry).FirstOrDefault();
			if (baseEntry != null && baseEntry.Deps.Count + 1 >= fullEvery)
			{
				baseEntry = null;
				warnings.Add($"Цепочка достигла {fullEvery} архивов — сделан полный бэкап");
			}
			if (baseEntry != null)
			{
				Progress((BackupState s) =>
				{
					s.Label = "Читаю предыдущий бэкап…";
				}, force: true);
				try
				{
					baseMan = ReadManifest(baseEntry.File, r.Password);
				}
				catch (ApiException)
				{
					baseEntry = null;
					warnings.Add("Пароль не подходит к предыдущему бэкапу — сделан полный");
				}
			}
		}
		HashSet<string> available = ((baseMan == null) ? new HashSet<string>() : ArchivesOf(Path.GetDirectoryName(baseEntry.File)).Keys.ToHashSet());
		List<(BrowserProfile, ManifestProfile, Dictionary<string, List<string>>)> plan = new List<(BrowserProfile, ManifestProfile, Dictionary<string, List<string>>)>();
		long totalBytes = 0L;
		foreach (BrowserProfile p in profiles)
		{
			Dictionary<string, List<string>> files = BrowserProfiles.Collect(p, cats);
			ManifestProfile m = new ManifestProfile
			{
				Key = p.Key,
				BrowserId = p.BrowserId,
				Browser = p.Browser,
				Family = p.Family,
				ProfileDir = p.ProfileDir,
				Name = p.Name,
				Root = p.Root,
				Folder = FolderOf(p.Key),
				Running = BrowserProfiles.IsRunning(p),
				Categories = cats
			};
			foreach (string f in files.Keys)
			{
				try
				{
					totalBytes += new FileInfo(Path.Combine(p.Dir, f.Replace('/', '\\'))).Length;
				}
				catch
				{
				}
			}
			plan.Add((p, m, files));
			if (m.Running)
			{
				warnings.Add(p.Browser + " был открыт: часть файлов могла быть занята или записана не до конца");
			}
		}
		int total = plan.Sum(((BrowserProfile P, ManifestProfile M, Dictionary<string, List<string>> Files) x) => x.Files.Count);
		Progress((BackupState s) =>
		{
			s.Phase = "copy";
			s.Total = total;
			s.TotalBytes = totalBytes;
			s.Done = 0;
			s.Bytes = 0L;
		}, force: true);
		BackupManifest manifest = new BackupManifest
		{
			Id = id,
			CreatedAt = created,
			Kind = ((baseMan != null) ? "incremental" : "full"),
			BaseId = baseMan?.Id,
			Machine = Environment.MachineName,
			User = Environment.UserName,
			Sid = CurrentSid(),
			Categories = cats,
			Note = r.Note
		};
		string name = $"OmniDesk-browsers-{DateTime.Now:yyyy-MM-dd_HH-mm}-{id.Substring(0, 6)}.omnibak";
		string final = Path.Combine(dest, name);
		string part = final + ".part";
		int stored = 0;
		int skipped = 0;
		List<string> csvToDelete = new List<string>();
		try
		{
			using (FileStream fs = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 1048576))
			{
				using Stream enc = BackupCrypto.CreateWriter(fs, r.Password, new BackupHeader
				{
					Id = id,
					CreatedAt = created,
					Kind = manifest.Kind,
					BaseId = manifest.BaseId
				});
				using ZipArchive zip = new ZipArchive(enc, ZipArchiveMode.Create, leaveOpen: false, Encoding.UTF8);
				byte[] buf = new byte[65536];
				foreach (var item in plan)
				{
					BrowserProfile p2 = item.Item1;
					ManifestProfile m2 = item.Item2;
					Dictionary<string, List<string>> files2 = item.Item3;
					Dictionary<string, ManifestFile> prev = baseMan?.Profiles.FirstOrDefault((ManifestProfile x) => x.Key == p2.Key)?.Files.ToDictionary((ManifestFile x) => x.P, StringComparer.OrdinalIgnoreCase);
					string label = p2.Browser + " · " + p2.Name;
					if (p2.Family == "chromium")
					{
						string ls = Path.Combine(p2.Root, "Local State");
						try
						{
							using FileStream src = BrowserProfiles.OpenShared(ls);
							using MemoryStream ms = new MemoryStream();
							src.CopyTo(ms);
							m2.KeyFp = BrowserProfiles.KeyFingerprint(JsonNode.Parse(ms.ToArray()));
							ms.Position = 0L;
							using Stream e = zip.CreateEntry(m2.Folder + "/Local State", CompressionLevel.Optimal).Open();
							ms.CopyTo(e);
							m2.LocalState = true;
						}
						catch (Exception ex2) when ((ex2 is IOException || ex2 is UnauthorizedAccessException || ex2 is JsonException) ? true : false)
						{
							m2.Skipped.Add(new SkippedFile("Local State", ex2.Message));
						}
					}
					foreach (var (rel, fcats) in files2.OrderBy((KeyValuePair<string, List<string>> x) => x.Key, StringComparer.Ordinal))
					{
						ct.ThrowIfCancellationRequested();
						string full = Path.Combine(p2.Dir, rel.Replace('/', '\\'));
						FileInfo fi;
						try
						{
							fi = new FileInfo(full);
							if (!fi.Exists)
							{
								continue;
							}
						}
						catch
						{
							continue;
						}
						long mtime = new DateTimeOffset(fi.LastWriteTimeUtc).ToUnixTimeMilliseconds();
						ManifestFile entry = new ManifestFile
						{
							P = rel,
							Size = fi.Length,
							Mtime = mtime,
							Cats = fcats
						};
						if (prev != null && prev.TryGetValue(rel, out var old) && old.Size == fi.Length && old.Mtime == mtime && available.Contains(old.In))
						{
							entry.In = old.In;
							entry.Sha = old.Sha;
							m2.Files.Add(entry);
							Progress((BackupState s) =>
							{
								s.Done++;
								s.Bytes += fi.Length;
								s.Label = label;
							});
							continue;
						}
						try
						{
							using FileStream src2 = BrowserProfiles.OpenShared(full);
							CompressionLevel level = (Stored.Contains(Path.GetExtension(rel)) ? CompressionLevel.NoCompression : ((fi.Length > 67108864) ? CompressionLevel.Fastest : CompressionLevel.Optimal));
							ZipArchiveEntry ze = zip.CreateEntry(m2.Folder + "/files/" + rel, level);
							ze.LastWriteTime = fi.LastWriteTime;
							using Stream dst = ze.Open();
							using IncrementalHash sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
							long size = 0L;
							int n;
							while ((n = src2.Read(buf, 0, buf.Length)) > 0)
							{
								ct.ThrowIfCancellationRequested();
								dst.Write(buf, 0, n);
								sha.AppendData(buf, 0, n);
								size += n;
								int nn = n;
								Progress((BackupState s) =>
								{
									s.Bytes += nn;
									s.Label = label;
								});
							}
							entry.Size = size;
							entry.Sha = Convert.ToHexString(sha.GetHashAndReset()).ToLowerInvariant().Substring(0, 32);
							entry.In = id;
							m2.Files.Add(entry);
							stored++;
						}
						catch (Exception ex3) when ((ex3 is IOException || ex3 is UnauthorizedAccessException) ? true : false)
						{
							m2.Skipped.Add(new SkippedFile(rel, (ex3 is UnauthorizedAccessException) ? "нет доступа" : "занят браузером"));
							skipped++;
						}
						Progress((BackupState s) =>
						{
							s.Done++;
							s.Label = label;
						});
					}
					Progress((BackupState s) =>
					{
						s.Phase = "exports";
						s.Label = label + ": закладки, вкладки, история";
					}, force: true);
					try
					{
						Exports(zip, p2, m2, cats);
					}
					catch (Exception ex4)
					{
						warnings.Add(label + ": читаемые копии не созданы — " + ex4.Message);
						Log.Info($"Бэкап браузеров: экспорт {p2.Key}: {ex4}");
					}
					manifest.Profiles.Add(m2);
				}
				int csvN = 0;
				foreach (CsvInput c in r.Csv ?? new List<CsvInput>())
				{
					string path = Shell.Expand(c.Path);
					if (!File.Exists(path))
					{
						throw new ApiException("Файл не найден: " + path);
					}
					string fname = $"{++csvN}-{string.Concat(c.Browser.Split(Path.GetInvalidFileNameChars()))}.csv";
					using (FileStream src3 = File.OpenRead(path))
					{
						using Stream e2 = zip.CreateEntry("passwords/" + fname, CompressionLevel.Optimal).Open();
						src3.CopyTo(e2);
					}
					manifest.PasswordCsv.Add(new CsvEntry
					{
						File = fname,
						Browser = c.Browser,
						Size = new FileInfo(path).Length
					});
					if (c.Delete)
					{
						csvToDelete.Add(path);
					}
				}
				manifest.Deps = (from x in manifest.Profiles.SelectMany((ManifestProfile x) => x.Files)
					select x.In into x
					where x != id
					select x).Distinct().ToList();
				manifest.Warnings = warnings;
				Text(zip, "index.html", BrowserExports.IndexHtml(manifest));
				Text(zip, "README.txt", "Бэкап браузеров OmniDesk (.omnibak)\r\n===================================\r\nАрхив зашифрован (AES-256-GCM, ключ из пароля через PBKDF2-SHA256). Открыть его можно в OmniDesk:\r\n«Бэкап браузеров» → «Восстановление» → выбрать файл и ввести пароль.\r\n\r\nВнутри:\r\n  index.html                      — оглавление читаемых копий\r\n  <браузер-профиль>/bookmarks.html — закладки (импорт в любой браузер: «Закладки → Импорт → HTML»)\r\n  <браузер-профиль>/tabs.html      — открытые вкладки ссылками\r\n  <браузер-профиль>/history.csv    — история\r\n  <браузер-профиль>/extensions.html — расширения со ссылками на магазин\r\n  <браузер-профиль>/files/…        — файлы профиля как есть\r\n  passwords/*.csv                 — пароли, которые вы сами экспортировали из браузера (открытым текстом!)\r\n\r\nСохранённые пароли и cookies хранятся в зашифрованных файлах браузера. Расшифровать их сможет только\r\nтот же браузер под той же учётной записью Windows. Для переноса на другой компьютер используйте\r\nэкспорт паролей в CSV из самого браузера.");
				Text(zip, "manifest.json", BrowserExports.Json(manifest));
			}
			File.Move(part, final, overwrite: true);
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
			throw;
		}
		foreach (string c2 in csvToDelete)
		{
			try
			{
				long len = new FileInfo(c2).Length;
				using (FileStream w = new FileStream(c2, FileMode.Open, FileAccess.Write))
				{
					w.Write(new byte[len]);
					w.Flush(flushToDisk: true);
				}
				File.Delete(c2);
			}
			catch (Exception ex5)
			{
				warnings.Add("Не удалось удалить " + c2 + ": " + ex5.Message);
			}
		}
		BackupEntry entry2 = new BackupEntry
		{
			Id = id,
			File = final,
			CreatedAt = created,
			Kind = manifest.Kind,
			BaseId = manifest.BaseId,
			Deps = manifest.Deps,
			Size = new FileInfo(final).Length,
			Auto = auto,
			Profiles = manifest.Profiles.Select((ManifestProfile x) => x.Browser + " · " + x.Name).ToList(),
			Categories = cats,
			Files = manifest.Profiles.Sum((ManifestProfile x) => x.Files.Count),
			Stored = stored,
			Skipped = skipped,
			Warnings = warnings,
			Exists = true,
			Note = r.Note
		};
		store.PutAs("bbackup-history", id, entry2);
		if (auto)
		{
			Prune(dest, Math.Max(1, Config().Keep));
		}
		hub.Publish("bbackup.changed");
		return entry2;
	}

	private static void Text(ZipArchive zip, string name, string text)
	{
		using Stream e = zip.CreateEntry(name, CompressionLevel.Optimal).Open();
		e.Write(Encoding.UTF8.GetBytes(text));
	}

	private void Exports(ZipArchive zip, BrowserProfile p, ManifestProfile m, List<string> cats)
	{
		string title = p.Browser + " · " + p.Name;
		bool ff = p.Family == "firefox";
		if (cats.Contains("bookmarks"))
		{
			(string, int)? bm = (ff ? WithDb(Path.Combine(p.Dir, "places.sqlite"), BrowserExports.FirefoxBookmarks) : BrowserExports.ChromiumBookmarks(p.Dir));
			if (bm.HasValue)
			{
				(string, int) b = bm.GetValueOrDefault();
				Text(zip, m.Folder + "/bookmarks.html", b.Item1);
				m.Stats.Bookmarks = b.Item2;
				m.Exports.Add("bookmarks.html");
			}
			if (!ff && Directory.EnumerateFiles(p.Dir, "EncryptedBookmarks*").Any())
			{
				m.Notes.Add("Закладки частично хранятся браузером в зашифрованном виде — HTML-копия может быть неполной, сами файлы сохранены и восстановятся");
			}
		}
		if (cats.Contains("sessions"))
		{
			TabsExport t = (ff ? BrowserExports.FirefoxTabs(p.Dir) : BrowserExports.ChromiumTabs(p.Dir));
			m.Stats.Windows = t.Windows.Count;
			m.Stats.Tabs = t.Windows.Sum((WindowInfo w) => w.Tabs.Count);
			m.TabsNote = t.Note;
			Text(zip, m.Folder + "/tabs.json", BrowserExports.Json(t));
			Text(zip, m.Folder + "/tabs.html", BrowserExports.TabsHtml("Вкладки — " + title, t));
			m.Exports.Add("tabs.html");
			m.Exports.Add("tabs.json");
		}
		if (cats.Contains("history"))
		{
			(string, int) h = WithDb(Path.Combine(p.Dir, ff ? "places.sqlite" : "History"), (SqliteConnection con) => BrowserExports.History(con, ff));
			(string, int) hh = h;
			Text(zip, m.Folder + "/history.csv", hh.Item1);
			m.Stats.History = hh.Item2;
			m.Exports.Add("history.csv");
		}
		if (cats.Contains("extensions"))
		{
			List<ExtensionInfo> list = (ff ? BrowserExports.FirefoxExtensions(p.Dir) : BrowserExports.ChromiumExtensions(p.Dir, p.BrowserId));
			m.Stats.Extensions = list.Count;
			Text(zip, m.Folder + "/extensions.json", BrowserExports.Json(list));
			Text(zip, m.Folder + "/extensions.html", BrowserExports.ExtensionsHtml("Расширения — " + title, list));
			m.Exports.Add("extensions.html");
			m.Exports.Add("extensions.json");
		}
	}

	private static T? WithDb<T>(string src, Func<SqliteConnection, T> fn)
	{
		if (!File.Exists(src))
		{
			return default;
		}
		string dir = Path.Combine(Path.GetTempPath(), "omnidesk-bbackup", Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(dir);
		try
		{
			string dst = Path.Combine(dir, "db.sqlite");
			string[] array = new string[3] { "", "-wal", "-journal" };
			foreach (string suf in array)
			{
				if (!File.Exists(src + suf))
				{
					continue;
				}
				try
				{
					using FileStream i2 = BrowserProfiles.OpenShared(src + suf);
					using FileStream o = File.Create(dst + suf);
					i2.CopyTo(o);
				}
				catch (IOException) when (suf != "")
				{
				}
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
		catch (IOException)
		{
			return default;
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

	private static bool SameDir(string a, string b)
	{
		return string.Equals(Path.GetFullPath(a).TrimEnd('\\'), Path.GetFullPath(b).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
	}

	private static Dictionary<string, string> ArchivesOf(string dir)
	{
		Dictionary<string, string> r = new Dictionary<string, string>();
		if (!Directory.Exists(dir))
		{
			return r;
		}
		foreach (string f in Directory.EnumerateFiles(dir, "*.omnibak"))
		{
			try
			{
				r[BackupCrypto.ReadHeader(f).Id] = f;
			}
			catch
			{
			}
		}
		return r;
	}

	private static BackupManifest ReadManifest(ZipArchive zip)
	{
		ZipArchiveEntry e = zip.GetEntry("manifest.json") ?? throw new ApiException("В архиве нет manifest.json");
		using Stream s = e.Open();
		return JsonSerializer.Deserialize<BackupManifest>(s, Json.Options) ?? throw new ApiException("Повреждённый manifest.json");
	}

	private static BackupManifest ReadManifest(string file, string password)
	{
		using Stream s = BackupCrypto.OpenReader(file, password);
		using ZipArchive zip = new ZipArchive(s, ZipArchiveMode.Read);
		return ReadManifest(zip);
	}

	private Chain OpenChain(string file, string password, bool needDeps)
	{
		file = Shell.Expand(file);
		if (!File.Exists(file))
		{
			throw new ApiException("Файл не найден: " + file, 404);
		}
		Chain ch = new Chain();
		try
		{
			ZipArchive zip = new ZipArchive(BackupCrypto.OpenReader(file, password), ZipArchiveMode.Read);
			ch.Manifest = ReadManifest(zip);
			ch.Zips[ch.Manifest.Id] = zip;
			if (ch.Manifest.Deps.Count > 0)
			{
				Dictionary<string, string> near = ArchivesOf(Path.GetDirectoryName(file));
				foreach (string dep in ch.Manifest.Deps)
				{
					string path = near.GetValueOrDefault(dep) ?? store.GetAs<BackupEntry>("bbackup-history", dep)?.File;
					if (path == null || !File.Exists(path))
					{
						ch.Missing.Add(dep);
					}
					else if (needDeps)
					{
						try
						{
							ch.Zips[dep] = new ZipArchive(BackupCrypto.OpenReader(path, password), ZipArchiveMode.Read);
						}
						catch (ApiException)
						{
							ch.Missing.Add(dep);
						}
					}
				}
			}
			return ch;
		}
		catch
		{
			ch.Dispose();
			throw;
		}
	}

	public object Inspect(ArchiveRequest r)
	{
		using Chain ch = OpenChain(r.File, r.Password, needDeps: false);
		BackupManifest m = ch.Manifest;
		ZipArchive zip = ch.Zips[m.Id];
		List<BrowserProfile> current = BrowserProfiles.Discover();
		return new
		{
			Id = m.Id,
			CreatedAt = m.CreatedAt,
			Kind = m.Kind,
			Machine = m.Machine,
			User = m.User,
			Note = m.Note,
			Warnings = m.Warnings,
			Categories = m.Categories,
			sameUser = (m.Sid == CurrentSid()),
			sameMachine = string.Equals(m.Machine, Environment.MachineName, StringComparison.OrdinalIgnoreCase),
			missing = ch.Missing,
			passwordCsv = m.PasswordCsv,
			profiles = m.Profiles.Select((ManifestProfile p) =>
			{
				string key = p.Key;
				string browserId = p.BrowserId;
				string browser = p.Browser;
				string family = p.Family;
				string name = p.Name;
				string profileDir = p.ProfileDir;
				bool running = p.Running;
				ProfileStats stats = p.Stats;
				string? tabsNote = p.TabsNote;
				List<string> notes = p.Notes;
				List<string> categories = (from c in BrowserProfiles.Categories
					select c.Id into c
					where p.Files.Any((ManifestFile f) => f.Cats.Contains(c))
					select c).ToList();
				int count = p.Files.Count;
				long bytes = p.Files.Sum((ManifestFile f) => f.Size);
				List<SkippedFile> skipped = p.Skipped;
				TabsExport? tabs = ReadJsonEntry<TabsExport>(zip, p.Folder + "/tabs.json");
				List<ExtensionInfo>? extensions = ReadJsonEntry<List<ExtensionInfo>>(zip, p.Folder + "/extensions.json");
				bool existsHere = current.Any((BrowserProfile c) => c.Key == p.Key);
				bool? keyMatches;
				if (p.KeyFp != null)
				{
					BrowserProfile browserProfile = current.FirstOrDefault((BrowserProfile c) => c.Key == p.Key);
					if (browserProfile != null)
					{
						keyMatches = BrowserProfiles.KeyFingerprint(BrowserProfiles.ReadJson(Path.Combine(browserProfile.Root, "Local State"))) == p.KeyFp;
						goto IL_01bd;
					}
				}
				keyMatches = null;
				goto IL_01bd;
				IL_01bd:
				return new
				{
					Key = key,
					BrowserId = browserId,
					Browser = browser,
					Family = family,
					Name = name,
					ProfileDir = profileDir,
					Running = running,
					Stats = stats,
					TabsNote = tabsNote,
					Notes = notes,
					categories = categories,
					files = count,
					bytes = bytes,
					skipped = skipped,
					tabs = tabs,
					extensions = extensions,
					existsHere = existsHere,
					keyMatches = keyMatches
				};
			}).ToList()
		};
	}

	private static T? ReadJsonEntry<T>(ZipArchive zip, string name)
	{
		ZipArchiveEntry e = zip.GetEntry(name);
		if (e == null)
		{
			return default;
		}
		using Stream s = e.Open();
		return JsonSerializer.Deserialize<T>(s, Json.Options);
	}

	public object Extract(ExtractRequest r)
	{
		using Chain ch = OpenChain(r.File, r.Password, needDeps: false);
		BackupManifest m = ch.Manifest;
		ZipArchive zip = ch.Zips[m.Id];
		string dest = Path.Combine(Shell.Expand(r.Dest), $"Бэкап браузеров {DateTimeOffset.FromUnixTimeMilliseconds(m.CreatedAt).ToLocalTime():yyyy-MM-dd HH-mm}");
		Directory.CreateDirectory(dest);
		int n = 0;
		foreach (ZipArchiveEntry e in zip.Entries)
		{
			string[] parts = e.FullName.Split('/');
			if (e.FullName == "index.html" || e.FullName == "README.txt" || (parts.Length == 2 && m.Profiles.Any((ManifestProfile p) => p.Folder == parts[0]) && parts[1].Length > 0 && parts[1] != "Local State" && !parts[1].EndsWith(".json")) || (r.Passwords && parts.Length == 2 && parts[0] == "passwords"))
			{
				string target = SafeJoin(dest, e.FullName);
				Directory.CreateDirectory(Path.GetDirectoryName(target));
				e.ExtractToFile(target, overwrite: true);
				n++;
			}
		}
		return new
		{
			dest = dest,
			files = n,
			index = Path.Combine(dest, "index.html")
		};
	}

	private static string SafeJoin(string root, string rel)
	{
		string full = Path.GetFullPath(Path.Combine(root, rel.Replace('/', '\\')));
		if (!full.StartsWith(Path.GetFullPath(root).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
		{
			throw new ApiException("Недопустимый путь в архиве: " + rel);
		}
		return full;
	}

	public object Restore(RestoreRequest r)
	{
		lock (_lock)
		{
			if (_state.Running)
			{
				throw new ApiException("Дождитесь окончания бэкапа");
			}
		}
		Chain ch = OpenChain(r.File, r.Password, needDeps: true);
		try
		{
			BackupManifest m = ch.Manifest;
			ManifestProfile src = m.Profiles.FirstOrDefault((ManifestProfile p) => p.Key == r.Profile) ?? throw new ApiException("В архиве нет такого профиля");
			List<string> cats = r.Categories.Where(BrowserProfiles.ById.ContainsKey).Distinct().ToList();
			if (cats.Count == 0)
			{
				throw new ApiException("Выберите, что восстановить");
			}
			List<ManifestFile> files = src.Files.Where((ManifestFile manifestFile) => manifestFile.Cats.Any(cats.Contains)).ToList();
			List<ManifestFile> lost = files.Where((ManifestFile manifestFile) => !ch.Zips.ContainsKey(manifestFile.In)).ToList();
			if (lost.Count > 0)
			{
				throw new ApiException("Не хватает предыдущих архивов цепочки (" + string.Join(", ", ch.Missing) + "): положите их в ту же папку");
			}
			List<string> warnings = new List<string>();
			BrowserProfile target = ResolveTarget(r, src, warnings);
			if (BrowserProfiles.IsRunning(target))
			{
				throw new ApiException("Закройте " + target.Browser + " полностью (и значок в трее) — иначе он перезапишет восстановленные файлы");
			}
			string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
			string undoDir = Path.Combine(paths.Sub("browser-backup-undo"), stamp + "-" + FolderOf(target.Key));
			Directory.CreateDirectory(undoDir);
			UndoInfo undo = new UndoInfo
			{
				TargetDir = target.Dir,
				Browser = target.Browser + " · " + target.Name,
				CreatedAt = Now
			};
			foreach (string c in cats)
			{
				foreach (string rel in BrowserProfiles.Files(target.Dir, target.Family, c).ToList())
				{
					string from = Path.Combine(target.Dir, rel.Replace('/', '\\'));
					string to = SafeJoin(Path.Combine(undoDir, "files"), rel);
					if (File.Exists(from) && !undo.Moved.Contains(rel))
					{
						Directory.CreateDirectory(Path.GetDirectoryName(to));
						File.Move(from, to, overwrite: true);
						undo.Moved.Add(rel);
					}
				}
			}
			int restored = 0;
			foreach (ManifestFile f in files)
			{
				ZipArchiveEntry e = ch.Zips[f.In].GetEntry(src.Folder + "/files/" + f.P);
				if (e == null)
				{
					warnings.Add("В архиве нет файла " + f.P);
					continue;
				}
				string to2 = SafeJoin(target.Dir, f.P);
				Directory.CreateDirectory(Path.GetDirectoryName(to2));
				e.ExtractToFile(to2, overwrite: true);
				try
				{
					File.SetLastWriteTimeUtc(to2, DateTimeOffset.FromUnixTimeMilliseconds(f.Mtime).UtcDateTime);
				}
				catch
				{
				}
				undo.Created.Add(f.P);
				restored++;
			}
			bool secretCats = cats.Intersect(new _003C_003Ez__ReadOnlyArray<string>(new string[4] { "passwords", "cookies", "autofill", "extensions" })).Any();
			if (((target.Family == "chromium") & secretCats) && src.LocalState)
			{
				string lsPath = Path.Combine(target.Root, "Local State");
				JsonNode cur = BrowserProfiles.ReadJson(lsPath);
				JsonNode backupLs = ReadNode(ch.Zips[m.Id], src.Folder + "/Local State");
				if (BrowserProfiles.KeyFingerprint(cur) != src.KeyFp && backupLs?["os_crypt"] is JsonObject oc)
				{
					if (r.ReplaceKey || cur == null)
					{
						if (File.Exists(lsPath))
						{
							File.Copy(lsPath, Path.Combine(undoDir, "Local State"), overwrite: true);
							undo.LocalState = lsPath;
						}
						JsonObject node = (cur as JsonObject) ?? new JsonObject();
						node["os_crypt"] = oc.DeepClone();
						File.WriteAllText(lsPath, node.ToJsonString());
						warnings.Add("Ключ шифрования браузера заменён на сохранённый: пароли и cookies других профилей этого браузера, сохранённые после бэкапа, перестанут открываться (откат вернёт как было)");
					}
					else
					{
						warnings.Add("Ключ шифрования браузера отличается от сохранённого: восстановленные пароли и cookies не откроются. Включите «Заменить ключ шифрования» или импортируйте пароли из CSV");
					}
				}
			}
			if (cats.Intersect(new _003C_003Ez__ReadOnlyArray<string>(new string[2] { "passwords", "cookies" })).Any() && m.Sid != CurrentSid())
			{
				warnings.Add((target.Family == "firefox") ? "Бэкап с другой учётной записи Windows: пароли Firefox переносятся (logins.json + key4.db), cookies — тоже" : "Бэкап с другой учётной записи Windows или другого ПК: зашифрованные пароли и cookies Chromium здесь не расшифруются — импортируйте пароли из CSV через сам браузер");
			}
			if (cats.Contains("settings") && target.Family == "chromium" && !string.Equals(m.Machine, Environment.MachineName, StringComparison.OrdinalIgnoreCase))
			{
				warnings.Add("Защищённые настройки (Secure Preferences) привязаны к ПК: часть из них браузер сбросит, расширения может попросить включить заново");
			}
			if (cats.Contains("sessions"))
			{
				warnings.Add("Чтобы вкладки открылись сами, в настройках браузера должно быть «Продолжить с того же места» / «Открывать предыдущие окна и вкладки». Иначе — «Открыть вкладки из бэкапа»");
			}
			if (target.Family == "firefox" && cats.Intersect(new _003C_003Ez__ReadOnlyArray<string>(new string[2] { "bookmarks", "history" })).Count() == 1)
			{
				warnings.Add("В Firefox закладки и история хранятся в одном файле (places.sqlite) — восстановлено и то, и другое");
			}
			undo.Warnings = warnings;
			File.WriteAllText(Path.Combine(undoDir, "undo.json"), JsonSerializer.Serialize(undo, Json.Pretty));
			Log.Info($"Бэкап браузеров: восстановлено {restored} файлов в {target.Dir}, откат: {undoDir}");
			return new
			{
				target = target.Dir,
				browser = target.Browser,
				profile = target.Name,
				restored = restored,
				moved = undo.Moved.Count,
				undo = undoDir,
				warnings = warnings,
				exe = target.Exe
			};
		}
		finally
		{
			if (ch != null)
			{
				((IDisposable)ch).Dispose();
			}
		}
	}

	private static JsonNode? ReadNode(ZipArchive zip, string name)
	{
		ZipArchiveEntry e = zip.GetEntry(name);
		if (e == null)
		{
			return null;
		}
		using Stream s = e.Open();
		return JsonNode.Parse(s);
	}

	private BrowserProfile ResolveTarget(RestoreRequest r, ManifestProfile src, List<string> warnings)
	{
		List<BrowserProfile> all = BrowserProfiles.Discover();
		switch (r.Mode)
		{
		case "profile":
		{
			BrowserProfile t = all.FirstOrDefault((BrowserProfile p) => p.Key == r.Target) ?? throw new ApiException("Профиль для восстановления не найден");
			Family(t, src);
			if (t.BrowserId != src.BrowserId && r.Categories.Intersect(new _003C_003Ez__ReadOnlyArray<string>(new string[3] { "passwords", "cookies", "autofill" })).Any())
			{
				warnings.Add($"Восстановление из {src.Browser} в {t.Browser}: пароли и cookies зашифрованы ключом другого браузера и, скорее всего, не откроются");
			}
			return t;
		}
		case "same":
		{
			BrowserProfile t2 = all.FirstOrDefault((BrowserProfile p) => p.Key == src.Key);
			if (t2 != null)
			{
				return t2;
			}
			return CreateProfile(src.BrowserId, string.IsNullOrEmpty(src.ProfileDir) ? null : src.ProfileDir, src.Name, src, all);
		}
		case "new":
			return CreateProfile(r.BrowserId ?? src.BrowserId, null, string.IsNullOrWhiteSpace(r.NewName) ? (src.Name + " (из бэкапа)") : r.NewName.Trim(), src, all);
		default:
			throw new ApiException("Неизвестный режим восстановления");
		}
	}

	private static void Family(BrowserProfile t, ManifestProfile src)
	{
		if (t.Family != src.Family)
		{
			throw new ApiException("Файлы Firefox и Chromium-браузеров несовместимы. Для переноса между ними используйте закладки HTML, «Открыть вкладки» и CSV паролей");
		}
	}

	private static BrowserProfile CreateProfile(string browserId, string? dirName, string name, ManifestProfile src, List<BrowserProfile> all)
	{
		if (browserId == "firefox")
		{
			if (src.Family != "firefox")
			{
				throw new ApiException("Файлы Chromium нельзя восстановить в Firefox — используйте закладки HTML и «Открыть вкладки»");
			}
			string ffRoot = BrowserProfiles.FirefoxRoot;
			if (!Directory.Exists(ffRoot))
			{
				throw new ApiException("Firefox не найден: установите и запустите его один раз");
			}
			if (dirName == null)
			{
				dirName = Convert.ToHexString(RandomNumberGenerator.GetBytes(4)).ToLowerInvariant() + "." + Slug(name);
			}
			string dir = Path.Combine(ffRoot, "Profiles", dirName);
			Directory.CreateDirectory(dir);
			RegisterFirefox(ffRoot, dirName, name);
			return new BrowserProfile
			{
				Key = "firefox:" + dirName,
				BrowserId = "firefox",
				Browser = "Firefox",
				Family = "firefox",
				Root = Path.GetDirectoryName(dir),
				Dir = dir,
				ProfileDir = dirName,
				Name = name,
				Exe = BrowserProfiles.FindExe("firefox", null)
			};
		}
		if (src.Family != "chromium")
		{
			throw new ApiException("Файлы Firefox нельзя восстановить в Chromium-браузер — используйте закладки HTML и «Открыть вкладки»");
		}
		string root = all.FirstOrDefault((BrowserProfile p) => p.BrowserId == browserId)?.Root ?? BrowserProfiles.RootOf(browserId) ?? throw new ApiException("Браузер не найден: установите его и запустите один раз, затем закройте");
		if (dirName == null)
		{
			int n = 1;
			while (Directory.Exists(Path.Combine(root, $"Profile {n}")))
			{
				n++;
			}
			dirName = $"Profile {n}";
		}
		string pdir = Path.Combine(root, dirName);
		Directory.CreateDirectory(pdir);
		RegisterChromium(root, dirName, name);
		string bname = all.FirstOrDefault((BrowserProfile p) => p.BrowserId == browserId)?.Browser ?? src.Browser;
		return new BrowserProfile
		{
			Key = browserId + ":" + dirName,
			BrowserId = browserId,
			Browser = bname,
			Family = "chromium",
			Root = root,
			Dir = pdir,
			ProfileDir = dirName,
			Name = name,
			Exe = BrowserProfiles.FindExe(browserId, root)
		};
	}

	private static string Slug(string s)
	{
		string r = new string(s.Where((char c) =>
		{
			bool flag = char.IsLetterOrDigit(c);
			bool flag2 = flag;
			if (!flag2)
			{
				bool flag3 = ((c == '-' || c == '_') ? true : false);
				flag2 = flag3;
			}
			return flag2;
		}).ToArray());
		if (r.Length != 0)
		{
			return r;
		}
		return "restored";
	}

	private static void RegisterChromium(string root, string dir, string name)
	{
		string ls = Path.Combine(root, "Local State");
		JsonObject node = (File.Exists(ls) ? (BrowserProfiles.ReadJson(ls) as JsonObject) : null) ?? new JsonObject();
		JsonObject prof = node["profile"] as JsonObject;
		if (prof == null)
		{
			prof = (JsonObject)(node["profile"] = new JsonObject());
		}
		JsonObject cache = prof["info_cache"] as JsonObject;
		if (cache == null)
		{
			cache = (JsonObject)(prof["info_cache"] = new JsonObject());
		}
		if (cache[dir] is JsonObject existing)
		{
			existing["name"] = name;
			existing["is_using_default_name"] = false;
		}
		else
		{
			cache[dir] = new JsonObject
			{
				["name"] = name,
				["is_using_default_name"] = false,
				["avatar_icon"] = "chrome://theme/IDR_PROFILE_AVATAR_26",
				["active_time"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
			};
		}
		if (prof["profiles_order"] is JsonArray order && !order.Any((JsonNode x) => x?.ToString() == dir))
		{
			order.Add(dir);
		}
		File.WriteAllText(ls, node.ToJsonString());
	}

	private static void RegisterFirefox(string root, string dir, string name)
	{
		string ini = Path.Combine(root, "profiles.ini");
		string text = (File.Exists(ini) ? File.ReadAllText(ini) : "[General]\r\nStartWithLastProfile=1\r\nVersion=2\r\n");
		if (!text.Contains("Path=Profiles/" + dir, StringComparison.OrdinalIgnoreCase))
		{
			int n = 0;
			while (text.Contains($"[Profile{n}]"))
			{
				n++;
			}
			text = text.TrimEnd() + $"\r\n\r\n[Profile{n}]\r\nName={name}\r\nIsRelative=1\r\nPath=Profiles/{dir}\r\n";
			File.WriteAllText(ini, text);
		}
	}

	public object Undo(UndoRequest r)
	{
		string undoRoot = paths.Sub("browser-backup-undo");
		string dir = Path.GetFullPath(r.Undo);
		if (!dir.StartsWith(Path.GetFullPath(undoRoot), StringComparison.OrdinalIgnoreCase))
		{
			throw new ApiException("Это не папка отката OmniDesk");
		}
		UndoInfo info = JsonSerializer.Deserialize<UndoInfo>(File.ReadAllText(Path.Combine(dir, "undo.json")), Json.Options) ?? throw new ApiException("Повреждён undo.json");
		BrowserProfile running = BrowserProfiles.Discover().FirstOrDefault((BrowserProfile p) => SameDir(p.Dir, info.TargetDir));
		if (running != null && BrowserProfiles.IsRunning(running))
		{
			throw new ApiException("Закройте " + running.Browser + ", затем повторите откат");
		}
		foreach (string rel in info.Created)
		{
			try
			{
				File.Delete(SafeJoin(info.TargetDir, rel));
			}
			catch
			{
			}
		}
		int back = 0;
		foreach (string rel2 in info.Moved)
		{
			string from = SafeJoin(Path.Combine(dir, "files"), rel2);
			if (File.Exists(from))
			{
				string to = SafeJoin(info.TargetDir, rel2);
				Directory.CreateDirectory(Path.GetDirectoryName(to));
				File.Move(from, to, overwrite: true);
				back++;
			}
		}
		if (info.LocalState != null && File.Exists(Path.Combine(dir, "Local State")))
		{
			File.Copy(Path.Combine(dir, "Local State"), info.LocalState, overwrite: true);
		}
		Directory.Delete(dir, recursive: true);
		return new
		{
			ok = true,
			returned = back,
			removed = info.Created.Count
		};
	}

	public object UndoList()
	{
		string root = paths.Sub("browser-backup-undo");
		return (from x in Directory.EnumerateDirectories(root).Select((string d) =>
			{
				try
				{
					UndoInfo undoInfo = JsonSerializer.Deserialize<UndoInfo>(File.ReadAllText(Path.Combine(d, "undo.json")), Json.Options);
					return new
					{
						dir = d,
						Browser = undoInfo.Browser,
						CreatedAt = undoInfo.CreatedAt,
						TargetDir = undoInfo.TargetDir,
						moved = undoInfo.Moved.Count,
						created = undoInfo.Created.Count
					};
				}
				catch
				{
					return (object)null;
				}
			})
			where x != null
			select x).Reverse().ToList();
	}

	public object Launch(LaunchRequest r)
	{
		List<string> urls = r.Urls.Where((string uriString) =>
		{
			bool flag = Uri.TryCreate(uriString, UriKind.Absolute, out Uri result);
			bool flag2 = flag;
			if (flag2)
			{
				bool flag3;
				switch (result.Scheme)
				{
				case "http":
				case "https":
				case "ftp":
				case "file":
					flag3 = true;
					break;
				default:
					flag3 = false;
					break;
				}
				flag2 = flag3;
			}
			return flag2;
		}).Distinct().Take(300)
			.ToList();
		if (urls.Count == 0)
		{
			throw new ApiException("Нет ссылок, которые можно открыть (служебные страницы браузера пропускаются)");
		}
		if (string.IsNullOrEmpty(r.Target) || r.Target == "default")
		{
			foreach (string u in urls)
			{
				Shell.Open(u);
				Thread.Sleep((urls.Count > 1) ? 120 : 0);
			}
			return new
			{
				opened = urls.Count
			};
		}
		BrowserProfile p = BrowserProfiles.Discover().FirstOrDefault((BrowserProfile x) => x.Key == r.Target) ?? throw new ApiException("Браузер не найден");
		if (p.Exe == null)
		{
			throw new ApiException("Не нашёл программу " + p.Browser);
		}
		List<string> batch = new List<string>();
		int len = 0;
		int opened = 0;
		bool first = true;
		foreach (string u2 in urls)
		{
			if (len + u2.Length > 24000 || batch.Count >= 50)
			{
				Flush();
			}
			batch.Add(u2);
			len += u2.Length + 3;
		}
		Flush();
		return new { opened };
		void Flush()
		{
			if (batch.Count != 0)
			{
				ProcessStartInfo psi = new ProcessStartInfo(p.Exe)
				{
					UseShellExecute = false
				};
				if (p.Family == "chromium")
				{
					if (p.ProfileDir.Length > 0)
					{
						psi.ArgumentList.Add("--profile-directory=" + p.ProfileDir);
					}
					if (r.NewWindow & first)
					{
						psi.ArgumentList.Add("--new-window");
					}
				}
				else
				{
					psi.ArgumentList.Add("-P");
					psi.ArgumentList.Add(p.Name);
					if (r.NewWindow & first)
					{
						psi.ArgumentList.Add("-new-window");
					}
				}
				foreach (string u3 in batch)
				{
					psi.ArgumentList.Add(u3);
				}
				Process.Start(psi)?.Dispose();
				opened += batch.Count;
				batch.Clear();
				len = 0;
				first = false;
				Thread.Sleep(400);
			}
		}
	}

	public List<BackupEntry> History()
	{
		List<BackupEntry> list = store.ListAs<BackupEntry>("bbackup-history");
		foreach (BackupEntry e in list)
		{
			e.Exists = File.Exists(e.File);
		}
		return list.OrderByDescending((BackupEntry backupEntry) => backupEntry.CreatedAt).ToList();
	}

	public object Delete(string id, bool file)
	{
		BackupEntry e = store.GetAs<BackupEntry>("bbackup-history", id) ?? throw new ApiException("Не найдено", 404);
		List<BackupEntry> dependents = (from x in History()
			where x.Id != id && x.Exists && x.Deps.Contains(id)
			select x).ToList();
		if (file && dependents.Count > 0)
		{
			throw new ApiException($"От этого архива зависят более новые инкрементальные бэкапы ({dependents.Count}) — удалите сначала их");
		}
		if (file && File.Exists(e.File))
		{
			File.Delete(e.File);
		}
		store.Delete("bbackup-history", id);
		hub.Publish("bbackup.changed");
		return new
		{
			ok = true
		};
	}

	public object ScanFolder(FolderRequest r)
	{
		string dir = Shell.Expand(r.Path);
		if (!Directory.Exists(dir))
		{
			throw new ApiException("Папка не найдена", 404);
		}
		int added = 0;
		foreach (var (id, file) in ArchivesOf(dir))
		{
			if (store.Get("bbackup-history", id) == null)
			{
				BackupHeader h = BackupCrypto.ReadHeader(file);
				store.PutAs("bbackup-history", id, new BackupEntry
				{
					Id = id,
					File = file,
					CreatedAt = h.CreatedAt,
					Kind = h.Kind,
					BaseId = h.BaseId,
					Size = new FileInfo(file).Length,
					Note = "Найден в папке"
				});
				added++;
			}
		}
		hub.Publish("bbackup.changed");
		return new { added };
	}

	private void Prune(string dest, int keep)
	{
		List<BackupEntry> all = (from backupEntry in History()
			where backupEntry.Exists
			select backupEntry).ToList();
		List<BackupEntry> autos = (from backupEntry in all
			where backupEntry.Auto && SameDir(Path.GetDirectoryName(backupEntry.File), dest)
			orderby backupEntry.CreatedAt descending
			select backupEntry).ToList();
		HashSet<string> keepSet = (from backupEntry in autos.Take(keep)
			select backupEntry.Id).ToHashSet();
		HashSet<string> needed = new HashSet<string>(keepSet);
		foreach (BackupEntry e in all.Where((BackupEntry backupEntry) => keepSet.Contains(backupEntry.Id) || !backupEntry.Auto))
		{
			foreach (string d in e.Deps)
			{
				needed.Add(d);
			}
		}
		foreach (BackupEntry e2 in autos.Where((BackupEntry backupEntry) => !needed.Contains(backupEntry.Id)))
		{
			try
			{
				File.Delete(e2.File);
				store.Delete("bbackup-history", e2.Id);
				Log.Info("Бэкап браузеров: удалён старый архив " + e2.File);
			}
			catch (Exception ex)
			{
				Log.Info("Бэкап браузеров: не удалось удалить " + e2.File + ": " + ex.Message);
			}
		}
	}

	public BackupConfig Config()
	{
		BackupConfig c = store.GetAs<BackupConfig>("bbackup", "config") ?? new BackupConfig();
		c.HasPassword = secrets.Has("bbackup.password");
		c.NextRun = (c.Enabled ? new long?(NextSlot(c)) : ((long?)null));
		return c;
	}

	public BackupConfig SaveConfig(ConfigRequest r)
	{
		BackupConfig old = Config();
		BackupConfig c = r.Config;
		if (r.Password != null)
		{
			if (r.Password.Length > 0 && r.Password.Length < 8)
			{
				throw new ApiException("Пароль архива — минимум 8 символов");
			}
			secrets.Set("bbackup.password", (r.Password.Length > 0) ? r.Password : null);
		}
		if (c.Enabled && !secrets.Has("bbackup.password"))
		{
			throw new ApiException("Для автоматических бэкапов нужен пароль архива — он хранится под защитой Windows (DPAPI)");
		}
		c.Hour = Math.Clamp(c.Hour, 0, 23);
		c.Weekday = Math.Clamp(c.Weekday, 0, 6);
		c.Keep = Math.Clamp(c.Keep, 1, 365);
		c.FullEvery = Math.Clamp(c.FullEvery, 1, 100);
		c.Frequency = ((c.Frequency == "weekly") ? "weekly" : "daily");
		c.EnabledAt = (c.Enabled ? new long?((!old.Enabled) ? Now : (old.EnabledAt ?? Now)) : ((long?)null));
		c.LastRun = old.LastRun;
		c.LastResult = old.LastResult;
		NormCats((c.Categories.Count == 0) ? null : c.Categories);
		store.PutAs("bbackup", "config", c);
		hub.Publish("bbackup.changed");
		return Config();
	}

	public object RunScheduledNow()
	{
		BackupConfig c = Config();
		string pwd = secrets.Get("bbackup.password") ?? throw new ApiException("Сначала сохраните пароль для автоматических бэкапов");
		object r = Start(new BackupRequest(c.Profiles, c.Categories, pwd, c.Dest, c.Incremental), auto: true);
		c.LastRun = Now;
		c.LastResult = "Выполняется…";
		store.PutAs("bbackup", "config", c);
		return r;
	}

	private static long NextSlot(BackupConfig c)
	{
		DateTime now = DateTime.Now;
		DateTime slot = now.Date.AddHours(c.Hour);
		if (c.Frequency == "weekly")
		{
			slot = slot.AddDays(-((int)(slot.DayOfWeek - c.Weekday + 7) % 7));
		}
		if (slot > now)
		{
			slot = slot.AddDays((c.Frequency == "weekly") ? (-7) : (-1));
		}
		long lastSlot = new DateTimeOffset(slot).ToUnixTimeMilliseconds();
		long since = Math.Max(c.LastRun.GetValueOrDefault(), c.EnabledAt.GetValueOrDefault());
		if (since < lastSlot)
		{
			return lastSlot;
		}
		return new DateTimeOffset(slot.AddDays((!(c.Frequency == "weekly")) ? 1 : 7)).ToUnixTimeMilliseconds();
	}

	protected override async Task ExecuteAsync(CancellationToken ct)
	{
		await Task.Delay(TimeSpan.FromSeconds(45L), ct);
		while (!ct.IsCancellationRequested)
		{
			try
			{
				BackupConfig c = Config();
				if (c.Enabled && c.NextRun <= Now && !State().Running)
				{
					string pwd = secrets.Get("bbackup.password");
					if (pwd != null)
					{
						Log.Info("Бэкап браузеров: запуск по расписанию");
						c.LastRun = Now;
						c.LastResult = "Выполняется…";
						store.PutAs("bbackup", "config", c);
						Start(new BackupRequest(c.Profiles, c.Categories, pwd, c.Dest, c.Incremental), auto: true);
					}
				}
			}
			catch (Exception ex)
			{
				Log.Error("Бэкап браузеров: расписание", ex);
			}
			await Task.Delay(TimeSpan.FromMinutes(1L), ct);
		}
	}
}
