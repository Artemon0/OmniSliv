using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;

namespace OmniDesk.Core;

public sealed class SettingsService
{
	private readonly string _file;

	private readonly string _backupDir;

	private readonly object _lock = new object();

	private JsonObject _data;

	private DateTime _lastWrite;

	private DateTime _lastBackup;

	private const int KeepBackups = 40;

	public event Action<JsonObject>? Changed;

	private static JsonObject Defaults()
	{
		JsonObject jsonObject = new JsonObject
		{
			["theme"] = "dark",
			["accent"] = "#7c5cff",
			["language"] = "ru",
			["closeToTray"] = true,
			["startMinimized"] = false,
			["autostart"] = false,
			["hotkeys"] = new JsonObject
			{
				["palette"] = "Ctrl+Alt+Space",
				["colorPicker"] = "Ctrl+Alt+C",
				["ruler"] = "Ctrl+Alt+R",
				["marker"] = "Ctrl+Alt+M",
				["awake"] = "Ctrl+Alt+K",
				["showMain"] = "Ctrl+Alt+O",
				["gbToggle"] = "",
				["newNote"] = "",
				["voiceNote"] = "",
				["clipboard"] = "",
				["crosshair"] = "Ctrl+Alt+X",
				["crosshairNext"] = "",
				["streamer"] = "",
				["ocrTranslate"] = "Ctrl+Alt+T",
				["ocrLive"] = ""
			},
			["localHotkeys"] = new JsonObject
			{
				["quick"] = "Ctrl+K",
				["sidebar"] = "Ctrl+B"
			},
			["ai"] = new JsonObject
			{
				["provider"] = "openai",
				["temperature"] = 0.7,
				["systemPrompt"] = "Ты полезный ассистент внутри приложения OmniDesk. Отвечай кратко и по делу, на языке пользователя.",
				["providers"] = new JsonObject
				{
					["openai"] = new JsonObject
					{
						["baseUrl"] = "https://api.openai.com/v1",
						["model"] = "gpt-4o-mini"
					},
					["anthropic"] = new JsonObject
					{
						["baseUrl"] = "https://api.anthropic.com",
						["model"] = "claude-opus-5-5"
					},
					["gemini"] = new JsonObject
					{
						["baseUrl"] = "https://generativelanguage.googleapis.com/v1beta",
						["model"] = "",
						["keyId"] = ""
					},
					["ollama"] = new JsonObject
					{
						["baseUrl"] = "http://127.0.0.1:11434",
						["model"] = "llama3.1"
					},
					["custom"] = new JsonObject
					{
						["baseUrl"] = "http://127.0.0.1:1234/v1",
						["model"] = "local-model"
					},
					["openrouter"] = new JsonObject
					{
						["baseUrl"] = "https://openrouter.ai/api/v1",
						["model"] = "openrouter/auto"
					},
					["groq"] = new JsonObject
					{
						["baseUrl"] = "https://api.groq.com/openai/v1",
						["model"] = "llama-3.3-70b-versatile"
					},
					["deepseek"] = new JsonObject
					{
						["baseUrl"] = "https://api.deepseek.com/v1",
						["model"] = "deepseek-chat"
					},
					["mistral"] = new JsonObject
					{
						["baseUrl"] = "https://api.mistral.ai/v1",
						["model"] = "mistral-small-latest"
					}
				},
				["rotation"] = new JsonObject
				{
					["strategy"] = "failover",
					["cooldownSec"] = 60,
					["quotaCooldownMin"] = 60,
					["firstTokenTimeoutSec"] = 60,
					["idleTimeoutSec"] = 120,
					["maxAttempts"] = 8
				},
				["chain"] = new JsonArray()
			},
			["translator"] = new JsonObject
			{
				["from"] = "auto",
				["to"] = "ru"
			}
		};
		JsonObject jsonObject2 = new JsonObject { ["base"] = "rub" };
		_003C_003Ey__InlineArray8<JsonNode> buffer = default;
		buffer[0] = "usd";
		buffer[1] = "eur";
		buffer[2] = "rub";
		buffer[3] = "cny";
		buffer[4] = "gbp";
		buffer[5] = "jpy";
		buffer[6] = "kzt";
		buffer[7] = "btc";
		jsonObject2["favorites"] = new JsonArray(buffer);
		jsonObject["currency"] = jsonObject2;
		jsonObject["picker"] = new JsonObject
		{
			["format"] = "hex",
			["history"] = new JsonArray()
		};
		jsonObject["booster"] = new JsonObject
		{
			["killList"] = new JsonArray(),
			["powerPlan"] = "",
			["trimMemory"] = true
		};
		jsonObject["clicker"] = new JsonObject
		{
			["hotkeys"] = new JsonObject
			{
				["toggle"] = "Ctrl+F6",
				["play"] = "Ctrl+F7",
				["record"] = "Ctrl+F8",
				["stop"] = ""
			},
			["record"] = new JsonObject
			{
				["moves"] = true,
				["moveIntervalMs"] = 15,
				["clicks"] = true,
				["keys"] = true,
				["wheel"] = true
			}
		};
		JsonObject jsonObject3 = new JsonObject
		{
			["enabled"] = true,
			["images"] = true,
			["keepDays"] = 0
		};
		_003C_003Ey__InlineArray5<JsonNode> buffer2 = default;
		buffer2[0] = "keepass";
		buffer2[1] = "keepassxc";
		buffer2[2] = "1password";
		buffer2[3] = "bitwarden";
		buffer2[4] = "enpass";
		jsonObject3["ignoreApps"] = new JsonArray(buffer2);
		jsonObject["clipboard"] = jsonObject3;
		jsonObject["media"] = new JsonObject
		{
			["mode"] = "smart",
			["pinned"] = null,
			["priority"] = new JsonArray(),
			["fallback"] = "smart",
			["ignore"] = new JsonArray(),
			["blipSeconds"] = 5,
			["interceptKeys"] = true,
			["hotkeys"] = new JsonObject
			{
				["toggle"] = "",
				["next"] = "",
				["prev"] = "",
				["stop"] = "",
				["seekFwd"] = "",
				["seekBack"] = "",
				["cycle"] = "",
				["show"] = "",
				["volUp"] = "",
				["volDown"] = "",
				["mute"] = ""
			},
			["seekStep"] = 10,
			["notifyTrack"] = false,
			["osd"] = true,
			["tray"] = true,
			["includeOmni"] = true,
			["volumeStep"] = 5,
			["volumeMaster"] = true,
			["appVolume"] = true,
			["yandexAuto"] = true,
			["names"] = new JsonObject(),
			["seen"] = new JsonObject()
		};
		jsonObject["usb"] = new JsonObject
		{
			["notifyConnect"] = true,
			["conflict"] = "rename"
		};
		JsonObject jsonObject4 = new JsonObject
		{
			["enabled"] = true,
			["intervalHours"] = 4,
			["notify"] = true
		};
		_003C_003Ey__InlineArray4<JsonNode> buffer3 = default;
		buffer3[0] = "epic";
		buffer3[1] = "steam";
		buffer3[2] = "gog";
		buffer3[3] = "prime";
		jsonObject4["notifyPlatforms"] = new JsonArray(buffer3);
		jsonObject4["notifyTypes"] = new JsonArray((JsonNode?)"game");
		jsonObject4["notifyGenres"] = new JsonArray();
		jsonObject4["notifyUpcoming"] = false;
		jsonObject4["minWorth"] = 0;
		jsonObject["giveaways"] = jsonObject4;
		jsonObject["crosshair"] = new JsonObject
		{
			["enabled"] = false,
			["active"] = "",
			["display"] = "",
			["offsetX"] = 0,
			["offsetY"] = 0,
			["hideCapture"] = false,
			["profiles"] = new JsonArray()
		};
		jsonObject["streamer"] = new JsonObject
		{
			["manual"] = false,
			["auto"] = true,
			["discord"] = true,
			["obs"] = true,
			["anyCapture"] = false,
			["reveal"] = "click",
			["maskNotify"] = true,
			["hideWindows"] = false,
			["hide"] = new JsonObject
			{
				["clipboard"] = true,
				["secrets"] = true,
				["ai"] = true,
				["notes"] = true,
				["paths"] = true
			}
		};
		_003C_003Ey__InlineArray4<JsonNode> buffer4 = default;
		buffer4[0] = "Europe/Moscow";
		buffer4[1] = "Europe/London";
		buffer4[2] = "America/New_York";
		buffer4[3] = "Asia/Tokyo";
		jsonObject["clocks"] = new JsonArray(buffer4);
		jsonObject["widgets"] = new JsonArray();
		return jsonObject;
	}

