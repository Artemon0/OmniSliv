using System;
using System.IO;
using System.Text.Json.Nodes;
using System.Threading;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class UsageService
{
	private readonly string _file;

	private readonly object _gate = new object();

	private JsonObject _data;

	private long _dirtyAt;

	public UsageService(AppPaths paths)
	{
		_file = Path.Combine(paths.Data, "usage.json");
		try
		{
			_data = (JsonNode.Parse(File.ReadAllText(_file)) as JsonObject) ?? new JsonObject();
		}
		catch
		{
			_data = new JsonObject();
		}
		JsonObject data = _data;
		if (data["since"] == null)
		{
			JsonNode jsonNode = (data["since"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
		}
		data = _data;
		if (data["modules"] == null)
		{
			JsonNode jsonNode = (data["modules"] = new JsonObject());
		}
	}

	public void Track(string id, long ms, bool opened)
	{
		if (string.IsNullOrWhiteSpace(id) || id.Length > 40 || ms < 0)
		{
			return;
		}
		ms = Math.Min(ms, 21600000L);
		lock (_gate)
		{
			JsonObject mods = (JsonObject)_data["modules"];
			JsonObject m = (mods[id] as JsonObject) ?? new JsonObject
			{
				["opens"] = 0,
				["ms"] = 0L
			};
			if (opened)
			{
				m["opens"] = (m["opens"]?.GetValue<int>() ?? 0) + 1;
			}
			m["ms"] = (m["ms"]?.GetValue<long>() ?? 0) + ms;
			m["last"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
			mods[id] = m;
			if (_dirtyAt == 0L)
			{
				_dirtyAt = Environment.TickCount64;
			}
		}
		if (Environment.TickCount64 - Interlocked.Read(in _dirtyAt) > 20000)
		{
			Save();
		}
	}

	public void Save()
	{
		lock (_gate)
		{
			if (_dirtyAt == 0L)
			{
				return;
			}
			try
			{
				File.WriteAllText(_file, _data.ToJsonString());
				_dirtyAt = 0L;
			}
			catch
			{
			}
		}
	}

	public JsonObject Get()
	{
		lock (_gate)
		{
			return (JsonObject)_data.DeepClone();
		}
	}

	public void Reset()
	{
		lock (_gate)
		{
			_data = new JsonObject
			{
				["since"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
				["modules"] = new JsonObject()
			};
			_dirtyAt = 1L;
		}
		Save();
	}
}
