using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using OmniDesk.Core;
using OmniDesk.Services.Audio;

namespace OmniDesk.Services;

public static class HotkeyCatalog
{
	private static readonly Dictionary<string, string> Global = new Dictionary<string, string>
	{
		["palette"] = "Палитра команд",
		["colorPicker"] = "Пипетка",
		["ruler"] = "Линейка",
		["marker"] = "Маркер на экране",
		["awake"] = "Переключить «Не спать»",
		["showMain"] = "Показать OmniDesk",
		["gbToggle"] = "Game Booster: подключить / отключить",
		["newNote"] = "Новая заметка",
		["voiceNote"] = "Голосовая заметка: начать / закончить запись",
		["clipboard"] = "Открыть буфер обмена",
		["crosshair"] = "Прицел: показать / убрать",
		["crosshairNext"] = "Прицел: следующий из моих",
		["streamer"] = "Режим стримера: включить / выключить",
		["ocrTranslate"] = "Перевод с экрана: выделить область",
		["ocrLive"] = "Живой перевод области экрана",
		["quickMixer"] = "Быстрый микшер (Аудио-студия)"
	};

	private static readonly Dictionary<string, string> Audio = new Dictionary<string, string>
	{
		["ptt"] = "Войсченджер: рация (пока зажата)",
		["bypass"] = "Войсченджер: эффекты вкл / выкл",
		["voice"] = "Войсченджер: включить / выключить",
		["nextPreset"] = "Войсченджер: следующий голос",
		["stopSounds"] = "Саундпад: остановить все звуки"
	};

	private static readonly Dictionary<string, string> Clicker = new Dictionary<string, string>
	{
		["toggle"] = "Автокликер: старт / стоп",
		["play"] = "Макрос: воспроизвести последний / стоп",
		["record"] = "Запись макроса: начать / закончить",
		["stop"] = "Автокликер и макросы: остановить всё"
	};

	private static readonly Dictionary<string, string> Media = new Dictionary<string, string>
	{
		["toggle"] = "Пауза / воспроизведение",
		["next"] = "Следующий трек",
		["prev"] = "Предыдущий трек",
		["stop"] = "Стоп",
		["seekFwd"] = "Перемотать вперёд",
		["seekBack"] = "Перемотать назад",
		["cycle"] = "Переключить приложение (по кругу)",
		["show"] = "Показать, что играет",
		["volUp"] = "Громче (выбранное приложение)",
		["volDown"] = "Тише (выбранное приложение)",
		["mute"] = "Без звука / со звуком"
	};

	private static readonly Dictionary<string, string> RemapActions = new Dictionary<string, string>
	{
		["calc"] = "Калькулятор OmniDesk",
		["clipboard"] = "Буфер обмена",
		["explorer"] = "Проводник OmniDesk",
		["mouse"] = "Ползунок сенсы мыши",
		["notes"] = "Быстрые заметки",
		["player"] = "Плеер",
		["audio"] = "Аудио-студия",
		["recorder"] = "Запись экрана: начать / остановить",
		["winsnip"] = "Ножницы Windows",
		["marker"] = "Снимок с пометками",
		["block"] = "Заблокирована (глушится)",
		["custom"] = "Своя программа или файл"
	};

	private static readonly string[] GroupOrder = new string[7] { "global", "remaps", "media", "audio", "soundpad", "clicker", "bots" };

	private static readonly Dictionary<string, (string Title, string Module)> Groups = new Dictionary<string, (string, string)>
	{
		["global"] = ("Общие (во всех программах)", "settings"),
		["remaps"] = ("Особые клавиши клавиатуры", "settings"),
		["media"] = ("Музыка и видео («Сейчас играет»)", "player"),
		["audio"] = ("Аудио-студия", "audio"),
		["soundpad"] = ("Саундпад", "audio"),
		["clicker"] = ("Автокликер и макросы", "clicker"),
		["bots"] = ("Конструктор ботов", "bots")
	};

