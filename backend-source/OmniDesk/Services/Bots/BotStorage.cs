using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using OmniDesk.Core;

namespace OmniDesk.Services.Bots;

public sealed class BotStorage(DocStore docs, string botId)
{
	private const string Col = "botdata";

	private readonly ConcurrentDictionary<string, ConcurrentDictionary<string, object?>> _users = new ConcurrentDictionary<string, ConcurrentDictionary<string, object>>();

	private volatile bool _dirty;

	private readonly object _gate = new object();

	public ConcurrentDictionary<string, object?> Global { get; } = new ConcurrentDictionary<string, object>();

	public ConcurrentDictionary<string, string> Subscribers { get; } = new ConcurrentDictionary<string, string>();

	public IEnumerable<string> UserIds => _users.Keys;

	public void Load()
	{
		JsonObject doc = docs.Get("botdata", botId);
		if (doc == null)
		{
			return;
		}
		string key;
		object value;
		if (BotExpr.FromJson(doc["global"]) is Dictionary<string, object> g)
		{
			foreach (KeyValuePair<string, object> item in g)
			{
				item.Deconstruct(out key, out value);
				string k = key;
				object v = value;
				Global[k] = v;
			}
		}
		if (BotExpr.FromJson(doc["users"]) is Dictionary<string, object> us)
		{
			foreach (KeyValuePair<string, object> item2 in us)
			{
				item2.Deconstruct(out key, out value);
				string uid = key;
				object data = value;
				if (data is Dictionary<string, object> d)
				{
					_users[uid] = new ConcurrentDictionary<string, object>(d);
				}
			}
		}
		if (!(BotExpr.FromJson(doc["subscribers"]) is Dictionary<string, object> subs))
		{
			return;
		}
		foreach (KeyValuePair<string, object> item3 in subs)
		{
			item3.Deconstruct(out key, out value);
			string k2 = key;
			object v2 = value;
			Subscribers[k2] = BotExpr.Str(v2);
		}
	}

	public ConcurrentDictionary<string, object?> User(string userId)
	{
		return _users.GetOrAdd((userId.Length == 0) ? "_" : userId, (string _) => new ConcurrentDictionary<string, object>());
	}

	public void MarkDirty()
	{
		_dirty = true;
	}

	public void Flush(bool force = false)
	{
		if (!_dirty && !force)
		{
			return;
		}
		lock (_gate)
		{
			_dirty = false;
			JsonObject doc = new JsonObject
			{
				["global"] = BotExpr.ToJson(new Dictionary<string, object>(Global)),
				["users"] = BotExpr.ToJson(((IEnumerable<KeyValuePair<string, ConcurrentDictionary<string, object>>>)_users).ToDictionary((Func<KeyValuePair<string, ConcurrentDictionary<string, object>>, string>)((KeyValuePair<string, ConcurrentDictionary<string, object>> kv) => kv.Key), (Func<KeyValuePair<string, ConcurrentDictionary<string, object>>, object>)((KeyValuePair<string, ConcurrentDictionary<string, object>> kv) => new Dictionary<string, object>(kv.Value)))),
				["subscribers"] = BotExpr.ToJson(new Dictionary<string, string>(Subscribers))
			};
			try
			{
				docs.Put("botdata", doc, botId);
			}
			catch (Exception ex)
			{
				Log.Error("Бот " + botId + ": не удалось сохранить данные", ex);
			}
		}
	}

	public object Summary()
	{
		return new
		{
			global = BotExpr.Preview(new Dictionary<string, object>(Global)),
			users = _users.ToDictionary((KeyValuePair<string, ConcurrentDictionary<string, object>> kv) => kv.Key, (KeyValuePair<string, ConcurrentDictionary<string, object>> kv) => BotExpr.Preview(new Dictionary<string, object>(kv.Value))),
			subscribers = Subscribers.Count
		};
	}

	public void Clear()
	{
		Global.Clear();
		_users.Clear();
		Subscribers.Clear();
		Flush(force: true);
	}
}
