using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using NAudio.Wasapi.CoreAudioApi;
using OmniDesk.Core;
using OmniDesk.Linux;

namespace OmniDesk.Services.Audio;

public sealed class MixerService(AudioEngine engine, EventHub hub, DocStore store, SettingsService settings) : IHostedService, IMMNotificationClient
{
	private sealed record Listen(AudioInput Input, AudioOutput Output);

	private sealed class AppAcc
	{
		public string Key = "";

		public string Name = "";

		public string Path = "";

		public bool System;

		public bool Active;

		public bool AllMuted = true;

		public float Volume;

		public int Sessions;

		public HashSet<uint> Pids = new HashSet<uint>();

		public HashSet<string> Devices = new HashSet<string>();
	}

	private static class Native
	{
		[DllImport("kernel32.dll")]
		public static extern nint OpenProcess(uint access, bool inherit, uint pid);

		[DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
		public static extern bool QueryFullProcessImageName(nint h, int flags, StringBuilder sb, ref int size);

		[DllImport("kernel32.dll")]
		public static extern bool CloseHandle(nint h);
	}

	public const string ProfileCol = "audio-profiles";

	private readonly object _gate = new object();

	private readonly Dictionary<uint, (string Name, string Path, long At)> _proc = new Dictionary<uint, (string, string, long)>();

	private readonly Dictionary<string, (Part? Part, long At)> _boost = new Dictionary<string, (Part, long)>();

	private readonly Dictionary<string, Listen> _listen = new Dictionary<string, Listen>();

	private readonly Dictionary<string, AudioInput> _micMeters = new Dictionary<string, AudioInput>();

	private List<(string Kind, string Key, AudioMeterInformation Meter)> _meters = new List<(string, string, AudioMeterInformation)>();

	private Dictionary<string, List<uint>> _appPids = new Dictionary<string, List<uint>>();

	private long _metersUntil;

	private long _metersBuilt;

	private Thread? _meterThread;

	private Timer? _devicesTimer;

	private readonly Dictionary<string, MMDevice> _devCache = new Dictionary<string, MMDevice>();

	public Task StartAsync(CancellationToken ct)
	{
		if (!OperatingSystem.IsWindows())
		{
			return Task.CompletedTask;
		}
		try
		{
			engine.Enumerator.RegisterEndpointNotificationCallback(this);
		}
		catch (Exception ex)
		{
			Log.Error("Аудио: уведомления устройств", ex);
		}
		_devicesTimer = new Timer((object? _) =>
		{
			hub.Publish("audio.devices");
		}, null, -1, -1);
		Task.Run(() =>
		{
			try
			{
				Snapshot();
			}
			catch
			{
			}
		});
		return Task.CompletedTask;
	}

	public Task StopAsync(CancellationToken ct)
	{
		lock (_gate)
		{
			foreach (Listen l in _listen.Values)
			{
				l.Input.Dispose();
				l.Output.Dispose();
			}
			_listen.Clear();
			foreach (AudioInput m in _micMeters.Values)
			{
				m.Dispose();
			}
			_micMeters.Clear();
		}
		return Task.CompletedTask;
	}