	public static object List(IServiceProvider sp, string? find = null)
	{
		HotkeyService hk = sp.GetRequiredService<HotkeyService>();
		DocStore docs = sp.GetRequiredService<DocStore>();
		SettingsService settings = sp.GetRequiredService<SettingsService>();
		List<JsonObject> items = new List<JsonObject>();
		Lazy<Dictionary<string, string>> presets = new Lazy<Dictionary<string, string>>(() =>
		{
			try
			{
				return sp.GetRequiredService<AudioEngine>().Presets().ToDictionary((VoicePreset p) => p.Id, (VoicePreset p) => p.Name);
			}
			catch
			{
				return new Dictionary<string, string>();
			}
		});
		Dictionary<string, KeyRemapRule> remaps = sp.GetRequiredService<KeyRemapService>().List().ToDictionary((KeyRemapRule keyRemapRule) => keyRemapRule.Id);
		string key;
		foreach (var item in hk.Sources())
		{
			string group = item.Group;
			string id = item.Id;
			string text = item.Text;
			string note = null;
			bool editable = true;
			bool canDisable = true;
			string param = null;
			string title;
			switch (group)
			{
			case "global":
				title = Global.GetValueOrDefault(id, id);
				break;
			case "remaps":
			{
				string text3;
				if (!id.StartsWith("remap."))
				{
					text3 = id;
				}
				else
				{
					key = id;
					text3 = key.Substring(6, key.Length - 6);
				}
				string rid = text3;
				KeyRemapRule r = remaps.GetValueOrDefault(rid);
				RemapCatalogItem catalog = KeyRemapService.Catalog.FirstOrDefault((RemapCatalogItem c) => c.Id == rid);
				title = (r?.Title ?? catalog?.Title ?? rid) + " → " + RemapActions.GetValueOrDefault(r?.Action ?? "", r?.Action ?? "?");
				note = ((catalog != null) ? ("Обычно в Windows: " + catalog.DefaultWindows) : null);
				editable = catalog == null;
				param = "remaps";
				break;
			}
			case "media":
				if (id.StartsWith("media.key."))
				{
					Dictionary<string, string> media = Media;
					key = id;
					string key5 = key.Substring(10, key.Length - 10);
					key = id;
					title = "Медиаклавиша → «Сейчас играет»: " + media.GetValueOrDefault(key5, key.Substring(10, key.Length - 10));
					note = "Медиаклавиши клавиатуры отправляются в выбранное в «Сейчас играет» приложение";
					editable = false;
				}
				else
				{
					Dictionary<string, string> media2 = Media;
					key = id;
					string key6 = key.Substring(6, key.Length - 6);
					key = id;
					title = media2.GetValueOrDefault(key6, key.Substring(6, key.Length - 6));
				}
				break;
			case "audio":
				if (id.StartsWith("audio.preset."))
				{
					Dictionary<string, string> value = presets.Value;
					key = id;
					string key3 = key.Substring(13, key.Length - 13);
					key = id;
					title = "Голос «" + value.GetValueOrDefault(key3, key.Substring(13, key.Length - 13)) + "»";
				}
				else
				{
					Dictionary<string, string> audio = Audio;
					key = id;
					string key4 = key.Substring(6, key.Length - 6);
					key = id;
					title = audio.GetValueOrDefault(key4, key.Substring(6, key.Length - 6));
				}
				break;
			case "soundpad":
			{
				if (id == "pad.stop")
				{
					title = Audio["stopSounds"];
					break;
				}
				key = id;
				string text2 = docs.Get("soundpad", key.Substring(4, key.Length - 4))?.Str("name");
				if (text2 == null)
				{
					key = id;
					text2 = key.Substring(4, key.Length - 4);
				}
				title = "Звук «" + text2 + "»";
				break;
			}
			case "clicker":
			{
				if (id.StartsWith("macro:"))
				{
					key = id;
					title = "Макрос «" + (docs.Get("macros", key.Substring(6, key.Length - 6))?.Str("name") ?? "без имени") + "»";
					break;
				}
				Dictionary<string, string> clicker = Clicker;
				key = id;
				string key2 = key.Substring(8, key.Length - 8);
				key = id;
				title = clicker.GetValueOrDefault(key2, key.Substring(8, key.Length - 8));
				break;
			}
			case "bots":
				title = "Бот: блок «Горячая клавиша»";
				note = "Меняется в схеме бота";
				editable = false;
				canDisable = false;
				break;
			default:
				title = id;
				editable = false;
				canDisable = false;
				break;
			}
			items.Add(new JsonObject
			{
				["id"] = id,
				["group"] = group,
				["groupTitle"] = Groups.GetValueOrDefault(group).Title ?? group,
				["module"] = Groups.GetValueOrDefault(group).Module ?? param,
				["title"] = title,
				["keys"] = text,
				["norm"] = HotkeyService.Normalize(text),
				["editable"] = editable,
				["canDisable"] = canDisable,
				["note"] = note
			});
		}
		if (settings.At("localHotkeys") is JsonObject local)
		{
			foreach (KeyValuePair<string, JsonNode> item2 in local)
			{
				item2.Deconstruct(out key, out var value2);
				string id2 = key;
				JsonNode v = value2;
				if (v is JsonValue jv && jv.TryGetValue<string>(out string s) && !string.IsNullOrWhiteSpace(s))
				{
					List<JsonObject> list = items;
					JsonObject jsonObject = new JsonObject();
					jsonObject["id"] = "local." + id2;
					jsonObject["group"] = "local";
					jsonObject["groupTitle"] = "В окне OmniDesk";
					jsonObject["module"] = "settings";
					JsonObject jsonObject2 = jsonObject;
					if (id2 == "quick")
					{
						key = "Быстрые команды";
					}
					else
					{
						key = ((!(id2 == "sidebar")) ? id2 : "Свернуть меню");
					}
					jsonObject2["title"] = key;
					jsonObject["keys"] = s;
					jsonObject["norm"] = HotkeyService.Normalize(s);
					jsonObject["editable"] = true;
					jsonObject["canDisable"] = true;
					list.Add(jsonObject);
				}
			}
		}
		HashSet<JsonObject> dup = (from node in items
			where node.Str("norm") != null && node.Str("group") != "local"
			group node by node.Str("norm") into g
			where g.Count() > 1
			select g).SelectMany((IGrouping<string, JsonObject> g) => g).ToHashSet();
		foreach (JsonObject i in dup)
		{
			i["conflict"] = true;
		}
		List<string> order = GroupOrder.Append("local").ToList();
		return new
		{
			hookActive = (hk.Active || !OperatingSystem.IsWindows()),
			find = ((find == null) ? null : HotkeyService.Normalize(find)),
			items = from node in items
				orderby order.IndexOf(node.Str("group") ?? ""), node.Str("title")
				select node
		};
	}