	public SettingsService(AppPaths paths)
	{
		_file = Path.Combine(paths.Data, "settings.json");
		_backupDir = Path.Combine(paths.Data, "settings-backups");
		_data = Defaults();
		try
		{
			if (File.Exists(_file))
			{
				_lastWrite = File.GetLastWriteTimeUtc(_file);
				if (JsonNode.Parse(File.ReadAllText(_file)) is JsonObject saved)
				{
					Merge(_data, saved);
				}
			}
		}
		catch (Exception ex)
		{
			Log.Error("Не удалось прочитать settings.json", ex);
			Backup("unreadable");
		}
	}

	private void Backup(string? tag = null)
	{
		try
		{
			if (!File.Exists(_file))
			{
				return;
			}
			Directory.CreateDirectory(_backupDir);
			string name = $"settings-{DateTime.Now:yyyyMMdd-HHmmss-fff}{((tag != null) ? ("-" + tag) : "")}.json";
			File.Copy(_file, Path.Combine(_backupDir, name), overwrite: true);
			_lastBackup = DateTime.UtcNow;
			foreach (FileInfo old in (from f in new DirectoryInfo(_backupDir).GetFiles("settings-*.json")
				orderby f.Name descending
				select f).Skip(40))
			{
				try
				{
					old.Delete();
				}
				catch
				{
				}
			}
		}
		catch (Exception ex)
		{
			Log.Error("Настройки: копия settings.json", ex);
		}
	}

