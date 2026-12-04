using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Win32;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class KeyRemapService(DocStore docs, HotkeyService hotkeys, EventHub hub, KeyboardProfile keyboard) : IHostedService
{
	public const string Col = "key-remaps";

	public static readonly List<RemapCatalogItem> Catalog;

	private static readonly Dictionary<string, int> AppKeys;

	private const string AppKeyRoot = "Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\AppKey";

	private const string BackupCol = "key-remaps-appkey";

	private static string? UiCommand
	{
		get
		{
			string c = Environment.GetEnvironmentVariable("OMNI_UI_CMD");
			if (c == null || c.Length <= 0)
			{
				return null;
			}
			return c;
		}
	}

	public Task StartAsync(CancellationToken ct)
	{
		EnsureDefaults();
		hotkeys.Triggered += OnHotkey;
		SyncBindings();
		return Task.CompletedTask;
	}

	public Task StopAsync(CancellationToken ct)
	{
		hotkeys.Triggered -= OnHotkey;
		return Task.CompletedTask;
	}

	private void EnsureDefaults()
	{
		List<KeyRemapRule> existing = List();
		if (existing.Count != 0)
		{
			return;
		}
		bool hasCalc = keyboard.Get().Keys.FirstOrDefault((KeyboardProfile.KeyInfo k) => k.Id == "calc")?.Status == "has";
		foreach (RemapCatalogItem item in Catalog)
		{
			KeyRemapRule rule = new KeyRemapRule
			{
				Id = item.Id,
				Key = item.Key,
				Title = item.Title,
				Enabled = ((item.Id == "calc") & hasCalc),
				Action = item.DefaultAction,
				CustomTarget = null
			};
			docs.PutAs("key-remaps", rule.Id, rule);
		}
	}

	public List<KeyRemapRule> List()
	{
		return (from r in docs.List("key-remaps").Select((JsonObject d) =>
			{
				try
				{
					return d.Deserialize<KeyRemapRule>(Json.Options);
				}
				catch
				{
					return (KeyRemapRule)null;
				}
			})
			where r != null
			select r).Cast<KeyRemapRule>().ToList();
	}

	public KeyRemapRule? Get(string id)
	{
		return docs.GetAs<KeyRemapRule>("key-remaps", id);
	}

	public void Save(KeyRemapRule rule)
	{
		docs.PutAs("key-remaps", rule.Id, rule);
		SyncBindings();
	}

	public void Toggle(string id, bool enabled)
	{
		KeyRemapRule r = Get(id);
		if (r == null)
		{
			RemapCatalogItem cat = Catalog.FirstOrDefault((RemapCatalogItem c) => c.Id == id);
			if (cat != null)
			{
				r = new KeyRemapRule
				{
					Id = cat.Id,
					Key = cat.Key,
					Title = cat.Title,
					Enabled = enabled,
					Action = cat.DefaultAction
				};
			}
		}
		if (r != null)
		{
			r.Enabled = enabled;
			Save(r);
		}
	}

	public void Reset(string id)
	{
		RemapCatalogItem cat = Catalog.FirstOrDefault((RemapCatalogItem c) => c.Id == id);
		if (cat != null)
		{
			KeyRemapRule r = new KeyRemapRule
			{
				Id = cat.Id,
				Key = cat.Key,
				Title = cat.Title,
				Enabled = false,
				Action = cat.DefaultAction
			};
			Save(r);
		}
		else
		{
			docs.Delete("key-remaps", id);
			SyncBindings();
		}
	}

	public void ResetAll()
	{
		foreach (KeyRemapRule rule in List())
		{
			if (Catalog.All((RemapCatalogItem c) => c.Id != rule.Id))
			{
				docs.Delete("key-remaps", rule.Id);
				continue;
			}
			rule.Enabled = false;
			rule.Action = Catalog.First((RemapCatalogItem c) => c.Id == rule.Id).DefaultAction;
			docs.PutAs("key-remaps", rule.Id, rule);
		}
		SyncBindings();
	}

	public void SyncBindings()
	{
		List<KeyRemapRule> active = (from r in List()
			where r.Enabled && !string.IsNullOrWhiteSpace(r.Key)
			select r).ToList();
		List<KeyValuePair<string, string>> pairs = active.Select((KeyRemapRule r) => new KeyValuePair<string, string>("remap." + r.Id, r.Key)).ToList();
		hotkeys.SetExtra("remaps", pairs);
		try
		{
			SyncAppKeys(active);
		}
		catch (Exception ex)
		{
			Log.Error("Переназначение клавиш: реестр AppKey", ex);
		}
	}

	private void SyncAppKeys(List<KeyRemapRule> active)
	{
		string ui = UiCommand;
		foreach (KeyValuePair<string, int> appKey in AppKeys)
		{
			var (id, num2) = appKey;
			bool on = ui != null && active.Any((KeyRemapRule r) => r.Id == id && r.Action != "block");
			string path = $"{"Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\AppKey"}\\{num2}";
			JsonObject ours = docs.Get("key-remaps-appkey", id);
			if (on)
			{
				string cmd = ui + " --omni-remap=" + id;
				using RegistryKey cur = Registry.CurrentUser.OpenSubKey(path);
				if (cur?.GetValue("ShellExecute") as string == cmd)
				{
					continue;
				}
				if (ours == null)
				{
					docs.Put("key-remaps-appkey", new JsonObject
					{
						["id"] = id,
						["existed"] = cur != null,
						["shellExecute"] = cur?.GetValue("ShellExecute") as string,
						["association"] = cur?.GetValue("Association") as string
					}, id);
				}
				using RegistryKey k = Registry.CurrentUser.CreateSubKey(path);
				k.SetValue("ShellExecute", cmd);
				try
				{
					k.DeleteValue("Association", throwOnMissingValue: false);
				}
				catch
				{
				}
				Log.Info($"Переназначение клавиш: клавиша приложения {num2} ({id}) → OmniDesk");
			}
			else
			{
				if (ours == null)
				{
					continue;
				}
				if (ours.Bool("existed"))
				{
					using RegistryKey k2 = Registry.CurrentUser.CreateSubKey(path);
					string se = ours.Str("shellExecute");
					if (se != null)
					{
						k2.SetValue("ShellExecute", se);
					}
					else
					{
						k2.DeleteValue("ShellExecute", throwOnMissingValue: false);
					}
					string assoc = ours.Str("association");
					if (assoc != null)
					{
						k2.SetValue("Association", assoc);
					}
				}
				else
				{
					Registry.CurrentUser.DeleteSubKeyTree(path, throwOnMissingSubKey: false);
				}
				docs.Delete("key-remaps-appkey", id);
				Log.Info($"Переназначение клавиш: клавиша приложения {num2} ({id}) — снова как в Windows");
			}
		}
	}

	private void OnHotkey(string id, bool down)
	{
		if (down && id.StartsWith("remap."))
		{
			string ruleId = id.Substring(6, id.Length - 6);
			KeyRemapRule rule = Get(ruleId);
			if (rule != null && rule.Enabled)
			{
				hub.Publish("system.remap", new
				{
					id = rule.Id,
					key = rule.Key,
					action = rule.Action,
					target = rule.CustomTarget
				});
			}
		}
	}

	public object State()
	{
		return new
		{
			catalog = Catalog,
			rules = List(),
			keyboard = keyboard.Get()
		};
	}

	static KeyRemapService()
	{
		int num = 9;
		List<RemapCatalogItem> list = new List<RemapCatalogItem>(num);
		CollectionsMarshal.SetCount(list, num);
		Span<RemapCatalogItem> span = CollectionsMarshal.AsSpan(list);
		int num2 = 0;
		span[num2] = new RemapCatalogItem
		{
			Id = "calc",
			Key = "LaunchApp2",
			Title = "Клавиша «Калькулятор»",
			DefaultWindows = "Калькулятор Windows (calc.exe)",
			DefaultAction = "calc",
			Icon = "calculator",
			VkCode = 183
		};
		num2++;
		span[num2] = new RemapCatalogItem
		{
			Id = "explorer",
			Key = "LaunchApp1",
			Title = "Клавиша «Мой компьютер»",
			DefaultWindows = "Проводник Windows (explorer.exe)",
			DefaultAction = "explorer",
			Icon = "folder-open",
			VkCode = 182
		};
		num2++;
		span[num2] = new RemapCatalogItem
		{
			Id = "mail",
			Key = "LaunchMail",
			Title = "Клавиша «Почта»",
			DefaultWindows = "Почта Windows / Outlook",
			DefaultAction = "mail",
			Icon = "mail",
			VkCode = 180
		};
		num2++;
		span[num2] = new RemapCatalogItem
		{
			Id = "media",
			Key = "LaunchMediaSelect",
			Title = "Клавиша «Медиаплеер»",
			DefaultWindows = "Проигрыватель Windows Media",
			DefaultAction = "player",
			Icon = "circle-play",
			VkCode = 181
		};
		num2++;
		span[num2] = new RemapCatalogItem
		{
			Id = "browser",
			Key = "BrowserHome",
			Title = "Клавиша «Домашняя страница»",
			DefaultWindows = "Браузер по умолчанию (Edge/Chrome)",
			DefaultAction = "downloader",
			Icon = "compass",
			VkCode = 172
		};
		num2++;
		span[num2] = new RemapCatalogItem
		{
			Id = "search",
			Key = "BrowserSearch",
			Title = "Клавиша «Поиск»",
			DefaultWindows = "Системный поиск Windows",
			DefaultAction = "palette",
			Icon = "search",
			VkCode = 170
		};
		num2++;
		span[num2] = new RemapCatalogItem
		{
			Id = "printscreen",
			Key = "PrintScreen",
			Title = "Клавиша Print Screen (снимок экрана)",
			DefaultWindows = "Ножницы Windows (Snipping Tool)",
			DefaultAction = "marker",
			Icon = "camera",
			VkCode = 44
		};
		num2++;
		span[num2] = new RemapCatalogItem
		{
			Id = "winexplorer",
			Key = "Win+E",
			Title = "Комбинация Win + E",
			DefaultWindows = "Проводник Windows",
			DefaultAction = "explorer",
			Icon = "folder",
			VkCode = 69
		};
		num2++;
		span[num2] = new RemapCatalogItem
		{
			Id = "winclipboard",
			Key = "Win+V",
			Title = "Комбинация Win + V",
			DefaultWindows = "Журнал буфера обмена Windows",
			DefaultAction = "clipboard",
			Icon = "clipboard-list",
			VkCode = 86
		};
		Catalog = list;
		AppKeys = new Dictionary<string, int>
		{
			["calc"] = 18,
			["explorer"] = 17,
			["mail"] = 15,
			["media"] = 16,
			["browser"] = 7,
			["search"] = 5
		};
	}
}
