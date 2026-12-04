using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace OmniDesk.Core;

public sealed class DocStore
{
	private sealed class Col
	{
		public readonly object Lock = new object();

		public readonly Dictionary<string, JsonObject> Docs = new Dictionary<string, JsonObject>();

		public string Dir = "";
	}

	private static readonly Regex NameRx = new Regex("^[a-z0-9_-]{1,48}$", RegexOptions.Compiled);

	private static readonly Regex IdRx = new Regex("^[A-Za-z0-9_.-]{1,80}$", RegexOptions.Compiled);

	private readonly string _root;

	private readonly ConcurrentDictionary<string, Col> _cols = new ConcurrentDictionary<string, Col>();

	public event Action<string, string, JsonObject?>? Changed;

	public DocStore(AppPaths paths)
	{
		_root = paths.Sub("store");
	}

	public static string NewId()
	{
		return Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).ToLowerInvariant();
	}

	private Col Load(string name)
	{
		if (!NameRx.IsMatch(name))
		{
			throw new ApiException("Недопустимое имя коллекции");
		}
		return _cols.GetOrAdd(name, (string n) =>
		{
			Col col = new Col
			{
				Dir = Path.Combine(_root, n)
			};
			Directory.CreateDirectory(col.Dir);
			foreach (string current in Directory.EnumerateFiles(col.Dir, "*.json"))
			{
				try
				{
					if (JsonNode.Parse(File.ReadAllText(current)) is JsonObject value)
					{
						col.Docs[Path.GetFileNameWithoutExtension(current)] = value;
					}
				}
				catch (Exception ex)
				{
					Log.Error("Повреждён документ " + current, ex);
				}
			}
			return col;
		});
	}

	private static void CheckId(string id)
	{
		if (!IdRx.IsMatch(id))
		{
			throw new ApiException("Недопустимый id документа");
		}
	}

	public List<JsonObject> List(string name)
	{
		Col c = Load(name);
		lock (c.Lock)
		{
			return c.Docs.Values.Select((JsonObject d) => (JsonObject)d.DeepClone()).ToList();
		}
	}

	public JsonObject? Get(string name, string id)
	{
		CheckId(id);
		Col c = Load(name);
		lock (c.Lock)
		{
			JsonObject d;
			return c.Docs.TryGetValue(id, out d) ? ((JsonObject)d.DeepClone()) : null;
		}
	}

	public JsonObject Put(string name, JsonObject doc, string? id = null)
	{
		if (id == null)
		{
			id = doc.Str("id") ?? NewId();
		}
		CheckId(id);
		Col c = Load(name);
		JsonObject saved;
		lock (c.Lock)
		{
			long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
			JsonObject copy = (JsonObject)doc.DeepClone();
			copy["id"] = id;
			if (c.Docs.TryGetValue(id, out JsonObject old) && old["createdAt"] != null)
			{
				copy["createdAt"] = old["createdAt"].DeepClone();
			}
			JsonObject jsonObject = copy;
			if (jsonObject["createdAt"] == null)
			{
				JsonNode jsonNode = (jsonObject["createdAt"] = now);
			}
			copy["updatedAt"] = now;
			string path = Path.Combine(c.Dir, id + ".json");
			string tmp = path + ".tmp";
			File.WriteAllText(tmp, copy.ToJsonString(Json.Options));
			File.Move(tmp, path, overwrite: true);
			c.Docs[id] = copy;
			saved = (JsonObject)copy.DeepClone();
		}
		Changed?.Invoke(name, id, saved);
		return saved;
	}

	public JsonObject Patch(string name, string id, JsonObject patch)
	{
		JsonObject cur = Get(name, id) ?? throw new ApiException("Документ не найден", 404);
		foreach (var (k, jsonNode2) in patch)
		{
			cur[k] = jsonNode2?.DeepClone();
		}
		return Put(name, cur, id);
	}

	public bool Delete(string name, string id)
	{
		CheckId(id);
		Col c = Load(name);
		bool removed;
		lock (c.Lock)
		{
			removed = c.Docs.Remove(id);
			string path = Path.Combine(c.Dir, id + ".json");
			if (File.Exists(path))
			{
				File.Delete(path);
			}
		}
		if (removed)
		{
			Changed?.Invoke(name, id, null);
		}
		return removed;
	}

	public List<T> ListAs<T>(string name)
	{
		return (from o in List(name)
			select o.Deserialize<T>(Json.Options) into x
			where x != null
			select (x)).ToList();
	}

	public T? GetAs<T>(string name, string id) where T : class
	{
		JsonObject? jsonObject = Get(name, id);
		if (jsonObject == null)
		{
			return null;
		}
		return jsonObject.Deserialize<T>(Json.Options);
	}

	public void PutAs<T>(string name, string id, T obj)
	{
		Put(name, JsonSerializer.SerializeToNode(obj, Json.Options).AsObject(), id);
	}
}