	public object Snapshot()
	{
		if (!OperatingSystem.IsWindows())
		{
			return LinuxAudio.MixerSnapshot();
		}
		lock (_gate)
		{
			MMDeviceEnumerator en = engine.Enumerator;
			string defOut = Def(DataFlow.Render, Role.Multimedia);
			string defOutComm = Def(DataFlow.Render, Role.Communications);
			string defIn = Def(DataFlow.Capture, Role.Multimedia);
			string defInComm = Def(DataFlow.Capture, Role.Communications);
			List<(string, string, AudioMeterInformation)> meters = new List<(string, string, AudioMeterInformation)>();
			List<object> devices = new List<object>();
			Dictionary<string, AppAcc> apps = new Dictionary<string, AppAcc>();
			foreach (MMDevice d in Devices(DataFlow.All))
			{
				bool render = d.DataFlow == DataFlow.Render;
				float vol = 0f;
				bool muted = false;
				try
				{
					vol = d.AudioEndpointVolume.MasterVolumeLevelScalar;
					muted = d.AudioEndpointVolume.Mute;
				}
				catch
				{
				}
				try
				{
					if (render)
					{
						meters.Add(("d", d.ID, d.AudioMeterInformation));
					}
				}
				catch
				{
				}
				devices.Add(new
				{
					id = d.ID,
					name = AudioEngine.NameOf(d),
					flow = (render ? "render" : "capture"),
					isDefault = (d.ID == (render ? defOut : defIn)),
					isDefaultComm = (d.ID == (render ? defOutComm : defInComm)),
					volume = (int)Math.Round(vol * 100f),
					muted = muted,
					cable = AudioEngine.IsCable(d),
					boost = (render ? null : Boost(d)),
					listen = (_listen.TryGetValue(d.ID, out Listen l) ? new
					{
						target = l.Output.DeviceId,
						volume = l.Output.VoiceGain
					} : null)
				});
				if (!render)
				{
					continue;
				}
				try
				{
					AudioSessionManager mgr = d.AudioSessionManager;
					mgr.RefreshSessions();
					SessionCollection ss = mgr.Sessions;
					for (int i = 0; i < ss.Count; i++)
					{
						try
						{
							AudioSessionControl s = ss[i];
							if (s.State == AudioSessionState.AudioSessionStateExpired)
							{
								continue;
							}
							uint pid = s.GetProcessID;
							bool system = s.IsSystemSoundsSession;
							string name;
							string path;
							if (!system)
							{
								(name, path) = ProcInfo(pid);
							}
							else
							{
								name = "Системные звуки";
								path = "";
							}
							if (system || !string.IsNullOrEmpty(name))
							{
								string key = (system ? "#system" : (string.IsNullOrEmpty(path) ? name : Path.GetFileNameWithoutExtension(path)).ToLowerInvariant());
								if (!apps.TryGetValue(key, out var a))
								{
									AppAcc appAcc = new AppAcc
									{
										Key = key,
										Name = name,
										Path = path,
										System = system
									};
									a = appAcc;
									apps[key] = appAcc;
								}
								a.Pids.Add(pid);
								a.Devices.Add(d.ID);
								SimpleAudioVolume sv = s.SimpleAudioVolume;
								a.Volume = Math.Max(a.Volume, sv.Volume);
								a.AllMuted &= sv.Mute;
								a.Active |= s.State == AudioSessionState.AudioSessionStateActive;
								a.Sessions++;
								meters.Add(("a", key, s.AudioMeterInformation));
							}
						}
						catch
						{
						}
					}
				}
				catch (Exception ex)
				{
					Log.Error("Микшер: сеансы " + AudioEngine.NameOf(d), ex);
				}
			}
			_meters = meters;
			_metersBuilt = Environment.TickCount64;
			_appPids = apps.ToDictionary((KeyValuePair<string, AppAcc> keyValuePair) => keyValuePair.Key, (KeyValuePair<string, AppAcc> keyValuePair) => keyValuePair.Value.Pids.ToList());
			bool policy = AudioPolicyConfig.Available;
			var list = (from appAcc2 in apps.Values
				orderby appAcc2.System ? 1 : 0, appAcc2.Active descending
				select appAcc2).ThenBy((AppAcc appAcc2) => appAcc2.Name, StringComparer.CurrentCultureIgnoreCase).Select((AppAcc appAcc2) =>
			{
				uint num = appAcc2.Pids.FirstOrDefault();
				return new
				{
					key = appAcc2.Key,
					name = appAcc2.Name,
					path = appAcc2.Path,
					system = appAcc2.System,
					pids = appAcc2.Pids,
					sessions = appAcc2.Sessions,
					active = appAcc2.Active,
					volume = (int)Math.Round(appAcc2.Volume * 100f),
					muted = appAcc2.AllMuted,
					devices = appAcc2.Devices,
					render = ((policy && !appAcc2.System && num != 0) ? AudioPolicyConfig.Get(num, 0) : ""),
					capture = ((policy && !appAcc2.System && num != 0) ? AudioPolicyConfig.Get(num, 1) : "")
				};
			}).ToList();
			return new
			{
				devices = devices,
				apps = list,
				routing = policy,
				micMeters = (settings.At("audio.micMeters")?.GetValue<bool>() ?? true)
			};
			string Def(DataFlow f, Role r)
			{
				try
				{
					return en.GetDefaultAudioEndpoint(f, r).ID;
				}
				catch
				{
					return "";
				}
			}
		}
	}

