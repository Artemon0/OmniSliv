using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using MediaDevices;
using Microsoft.Extensions.Hosting;
using OmniDesk.Core;
using OmniDesk.Linux;

namespace OmniDesk.Services;

public sealed class UsbService(EventHub hub, SettingsService settings, AppPaths paths) : IHostedService, IDisposable
{
	public sealed record Storage(string Id, string Name, string Root, long Total, long Free);

	public sealed record UsbDevice(string Id, string Kind, string Transport, string Name, string? Manufacturer, string? Model, int? Battery, List<Storage> Storages, string? Hint);

	public sealed record Entry(string Name, string Path, bool IsDir, long Size, long? Modified);

	public sealed record TransferBody(string Device, List<string> Sources, string Dest, string? Conflict = null);

	public sealed record ImportBody(string Device, string? Dest = null, bool Videos = true, bool Screenshots = true);

	private sealed class Mtp
	{
		public required MediaDevice Dev;

		public readonly SemaphoreSlim Gate = new SemaphoreSlim(1, 1);
	}

	public sealed class Job
	{
		internal readonly CancellationTokenSource Cts = new CancellationTokenSource();

		internal long LastPublish;

		public string Id { get; init; } = DocStore.NewId();

		public required string Kind { get; init; }

		public required string Device { get; init; }

		public required string DeviceName { get; init; }

		public string State { get; set; } = "running";

		public int Files { get; set; }

		public int TotalFiles { get; set; }

		public int Skipped { get; set; }

		public long Bytes { get; set; }

		public long TotalBytes { get; set; }

		public string? Current { get; set; }

		public string? Error { get; set; }

		public string? Dest { get; set; }

		public long StartedAt { get; init; } = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

		public long? EndedAt { get; set; }

		public List<string> Failed { get; } = new List<string>();
	}

	private sealed class ProgressStream(Stream inner, Action<int> progress, CancellationToken ct) : Stream
	{
		public override bool CanRead => inner.CanRead;

		public override bool CanSeek => inner.CanSeek;

		public override bool CanWrite => inner.CanWrite;

		public override long Length => inner.Length;

		public override long Position
		{
			get
			{
				return inner.Position;
			}
			set
			{
				inner.Position = value;
			}
		}

		public override void Flush()
		{
			inner.Flush();
		}

		public override long Seek(long offset, SeekOrigin origin)
		{
			return inner.Seek(offset, origin);
		}

		public override void SetLength(long value)
		{
			inner.SetLength(value);
		}

		public override int Read(byte[] buffer, int offset, int count)
		{
			ct.ThrowIfCancellationRequested();
			int n = inner.Read(buffer, offset, count);
			if (n > 0)
			{
				progress(n);
			}
			return n;
		}

		public override void Write(byte[] buffer, int offset, int count)
		{
			ct.ThrowIfCancellationRequested();
			inner.Write(buffer, offset, count);
			progress(count);
		}

		public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default(CancellationToken))
		{
			ct.ThrowIfCancellationRequested();
			int n = await inner.ReadAsync(buffer, token);
			if (n > 0)
			{
				progress(n);
			}
			return n;
		}

