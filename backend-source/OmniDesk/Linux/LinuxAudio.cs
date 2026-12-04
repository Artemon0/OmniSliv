using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using OmniDesk.Core;
using OmniDesk.Services.Recorder;

namespace OmniDesk.Linux;

public static class LinuxAudio
{
	public sealed record Stream(int Index, uint Pid, string Exe, string App, float Volume, bool Muted, bool Active);

	private sealed record Dev(string Name, string Desc, float Volume, bool Muted, bool Monitor);

	private static bool Available => Os.Has("pactl");

	public static List<Stream> Streams()
	{
		List<Stream> list = new List<Stream>();
		if (!Available)
		{
			return list;
		}
		var (code, text) = Os.Run("pactl", new _003C_003Ez__ReadOnlyArray<string>(new string[4] { "-f", "json", "list", "sink-inputs" }), 3000);
		if (code != 0 || text.Length == 0)
		{
			return list;
		}
		try
		{
			using JsonDocument doc = JsonDocument.Parse(text);
			foreach (JsonElement si in doc.RootElement.EnumerateArray())
			{
				JsonElement props = (si.TryGetProperty("properties", out var p) ? p : default(JsonElement));
				string exe = Prop("application.process.binary");
				string app = Prop("application.name");
				if (exe.Length != 0 || app.Length != 0)
				{
					uint.TryParse(Prop("application.process.id"), out var pid);
					list.Add(new Stream(si.GetProperty("index").GetInt32(), pid, (exe.Length > 0) ? exe : app, (app.Length > 0) ? app : exe, VolumeOf(si), si.TryGetProperty("mute", out var m) && m.ValueKind == JsonValueKind.True, !si.TryGetProperty("corked", out var c) || c.ValueKind != JsonValueKind.True));
				}
				string Prop(string k)
				{
					if (props.ValueKind != JsonValueKind.Object || !props.TryGetProperty(k, out var v))
					{
						return "";
					}
					return v.GetString() ?? "";
				}
			}
		}
		catch (Exception ex)
		{
			Log.Error("pactl sink-inputs", ex);
		}
		return list;
	}

	private static float VolumeOf(JsonElement e)
	{
		if (!e.TryGetProperty("volume", out var vol) || vol.ValueKind != JsonValueKind.Object)
		{
			return 1f;
		}
		List<float> vals = new List<float>();
		foreach (JsonProperty item in vol.EnumerateObject())
		{
			if (item.Value.TryGetProperty("value_percent", out var vp))
			{
				string s = vp.GetString();
				if (s != null && float.TryParse(s.TrimEnd('%'), NumberStyles.Float, CultureInfo.InvariantCulture, out var f))
				{
					vals.Add(f / 100f);
				}
			}
		}
		if (vals.Count != 0)
		{
			return Math.Clamp(vals.Average(), 0f, 1.5f);
		}
		return 1f;
	}

	public static (float Volume, bool Muted)? Master()
	{
		if (!Available)
		{
			return null;
		}
		var (c1, v) = Os.Run("pactl", new _003C_003Ez__ReadOnlyArray<string>(new string[2] { "get-sink-volume", "@DEFAULT_SINK@" }), 2000);
		var (c2, m) = Os.Run("pactl", new _003C_003Ez__ReadOnlyArray<string>(new string[2] { "get-sink-mute", "@DEFAULT_SINK@" }), 2000);
		if (c1 != 0)
		{
			return null;
		}
		List<int> pct = (from x in Regex.Matches(v, "(\\d+)%")
			select int.Parse(x.Groups[1].Value)).ToList();
		return ((pct.Count == 0) ? 1f : ((float)pct.Average() / 100f), c2 == 0 && m.Contains("yes"));
	}

	public static bool SetMaster(float? volume, bool? mute)
	{
		if (!Available)
		{
			return false;
		}
		bool ok = true;
		if (volume.HasValue)
		{
			float v = volume.GetValueOrDefault();
			ok &= Os.Run("pactl", new _003C_003Ez__ReadOnlyArray<string>(new string[3]
			{
				"set-sink-volume",
				"@DEFAULT_SINK@",
				Pct(v)
			}), 2000).Exit == 0;
		}
		if (mute.HasValue)
		{
			bool mm = mute == true;
			ok &= Os.Run("pactl", new _003C_003Ez__ReadOnlyArray<string>(new string[3]
			{
				"set-sink-mute",
				"@DEFAULT_SINK@",
				mm ? "1" : "0"
			}), 2000).Exit == 0;
		}
		return ok;
	}

	public static bool SetStream(int index, float? volume, bool? mute)
	{
		bool ok = true;
		if (volume.HasValue)
		{
			float v = volume.GetValueOrDefault();
			ok &= Os.Run("pactl", new _003C_003Ez__ReadOnlyArray<string>(new string[3]
			{
				"set-sink-input-volume",
				index.ToString(),
				Pct(v)
			}), 2000).Exit == 0;
		}
		if (mute.HasValue)
		{
			bool mm = mute == true;
			ok &= Os.Run("pactl", new _003C_003Ez__ReadOnlyArray<string>(new string[3]
			{
				"set-sink-input-mute",
				index.ToString(),
				mm ? "1" : "0"
			}), 2000).Exit == 0;
		}
		return ok;
	}