	private List<MMDevice> Devices(DataFlow flow)
	{
		List<MMDevice> list = new List<MMDevice>();
		foreach (MMDevice d in engine.Enumerator.EnumerateAudioEndPoints(flow, DeviceState.Active))
		{
			string id;
			try
			{
				id = d.ID;
			}
			catch
			{
				continue;
			}
			lock (_devCache)
			{
				if (_devCache.TryGetValue(id, out MMDevice cached))
				{
					list.Add(cached);
					d.Dispose();
				}
				else
				{
					_devCache[id] = d;
					list.Add(d);
				}
			}
		}
		return list;
	}

	private void ForgetDevice(string id)
	{
		lock (_devCache)
		{
			if (_devCache.Remove(id, out MMDevice d))
			{
				try
				{
					d.Dispose();
				}
				catch
				{
				}
			}
		}
		_boost.Remove(id);
		AudioEngine.ForgetName(id);
	}

	private (string Name, string Path) ProcInfo(uint pid)
	{
		long now = Environment.TickCount64;
		if (_proc.TryGetValue(pid, out (string, string, long) c) && now - c.Item3 < 30000)
		{
			return (Name: c.Item1, Path: c.Item2);
		}
		string name = "";
		string path = "";
		try
		{
			using Process p = Process.GetProcessById((int)pid);
			name = p.ProcessName;
			try
			{
				path = p.MainModule?.FileName ?? "";
				string desc = ((path != "") ? FileVersionInfo.GetVersionInfo(path).FileDescription : null);
				if (!string.IsNullOrWhiteSpace(desc))
				{
					name = desc.Trim();
				}
			}
			catch
			{
			}
			if (path == "")
			{
				path = QueryPath(pid);
			}
		}
		catch
		{
		}
		if (_proc.Count > 400)
		{
			_proc.Clear();
		}
		_proc[pid] = (name, path, now);
		return (Name: name, Path: path);
	}

	private static string QueryPath(uint pid)
	{
		nint h = Native.OpenProcess(4096u, inherit: false, pid);
		if (h == 0)
		{
			return "";
		}
		try
		{
			StringBuilder sb = new StringBuilder(1024);
			int size = sb.Capacity;
			return Native.QueryFullProcessImageName(h, 0, sb, ref size) ? sb.ToString() : "";
		}
		finally
		{
			Native.CloseHandle(h);
		}
	}

	public object SetDevice(string id, double? volume, bool? muted)
	{
		if (!OperatingSystem.IsWindows())
		{
			return LinuxAudio.SetDevice(id, volume, muted);
		}
		MMDevice d = engine.Enumerator.GetDevice(id);
		if (volume.HasValue)
		{
			double v = volume.GetValueOrDefault();
			d.AudioEndpointVolume.MasterVolumeLevelScalar = (float)Math.Clamp(v / 100.0, 0.0, 1.0);
		}
		if (muted.HasValue)
		{
			bool m = muted == true;
			d.AudioEndpointVolume.Mute = m;
		}
		return new
		{
			ok = true,
			volume = (int)Math.Round(d.AudioEndpointVolume.MasterVolumeLevelScalar * 100f),
			muted = d.AudioEndpointVolume.Mute
		};
	}

	public object SetApp(string key, double? volume, bool? muted)
	{
		if (!OperatingSystem.IsWindows())
		{
			return LinuxAudio.SetApp(key, volume, muted);
		}
		int n = 0;
		lock (_gate)
		{
			ForSessions(key, (AudioSessionControl s) =>
			{
				if (volume.HasValue)
				{
					double valueOrDefault = volume.GetValueOrDefault();
					s.SimpleAudioVolume.Volume = (float)Math.Clamp(valueOrDefault / 100.0, 0.0, 1.0);
				}
				if (muted.HasValue)
				{
					bool valueOrDefault2 = muted == true;
					s.SimpleAudioVolume.Mute = valueOrDefault2;
				}
				n++;
			});
		}
		return new
		{
			ok = (n > 0),
			sessions = n
		};
	}