	public static object Set(IServiceProvider sp, string id, string? keys)
	{
		SettingsService settings = sp.GetRequiredService<SettingsService>();
		DocStore docs = sp.GetRequiredService<DocStore>();
		keys = (string.IsNullOrWhiteSpace(keys) ? "" : keys.Trim());
		if (keys.Length > 0 && HotkeyService.Normalize(keys) == null)
		{
			throw new ApiException("Не понял сочетание");
		}
		if (id.StartsWith("local."))
		{
			string[] array = new string[2] { "localHotkeys", null };
			string text = id;
			array[1] = text.Substring(6, text.Length - 6);
			settings.Patch(Patch(array));
		}
		else if (id.StartsWith("remap."))
		{
			KeyRemapService remap = sp.GetRequiredService<KeyRemapService>();
			string text = id;
			string rid = text.Substring(6, text.Length - 6);
			if (keys.Length == 0)
			{
				remap.Toggle(rid, enabled: false);
			}
			else
			{
				KeyRemapRule r = remap.Get(rid) ?? throw new ApiException("Не найдено", 404);
				if (KeyRemapService.Catalog.Any((RemapCatalogItem c) => c.Id == rid))
				{
					throw new ApiException("У этой клавиши своё сочетание — её можно только выключить");
				}
				r.Key = keys;
				remap.Save(r);
			}
		}
		else if (id.StartsWith("media.key."))
		{
			if (keys.Length != 0)
			{
				throw new ApiException("Медиаклавиши можно только выключить");
			}
			settings.Patch(new JsonObject { ["media"] = new JsonObject { ["interceptKeys"] = false } });
		}
		else if (id.StartsWith("media."))
		{
			string[] array2 = new string[3] { "media", "hotkeys", null };
			string text = id;
			array2[2] = text.Substring(6, text.Length - 6);
			settings.Patch(Patch(array2));
		}
		else if (id.StartsWith("audio.preset."))
		{
			string text = id;
			string pid = text.Substring(13, text.Length - 13);
			JsonObject d = docs.Get("audio-presets", pid) ?? new JsonObject { ["id"] = pid };
			d["hotkey"] = keys;
			docs.Put("audio-presets", d, pid);
		}
		else if (id == "pad.stop")
		{
			settings.Patch(Patch(new string[3] { "audio", "hotkeys", "stopSounds" }));
		}
		else if (id.StartsWith("audio."))
		{
			string[] array3 = new string[3] { "audio", "hotkeys", null };
			string text = id;
			array3[2] = text.Substring(6, text.Length - 6);
			settings.Patch(Patch(array3));
		}
		else if (id.StartsWith("pad."))
		{
			string text = id;
			SetDoc("soundpad", text.Substring(4, text.Length - 4));
		}
		else if (id.StartsWith("clicker."))
		{
			string[] array4 = new string[3] { "clicker", "hotkeys", null };
			string text = id;
			array4[2] = text.Substring(8, text.Length - 8);
			settings.Patch(Patch(array4));
		}
		else if (id.StartsWith("macro:"))
		{
			string text = id;
			SetDoc("macros", text.Substring(6, text.Length - 6));
		}
		else
		{
			if (id.StartsWith("bot:"))
			{
				throw new ApiException("Это сочетание задаётся в схеме бота — откройте «Конструктор ботов»");
			}
			if (!Global.ContainsKey(id) && (!(settings.At("hotkeys") is JsonObject hk) || !hk.ContainsKey(id)))
			{
				throw new ApiException("Неизвестное сочетание");
			}
			settings.Patch(Patch(new string[2] { "hotkeys", id }));
		}
		return new
		{
			ok = true
		};
		JsonObject Patch(params string[] path)
		{
			JsonNode leaf = JsonValue.Create(keys);
			for (int i = path.Length - 1; i >= 0; i--)
			{
				leaf = new JsonObject { [path[i]] = leaf };
			}
			return (JsonObject)leaf;
		}
		void SetDoc(string col, string docId)
		{
			JsonObject d2 = docs.Get(col, docId) ?? throw new ApiException("Не найдено", 404);
			d2["hotkey"] = ((keys.Length == 0) ? null : keys);
			docs.Put(col, d2, docId);
		}
	}
}