	public static List<AudioDevice> Devices(bool output)
	{
		List<AudioDevice> list = new List<AudioDevice>();
		if (!Available)
		{
			return list;
		}
		string def = Os.Run("pactl", new _003C_003Ez__ReadOnlySingleElementList<string>(output ? "get-default-sink" : "get-default-source"), 2000).Out.Trim();
		string json = Os.Run("pactl", new _003C_003Ez__ReadOnlyArray<string>(new string[4]
		{
			"-f",
			"json",
			"list",
			output ? "sinks" : "sources"
		}), 3000).Out;
		foreach (var l in (json != null && json.Length > 0) ? Parse(json) : new List<(string, string)>())
		{
			if (output || !l.Item1.EndsWith(".monitor"))
			{
				string id;
				if (!output)
				{
					(id, _) = l;
				}
				else
				{
					id = l.Item1 + ".monitor";
				}
				list.Add(new AudioDevice(id, l.Item2, l.Item1 == def));
			}
		}
		return list;
	}

	private static List<(string Name, string Desc)> Parse(string json)
	{
		List<(string, string)> res = new List<(string, string)>();
		try
		{
			using JsonDocument doc = JsonDocument.Parse(json);
			foreach (JsonElement e in doc.RootElement.EnumerateArray())
			{
				string name = (e.TryGetProperty("name", out var n) ? (n.GetString() ?? "") : "");
				string desc = (e.TryGetProperty("description", out var d) ? (d.GetString() ?? name) : name);
				if (name.Length > 0)
				{
					res.Add((name, desc));
				}
			}
		}
		catch
		{
		}
		return res;
	}

	private static List<Dev> Devs(string kind)
	{
		List<Dev> res = new List<Dev>();
		var (code, json) = Os.Run("pactl", new _003C_003Ez__ReadOnlyArray<string>(new string[4] { "-f", "json", "list", kind }), 3000);
		if (code != 0 || json.Length == 0)
		{
			return res;
		}
		try
		{
			using JsonDocument doc = JsonDocument.Parse(json);
			foreach (JsonElement e in doc.RootElement.EnumerateArray())
			{
				string name = (e.TryGetProperty("name", out var n) ? (n.GetString() ?? "") : "");
				if (name.Length == 0)
				{
					continue;
				}
				string desc = (e.TryGetProperty("description", out var d) ? (d.GetString() ?? name) : name);
				int num;
				if (e.TryGetProperty("monitor_of_sink", out var mo) && mo.ValueKind == JsonValueKind.String)
				{
					string ms = mo.GetString();
					if (ms != null && ms.Length > 0)
					{
						num = ((ms != "n/a") ? 1 : 0);
						goto IL_0129;
					}
				}
				num = 0;
				goto IL_0129;
				IL_0129:
				bool monitor = (byte)num != 0;
				res.Add(new Dev(name, desc, VolumeOf(e), e.TryGetProperty("mute", out var m) && m.ValueKind == JsonValueKind.True, monitor || name.EndsWith(".monitor")));
			}
		}
		catch (Exception ex)
		{
			Log.Error("pactl " + kind, ex);
		}
		return res;
	}

	private static string AppKey(Stream s)
	{
		return Path.GetFileNameWithoutExtension(s.Exe).ToLowerInvariant();
	}

	public static object MixerSnapshot()
	{
		if (!Available)
		{
			throw new ApiException("Нужен pactl (пакет pulseaudio-utils) — он управляет звуком и в PulseAudio, и в PipeWire", 501);
		}
		string defSink = Os.Run("pactl", new _003C_003Ez__ReadOnlySingleElementList<string>("get-default-sink"), 2000).Out.Trim();
		string defSource = Os.Run("pactl", new _003C_003Ez__ReadOnlySingleElementList<string>("get-default-source"), 2000).Out.Trim();
		List<object> devices = new List<object>();
		foreach (Dev d in Devs("sinks"))
		{
			devices.Add(new
			{
				id = "sink:" + d.Name,
				name = d.Desc,
				flow = "render",
				isDefault = (d.Name == defSink),
				isDefaultComm = (d.Name == defSink),
				volume = (int)Math.Round(d.Volume * 100f),
				muted = d.Muted,
				cable = d.Name.Contains("null", StringComparison.OrdinalIgnoreCase),
				boost = (object)null,
				listen = (object)null
			});
		}
		foreach (Dev d2 in from x in Devs("sources")
			where !x.Monitor
			select x)
		{
			devices.Add(new
			{
				id = "source:" + d2.Name,
				name = d2.Desc,
				flow = "capture",
				isDefault = (d2.Name == defSource),
				isDefaultComm = (d2.Name == defSource),
				volume = (int)Math.Round(d2.Volume * 100f),
				muted = d2.Muted,
				cable = false,
				boost = (object)null,
				listen = (object)null
			});
		}
		var apps = (from g in Streams().GroupBy(AppKey)
			select new
			{
				key = g.Key,
				name = g.First().App,
				path = "",
				system = false,
				pids = g.Select((Stream s) => s.Pid).Distinct().ToList(),
				sessions = g.Count(),
				active = g.Any((Stream s) => s.Active),
				volume = (int)Math.Round(g.Max((Stream s) => s.Volume) * 100f),
				muted = g.All((Stream s) => s.Muted),
				devices = new List<string>(),
				render = "",
				capture = ""
			} into a
			orderby a.active descending
			select a).ThenBy(a => a.name, StringComparer.CurrentCultureIgnoreCase).ToList();
		return new
		{
			devices = devices,
			apps = apps,
			routing = true,
			micMeters = false
		};
	}