	private void ForSessions(string key, Action<AudioSessionControl> act)
	{
		foreach (MMDevice d in Devices(DataFlow.Render))
		{
			try
			{
				AudioSessionManager mgr = d.AudioSessionManager;
				mgr.RefreshSessions();
				SessionCollection ss = mgr.Sessions;
				for (int i = 0; i < ss.Count; i++)
				{
					try
					{
						AudioSessionControl s = ss[i];
						if (s.State != AudioSessionState.AudioSessionStateExpired)
						{
							string k;
							if (s.IsSystemSoundsSession)
							{
								k = "#system";
							}
							else
							{
								(string Name, string Path) tuple = ProcInfo(s.GetProcessID);
								string name = tuple.Name;
								string path = tuple.Path;
								k = (string.IsNullOrEmpty(path) ? name : Path.GetFileNameWithoutExtension(path)).ToLowerInvariant();
							}
							if (k == key)
							{
								act(s);
							}
						}
					}
					catch
					{
					}
				}
			}
			catch
			{
			}
		}
	}

	public object Route(string key, string flow, string? deviceId)
	{
		if (!OperatingSystem.IsWindows())
		{
			return LinuxAudio.Route(key, flow, deviceId);
		}
		if (!AudioPolicyConfig.Available)
		{
			throw new ApiException("Эта версия Windows не даёт менять устройство приложения");
		}
		Snapshot();
		_appPids.TryGetValue(key, out List<uint> pids);
		if (pids == null || pids.Count == 0)
		{
			throw new ApiException("Приложение не найдено — оно сейчас не воспроизводит звук");
		}
		int f = ((flow == "capture") ? 1 : 0);
		int ok = Enumerable.Count(pids, (uint pid) => AudioPolicyConfig.Set(pid, f, deviceId));
		return new
		{
			ok = (ok > 0),
			processes = ok
		};
	}

	private object? Boost(MMDevice d)
	{
		Part part = BoostPart(d);
		if (part == null)
		{
			return null;
		}
		try
		{
			AudioVolumeLevel lvl = part.AudioVolumeLevel;
			lvl.GetLevelRange(0u, out var min, out var max, out var step);
			return new
			{
				db = Math.Round(lvl.GetLevel(0u), 1),
				min = min,
				max = max,
				step = step,
				name = part.Name
			};
		}
		catch
		{
			return null;
		}
	}

	private Part? BoostPart(MMDevice d)
	{
		long now = Environment.TickCount64;
		if (_boost.TryGetValue(d.ID, out (Part, long) c) && now - c.Item2 < 60000)
		{
			return c.Item1;
		}
		Part found = null;
		try
		{
			Connector conn = d.DeviceTopology.GetConnector(0u);
			if (conn.IsConnected)
			{
				found = FindBoost(conn.ConnectedTo.Part, 0, new HashSet<string>());
			}
		}
		catch
		{
		}
		_boost[d.ID] = (found, now);
		return found;
	}

	private static Part? FindBoost(Part p, int depth, HashSet<string> seen)
	{
		if (depth > 24)
		{
			return null;
		}
		try
		{
			if (!seen.Add(p.GlobalId))
			{
				return null;
			}
		}
		catch
		{
		}
		try
		{
			string name = p.Name ?? "";
			if (name.Contains("boost", StringComparison.OrdinalIgnoreCase) || name.Contains("усилен", StringComparison.OrdinalIgnoreCase))
			{
				try
				{
					AudioVolumeLevel audioVolumeLevel = p.AudioVolumeLevel;
					if (audioVolumeLevel != null && audioVolumeLevel.ChannelCount != 0)
					{
						return p;
					}
				}
				catch
				{
				}
			}
		}
		catch
		{
		}
		try
		{
			PartsList incoming = p.PartsIncoming;
			uint i = 0u;
			while (incoming != null && i < incoming.Count)
			{
				Part r = FindBoost(incoming[i], depth + 1, seen);
				if (r != null)
				{
					return r;
				}
				i++;
			}
		}
		catch
		{
		}
		return null;
	}

