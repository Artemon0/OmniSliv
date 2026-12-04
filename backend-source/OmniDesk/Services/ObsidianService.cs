using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class ObsidianService(SettingsService settings, DocStore store)
{
	public sealed record Vault(string Name, string Path, bool Detected, bool Default = false);

	private static readonly Regex TagRx = new Regex("(^|\\s)#([\\p{L}\\d_/-]{2,40})", RegexOptions.Compiled);

	private static string DefaultVaultPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Personal), "OmniDesk Obsidian");

	private static string? EnsureDefaultVault()
	{
		try
		{
			string p = DefaultVaultPath;
			if (!Directory.Exists(p))
			{
				Directory.CreateDirectory(p);
				File.WriteAllText(Path.Combine(p, "Добро пожаловать.md"), "# Хранилище OmniDesk\n\nЭту папку OmniDesk создал сам — это хранилище Obsidian по умолчанию. Заметки лежат здесь обычными файлами .md.\n\n- Писать можно и в OmniDesk («Заметки» → источник «Obsidian»), и в самом Obsidian: «Open folder as vault» → эта папка.\n- Ссылки между заметками — [[Название заметки]].\n- Другие хранилища подключаются в «Заметках» кнопкой «Подключить папку».\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
				Log.Info("Obsidian: создано хранилище по умолчанию " + p);
			}
			return p;
		}
		catch (Exception ex)
		{
			Log.Error("Obsidian: хранилище по умолчанию", ex);
			return null;
		}
	}

	public List<Vault> Vaults()
	{
		List<Vault> list = new List<Vault>();
		string def = EnsureDefaultVault();
		if (def != null)
		{
			list.Add(new Vault("OmniDesk Obsidian", def, Detected: false, Default: true));
		}
		try
		{
			string cfg = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "obsidian", "obsidian.json");
			if (File.Exists(cfg) && JsonNode.Parse(File.ReadAllText(cfg))?["vaults"] is JsonObject vs)
			{
				foreach (var (_, v) in vs)
				{
					string p = v?.Str("path");
					if (p != null && Directory.Exists(p) && !list.Any((Vault x) => x.Path.Equals(p, StringComparison.OrdinalIgnoreCase)))
					{
						list.Add(new Vault(Path.GetFileName(p.TrimEnd('\\')), p, Detected: true));
					}
				}
			}
		}
		catch
		{
		}
		foreach (JsonNode n in (settings.At("notes.obsidianVaults") as JsonArray) ?? new JsonArray())
		{
			string p2 = (string?)n;
			if (p2 != null && Directory.Exists(p2) && !list.Any((Vault vault) => vault.Path.Equals(p2, StringComparison.OrdinalIgnoreCase)))
			{
				list.Add(new Vault(Path.GetFileName(p2.TrimEnd('\\')), p2, Detected: false));
			}
		}
		return list;
	}

	public object AddVault(string path)
	{
		path = FileSystemService.CheckPath(path);
		if (!Directory.Exists(path))
		{
			throw new ApiException("Папка не найдена", 404);
		}
		JsonArray arr = (settings.At("notes.obsidianVaults") as JsonArray) ?? new JsonArray();
		if (!arr.Any((JsonNode x) => string.Equals((string?)x, path, StringComparison.OrdinalIgnoreCase)))
		{
			arr.Add(path);
		}
		settings.Patch(new JsonObject { ["notes"] = new JsonObject { ["obsidianVaults"] = arr.DeepClone() } });
		return Vaults();
	}

	private string VaultRoot(string vault)
	{
		Vault v = Vaults().FirstOrDefault((Vault x) => x.Path.Equals(vault, StringComparison.OrdinalIgnoreCase)) ?? throw new ApiException("Хранилище не подключено", 404);
		return Path.GetFullPath(v.Path).TrimEnd('\\');
	}

	private string Full(string vault, string rel)
	{
		string root = VaultRoot(vault);
		string full = Path.GetFullPath(Path.Combine(root, rel.Replace('/', '\\')));
		if (!full.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase))
		{
			throw new ApiException("Путь вне хранилища");
		}
		if (!full.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
		{
			throw new ApiException("Только заметки .md");
		}
		if (full.Contains("\\.obsidian\\", StringComparison.OrdinalIgnoreCase))
		{
			throw new ApiException("Служебная папка Obsidian");
		}
		return full;
	}

	public object Notes(string vault)
	{
		string root = VaultRoot(vault);
		EnumerationOptions opts = new EnumerationOptions
		{
			RecurseSubdirectories = true,
			IgnoreInaccessible = true,
			AttributesToSkip = (FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint)
		};
		return (from n in (from f in Directory.EnumerateFiles(root, "*.md", opts)
				where !f.Contains("\\.obsidian\\", StringComparison.OrdinalIgnoreCase) && !f.Contains("\\.trash\\", StringComparison.OrdinalIgnoreCase)
				select f).Take(20000).Select((string f) =>
			{
				FileInfo fileInfo = new FileInfo(f);
				string input = "";
				try
				{
					using StreamReader streamReader = new StreamReader(f, Encoding.UTF8);
					char[] array = new char[1500];
					input = new string(array, 0, streamReader.Read(array, 0, array.Length));
				}
				catch
				{
				}
				string text = Path.GetRelativePath(root, f).Replace('\\', '/');
				string input2 = Regex.Replace(input, "^---\\r?\\n.*?\\r?\\n---\\r?\\n", "", RegexOptions.Singleline);
				string? fileNameWithoutExtension = Path.GetFileNameWithoutExtension(f);
				string folder = Path.GetDirectoryName(text)?.Replace('\\', '/') ?? "";
				long modified = new DateTimeOffset(fileInfo.LastWriteTimeUtc).ToUnixTimeMilliseconds();
				long length = fileInfo.Length;
				string text2 = Regex.Replace(input2, "[#*`>\\[\\]_-]+", " ").Trim();
				return new
				{
					rel = text,
					title = fileNameWithoutExtension,
					folder = folder,
					modified = modified,
					size = length,
					snippet = ((text2.Length > 140) ? text2.Substring(0, 140) : Regex.Replace(input2, "[#*`>\\[\\]_-]+", " ").Trim()),
					tags = (from m in TagRx.Matches(input)
						select m.Groups[2].Value.ToLowerInvariant()).Distinct().Take(10).ToList()
				};
			})
			orderby n.modified descending
			select n).ToList();
	}

	public object Read(string vault, string rel)
	{
		string f = Full(vault, rel);
		if (!File.Exists(f))
		{
			throw new ApiException("Заметка не найдена — возможно, её переименовали в Obsidian", 404);
		}
		return new
		{
			rel = rel,
			text = File.ReadAllText(f, Encoding.UTF8),
			modified = new DateTimeOffset(File.GetLastWriteTimeUtc(f)).ToUnixTimeMilliseconds()
		};
	}

	public object Write(string vault, string rel, string text, long? expected, bool force)
	{
		string f = Full(vault, rel);
		if (!force && expected.HasValue)
		{
			long exp = expected.GetValueOrDefault();
			if (File.Exists(f))
			{
				long now = new DateTimeOffset(File.GetLastWriteTimeUtc(f)).ToUnixTimeMilliseconds();
				if (Math.Abs(now - exp) > 1500)
				{
					throw new ApiException("Заметку изменили в Obsidian, пока она была открыта здесь", 409);
				}
			}
		}
		Directory.CreateDirectory(Path.GetDirectoryName(f));
		File.WriteAllText(f + ".omnitmp", text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
		File.Move(f + ".omnitmp", f, overwrite: true);
		return new
		{
			rel = rel,
			modified = new DateTimeOffset(File.GetLastWriteTimeUtc(f)).ToUnixTimeMilliseconds()
		};
	}

	private static string SafeName(string s)
	{
		s = string.Concat((s ?? "").Select((char c) =>
		{
			bool flag = Path.GetInvalidFileNameChars().Contains(c);
			bool flag2 = flag;
			if (!flag2)
			{
				bool flag3;
				switch (c)
				{
				case '#':
				case '[':
				case ']':
				case '^':
				case '|':
					flag3 = true;
					break;
				default:
					flag3 = false;
					break;
				}
				flag2 = flag3;
			}
			return (!flag2) ? c : ' ';
		})).Trim().TrimEnd('.');
		if (s.Length != 0)
		{
			if (s.Length <= 120)
			{
				return s;
			}
			return s.Substring(0, 120);
		}
		return "Без названия";
	}

	private string UniqueRel(string vault, string folder, string name)
	{
		string root = VaultRoot(vault);
		int i = 1;
		string rel;
		while (true)
		{
			rel = ((folder.Length > 0) ? (folder.Trim('/') + "/") : "") + ((i == 1) ? name : $"{name} {i}") + ".md";
			if (!File.Exists(Path.Combine(root, rel.Replace('/', '\\'))))
			{
				break;
			}
			i++;
		}
		return rel;
	}

	public object Create(string vault, string? folder, string title, string? text)
	{
		string rel = UniqueRel(vault, folder ?? "", SafeName(title));
		return Write(vault, rel, text ?? "", null, force: true);
	}

	public object Rename(string vault, string rel, string title)
	{
		string f = Full(vault, rel);
		string folder = Path.GetDirectoryName(rel.Replace('\\', '/'))?.Replace('\\', '/') ?? "";
		string newRel = UniqueRel(vault, folder, SafeName(title));
		File.Move(f, Full(vault, newRel));
		return new
		{
			rel = newRel
		};
	}

	public object Delete(string vault, string rel)
	{
		Trash.Send(new _003C_003Ez__ReadOnlySingleElementList<string>(Full(vault, rel)));
		return new
		{
			ok = true
		};
	}

	public object Export(string vault)
	{
		int count = 0;
		foreach (JsonObject n in store.List("notes"))
		{
			string t = n.Str("title");
			string title = ((t != null && t.Length > 0) ? t : "Без названия");
			JsonArray obj = n["tags"] as JsonArray;
			List<string> tags = ((obj != null) ? obj.Select((JsonNode x) => (string?)x).OfType<string>().ToList() : null) ?? new List<string>();
			long? num = n.Long("createdAt");
			object obj2;
			if (num.HasValue)
			{
				long c = num.GetValueOrDefault();
				obj2 = DateTimeOffset.FromUnixTimeMilliseconds(c).ToString("yyyy-MM-dd");
			}
			else
			{
				obj2 = null;
			}
			string created = (string)obj2;
			StringBuilder sb = new StringBuilder("---\n");
			if (tags.Count > 0)
			{
				sb.Append("tags: [").Append(string.Join(", ", tags)).Append("]\n");
			}
			if (created != null)
			{
				sb.Append("created: ").Append(created).Append('\n');
			}
			sb.Append("omnidesk: ").Append(n.Str("id")).Append("\n---\n\n")
				.Append(n.Str("body") ?? "");
			string existing = FindExported(vault, n.Str("id"));
			string rel = existing ?? UniqueRel(vault, "OmniDesk", SafeName(title));
			Write(vault, rel, sb.ToString(), null, force: true);
			count++;
		}
		return new
		{
			count = count,
			folder = "OmniDesk"
		};
	}

	private string? FindExported(string vault, string? id)
	{
		if (id == null)
		{
			return null;
		}
		string dir = Path.Combine(VaultRoot(vault), "OmniDesk");
		if (!Directory.Exists(dir))
		{
			return null;
		}
		foreach (string f in Directory.EnumerateFiles(dir, "*.md"))
		{
			try
			{
				using StreamReader r = new StreamReader(f);
				char[] buf = new char[600];
				if (new string(buf, 0, r.Read(buf, 0, buf.Length)).Contains("omnidesk: " + id))
				{
					return Path.GetRelativePath(VaultRoot(vault), f).Replace('\\', '/');
				}
			}
			catch
			{
			}
		}
		return null;
	}

	public object Import(string vault, List<string> rels)
	{
		int count = 0;
		foreach (string rel in rels.Take(500))
		{
			string text = File.ReadAllText(Full(vault, rel), Encoding.UTF8);
			string body = Regex.Replace(text, "^---\\r?\\n.*?\\r?\\n---\\r?\\n\\s*", "", RegexOptions.Singleline);
			List<string> tags = (from m in TagRx.Matches(text)
				select m.Groups[2].Value.ToLowerInvariant()).Distinct().ToList();
			store.Put("notes", new JsonObject
			{
				["title"] = Path.GetFileNameWithoutExtension(rel),
				["body"] = body,
				["tags"] = new JsonArray(((IEnumerable<string>)tags).Select((Func<string, JsonNode>)((string t) => t)).ToArray()),
				["pinned"] = false,
				["color"] = ""
			});
			count++;
		}
		return new { count };
	}
}
