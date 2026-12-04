using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using OmniDesk.Core;

namespace OmniDesk.Services.Media;

public sealed class OsImages(EventHub hub)
{
	public sealed record Entry(string Id, string Title, string Family, string About, string? Site);

	public sealed class Job
	{
		public string Id { get; set; } = "";

		public string State { get; set; } = "resolving";

		public int Progress { get; set; }

		public long Done { get; set; }

		public long Total { get; set; }

		public double Speed { get; set; }

		public string? File { get; set; }

		public string? Version { get; set; }

		public string? Error { get; set; }

		[JsonIgnore]
		public CancellationTokenSource Cts { get; } = new CancellationTokenSource();
	}

	public static readonly List<Entry> Catalog;

	private static readonly Dictionary<string, string> Mct;

	private readonly Dictionary<string, Job> _jobs = new Dictionary<string, Job>();

	private static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "OmniDesk", "Images");

	public object State()
	{
		List<object> files = (Directory.Exists(Folder) ? ((IEnumerable<object>)(from f in Directory.EnumerateFiles(Folder, "*.iso")
			select new
			{
				path = f,
				name = Path.GetFileName(f),
				size = new FileInfo(f).Length
			})).ToList() : new List<object>());
		lock (_jobs)
		{
			return new
			{
				catalog = Catalog,
				jobs = _jobs.Values.ToList(),
				folder = Folder,
				files = files
			};
		}
	}

	private void Publish(Job j)
	{
		hub.Publish("images.job", j);
	}

	public object Start(string id)
	{
		Entry e = Catalog.FirstOrDefault((Entry x) => x.Id == id) ?? throw new ApiException("Нет такого образа", 404);
		lock (_jobs)
		{
			bool flag = _jobs.TryGetValue(id, out Job cur);
			bool flag2 = flag;
			if (flag2)
			{
				bool flag3;
				switch (cur.State)
				{
				case "resolving":
				case "downloading":
				case "verifying":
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
				return cur;
			}
			Job job = new Job
			{
				Id = id
			};
			_jobs[id] = job;
			Task.Run(() => (!(e.Family == "windows")) ? RunIso(job) : RunMct(job));
			return job;
		}
	}

	public object Cancel(string id)
	{
		lock (_jobs)
		{
			if (_jobs.TryGetValue(id, out Job j))
			{
				j.Cts.Cancel();
			}
		}
		return new
		{
			ok = true
		};
	}

	private async Task RunIso(Job job)
	{
		CancellationToken ct = job.Cts.Token;
		try
		{
			Publish(job);
			(string, string, string) tuple = await Resolve(job.Id, ct);
			var (url, sha, _) = tuple;
			string version = (job.Version = tuple.Item3);
			Directory.CreateDirectory(Folder);
			string file = (job.File = Path.Combine(Folder, Path.GetFileName(new Uri(url).LocalPath)));
			bool flag = File.Exists(file) && sha != null;
			bool flag2 = flag;
			if (flag2)
			{
				flag2 = await Sha256(file, job, ct) == sha;
			}
			if (flag2)
			{
				job.State = "done";
				job.Progress = 100;
				Publish(job);
				return;
			}
			string part = file + ".part";
			job.State = "downloading";
			Publish(job);
			await Download(url, part, job, ct);
			job.State = "verifying";
			job.Progress = 0;
			Publish(job);
			if (sha != null && !string.Equals(await Sha256(part, job, ct), sha, StringComparison.OrdinalIgnoreCase))
			{
				File.Delete(part);
				throw new ApiException("Контрольная сумма не совпала — файл повреждён при загрузке и удалён. Попробуйте ещё раз.");
			}
			File.Move(part, file, overwrite: true);
			job.State = "done";
			job.Progress = 100;
			Log.Info($"Образы: скачан {Path.GetFileName(file)} ({version}), SHA-256 совпала");
		}
		catch (OperationCanceledException)
		{
			job.State = "canceled";
		}
		catch (Exception ex2)
		{
			job.State = "error";
			job.Error = ((ex2 is ApiException) ? ex2.Message : ("Не удалось скачать: " + ex2.Message));
			Log.Info("Образы: " + job.Id + ": " + ex2.Message);
		}
		Publish(job);
	}

	private static async Task<(string Url, string? Sha, string Version)> Resolve(string id, CancellationToken ct)
	{
		switch (id)
		{
		case "ubuntu":
			return await FromSums("https://releases.ubuntu.com/24.04/", "SHA256SUMS", "ubuntu-(24\\.04(?:\\.\\d+)?)-desktop-amd64\\.iso", ct);
		case "kubuntu":
			return await FromSums("https://cdimage.ubuntu.com/kubuntu/releases/24.04/release/", "SHA256SUMS", "kubuntu-(24\\.04(?:\\.\\d+)?)-desktop-amd64\\.iso", ct);
		case "debian":
			return await FromSums("https://cdimage.debian.org/debian-cd/current-live/amd64/iso-hybrid/", "SHA256SUMS", "debian-live-([\\d.]+)-amd64-gnome\\.iso", ct);
		case "arch":
			return await FromSums("https://geo.mirror.pkgbuild.com/iso/latest/", "sha256sums.txt", "archlinux-(\\d{4}\\.\\d{2}\\.\\d{2})-x86_64\\.iso", ct);
		case "opensuse":
		{
			Match m = Regex.Match(await Text("https://download.opensuse.org/tumbleweed/iso/openSUSE-Tumbleweed-DVD-x86_64-Current.iso.sha256", ct), "([0-9a-f]{64})\\s+(openSUSE-Tumbleweed-DVD-x86_64-(Snapshot\\d+)-Media\\.iso)");
			if (!m.Success)
			{
				throw new ApiException("openSUSE: не нашёл текущий образ");
			}
			return (Url: "https://download.opensuse.org/tumbleweed/iso/" + m.Groups[2].Value, Sha: m.Groups[1].Value, Version: m.Groups[3].Value);
		}
		case "mint":
		{
			string ver = (from match in Regex.Matches(await Text("https://mirrors.edge.kernel.org/linuxmint/stable/", ct), "href=\"(\\d+(?:\\.\\d+)?)/\"")
				select match.Groups[1].Value into v
				orderby (!Version.TryParse(v.Contains('.') ? v : (v + ".0"), out Version result)) ? new Version(0, 0) : result descending
				select v).FirstOrDefault() ?? throw new ApiException("Linux Mint: не нашёл версию");
			return await FromSums("https://mirrors.edge.kernel.org/linuxmint/stable/" + ver + "/", "sha256sum.txt", "linuxmint-(" + Regex.Escape(ver) + ")-cinnamon-64bit\\.iso", ct);
		}
		case "fedora":
		{
			JsonObject best = (from o in (((await Http.GetJson("https://fedoraproject.org/releases.json", ct)) as JsonArray) ?? new JsonArray()).OfType<JsonObject>()
				where o.Str("variant") == "Workstation" && o.Str("arch") == "x86_64" && (o.Str("link") ?? "").EndsWith(".iso") && int.TryParse(o.Str("version"), out var _)
				orderby int.Parse(o.Str("version")) descending
				select o).FirstOrDefault() ?? throw new ApiException("Fedora: не нашёл образ Workstation");
			return (Url: best.Str("link"), Sha: best.Str("sha256"), Version: best.Str("version"));
		}
		default:
			throw new ApiException("Нет такого образа", 404);
		}
	}

	private static async Task<(string, string?, string)> FromSums(string dir, string sums, string pattern, CancellationToken ct)
	{
		(string, string, Match) best = (from m in Regex.Matches(await Text(dir + sums, ct), "^([0-9a-f]{64})\\s+\\*?(\\S+)$", RegexOptions.Multiline)
			select (Sha: m.Groups[1].Value, File: m.Groups[2].Value, V: Regex.Match(m.Groups[2].Value, "^" + pattern + "$")) into x
			where x.V.Success
			select x).OrderByDescending(((string Sha, string File, Match V) x) => x.V.Groups[1].Value, Comparer<string>.Create(CompareVersions)).FirstOrDefault();
		if (best.Item2 == null)
		{
			throw new ApiException("Не нашёл образ в списке контрольных сумм");
		}
		return (dir + best.Item2, best.Item1, best.Item3.Groups[1].Value);
	}

	private static int CompareVersions(string a, string b)
	{
		string[] pa = a.Split('.');
		string[] pb = b.Split('.');
		for (int i = 0; i < Math.Max(pa.Length, pb.Length); i++)
		{
			int x = ((i < pa.Length && int.TryParse(pa[i], out var xa)) ? xa : 0);
			int y = ((i < pb.Length && int.TryParse(pb[i], out var yb)) ? yb : 0);
			if (x != y)
			{
				return x.CompareTo(y);
			}
		}
		return 0;
	}

	private static async Task<string> Text(string url, CancellationToken ct)
	{
		return await Http.Client.GetStringAsync(url, ct);
	}

	private async Task Download(string url, string part, Job job, CancellationToken ct)
	{
		long have = (File.Exists(part) ? new FileInfo(part).Length : 0);
		using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, url);
		if (have > 0)
		{
			req.Headers.Range = new RangeHeaderValue(have, null);
		}
		using HttpResponseMessage res = await Http.Streaming.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
		res.EnsureSuccessStatusCode();
		if (res.StatusCode != HttpStatusCode.PartialContent)
		{
			have = 0L;
		}
		job.Total = have + res.Content.Headers.ContentLength.GetValueOrDefault();
		job.Done = have;
		await using Stream src = await res.Content.ReadAsStreamAsync(ct);
		await using FileStream dst = new FileStream(part, (have > 0) ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None, 1048576);
		byte[] buf = new byte[1048576];
		long got = have;
		long lastBytes = have;
		Stopwatch sw = Stopwatch.StartNew();
		long lastTick = 0L;
		while (true)
		{
			int num;
			int n = (num = await src.ReadAsync(buf, ct));
			if (num <= 0)
			{
				break;
			}
			await dst.WriteAsync(buf.AsMemory(0, n), ct);
			got += n;
			if (sw.ElapsedMilliseconds - lastTick >= 700)
			{
				job.Speed = (double)(got - lastBytes) / ((double)(sw.ElapsedMilliseconds - lastTick) / 1000.0);
				lastBytes = got;
				lastTick = sw.ElapsedMilliseconds;
				job.Done = got;
				job.Progress = (int)((job.Total > 0) ? (got * 100 / job.Total) : 0);
				Publish(job);
			}
		}
		job.Done = got;
	}

	private async Task<string> Sha256(string file, Job job, CancellationToken ct)
	{
		string result;
		await using (FileStream fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, 1048576))
		{
			using SHA256 sha = SHA256.Create();
			byte[] buf = new byte[1048576];
			long done = 0L;
			long total = fs.Length;
			Stopwatch sw = Stopwatch.StartNew();
			int n;
			while ((n = await fs.ReadAsync(buf, ct)) > 0)
			{
				sha.TransformBlock(buf, 0, n, null, 0);
				done += n;
				if (sw.ElapsedMilliseconds > 700)
				{
					sw.Restart();
					job.Progress = (int)(done * 100 / Math.Max(1L, total));
					Publish(job);
				}
			}
			sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
			result = Convert.ToHexString(sha.Hash).ToLowerInvariant();
		}
		return result;
	}

	private async Task RunMct(Job job)
	{
		CancellationToken ct = job.Cts.Token;
		try
		{
			Publish(job);
			Directory.CreateDirectory(Folder);
			string file = (job.File = Path.Combine(Folder, (job.Id == "win11") ? "MediaCreationTool_Win11.exe" : "MediaCreationTool_Win10.exe"));
			job.State = "downloading";
			Publish(job);
			if (File.Exists(file))
			{
				File.Delete(file);
			}
			await Download(Mct[job.Id], file, job, ct);
			if (!Authenticode.SignedBy(file, "CN=Microsoft Corporation,"))
			{
				File.Delete(file);
				throw new ApiException("Программа Microsoft не прошла проверку подписи — не запускаю");
			}
			Process.Start(new ProcessStartInfo(file)
			{
				UseShellExecute = true,
				WorkingDirectory = Folder
			});
			job.State = "launched";
			job.Progress = 100;
		}
		catch (OperationCanceledException)
		{
			job.State = "canceled";
		}
		catch (Exception ex2)
		{
			job.State = "error";
			job.Error = ((ex2 is ApiException) ? ex2.Message : ("Не удалось скачать программу Microsoft: " + ex2.Message));
		}
		Publish(job);
	}

	static OsImages()
	{
		int num = 9;
		List<Entry> list = new List<Entry>(num);
		CollectionsMarshal.SetCount(list, num);
		Span<Entry> span = CollectionsMarshal.AsSpan(list);
		int num2 = 0;
		span[num2] = new Entry("win11", "Windows 11 (Домашняя, Pro и др.)", "windows", "Официальная программа Microsoft создаёт флешку или ISO. Домашняя, Pro и другие редакции — в одном образе, выбор при установке или по ключу.", "https://www.microsoft.com/software-download/windows11");
		num2++;
		span[num2] = new Entry("win10", "Windows 10 (Домашняя, Pro и др.)", "windows", "Официальная программа Microsoft создаёт флешку или ISO. Домашняя, Pro и другие редакции — в одном образе, выбор при установке или по ключу.", "https://www.microsoft.com/software-download/windows10");
		num2++;
		span[num2] = new Entry("ubuntu", "Ubuntu 24.04 LTS", "linux", "Самый популярный Linux: простой, поддержка до 2029 года.", "https://ubuntu.com/download/desktop");
		num2++;
		span[num2] = new Entry("mint", "Linux Mint (Cinnamon)", "linux", "Похож на Windows — лучший выбор для перехода с неё.", "https://linuxmint.com/download.php");
		num2++;
		span[num2] = new Entry("kubuntu", "Kubuntu 24.04 LTS", "linux", "Ubuntu с оболочкой KDE Plasma — гибкая настройка.", "https://kubuntu.org/getkubuntu/");
		num2++;
		span[num2] = new Entry("fedora", "Fedora Workstation", "linux", "Свежие версии программ, чистый GNOME.", "https://fedoraproject.org/workstation/download");
		num2++;
		span[num2] = new Entry("debian", "Debian (GNOME, live)", "linux", "Очень стабильная система — основа Ubuntu и Mint.", "https://www.debian.org/CD/live/");
		num2++;
		span[num2] = new Entry("opensuse", "openSUSE Tumbleweed", "linux", "Постоянно обновляемый дистрибутив с удобной настройкой YaST.", "https://get.opensuse.org/tumbleweed/");
		num2++;
		span[num2] = new Entry("arch", "Arch Linux", "linux", "Для опытных: собирается вручную из минимальной установки.", "https://archlinux.org/download/");
		Catalog = list;
		Mct = new Dictionary<string, string>
		{
			["win11"] = "https://go.microsoft.com/fwlink/?linkid=2156295",
			["win10"] = "https://go.microsoft.com/fwlink/?LinkId=691209"
		};
	}
}