		public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken token = default(CancellationToken))
		{
			ct.ThrowIfCancellationRequested();
			await inner.WriteAsync(buffer, token);
			progress(buffer.Length);
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				inner.Dispose();
			}
			base.Dispose(disposing);
		}
	}

	private readonly ConcurrentDictionary<string, Mtp> _mtp = new ConcurrentDictionary<string, Mtp>();

	private readonly ConcurrentDictionary<string, Job> _jobs = new ConcurrentDictionary<string, Job>();

	private ManagementEventWatcher? _watcher;

	private Timer? _linuxPoll;

	private Timer? _debounce;

	private HashSet<string> _known = new HashSet<string>();

	private bool _primed;

	public bool Busy => _jobs.Values.Any((Job j) => j.State == "running");

	public async Task<List<UsbDevice>> Devices()
	{
		return await Task.Run(() =>
		{
			List<UsbDevice> list = new List<UsbDevice>();
			try
			{
				list.AddRange(MtpDevices());
			}
			catch (Exception ex)
			{
				Log.Error("MTP: список устройств", ex);
			}
			try
			{
				list.AddRange(DriveDevices());
			}
			catch (Exception ex2)
			{
				Log.Error("USB-накопители", ex2);
			}
			return list;
		});
	}

	private IEnumerable<UsbDevice> MtpDevices()
	{
		if (!OperatingSystem.IsWindows()) yield break;
		HashSet<string> seen = new HashSet<string>();
		IEnumerable<MediaDevice> devices;
		try
		{
			devices = (MediaDeviceManager.Instance.GetDevices() ?? Array.Empty<MediaDevice>()).ToList();
		}
		catch (Exception ex)
		{
			Log.Error("WPD", ex);
			yield break;
		}
		foreach (MediaDevice d in devices)
		{
			string id = "mtp:" + d.DeviceId;
			seen.Add(id);
			UsbDevice info = null;
			try
			{
				Mtp m = _mtp.GetOrAdd(id, (string _) => new Mtp
				{
					Dev = d
				});
				m.Gate.Wait();
				try
				{
					if (!m.Dev.IsConnected)
					{
						m.Dev.Connect();
					}
					List<Storage> storages = new List<Storage>();
					foreach (MediaDriveInfo dr in m.Dev.GetDrives() ?? Array.Empty<MediaDriveInfo>())
					{
						string root = dr.RootDirectory?.FullName ?? ("\\" + dr.Name);
						storages.Add(new Storage(root, string.IsNullOrWhiteSpace(dr.VolumeLabel) ? (dr.Name ?? root.Trim('\\')) : dr.VolumeLabel, root, SafeLong(() => dr.TotalSize), SafeLong(() => dr.AvailableFreeSpace)));
					}
					if (storages.Count == 0)
					{
						foreach (string e in SafeEnum(() => m.Dev.GetDirectories("\\")))
						{
							storages.Add(new Storage(e, e.Trim('\\'), e, 0L, 0L));
						}
					}
					string name = First(m.Dev.FriendlyName, m.Dev.Description, m.Dev.Model, "Устройство");
					int? power = SafeInt(() => m.Dev.PowerLevel);
					string kind = KindOf(m.Dev);
					string transport = Transport(m.Dev);
					string? manufacturer = m.Dev.Manufacturer;
					string? model = m.Dev.Model;
					int? battery;
					switch (power)
					{
					default:
						battery = null;
						break;
					case 1:
					case 2:
					case 3:
					case 4:
					case 5:
					case 6:
					case 7:
					case 8:
					case 9:
					case 10:
					case 11:
					case 12:
					case 13:
					case 14:
					case 15:
					case 16:
					case 17:
					case 18:
					case 19:
					case 20:
					case 21:
					case 22:
					case 23:
					case 24:
					case 25:
					case 26:
					case 27:
					case 28:
					case 29:
					case 30:
					case 31:
					case 32:
					case 33:
					case 34:
					case 35:
					case 36:
					case 37:
					case 38:
					case 39:
					case 40:
					case 41:
					case 42:
					case 43:
					case 44:
					case 45:
					case 46:
					case 47:
					case 48:
					case 49:
					case 50:
					case 51:
					case 52:
					case 53:
					case 54:
					case 55:
					case 56:
					case 57:
					case 58:
					case 59:
					case 60:
					case 61:
					case 62:
					case 63:
					case 64:
					case 65:
					case 66:
					case 67:
					case 68:
					case 69:
					case 70:
					case 71:
					case 72:
					case 73:
					case 74:
					case 75:
					case 76:
					case 77:
					case 78:
					case 79:
					case 80:
					case 81:
					case 82:
					case 83:
					case 84:
					case 85:
					case 86:
					case 87:
					case 88:
					case 89:
					case 90:
					case 91:
					case 92:
					case 93:
					case 94:
					case 95:
					case 96:
					case 97:
					case 98:
					case 99:
					case 100:
						battery = power;
						break;
					}
					info = new UsbDevice(id, kind, transport, name, manufacturer, model, battery, storages, (storages.Count == 0) ? "Разблокируйте устройство и выберите на нём «Передача файлов» (на Quest — «Разрешить доступ к данным»)" : null);
				}
				finally
				{
					m.Gate.Release();
				}
			}
			catch (Exception ex2)
			{
				Log.Error("MTP " + d.FriendlyName, ex2);
				info = new UsbDevice(id, "phone", "USB", First(d.FriendlyName, d.Description, "Устройство"), null, null, null, new List<Storage>(), "Устройство не отвечает: разблокируйте его и разрешите доступ к файлам. Если не помогло — переподключите кабель.");
				if (_mtp.TryRemove(id, out Mtp bad))
				{
					try
					{
						bad.Dev.Dispose();
					}
					catch
					{
					}
				}
			}
			if (info != null)
			{
				yield return info;
			}
		}
		foreach (string gone in _mtp.Keys.Where((string k) => !seen.Contains(k)).ToList())
		{
			if (_mtp.TryRemove(gone, out Mtp m2))
			{
				try
				{
					m2.Dev.Dispose();
				}
				catch
				{
				}
			}
		}
	}

	private static string Transport(MediaDevice d)
	{
		try
		{
			return d.Transport switch
			{
				DeviceTransport.IP => "Wi-Fi", 
				DeviceTransport.Bluetooth => "Bluetooth", 
				_ => "USB", 
			};
		}
		catch
		{
			return "USB";
		}
	}

	private static string KindOf(MediaDevice d)
	{
		string text = $"{d.FriendlyName} {d.Description} {d.Manufacturer} {d.Model}".ToLowerInvariant();
		if (Regex.IsMatch(text, "quest|oculus|meta|pico|vive|vision pro|\\bvr\\b"))
		{
			return "vr";
		}
		if (Regex.IsMatch(text, "\\btv\\b|bravia|android tv|google tv|shield|fire tv|mi box|телевизор"))
		{
			return "tv";
		}
		if (Regex.IsMatch(text, "kindle|pocketbook|kobo|onyx|boox|e-?reader|книга"))
		{
			return "ebook";
		}
		if (Regex.IsMatch(text, "\\btab\\b|tablet|ipad|\\bpad\\b|mediapad|matepad|планшет|galaxy tab"))
		{
			return "tablet";
		}
		try
		{
			return d.DeviceType switch
			{
				DeviceType.Camera => "camera", 
				DeviceType.MediaPlayer => "player", 
				DeviceType.Video => "camera", 
				_ => "phone", 
			};
		}
		catch
		{
			return "phone";
		}
	}

	private static string First(params string?[] v)
	{
		return v.FirstOrDefault((string x) => !string.IsNullOrWhiteSpace(x))?.Trim() ?? "";
	}

	private static long SafeLong(Func<long> f)
	{
		try
		{
			return f();
		}
		catch
		{
			return 0L;
		}
	}

	private static int? SafeInt(Func<uint?> f)
	{
		try
		{
			uint? num = f();
			int? result;
			if (num.HasValue)
			{
				uint v = num.GetValueOrDefault();
				result = (int)v;
			}
			else
			{
				result = null;
			}
			return result;
		}
		catch
		{
			return null;
		}
	}

	private static IEnumerable<string> SafeEnum(Func<IEnumerable<string>> f)
	{
		try
		{
			return f().ToList();
		}
		catch
		{
			return Array.Empty<string>();
		}
	}

	private IEnumerable<UsbDevice> DriveDevices()
	{
		if (!OperatingSystem.IsWindows())
		{
			foreach (UsbDevice item in LinuxUsb.Devices())
			{
				yield return item;
			}
			yield break;
		}
		Dictionary<string, string?> usb = UsbDiskLetters();
		string[] array = (Environment.GetEnvironmentVariable("OMNI_USB_EXTRA") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		foreach (string extra in array)
		{
			usb.TryAdd(extra.EndsWith('\\') ? extra : (extra + "\\"), "Тестовый накопитель");
		}
		string system = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
		DriveInfo[] drives = DriveInfo.GetDrives();
		foreach (DriveInfo d in drives)
		{
			if (string.Equals(d.Name, system, StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			bool isUsb = usb.TryGetValue(d.Name, out string model);
			if (d.DriveType != DriveType.Removable && !isUsb)
			{
				continue;
			}
			if (!d.IsReady)
			{
				yield return new UsbDevice("drive:" + d.Name, "card", "USB", "Пустой слот (" + d.Name.TrimEnd('\\') + ")", null, model, null, new List<Storage>(), "Вставьте карту памяти или диск");
				continue;
			}
			string label;
			if (string.IsNullOrWhiteSpace(d.VolumeLabel))
			{
				label = ((d.DriveType == DriveType.Removable) ? "USB-накопитель" : "Внешний диск");
			}
			else
			{
				label = d.VolumeLabel;
			}
			string low = (model ?? "").ToLowerInvariant() + " " + label.ToLowerInvariant();
			string kind;
			if (low.Contains("kindle") || low.Contains("pocketbook") || low.Contains("kobo"))
			{
				kind = "ebook";
			}
			else if ((low.Contains("sd") && low.Contains("card")) || low.Contains("reader"))
			{
				kind = "card";
			}
			else
			{
				kind = ((d.DriveType == DriveType.Removable) ? "flash" : "disk");
			}
			long total = 0L;
			long free = 0L;
			try
			{
				total = d.TotalSize;
				free = d.AvailableFreeSpace;
			}
			catch
			{
			}
			string id = "drive:" + d.Name;
			string name = label + " (" + d.Name.TrimEnd('\\') + ")";
			string model2 = model;
			int num = 1;
			List<Storage> list = new List<Storage>(num);
			CollectionsMarshal.SetCount(list, num);
			Span<Storage> span = CollectionsMarshal.AsSpan(list);
			int index = 0;
			span[index] = new Storage(d.Name, label + " · " + d.DriveFormat, d.Name, total, free);
			yield return new UsbDevice(id, kind, "USB", name, null, model2, null, list, null);
		}
	}

	private static Dictionary<string, string?> UsbDiskLetters()
	{
		Dictionary<string, string> res = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		try
		{
			using ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT DeviceID, InterfaceType, PNPDeviceID, Model FROM Win32_DiskDrive");
			foreach (ManagementObject disk in s.Get())
			{
				using (disk)
				{
					string iface = (disk["InterfaceType"] as string) ?? "";
					string pnp = (disk["PNPDeviceID"] as string) ?? "";
					if (!iface.Equals("USB", StringComparison.OrdinalIgnoreCase) && !pnp.StartsWith("USBSTOR", StringComparison.OrdinalIgnoreCase) && !pnp.Contains("UASPSTOR", StringComparison.OrdinalIgnoreCase))
					{
						continue;
					}
					foreach (ManagementObject part in disk.GetRelated("Win32_DiskPartition"))
					{
						using (part)
						{
							foreach (ManagementObject ld in part.GetRelated("Win32_LogicalDisk"))
							{
								using (ld)
								{
									res[(ld["DeviceID"] as string) + "\\"] = disk["Model"] as string;
								}
							}
						}
					}
				}
			}
		}
		catch (Exception ex)
		{
			Log.Error("WMI: USB-диски", ex);
		}
		return res;
	}

	public async Task<List<Entry>> List(string device, string path)
	{
		return await Task.Run(async () =>
		{
			if (IsDrive(device, out string root))
			{
				string full = DrivePath(root, path);
				DirectoryInfo dir = new DirectoryInfo(full);
				if (!dir.Exists)
				{
					throw new ApiException("Папка не найдена", 404);
				}
				return (from e in dir.EnumerateFileSystemInfos("*", new System.IO.EnumerationOptions
					{
						IgnoreInaccessible = true,
						AttributesToSkip = FileAttributes.System
					})
					select new Entry(e.Name, e.FullName, e is DirectoryInfo, (e is FileInfo fileInfo) ? fileInfo.Length : 0, new DateTimeOffset(e.LastWriteTimeUtc).ToUnixTimeMilliseconds()) into e
					orderby e.IsDir descending
					select e).ThenBy((Entry e) => e.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
			}
			Mtp m = await Mtp_(device);
			await m.Gate.WaitAsync();
			try
			{
				MediaDirectoryInfo d = m.Dev.GetDirectoryInfo(string.IsNullOrEmpty(path) ? "\\" : path);
				return (from e in d.EnumerateFileSystemInfos().Select((MediaFileSystemInfo e) =>
					{
						bool flag = e is MediaDirectoryInfo || e.Attributes.HasFlag(MediaFileAttributes.Directory);
						string name = e.Name;
						string fullName = e.FullName;
						bool isDir = flag;
						ulong size = (flag ? 0 : e.Length);
						DateTime? lastWriteTime = e.LastWriteTime;
						long? modified;
						if (lastWriteTime.HasValue)
						{
							DateTime valueOrDefault = lastWriteTime.GetValueOrDefault();
							modified = new DateTimeOffset(valueOrDefault).ToUnixTimeMilliseconds();
						}
						else
						{
							modified = null;
						}
						return new Entry(name, fullName, isDir, (long)size, modified);
					})
					orderby e.IsDir descending
					select e).ThenBy((Entry e) => e.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
			}
			catch (Exception ex) when (!(ex is ApiException))
			{
				throw new ApiException("Не удалось открыть папку: " + ex.Message);
			}
			finally
			{
				m.Gate.Release();
			}
		});
	}

	public async Task<byte[]?> Thumb(string device, string path)
	{
		if (IsDrive(device, out string _))
		{
			return null;
		}
		Mtp m = await Mtp_(device);
		await m.Gate.WaitAsync();
		try
		{
			MemoryStream ms = new MemoryStream();
			try
			{
				await Task.Run(() =>
				{
					m.Dev.DownloadThumbnail(path, ms);
				});
				return (ms.Length > 0) ? ms.ToArray() : null;
			}
			finally
			{
				if (ms != null)
				{
					((IDisposable)ms).Dispose();
				}
			}
		}
		catch
		{
			return null;
		}
		finally
		{
			m.Gate.Release();
		}
	}

	public async Task<object> Mkdir(string device, string path, string name)
	{
		CheckName(name);
		if (IsDrive(device, out string root))
		{
			Directory.CreateDirectory(Path.Combine(DrivePath(root, path), name));
			return new
			{
				ok = true
			};
		}
		await OnMtp(device, (MediaDevice d) =>
		{
			d.CreateDirectory(Join(path, name));
		});
		return new
		{
			ok = true
		};
	}

	public async Task<object> Rename(string device, string path, string newName)
	{
		CheckName(newName);
		if (IsDrive(device, out string root))
		{
			string full = DrivePath(root, path);
			string dest = Path.Combine(Path.GetDirectoryName(full), newName);
			if (Directory.Exists(full))
			{
				Directory.Move(full, dest);
			}
			else
			{
				File.Move(full, dest);
			}
			return new
			{
				ok = true
			};
		}
		await OnMtp(device, (MediaDevice d) =>
		{
			d.Rename(path, newName);
		});
		return new
		{
			ok = true
		};
	}

	public async Task<object> Delete(string device, List<string> items)
	{
		if (IsDrive(device, out string root))
		{
			foreach (string p in items)
			{
				string full = DrivePath(root, p);
				if (Directory.Exists(full))
				{
					Directory.Delete(full, recursive: true);
				}
				else
				{
					File.Delete(full);
				}
			}
			return new
			{
				ok = true
			};
		}
		await OnMtp(device, (MediaDevice d) =>
		{
			foreach (string current in items)
			{
				if (d.DirectoryExists(current))
				{
					d.DeleteDirectory(current, recursive: true);
				}
				else
				{
					d.DeleteFile(current);
				}
			}
		});
		return new
		{
			ok = true
		};
	}

	public async Task<object> Eject(string device)
	{
		if (!IsDrive(device, out string root))
		{
			throw new ApiException("Телефон и планшет можно просто отключить — извлекать их не нужно");
		}
		if (!OperatingSystem.IsWindows())
		{
			bool ok = await Task.Run(() => LinuxUsb.Eject(root));
			Changed();
			return new { ok };
		}
		TaskCompletionSource<bool> tcs = new TaskCompletionSource<bool>();
		Thread t = new Thread(() =>
		{
			try
			{
				Type typeFromProgID = Type.GetTypeFromProgID("Shell.Application");
				dynamic val = Activator.CreateInstance(typeFromProgID);
				dynamic val2 = val.NameSpace(17).ParseName(root.TrimEnd('\\'));
				val2.InvokeVerb("Eject");
				tcs.TrySetResult(result: true);
			}
			catch (Exception exception)
			{
				tcs.TrySetException(exception);
			}
		});
		t.SetApartmentState(ApartmentState.STA);
		t.Start();
		await tcs.Task;
		for (int i = 0; i < 20; i++)
		{
			if (!new DriveInfo(root).IsReady)
			{
				break;
			}
			await Task.Delay(250);
		}
		Changed();
		return new
		{
			ok = !new DriveInfo(root).IsReady
		};
	}

	public object Jobs()
	{
		return _jobs.Values.OrderByDescending((Job j) => j.StartedAt).Take(20).ToList();
	}

	public object Cancel(string id)
	{
		if (_jobs.TryGetValue(id, out Job j))
		{
			j.Cts.Cancel();
		}
		return Jobs();
	}

	private void Publish(Job j, bool force = false)
	{
		long now = Environment.TickCount64;
		if (force || now - j.LastPublish >= 250)
		{
			j.LastPublish = now;
			hub.Publish("usb.job", j);
		}
	}

	private Job NewJob(string kind, string device, string deviceName, string? dest)
	{
		Job j = new Job
		{
			Kind = kind,
			Device = device,
			DeviceName = deviceName,
			Dest = dest
		};
		_jobs[j.Id] = j;
		foreach (Job old in (from x in _jobs.Values
			where x.State != "running"
			orderby x.StartedAt descending
			select x).Skip(30).ToList())
		{
			_jobs.TryRemove(old.Id, out Job _);
		}
		return j;
	}

	private void Finish(Job j, Exception? ex)
	{
		Job job = j;
		string state;
		if (ex is OperationCanceledException)
		{
			state = "canceled";
		}
		else
		{
			state = ((ex != null) ? "error" : "done");
		}
		job.State = state;
		j.Error = ((ex is OperationCanceledException) ? null : ex?.Message);
		j.Current = null;
		j.EndedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
		Publish(j, force: true);
		if (j.State == "done")
		{
			string what;
			if (j.Kind == "upload")
			{
				what = "на " + j.DeviceName;
			}
			else
			{
				what = ((j.Kind == "import") ? ("с " + j.DeviceName + " в " + j.Dest) : ("с " + j.DeviceName));
			}
			hub.Notify((j.Kind == "import") ? "Импорт завершён" : "Передача завершена", $"{j.Files} файл(ов) {what}{((j.Skipped > 0) ? $", пропущено: {j.Skipped}" : "")}{((j.Failed.Count > 0) ? $", ошибок: {j.Failed.Count}" : "")}", "usb", (j.Failed.Count > 0) ? "warning" : "success", (j.Kind != "upload" && j.Dest != null) ? new
			{
				sharePath = j.Dest
			} : null);
		}
		else if (j.State == "error")
		{
			hub.Notify("Передача прервалась", j.Error ?? "", "usb", "error");
		}
	}

	private async Task<string> NameOf(string device)
	{
		return (await Devices()).FirstOrDefault((UsbDevice d) => d.Id == device)?.Name ?? device;
	}

	public async Task<Job> Upload(TransferBody b)
	{
		List<string> sources = b.Sources.Select(FileSystemService.CheckPath).ToList();
		string device = b.Device;
		Job j = NewJob("upload", device, await NameOf(b.Device), b.Dest);
		List<(string Local, string Remote, long Size)> plan = new List<(string, string, long)>();
		List<string> dirs = new List<string>();
		foreach (string src in sources)
		{
			if (File.Exists(src))
			{
				plan.Add((src, Join(b.Dest, Path.GetFileName(src)), new FileInfo(src).Length));
			}
			else
			{
				if (!Directory.Exists(src))
				{
					continue;
				}
				string baseRemote = Join(b.Dest, Path.GetFileName(src.TrimEnd('\\')));
				dirs.Add(baseRemote);
				foreach (string d in Directory.EnumerateDirectories(src, "*", new System.IO.EnumerationOptions
				{
					RecurseSubdirectories = true,
					IgnoreInaccessible = true
				}))
				{
					dirs.Add(Join(baseRemote, Path.GetRelativePath(src, d)));
				}
				foreach (string f in Directory.EnumerateFiles(src, "*", new System.IO.EnumerationOptions
				{
					RecurseSubdirectories = true,
					IgnoreInaccessible = true
				}))
				{
					plan.Add((f, Join(baseRemote, Path.GetRelativePath(src, f)), new FileInfo(f).Length));
				}
			}
		}
		j.TotalFiles = plan.Count;
		j.TotalBytes = plan.Sum(((string Local, string Remote, long Size) p) => p.Size);
		Publish(j, force: true);
		Task.Run(async () =>
		{
			Exception err = null;
			try
			{
				CheckSpace(b.Device, b.Dest, j.TotalBytes);
				foreach (string d2 in dirs)
				{
					await EnsureDir(b.Device, d2);
				}
				foreach (var (local, remote, size) in plan)
				{
					j.Cts.Token.ThrowIfCancellationRequested();
					j.Current = Path.GetFileName(local);
					Publish(j);
					try
					{
						string target = await Resolve(b.Device, remote, b.Conflict ?? "rename", size);
						if (target == null)
						{
							j.Skipped++;
							j.Bytes += size;
						}
						else
						{
							await using FileStream fs = new FileStream(local, FileMode.Open, FileAccess.Read, FileShare.Read, 1048576);
							await using ProgressStream ps = new ProgressStream(fs, (int n) =>
							{
								j.Bytes += n;
								Publish(j);
							}, j.Cts.Token);
							await WriteToDevice(b.Device, target, ps);
							j.Files++;
						}
					}
					catch (OperationCanceledException)
					{
						throw;
					}
					catch (Exception ex2)
					{
						j.Failed.Add(Path.GetFileName(local) + ": " + ex2.Message);
						Log.Error("USB: загрузка " + local, ex2);
					}
				}
			}
			catch (Exception ex3)
			{
				err = ex3;
			}
			Finish(j, err);
		});
		return j;
	}

	public async Task<Job> Download(TransferBody b)
	{
		string dest = FileSystemService.CheckPath(b.Dest);
		Directory.CreateDirectory(dest);
		string device = b.Device;
		Job j = NewJob("download", device, await NameOf(b.Device), dest);
		Publish(j, force: true);
		Task.Run(async () =>
		{
			Exception err = null;
			try
			{
				List<(string Remote, string Local, long Size)> plan = new List<(string, string, long)>();
				foreach (string src in b.Sources)
				{
					await Plan(b.Device, src, Path.Combine(dest, LeafName(src)), plan, j.Cts.Token);
				}
				j.TotalFiles = plan.Count;
				j.TotalBytes = plan.Sum(((string Remote, string Local, long Size) p) => p.Size);
				Publish(j, force: true);
				await CopyToPc(b.Device, plan, b.Conflict ?? "rename", j);
			}
			catch (Exception ex)
			{
				err = ex;
			}
			Finish(j, err);
		});
		return j;
	}

	public async Task<Job> Import(ImportBody b)
	{
		UsbDevice dev = (await Devices()).FirstOrDefault((UsbDevice d) => d.Id == b.Device) ?? throw new ApiException("Устройство не найдено", 404);
		string dest = b.Dest;
		string root = ((dest != null && dest.Length > 0) ? FileSystemService.CheckPath(b.Dest) : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "OmniDesk", Safe(dev.Name)));
		Job j = NewJob("import", b.Device, dev.Name, root);
		Publish(j, force: true);
		Task.Run(async () =>
		{
			Exception err = null;
			try
			{
				HashSet<string> index = LoadImported(dev.Id);
				string[] first = new string[12]
				{
					".jpg", ".jpeg", ".png", ".heic", ".heif", ".webp", ".gif", ".dng", ".raw", ".cr2",
					".nef", ".arw"
				};
				IEnumerable<string> second;
				if (!b.Videos)
				{
					IEnumerable<string> enumerable = Array.Empty<string>();
					second = enumerable;
				}
				else
				{
					IEnumerable<string> enumerable = new _003C_003Ez__ReadOnlyArray<string>(new string[7] { ".mp4", ".mov", ".3gp", ".mkv", ".avi", ".m4v", ".webm" });
					second = enumerable;
				}
				HashSet<string> media = first.Concat(second).ToHashSet(StringComparer.OrdinalIgnoreCase);
				List<Entry> found = new List<Entry>();
				foreach (Storage st in dev.Storages)
				{
					List<string> folders = new List<string> { Join(st.Root, "DCIM") };
					if (b.Screenshots)
					{
						folders.AddRange(new _003C_003Ez__ReadOnlyArray<string>(new string[5]
						{
							Join(st.Root, "Pictures\\Screenshots"),
							Join(st.Root, "Pictures"),
							Join(st.Root, "Screenshots"),
							Join(st.Root, "Oculus\\Screenshots"),
							Join(st.Root, "Oculus\\VideoShots")
						}));
					}
					foreach (string f in folders)
					{
						await Collect(b.Device, f, found, media, 0, j.Cts.Token);
					}
				}
				List<(string, string, long)> plan = new List<(string, string, long)>();
				foreach (Entry e in from entry in found
					group entry by entry.Path into g
					select g.First())
				{
					string key = $"{e.Path}|{e.Size}";
					if (index.Contains(key))
					{
						j.Skipped++;
					}
					else
					{
						long? modified = e.Modified;
						DateTimeOffset dateTimeOffset;
						if (modified.HasValue)
						{
							long ms = modified.GetValueOrDefault();
							dateTimeOffset = DateTimeOffset.FromUnixTimeMilliseconds(ms).ToLocalTime();
						}
						else
						{
							dateTimeOffset = DateTimeOffset.Now;
						}
						DateTimeOffset when = dateTimeOffset;
						plan.Add((e.Path, Path.Combine(root, when.ToString("yyyy-MM"), e.Name), e.Size));
					}
				}
				j.TotalFiles = plan.Count;
				j.TotalBytes = plan.Sum(((string Remote, string Local, long Size) p) => p.Size);
				Publish(j, force: true);
				await CopyToPc(b.Device, plan, "skip-same", j, (string done) =>
				{
					lock (index)
					{
						index.Add(done);
					}
				});
				SaveImported(dev.Id, index);
			}
			catch (Exception ex)
			{
				err = ex;
			}
			Finish(j, err);
		});
		return j;
	}

	private async Task Collect(string device, string folder, List<Entry> found, HashSet<string> exts, int depth, CancellationToken ct)
	{
		if (depth > 6)
		{
			return;
		}
		List<Entry> items;
		try
		{
			items = await List(device, folder);
		}
		catch
		{
			return;
		}
		foreach (Entry e in items)
		{
			ct.ThrowIfCancellationRequested();
			if (e.IsDir)
			{
				if (!e.Name.StartsWith('.') && !e.Name.Equals(".thumbnails", StringComparison.OrdinalIgnoreCase))
				{
					await Collect(device, e.Path, found, exts, depth + 1, ct);
				}
			}
			else if (exts.Contains(Path.GetExtension(e.Name)))
			{
				found.Add(e);
			}
		}
	}

	private async Task Plan(string device, string remote, string local, List<(string, string, long)> plan, CancellationToken ct)
	{
		ct.ThrowIfCancellationRequested();
		if (await IsDirectory(device, remote))
		{
			Directory.CreateDirectory(local);
			foreach (Entry e in await List(device, remote))
			{
				await Plan(device, e.Path, Path.Combine(local, e.Name), plan, ct);
			}
		}
		else
		{
			plan.Add((remote, local, await SizeOf(device, remote)));
		}
	}

	private async Task CopyToPc(string device, List<(string Remote, string Local, long Size)> plan, string conflict, Job j, Action<string>? onDone = null)
	{
		foreach (var (remote, local, size) in plan)
		{
			j.Cts.Token.ThrowIfCancellationRequested();
			j.Current = LeafName(remote);
			Publish(j);
			string target = local;
			if (File.Exists(target))
			{
				if (conflict == "skip" || (conflict == "skip-same" && new FileInfo(target).Length == size))
				{
					j.Skipped++;
					j.Bytes += size;
					onDone?.Invoke($"{remote}|{size}");
					continue;
				}
				if (conflict != "replace")
				{
					target = UniqueLocal(target);
				}
			}
			string part = target + ".part";
			try
			{
				Directory.CreateDirectory(Path.GetDirectoryName(target));
				await using (FileStream fs = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 1048576))
				{
					await using ProgressStream ps = new ProgressStream(fs, (int n) =>
					{
						j.Bytes += n;
						Publish(j);
					}, j.Cts.Token);
					await ReadFromDevice(device, remote, ps);
				}
				File.Move(part, target, overwrite: true);
				j.Files++;
				onDone?.Invoke($"{remote}|{size}");
			}
			catch (OperationCanceledException)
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
			catch (Exception ex2)
			{
				try
				{
					File.Delete(part);
				}
				catch
				{
				}
				j.Failed.Add(LeafName(remote) + ": " + ex2.Message);
				Log.Error("USB: скачивание " + remote, ex2);
			}
		}
	}

	private async Task WriteToDevice(string device, string remote, Stream src)
	{
		if (IsDrive(device, out string root))
		{
			string full = DrivePath(root, remote);
			await using FileStream dst = new FileStream(full + ".part", FileMode.Create, FileAccess.Write, FileShare.None, 1048576);
			await src.CopyToAsync(dst, 1048576);
			await dst.FlushAsync();
			dst.Close();
			File.Move(full + ".part", full, overwrite: true);
			return;
		}
		await OnMtp(device, (MediaDevice d) =>
		{
			d.UploadFile(src, remote);
		});
	}

	private async Task ReadFromDevice(string device, string remote, Stream dst)
	{
		if (IsDrive(device, out string root))
		{
			await using (FileStream src = new FileStream(DrivePath(root, remote), FileMode.Open, FileAccess.Read, FileShare.Read, 1048576))
			{
				await src.CopyToAsync(dst, 1048576);
				return;
			}
		}
		await OnMtp(device, (MediaDevice d) =>
		{
			d.DownloadFile(remote, dst);
		});
	}

	private async Task<bool> IsDirectory(string device, string path)
	{
		if (IsDrive(device, out string root))
		{
			return Directory.Exists(DrivePath(root, path));
		}
		bool r = false;
		await OnMtp(device, (MediaDevice d) =>
		{
			r = d.DirectoryExists(path);
		});
		return r;
	}

	private async Task<long> SizeOf(string device, string path)
	{
		if (IsDrive(device, out string root))
		{
			return new FileInfo(DrivePath(root, path)).Length;
		}
		long r = 0L;
		await OnMtp(device, (MediaDevice d) =>
		{
			r = (long)d.GetFileInfo(path).Length;
		});
		return r;
	}

	private async Task EnsureDir(string device, string path)
	{
		if (IsDrive(device, out string root))
		{
			Directory.CreateDirectory(DrivePath(root, path));
			return;
		}
		await OnMtp(device, (MediaDevice d) =>
		{
			if (!d.DirectoryExists(path))
			{
				d.CreateDirectory(path);
			}
		});
	}

	private async Task<string?> Resolve(string device, string remote, string conflict, long size)
	{
		if (!(await Task.Run(() => Exists(remote))))
		{
			return remote;
		}
		string root = conflict;
		if (!(root == "skip"))
		{
			if (root == "replace")
			{
				if (IsDrive(device, out root))
				{
					return remote;
				}
				await OnMtp(device, (MediaDevice d) =>
				{
					d.DeleteFile(remote);
				});
				return remote;
			}
			string dir = remote.Substring(0, Math.Max(0, remote.LastIndexOf('\\')));
			string stem = Path.GetFileNameWithoutExtension(remote);
			string ext = Path.GetExtension(remote);
			for (int i = 1; i < 1000; i++)
			{
				string p = $"{dir}\\{stem} ({i}){ext}";
				if (!(await Task.Run(() => Exists(p))))
				{
					return p;
				}
			}
			return null;
		}
		return null;
		bool Exists(string path)
		{
			if (!IsDrive(device, out string r))
			{
				return MtpExists(device, path);
			}
			return File.Exists(DrivePath(r, path));
		}
	}

	private bool MtpExists(string device, string path)
	{
		Mtp m = Mtp_(device).GetAwaiter().GetResult();
		m.Gate.Wait();
		try
		{
			return m.Dev.FileExists(path);
		}
		catch
		{
			return false;
		}
		finally
		{
			m.Gate.Release();
		}
	}

	private void CheckSpace(string device, string dest, long need)
	{
		if (IsDrive(device, out string root))
		{
			long free = new DriveInfo(root).AvailableFreeSpace;
			if (need > free)
			{
				throw new ApiException($"Не хватает места: нужно {need / 1048576} МБ, свободно {free / 1048576} МБ");
			}
		}
	}

	private async Task OnMtp(string device, Action<MediaDevice> action)
	{
		Mtp m = await Mtp_(device);
		await m.Gate.WaitAsync();
		try
		{
			await Task.Run(() =>
			{
				action(m.Dev);
			});
		}
		catch (COMException ex)
		{
			throw new ApiException("Устройство ответило ошибкой: " + ex.Message);
		}
		finally
		{
			m.Gate.Release();
		}
	}

	private async Task<Mtp> Mtp_(string device)
	{
		if (_mtp.TryGetValue(device, out Mtp m))
		{
			return m;
		}
		await Devices();
		if (!_mtp.TryGetValue(device, out m))
		{
			throw new ApiException("Устройство отключено", 404);
		}
		return m;
	}

	private static bool IsDrive(string device, out string root)
	{
		string text;
		if (!device.StartsWith("drive:"))
		{
			text = "";
		}
		else
		{
			text = device.Substring(6, device.Length - 6);
		}
		root = text;
		return root.Length > 0;
	}

	private static string DrivePath(string root, string path)
	{
		string path2;
		if (string.IsNullOrEmpty(path))
		{
			path2 = root;
		}
		else
		{
			path2 = (Path.IsPathRooted(path) ? path : Path.Combine(root, path));
		}
		string full = Path.GetFullPath(path2);
		if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase))
		{
			throw new ApiException("Путь вне устройства", 403);
		}
		return full;
	}

	private static string Join(string a, string b)
	{
		return a.TrimEnd('\\') + "\\" + b.TrimStart('\\');
	}

	private static string LeafName(string p)
	{
		string text = p.TrimEnd('\\');
		int num = p.TrimEnd('\\').LastIndexOf('\\') + 1;
		return text.Substring(num, text.Length - num);
	}

	private static string Safe(string s)
	{
		return string.Concat(s.Select((char c) => (!Path.GetInvalidFileNameChars().Contains(c)) ? c : '_')).Trim();
	}

	private static void CheckName(string n)
	{
		if (string.IsNullOrWhiteSpace(n) || n.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
		{
			throw new ApiException("Недопустимое имя");
		}
	}

	private static string UniqueLocal(string path)
	{
		string dir = Path.GetDirectoryName(path);
		string stem = Path.GetFileNameWithoutExtension(path);
		string ext = Path.GetExtension(path);
		int i = 1;
		string p;
		while (true)
		{
			p = Path.Combine(dir, $"{stem} ({i}){ext}");
			if (!File.Exists(p))
			{
				break;
			}
			i++;
		}
		return p;
	}

	private string ImportedFile(string device)
	{
		return Path.Combine(paths.Sub("usb"), Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(device))).Substring(0, 16) + ".json");
	}

	private HashSet<string> LoadImported(string device)
	{
		try
		{
			return File.Exists(ImportedFile(device)) ? (JsonSerializer.Deserialize<HashSet<string>>(File.ReadAllText(ImportedFile(device))) ?? new HashSet<string>()) : new HashSet<string>();
		}
		catch
		{
			return new HashSet<string>();
		}
	}

	private void SaveImported(string device, HashSet<string> set)
	{
		lock (set)
		{
			File.WriteAllText(ImportedFile(device), JsonSerializer.Serialize(set));
		}
	}

	public Task StartAsync(CancellationToken ct)
	{
		Task.Run(async () =>
		{
			if (!OperatingSystem.IsWindows())
			{
				string sig = LinuxUsb.Signature();
				_linuxPoll = new Timer((object? _) =>
				{
					string text = LinuxUsb.Signature();
					if (text != sig)
					{
						sig = text;
						Changed();
					}
				}, null, 3000, 3000);
				try
				{
					_known = (await Devices()).Select((UsbDevice d) => d.Id).ToHashSet();
				}
				catch
				{
				}
				_primed = true;
			}
			else
			{
				try
				{
					_watcher = new ManagementEventWatcher(new WqlEventQuery("SELECT * FROM Win32_DeviceChangeEvent"));
					_watcher.EventArrived += (object _, EventArrivedEventArgs _) =>
					{
						Changed();
					};
					_watcher.Start();
				}
				catch (Exception ex)
				{
					Log.Error("WMI: слежение за USB", ex);
				}
				try
				{
					_known = (await Devices()).Select((UsbDevice d) => d.Id).ToHashSet();
				}
				catch
				{
				}
				_primed = true;
			}
		}, ct);
		return Task.CompletedTask;
	}

	private void Changed()
	{
		if (_debounce == null)
		{
			_debounce = new Timer((object? _) =>
			{
				_ = Rescan();
			}, null, -1, -1);
		}
		_debounce.Change(1500, -1);
	}

	private async Task Rescan()
	{
		try
		{
			List<UsbDevice> list = await Devices();
			hub.Publish("usb.changed", list);
			HashSet<string> ids = list.Select((UsbDevice usbDevice) => usbDevice.Id).ToHashSet();
			bool notify = !(settings.At("usb.notifyConnect") is JsonValue v) || !v.TryGetValue<bool>(out var on) || on;
			if (_primed & notify)
			{
				foreach (UsbDevice d in list.Where((UsbDevice usbDevice) => !_known.Contains(usbDevice.Id) && (usbDevice.Storages.Count > 0 || usbDevice.Hint != null)))
				{
					hub.Notify("Подключено: " + d.Name, d.Hint ?? "Нажмите, чтобы открыть файлы устройства", "usb");
				}
			}
			_known = ids;
		}
		catch (Exception ex)
		{
			Log.Error("USB: обновление списка", ex);
		}
	}

	public Task StopAsync(CancellationToken ct)
	{
		try
		{
			_watcher?.Stop();
		}
		catch
		{
		}
		return Task.CompletedTask;
	}

	public void Dispose()
	{
		_watcher?.Dispose();
		_linuxPoll?.Dispose();
		_debounce?.Dispose();
		foreach (Job j in _jobs.Values)
		{
			j.Cts.Cancel();
		}
		foreach (Mtp m in _mtp.Values)
		{
			try
			{
				m.Dev.Dispose();
			}
			catch
			{
			}
		}
	}
}