	public object SetBoost(string id, double db)
	{
		MMDevice d = engine.Enumerator.GetDevice(id);
		Part part = BoostPart(d) ?? throw new ApiException("У этого микрофона нет аппаратного усиления");
		AudioVolumeLevel lvl = part.AudioVolumeLevel;
		lvl.GetLevelRange(0u, out var min, out var max, out var _);
		lvl.SetLevelUniform((float)Math.Clamp(db, min, max));
		return new
		{
			ok = true,
			db = Math.Round(lvl.GetLevel(0u), 1)
		};
	}

	public object SetListen(string id, bool on, string? target, double? volume)
	{
		lock (_gate)
		{
			if (_listen.Remove(id, out Listen old))
			{
				old.Input.Dispose();
				old.Output.Dispose();
			}
			if (!on)
			{
				return new
				{
					ok = true,
					listen = false
				};
			}
			MMDevice input = engine.Device(id, DataFlow.Capture) ?? throw new ApiException("Микрофон не найден");
			MMDevice outDev = engine.Device(target ?? "", DataFlow.Render) ?? throw new ApiException("Устройство вывода не найдено");
			AudioOutput output = new AudioOutput(outDev, "listen", null)
			{
				VoiceGain = (float)Math.Clamp(volume ?? 0.8, 0.0, 2.0)
			};
			AudioInput cap = new AudioInput(input, (float[] buf, int n) =>
			{
				output.PushVoice(buf.AsSpan(0, n));
			});
			cap.Start();
			_listen[id] = new Listen(cap, output);
			return new
			{
				ok = true,
				listen = true,
				latencyMs = Math.Round(cap.BufferMs + 12.0 + output.OutLatencyMs)
			};
		}
	}

	public void Meters(bool on)
	{
		if (!OperatingSystem.IsWindows())
		{
			return;
		}
		Interlocked.Exchange(ref _metersUntil, on ? (Environment.TickCount64 + 6000) : 0);
		if (on)
		{
			Thread meterThread = _meterThread;
			if (meterThread == null || !meterThread.IsAlive)
			{
				_meterThread = new Thread(MeterLoop)
				{
					IsBackground = true,
					Name = "audio-meters"
				};
				_meterThread.Start();
			}
		}
	}

	private void MeterLoop()
	{
		try
		{
			while (Environment.TickCount64 < Interlocked.Read(in _metersUntil))
			{
				if (Environment.TickCount64 - _metersBuilt > 3000)
				{
					try
					{
						Snapshot();
					}
					catch
					{
					}
				}
				SyncMicMeters(on: true);
				Dictionary<string, float> d = new Dictionary<string, float>();
				Dictionary<string, float> a = new Dictionary<string, float>();
				foreach (var (kind, key, meter) in _meters)
				{
					float v;
					try
					{
						v = meter.MasterPeakValue;
					}
					catch
					{
						continue;
					}
					Dictionary<string, float> dict = ((kind == "d") ? d : a);
					dict[key] = Math.Max(dict.GetValueOrDefault(key), MathF.Round(v, 3));
				}
				lock (_gate)
				{
					foreach (var (id, m) in _micMeters)
					{
						d[id] = MathF.Round(m.Peak, 3);
						m.Peak *= 0.5f;
					}
				}
				hub.Publish("audio.meters", new { d, a });
				Thread.Sleep(50);
			}
		}
		catch (Exception ex)
		{
			Log.Error("Микшер: индикаторы", ex);
		}
		finally
		{
			SyncMicMeters(on: false);
		}
	}

	private void SyncMicMeters(bool on)
	{
		lock (_gate)
		{
			if (on)
			{
				JsonNode? jsonNode = settings.At("audio.micMeters");
				if (jsonNode == null || jsonNode.GetValue<bool>())
				{
					HashSet<string> ids = new HashSet<string>();
					try
					{
						foreach (MMDevice dev in Devices(DataFlow.Capture))
						{
							ids.Add(dev.ID);
							if (!_micMeters.ContainsKey(dev.ID))
							{
								try
								{
									AudioInput cap = new AudioInput(dev, (float[] _, int _) =>
									{
									}, 20);
									cap.Start();
									_micMeters[dev.ID] = cap;
								}
								catch
								{
									_micMeters[dev.ID] = null;
								}
							}
						}
					}
					catch
					{
					}
					foreach (string id in _micMeters.Keys.Where((string k) => !ids.Contains(k)).ToList())
					{
						_micMeters[id]?.Dispose();
						_micMeters.Remove(id);
					}
					{
						foreach (string id2 in (from kv in _micMeters
							where kv.Value == null
							select kv.Key).ToList())
						{
							_micMeters.Remove(id2);
						}
						return;
					}
				}
			}
			foreach (AudioInput m in _micMeters.Values)
			{
				m.Dispose();
			}
			_micMeters.Clear();
		}
	}