	private void CheckExternal()
	{
		try
		{
			if (File.Exists(_file) && !(_lastWrite == default(DateTime)) && !(File.GetLastWriteTimeUtc(_file) == _lastWrite))
			{
				JsonObject theirs = JsonNode.Parse(File.ReadAllText(_file)) as JsonObject;
				HashSet<string> ours = _data.Select((KeyValuePair<string, JsonNode> kv) => kv.Key).ToHashSet();
				HashSet<string> keys = ((theirs != null) ? theirs.Select((KeyValuePair<string, JsonNode> kv) => kv.Key).ToHashSet() : null) ?? new HashSet<string>();
				List<string> gone = ours.Where((string k) => !keys.Contains(k)).ToList();
				List<string> added = keys.Where((string k) => !ours.Contains(k)).ToList();
				Log.Info($"Настройки: settings.json изменён другим процессом ({File.GetLastWriteTime(_file):HH:mm:ss}); нет разделов: [{string.Join(", ", gone)}], новые: [{string.Join(", ", added)}] — их версия сохранена в settings-backups, записываю свою");
				Backup("external");
			}
		}
		catch (Exception ex)
		{
			Log.Error("Настройки: проверка settings.json", ex);
		}
	}

	public JsonObject Get()
	{
		lock (_lock)
		{
			return (JsonObject)_data.DeepClone();
		}
	}

	public JsonNode? At(string path)
	{
		lock (_lock)
		{
			JsonNode cur = _data;
			string[] array = path.Split('.');
			foreach (string part in array)
			{
				if (!(cur is JsonObject o) || !o.TryGetPropertyValue(part, out cur))
				{
					return null;
				}
			}
			return cur?.DeepClone();
		}
	}

	public string Str(string path, string def = "")
	{
		if (!(At(path) is JsonValue v) || !v.TryGetValue<string>(out string s))
		{
			return def;
		}
		return s;
	}

	public JsonObject Patch(JsonObject patch)
	{
		JsonObject snapshot;
		lock (_lock)
		{
			Merge(_data, patch);
			CheckExternal();
			if (DateTime.UtcNow - _lastBackup > TimeSpan.FromMinutes(1L))
			{
				Backup();
			}
			File.WriteAllText(_file + ".tmp", _data.ToJsonString(Json.Pretty));
			File.Move(_file + ".tmp", _file, overwrite: true);
			try
			{
				_lastWrite = File.GetLastWriteTimeUtc(_file);
			}
			catch
			{
			}
			snapshot = (JsonObject)_data.DeepClone();
		}
		Changed?.Invoke(snapshot);
		return snapshot;
	}

	public JsonObject Reset()
	{
		JsonObject snapshot;
		lock (_lock)
		{
			Backup("before-reset");
			_data = Defaults();
			File.WriteAllText(_file + ".tmp", _data.ToJsonString(Json.Pretty));
			File.Move(_file + ".tmp", _file, overwrite: true);
			try
			{
				_lastWrite = File.GetLastWriteTimeUtc(_file);
			}
			catch
			{
			}
			snapshot = (JsonObject)_data.DeepClone();
		}
		Log.Info("Настройки сброшены по умолчанию (копия прежних — в settings-backups)");
		Changed?.Invoke(snapshot);
		return snapshot;
	}

	private static void Merge(JsonObject target, JsonObject patch)
	{
		foreach (var (k, v) in patch)
		{
			if (v is JsonObject po && target[k] is JsonObject to)
			{
				Merge(to, po);
			}
			else
			{
				target[k] = v?.DeepClone();
			}
		}
	}
}