	private static (string Kind, string Name) Split(string id)
	{
		string text;
		if (!id.StartsWith("source:"))
		{
			string item;
			if (!id.StartsWith("sink:"))
			{
				item = id;
			}
			else
			{
				text = id;
				item = text.Substring(5, text.Length - 5);
			}
			return (Kind: "sink", Name: item);
		}
		text = id;
		return (Kind: "source", Name: text.Substring(7, text.Length - 7));
	}

	public static object SetDevice(string id, double? volume, bool? muted)
	{
		var (kind, name) = Split(id);
		if (volume.HasValue)
		{
			double v = volume.GetValueOrDefault();
			Os.Run("pactl", new _003C_003Ez__ReadOnlyArray<string>(new string[3]
			{
				"set-" + kind + "-volume",
				name,
				Pct((float)(v / 100.0))
			}), 2000);
		}
		if (muted.HasValue)
		{
			bool m = muted == true;
			Os.Run("pactl", new _003C_003Ez__ReadOnlyArray<string>(new string[3]
			{
				"set-" + kind + "-mute",
				name,
				m ? "1" : "0"
			}), 2000);
		}
		Dev d = Devs(kind + "s").FirstOrDefault((Dev x) => x.Name == name);
		return new
		{
			ok = (d != null),
			volume = ((!(d == null)) ? ((int)Math.Round(d.Volume * 100f)) : 0),
			muted = (d?.Muted ?? false)
		};
	}

	public static object SetApp(string key, double? volume, bool? muted)
	{
		int n = (from s in Streams()
			where AppKey(s) == key
			select s).Count((Stream s) =>
		{
			int index = s.Index;
			float? volume2;
			if (volume.HasValue)
			{
				double valueOrDefault = volume.GetValueOrDefault();
				volume2 = (float)(valueOrDefault / 100.0);
			}
			else
			{
				volume2 = null;
			}
			return SetStream(index, volume2, muted);
		});
		return new
		{
			ok = (n > 0),
			sessions = n
		};
	}

	public static object Route(string key, string flow, string? deviceId)
	{
		if (flow == "capture")
		{
			string target = ((deviceId == null) ? "@DEFAULT_SOURCE@" : Split(deviceId).Name);
			(int Exit, string Out) tuple = Os.Run("pactl", new _003C_003Ez__ReadOnlyArray<string>(new string[4] { "-f", "json", "list", "source-outputs" }), 3000);
			int code = tuple.Exit;
			string json = tuple.Out;
			int moved = 0;
			if (code == 0)
			{
				try
				{
					using JsonDocument doc = JsonDocument.Parse(json);
					foreach (JsonElement so in doc.RootElement.EnumerateArray())
					{
						JsonElement props = (so.TryGetProperty("properties", out var p) ? p : default(JsonElement));
						string bin = ((props.ValueKind == JsonValueKind.Object && props.TryGetProperty("application.process.binary", out var b)) ? (b.GetString() ?? "") : "");
						if (!(Path.GetFileNameWithoutExtension(bin).ToLowerInvariant() != key) && Os.Run("pactl", new _003C_003Ez__ReadOnlyArray<string>(new string[3]
						{
							"move-source-output",
							so.GetProperty("index").GetInt32().ToString(),
							target
						}), 2000).Exit == 0)
						{
							moved++;
						}
					}
				}
				catch
				{
				}
			}
			if (moved == 0)
			{
				throw new ApiException("Приложение сейчас не записывает звук");
			}
			return new
			{
				ok = true,
				processes = moved
			};
		}
		string sink = ((deviceId == null) ? "@DEFAULT_SINK@" : Split(deviceId).Name);
		List<Stream> streams = (from s in Streams()
			where AppKey(s) == key
			select s).ToList();
		if (streams.Count == 0)
		{
			throw new ApiException("Приложение не найдено — оно сейчас не воспроизводит звук");
		}
		int ok = Enumerable.Count(streams, (Stream s) => Os.Run("pactl", new _003C_003Ez__ReadOnlyArray<string>(new string[3]
		{
			"move-sink-input",
			s.Index.ToString(),
			sink
		}), 2000).Exit == 0);
		return new
		{
			ok = (ok > 0),
			processes = ok
		};
	}

	private static string Pct(float v)
	{
		return Math.Round(Math.Clamp(v, 0f, 1f) * 100f).ToString(CultureInfo.InvariantCulture) + "%";
	}
}