	public List<JsonObject> Profiles()
	{
		return (from p in store.List("audio-profiles")
			orderby p.Str("name")
			select p).ToList();
	}

	public JsonObject SaveProfile(string name, string? id)
	{
		JsonObject snap = JsonSerializer.SerializeToNode(Snapshot(), Json.Options).AsObject();
		JsonObject apps = new JsonObject();
		foreach (JsonNode a in snap["apps"].AsArray())
		{
			apps[a.Str("key")] = new JsonObject
			{
				["name"] = a.Str("name"),
				["volume"] = a["volume"].GetValue<int>(),
				["muted"] = a["muted"].GetValue<bool>(),
				["render"] = a.Str("render") ?? "",
				["capture"] = a.Str("capture") ?? ""
			};
		}
		JsonObject devs = new JsonObject();
		foreach (JsonNode d in snap["devices"].AsArray())
		{
			devs[d.Str("id")] = new JsonObject
			{
				["name"] = d.Str("name"),
				["volume"] = d["volume"].GetValue<int>(),
				["muted"] = d["muted"].GetValue<bool>()
			};
		}
		JsonObject doc = new JsonObject
		{
			["name"] = name,
			["created"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
			["apps"] = apps,
			["devices"] = devs
		};
		return store.Put("audio-profiles", doc, id);
	}

	public object ApplyProfile(string id)
	{
		JsonObject p = store.Get("audio-profiles", id) ?? throw new ApiException("Профиль не найден", 404);
		Snapshot();
		int apps = 0;
		int devs = 0;
		string key;
		JsonNode value;
		if (p["devices"] is JsonObject ds)
		{
			foreach (KeyValuePair<string, JsonNode> item in ds)
			{
				item.Deconstruct(out key, out value);
				string devId = key;
				JsonNode v = value;
				try
				{
					SetDevice(devId, v?["volume"]?.GetValue<int>(), v?["muted"]?.GetValue<bool>());
					devs++;
				}
				catch
				{
				}
			}
		}
		if (p["apps"] is JsonObject aps)
		{
			foreach (KeyValuePair<string, JsonNode> item2 in aps)
			{
				item2.Deconstruct(out key, out value);
				string key2 = key;
				JsonNode v2 = value;
				if (!_appPids.ContainsKey(key2))
				{
					continue;
				}
				SetApp(key2, v2?["volume"]?.GetValue<int>(), v2?["muted"]?.GetValue<bool>());
				if (key2 != "#system" && AudioPolicyConfig.Available)
				{
					try
					{
						Route(key2, "render", v2.Str("render"));
					}
					catch
					{
					}
					try
					{
						Route(key2, "capture", v2.Str("capture"));
					}
					catch
					{
					}
				}
				apps++;
			}
		}
		return new
		{
			ok = true,
			apps = apps,
			devices = devs
		};
	}

	private void Changed()
	{
		_devicesTimer?.Change(400, -1);
	}

	public void OnDeviceStateChanged(string deviceId, DeviceState newState)
	{
		ForgetDevice(deviceId);
		Changed();
	}

	public void OnDeviceAdded(string pwstrDeviceId)
	{
		Changed();
	}

	public void OnDeviceRemoved(string deviceId)
	{
		ForgetDevice(deviceId);
		Changed();
	}

	public void OnDefaultDeviceChanged(DataFlow flow, Role role, string defaultDeviceId)
	{
		Changed();
	}

	public void OnPropertyValueChanged(string pwstrDeviceId, PropertyKey key)
	{
	}
}
