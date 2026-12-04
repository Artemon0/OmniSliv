using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using OmniDesk.Core;

namespace OmniDesk.Services.BrowserBackup;

public static class BrowserExports
{
	private sealed class BmNode
	{
		public string Title = "";

		public string? Url;

		public long Added;

		public List<BmNode> Children = new List<BmNode>();

		public bool Toolbar;
	}

	private const string Css = "body{font:14px/1.5 system-ui,Segoe UI,sans-serif;max-width:960px;margin:24px auto;padding:0 16px;color:#1d1d1f;background:#fff}@media(prefers-color-scheme:dark){body{color:#e6e6e6;background:#18181b}a{color:#8ab4f8}}h1{font-size:22px}h2{font-size:17px;margin-top:28px}ol{padding-left:22px}li{margin:2px 0;word-break:break-all}.m{opacity:.6;font-size:12px}.card{border:1px solid #8884;border-radius:10px;padding:12px 16px;margin:12px 0}";

	public static List<WindowInfo>? ParseSnss(byte[] d)
	{
		if (d.Length < 8 || Encoding.ASCII.GetString(d, 0, 4) != "SNSS")
		{
			return null;
		}
		int ver = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(4));
		if (ver != 1 && ver != 3)
		{
			return null;
		}
		Dictionary<int, (int Window, int Index, int Selected, bool Pinned, SortedDictionary<int, (string Url, string Title)> Navs)> tabs = new Dictionary<int, (int, int, int, bool, SortedDictionary<int, (string, string)>)>();
		List<int> windowOrder = new List<int>();
		Dictionary<int, int> windowSel = new Dictionary<int, int>();
		int pos = 8;
		while (pos + 2 <= d.Length)
		{
			int size = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(pos));
			pos += 2;
			if (size == 0 || pos + size > d.Length)
			{
				break;
			}
			byte id = d[pos];
			Span<byte> p = d.AsSpan(pos + 1, size - 1);
			pos += size;
			try
			{
				switch (id)
				{
				case 0:
				{
					int w2 = I(p, 0);
					(int, int, int, bool, SortedDictionary<int, (string, string)>) t6 = Tab(I(p, 4));
					tabs[I(p, 4)] = (w2, t6.Item2, t6.Item3, t6.Item4, t6.Item5);
					if (!windowOrder.Contains(w2))
					{
						windowOrder.Add(w2);
					}
					break;
				}
				case 2:
				{
					(int, int, int, bool, SortedDictionary<int, (string, string)>) t7 = Tab(I(p, 0));
					tabs[I(p, 0)] = (t7.Item1, I(p, 4), t7.Item3, t7.Item4, t7.Item5);
					break;
				}
				case 6:
				{
					int tabId = I(p, 4);
					int index = I(p, 8);
					int o = 12;
					int ulen = I(p, o);
					o += 4;
					if (ulen >= 0 && o + ulen <= p.Length)
					{
						string url = Encoding.UTF8.GetString(p.Slice(o, ulen));
						o += (ulen + 3) & -4;
						string title = "";
						int tlen = I(p, o);
						o += 4;
						if (tlen > 0 && o + tlen * 2 <= p.Length)
						{
							title = Encoding.Unicode.GetString(p.Slice(o, tlen * 2));
						}
						(int, int, int, bool, SortedDictionary<int, (string, string)>) t2 = Tab(tabId);
						t2.Item5[index] = (url, title);
						tabs[tabId] = t2;
					}
					break;
				}
				case 7:
				{
					(int, int, int, bool, SortedDictionary<int, (string, string)>) t3 = Tab(I(p, 0));
					tabs[I(p, 0)] = (t3.Item1, t3.Item2, I(p, 4), t3.Item4, t3.Item5);
					break;
				}
				case 8:
					windowSel[I(p, 0)] = I(p, 4);
					break;
				case 12:
				{
					(int, int, int, bool, SortedDictionary<int, (string, string)>) t5 = Tab(I(p, 0));
					tabs[I(p, 0)] = (t5.Item1, t5.Item2, t5.Item3, p.Length > 4 && p[4] != 0, t5.Item5);
					break;
				}
				case 16:
					tabs.Remove(I(p, 0));
					break;
				case 17:
				{
					int w = I(p, 0);
					foreach (int k3 in (from kv in tabs
						where kv.Value.Window == w
						select kv.Key).ToList())
					{
						tabs.Remove(k3);
					}
					windowOrder.Remove(w);
					break;
				}
				case 5:
				{
					(int, int, int, bool, SortedDictionary<int, (string, string)>) t4 = Tab(I(p, 0));
					int keep = I(p, 4);
					foreach (int k2 in t4.Item5.Keys.Where((int num2) => num2 >= keep).ToList())
					{
						t4.Item5.Remove(k2);
					}
					break;
				}
				case 24:
				{
					(int, int, int, bool, SortedDictionary<int, (string, string)>) t = Tab(I(p, 0));
					int from = I(p, 4);
					int cnt = I(p, 8);
					if (cnt <= 0)
					{
						break;
					}
					SortedDictionary<int, (string, string)> shifted = new SortedDictionary<int, (string, string)>();
					foreach (var (k, v) in t.Item5)
					{
						if (k < from)
						{
							shifted[k] = v;
						}
						else if (k >= from + cnt)
						{
							shifted[k - cnt] = v;
						}
					}
					tabs[I(p, 0)] = (t.Item1, t.Item2, t.Item3, t.Item4, shifted);
					break;
				}
				}
			}
			catch
			{
			}
		}
		List<WindowInfo> result = new List<WindowInfo>();
		foreach (int w3 in windowOrder)
		{
			List<(int, int, int, bool, SortedDictionary<int, (string, string)>)> wt = (from tuple2 in tabs.Values
				where tuple2.Window == w3 && tuple2.Navs.Count > 0
				orderby tuple2.Index
				select tuple2).ToList();
			if (wt.Count == 0)
			{
				continue;
			}
			WindowInfo win = new WindowInfo
			{
				Selected = Math.Clamp(windowSel.GetValueOrDefault(w3), 0, wt.Count - 1)
			};
			foreach (var t8 in wt)
			{
				(string, string) nav = (t8.Item5.TryGetValue(t8.Item3, out var n) ? n : t8.Item5.Last().Value);
				win.Tabs.Add(new TabInfo
				{
					Url = nav.Item1,
					Title = nav.Item2,
					Pinned = t8.Item4
				});
			}
			result.Add(win);
		}
		return result;
		static int I(ReadOnlySpan<byte> s, int num2)
		{
			if (s.Length < num2 + 4)
			{
				return 0;
			}
			return BinaryPrimitives.ReadInt32LittleEndian(s.Slice(num2, s.Length - num2));
		}
		(int, int, int, bool, SortedDictionary<int, (string, string)>) Tab(int key)
		{
			if (!tabs.TryGetValue(key, out (int, int, int, bool, SortedDictionary<int, (string, string)>) t9))
			{
				return (-1, 0, -1, false, new SortedDictionary<int, (string, string)>());
			}
			return t9;
		}
	}

	public static TabsExport ChromiumTabs(string dir)
	{
		List<FileInfo> candidates = new List<FileInfo>();
		string[] array = new string[2] { "Sessions", "Sessions_Encrypted" };
		foreach (string sub in array)
		{
			string sd = Path.Combine(dir, sub);
			if (Directory.Exists(sd))
			{
				candidates.AddRange(new DirectoryInfo(sd).GetFiles("Session_*"));
			}
		}
		string[] array2 = new string[2] { "Current Session", "Last Session" };
		foreach (string n in array2)
		{
			if (File.Exists(Path.Combine(dir, n)))
			{
				candidates.Add(new FileInfo(Path.Combine(dir, n)));
			}
		}
		List<FileInfo> sorted = candidates.OrderByDescending((FileInfo fileInfo) => fileInfo.LastWriteTimeUtc).ToList();
		bool encrypted = false;
		foreach (FileInfo f in sorted)
		{
			byte[] data;
			try
			{
				using FileStream fs = BrowserProfiles.OpenShared(f.FullName);
				using MemoryStream ms = new MemoryStream();
				fs.CopyTo(ms);
				data = ms.ToArray();
			}
			catch
			{
				continue;
			}
			List<WindowInfo> w = ParseSnss(data);
			if (w == null)
			{
				encrypted = true;
			}
			else if (w.Sum((WindowInfo x) => x.Tabs.Count) != 0)
			{
				return new TabsExport
				{
					Windows = w,
					Source = f.Name,
					SourceDate = new DateTimeOffset(f.LastWriteTimeUtc).ToUnixTimeMilliseconds(),
					Note = (encrypted ? "Новый файл сессии зашифрован браузером — список вкладок взят из более старой сессии. Сами файлы сессии сохранены целиком." : null)
				};
			}
		}
		return new TabsExport
		{
			Note = (encrypted ? "Сессия зашифрована браузером: список вкладок прочитать нельзя, но файлы сессии сохранены и восстановятся." : "Открытых вкладок не найдено.")
		};
	}

	public static byte[] MozLz4(byte[] src)
	{
		if (src.Length < 12 || Encoding.ASCII.GetString(src, 0, 7) != "mozLz40")
		{
			throw new InvalidDataException("Не mozLz4");
		}
		int size = (int)BinaryPrimitives.ReadUInt32LittleEndian(src.AsSpan(8));
		byte[] dst = new byte[size];
		int ip = 12;
		int op = 0;
		while (ip < src.Length)
		{
			int token = src[ip++];
			int lit = token >> 4;
			if (lit == 15)
			{
				int b;
				do
				{
					b = src[ip++];
					lit += b;
				}
				while (b == 255);
			}
			Buffer.BlockCopy(src, ip, dst, op, lit);
			ip += lit;
			op += lit;
			if (ip >= src.Length || op >= size)
			{
				break;
			}
			int off = src[ip] | (src[ip + 1] << 8);
			ip += 2;
			int ml = token & 0xF;
			if (ml == 15)
			{
				int b2;
				do
				{
					b2 = src[ip++];
					ml += b2;
				}
				while (b2 == 255);
			}
			ml += 4;
			if (off == 0 || off > op)
			{
				throw new InvalidDataException("Повреждённый LZ4");
			}
			int i = 0;
			while (i < ml && op < size)
			{
				dst[op] = dst[op - off];
				i++;
				op++;
			}
		}
		return dst;
	}

	public static TabsExport FirefoxTabs(string dir)
	{
		IOrderedEnumerable<FileInfo> files = from text in new string[3] { "sessionstore-backups/recovery.jsonlz4", "sessionstore.jsonlz4", "sessionstore-backups/previous.jsonlz4" }
			select new FileInfo(Path.Combine(dir, text.Replace('/', '\\'))) into fileInfo
			where fileInfo.Exists
			orderby fileInfo.LastWriteTimeUtc descending
			select fileInfo;
		foreach (FileInfo f in files)
		{
			try
			{
				byte[] raw;
				using (FileStream fs = BrowserProfiles.OpenShared(f.FullName))
				{
					using MemoryStream ms = new MemoryStream();
					fs.CopyTo(ms);
					raw = ms.ToArray();
				}
				JsonNode json = JsonNode.Parse(MozLz4(raw));
				TabsExport res = new TabsExport
				{
					Source = f.Name,
					SourceDate = new DateTimeOffset(f.LastWriteTimeUtc).ToUnixTimeMilliseconds()
				};
				foreach (JsonNode w in json?["windows"]?.AsArray() ?? new JsonArray())
				{
					WindowInfo win = new WindowInfo
					{
						Selected = Math.Max(0, (int)(w?["selected"]?.GetValue<double>() ?? 1.0) - 1)
					};
					foreach (JsonNode t in w?["tabs"]?.AsArray() ?? new JsonArray())
					{
						JsonArray entries = t?["entries"]?.AsArray();
						if (entries != null && entries.Count != 0)
						{
							int idx = Math.Clamp((int)(t?["index"]?.GetValue<double>() ?? ((double)entries.Count)) - 1, 0, entries.Count - 1);
							JsonNode e = entries[idx];
							win.Tabs.Add(new TabInfo
							{
								Url = (e?["url"]?.ToString() ?? ""),
								Title = (e?["title"]?.ToString() ?? ""),
								Pinned = (t != null && t["pinned"]?.GetValue<bool>() == true)
							});
						}
					}
					if (win.Tabs.Count > 0)
					{
						win.Selected = Math.Min(win.Selected, win.Tabs.Count - 1);
						res.Windows.Add(win);
					}
				}
				if (res.Windows.Count > 0)
				{
					return res;
				}
			}
			catch (Exception ex)
			{
				Log.Info("Бэкап браузеров: " + f.FullName + ": " + ex.Message);
			}
		}
		return new TabsExport
		{
			Note = "Открытых вкладок не найдено."
		};
	}

	public static (string Html, int Count)? ChromiumBookmarks(string dir)
	{
		if (!(BrowserProfiles.ReadJson(Path.Combine(dir, "Bookmarks"))?["roots"] is JsonObject roots))
		{
			return null;
		}
		List<BmNode> top = new List<BmNode>();
		int count = 0;
		List<(string, JsonNode)> all = roots.SelectMany((KeyValuePair<string, JsonNode> kv) => (!(kv.Value is JsonObject jsonObject) || jsonObject["children"] is JsonArray || !(kv.Key == "custom_root")) ? new _003C_003Ez__ReadOnlySingleElementList<(string, JsonNode)>((kv.Key, kv.Value)) : (from x in jsonObject
			where x.Key != "trash" && x.Value is JsonObject
			select (Key: x.Key, Value: x.Value))).ToList();
		foreach (var (k, v) in all)
		{
			if (!(v is JsonObject o) || !(o["children"] is JsonArray))
			{
				continue;
			}
			BmNode n = Conv(o);
			if (n.Children.Count == 0)
			{
				continue;
			}
			if (k == "bookmark_bar")
			{
				n.Toolbar = true;
				if (string.IsNullOrEmpty(n.Title))
				{
					n.Title = "Панель закладок";
				}
			}
			string text;
			switch (k)
			{
			case "other":
				text = "Другие закладки";
				break;
			case "synced":
				text = "Мобильные закладки";
				break;
			case "speedDial":
				text = "Экспресс-панель";
				break;
			case "unsorted":
				text = "Несортированные";
				break;
			case "userRoot":
				text = "Мои папки";
				break;
			case "pinboard":
			case "unsyncedPinboard":
				text = "Доски";
				break;
			default:
				text = k;
				break;
			}
			string friendly = text;
			bool flag = string.IsNullOrEmpty(n.Title);
			bool flag2 = flag;
			if (!flag2)
			{
				bool flag3;
				switch (k)
				{
				case "speedDial":
				case "unsorted":
				case "userRoot":
					flag3 = true;
					break;
				default:
					flag3 = false;
					break;
				}
				flag2 = flag3;
			}
			if (flag2)
			{
				n.Title = friendly;
			}
			top.Add(n);
		}
		return (NetscapeHtml(top), count);
		BmNode Conv(JsonNode jsonNode)
		{
			BmNode node = new BmNode
			{
				Title = (jsonNode["name"]?.ToString() ?? ""),
				Added = ChromeToUnix(jsonNode["date_added"]?.ToString())
			};
			if (jsonNode["type"]?.ToString() == "url")
			{
				node.Url = jsonNode["url"]?.ToString();
				count++;
			}
			else
			{
				foreach (JsonNode c in jsonNode["children"]?.AsArray() ?? new JsonArray())
				{
					if (c != null)
					{
						node.Children.Add(Conv(c));
					}
				}
			}
			return node;
		}
	}

	private static long ChromeToUnix(string? v)
	{
		if (!long.TryParse(v, out var t) || t <= 0)
		{
			return 0L;
		}
		return t / 1000000 - 11644473600L;
	}

	public static (string Html, int Count)? FirefoxBookmarks(SqliteConnection con)
	{
		Dictionary<long, (long Parent, int Type, string Title, string? Url, long Added, int Pos, string Guid)> nodes = new Dictionary<long, (long, int, string, string, long, int, string)>();
		using (SqliteCommand cmd = con.CreateCommand())
		{
			cmd.CommandText = "SELECT b.id, b.parent, b.type, IFNULL(b.title,''), p.url, IFNULL(b.dateAdded,0), b.position, b.guid FROM moz_bookmarks b LEFT JOIN moz_places p ON p.id = b.fk";
			using SqliteDataReader r = cmd.ExecuteReader();
			while (r.Read())
			{
				nodes[r.GetInt64(0)] = (r.GetInt64(1), r.GetInt32(2), r.GetString(3), r.IsDBNull(4) ? null : r.GetString(4), r.GetInt64(5) / 1000000, r.GetInt32(6), r.GetString(7));
			}
		}
		int count = 0;
		ILookup<long, KeyValuePair<long, (long Parent, int Type, string Title, string Url, long Added, int Pos, string Guid)>> byParent = nodes.Where((KeyValuePair<long, (long Parent, int Type, string Title, string Url, long Added, int Pos, string Guid)> kv) => kv.Key != kv.Value.Parent).ToLookup((KeyValuePair<long, (long Parent, int Type, string Title, string Url, long Added, int Pos, string Guid)> kv) => kv.Value.Parent);
		List<BmNode> top = new List<BmNode>();
		(string, string, bool)[] array = new (string, string, bool)[4]
		{
			("toolbar_____", "Панель закладок", true),
			("menu________", "Меню закладок", false),
			("unfiled_____", "Другие закладки", false),
			("mobile______", "Мобильные закладки", false)
		};
		for (int num = 0; num < array.Length; num++)
		{
			(string, string, bool) tuple = array[num];
			string guid = tuple.Item1;
			string title = tuple.Item2;
			bool toolbar = tuple.Item3;
			KeyValuePair<long, (long, int, string, string, long, int, string)> root = nodes.FirstOrDefault((KeyValuePair<long, (long Parent, int Type, string Title, string Url, long Added, int Pos, string Guid)> kv) => kv.Value.Guid == guid);
			if (root.Key != 0L || !(root.Value.Item7 != guid))
			{
				BmNode n = Build(root.Key);
				n.Title = title;
				n.Toolbar = toolbar;
				if (n.Children.Count > 0)
				{
					top.Add(n);
				}
			}
		}
		return (NetscapeHtml(top), count);
		BmNode Build(long id)
		{
			(long, int, string, string, long, int, string) n2 = nodes[id];
			BmNode node = new BmNode
			{
				Title = n2.Item3,
				Url = ((n2.Item2 == 1) ? n2.Item4 : null),
				Added = n2.Item5
			};
			if (n2.Item2 == 1)
			{
				if (n2.Item4 != null && !n2.Item4.StartsWith("place:"))
				{
					count++;
				}
				else
				{
					node.Url = null;
				}
			}
			foreach (KeyValuePair<long, (long, int, string, string, long, int, string)> c in byParent[id].OrderBy((KeyValuePair<long, (long Parent, int Type, string Title, string Url, long Added, int Pos, string Guid)> kv) => kv.Value.Pos))
			{
				if (c.Value.Item2 != 3)
				{
					BmNode child = Build(c.Key);
					if (child.Url != null || child.Children.Count > 0)
					{
						node.Children.Add(child);
					}
				}
			}
			return node;
		}
	}

	private static string NetscapeHtml(List<BmNode> top)
	{
		StringBuilder sb = new StringBuilder();
		sb.Append("<!DOCTYPE NETSCAPE-Bookmark-file-1>\n<!-- Экспорт OmniDesk. Импорт: в любом браузере «Закладки → Импорт → HTML-файл». -->\n");
		sb.Append("<META HTTP-EQUIV=\"Content-Type\" CONTENT=\"text/html; charset=UTF-8\">\n<TITLE>Bookmarks</TITLE>\n<H1>Bookmarks</H1>\n<DL><p>\n");
		foreach (BmNode n in top)
		{
			Write(n, 1);
		}
		sb.Append("</DL><p>\n");
		return sb.ToString();
		void Write(BmNode bmNode, int depth)
		{
			string pad = new string(' ', depth * 4);
			string add = ((bmNode.Added > 0) ? $" ADD_DATE=\"{bmNode.Added}\"" : "");
			if (bmNode.Url != null)
			{
				StringBuilder stringBuilder = sb;
				StringBuilder stringBuilder2 = stringBuilder;
				StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(20, 4, stringBuilder);
				handler.AppendFormatted(pad);
				handler.AppendLiteral("<DT><A HREF=\"");
				handler.AppendFormatted(WebUtility.HtmlEncode(bmNode.Url));
				handler.AppendLiteral("\"");
				handler.AppendFormatted(add);
				handler.AppendLiteral(">");
				handler.AppendFormatted(WebUtility.HtmlEncode(bmNode.Title));
				handler.AppendLiteral("</A>\n");
				stringBuilder2.Append(ref handler);
			}
			else
			{
				StringBuilder stringBuilder = sb;
				StringBuilder stringBuilder3 = stringBuilder;
				StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(22, 5, stringBuilder);
				handler.AppendFormatted(pad);
				handler.AppendLiteral("<DT><H3");
				handler.AppendFormatted(add);
				handler.AppendFormatted(bmNode.Toolbar ? " PERSONAL_TOOLBAR_FOLDER=\"true\"" : "");
				handler.AppendLiteral(">");
				handler.AppendFormatted(WebUtility.HtmlEncode(bmNode.Title));
				handler.AppendLiteral("</H3>\n");
				handler.AppendFormatted(pad);
				handler.AppendLiteral("<DL><p>\n");
				stringBuilder3.Append(ref handler);
				foreach (BmNode c in bmNode.Children)
				{
					Write(c, depth + 1);
				}
				stringBuilder = sb;
				StringBuilder stringBuilder4 = stringBuilder;
				handler = new StringBuilder.AppendInterpolatedStringHandler(9, 1, stringBuilder);
				handler.AppendFormatted(pad);
				handler.AppendLiteral("</DL><p>\n");
				stringBuilder4.Append(ref handler);
			}
		}
	}

	public static (string Csv, int Count) History(SqliteConnection con, bool firefox)
	{
		StringBuilder sb = new StringBuilder("\ufeffurl,title,visit_count,last_visit\r\n");
		int n = 0;
		using SqliteCommand cmd = con.CreateCommand();
		cmd.CommandText = (firefox ? "SELECT url, IFNULL(title,''), visit_count, IFNULL(last_visit_date,0) FROM moz_places WHERE last_visit_date IS NOT NULL ORDER BY last_visit_date DESC" : "SELECT url, IFNULL(title,''), visit_count, last_visit_time FROM urls WHERE hidden = 0 ORDER BY last_visit_time DESC");
		using SqliteDataReader r = cmd.ExecuteReader();
		while (r.Read())
		{
			long t = r.GetInt64(3);
			long ms = (firefox ? (t / 1000) : (t / 1000 - 11644473600000L));
			string when = ((t > 0) ? DateTimeOffset.FromUnixTimeMilliseconds(ms).ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") : "");
			sb.Append(Csv(r.GetString(0))).Append(',').Append(Csv(r.GetString(1)))
				.Append(',')
				.Append(r.GetInt64(2))
				.Append(',')
				.Append(when)
				.Append("\r\n");
			n++;
		}
		return (Csv: sb.ToString(), Count: n);
	}

	private static string Csv(string s)
	{
		if (s.IndexOfAny(new char[4] { ',', '"', '\n', '\r' }) < 0)
		{
			return s;
		}
		return "\"" + s.Replace("\"", "\"\"") + "\"";
	}

	public static List<ExtensionInfo> ChromiumExtensions(string dir, string browserId)
	{
		List<ExtensionInfo> list = new List<ExtensionInfo>();
		Dictionary<string, JsonNode> settings = new Dictionary<string, JsonNode>();
		string[] array = new string[2] { "Preferences", "Secure Preferences" };
		foreach (string f in array)
		{
			if (!(BrowserProfiles.ReadJson(Path.Combine(dir, f))?["extensions"]?["settings"] is JsonObject o))
			{
				continue;
			}
			foreach (var (k, v) in o)
			{
				if (v != null)
				{
					settings[k] = v;
				}
			}
		}
		string extDir = Path.Combine(dir, "Extensions");
		if (!Directory.Exists(extDir))
		{
			return list;
		}
		string[] directories = Directory.GetDirectories(extDir);
		foreach (string d in directories)
		{
			string id = Path.GetFileName(d);
			if (id == "Temp")
			{
				continue;
			}
			settings.TryGetValue(id, out var s);
			int loc = s?["location"]?.GetValue<int>() ?? 1;
			if ((loc == 5 || loc == 10) ? true : false)
			{
				continue;
			}
			string ver = Directory.GetDirectories(d).OrderByDescending((string x) => x, StringComparer.Ordinal).FirstOrDefault();
			if (ver == null)
			{
				continue;
			}
			JsonNode manifest = BrowserProfiles.ReadJson(Path.Combine(ver, "manifest.json"));
			if (manifest == null)
			{
				continue;
			}
			string name = Localize(manifest["name"]?.ToString() ?? id, ver, manifest["default_locale"]?.ToString());
			JsonNode jsonNode2 = s?["disable_reasons"];
			bool flag;
			if (!(jsonNode2 is JsonArray jsonArray))
			{
				if (jsonNode2 is JsonValue jsonValue)
				{
					JsonValue v2 = jsonValue;
					if (v2.TryGetValue<int>(out var i2))
					{
						flag = i2 != 0;
						goto IL_029a;
					}
				}
				flag = s?["state"] is JsonValue st && st.TryGetValue<int>(out var sv) && sv == 0;
			}
			else
			{
				JsonArray a = jsonArray;
				flag = a.Count > 0;
			}
			goto IL_029a;
			IL_029a:
			bool disabled = flag;
			string text2;
			switch (browserId)
			{
			case "edge":
				if (s == null || s["from_webstore"]?.GetValue<bool>() != true)
				{
					text2 = "https://microsoftedge.microsoft.com/addons/detail/" + id;
					break;
				}
				goto default;
			case "opera":
			case "operagx":
				if (s == null || s["from_webstore"]?.GetValue<bool>() != true)
				{
					text2 = "https://addons.opera.com/ru/extensions/details/app_id/" + id;
					break;
				}
				goto default;
			default:
				text2 = "https://chromewebstore.google.com/detail/" + id;
				break;
			}
			string store = text2;
			list.Add(new ExtensionInfo
			{
				Id = id,
				Name = name,
				Version = manifest["version"]?.ToString(),
				Enabled = !disabled,
				Url = ((loc == 4) ? null : store)
			});
		}
		return list.OrderBy((ExtensionInfo x) => x.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
	}

	private static string Localize(string name, string verDir, string? locale)
	{
		if (!name.StartsWith("__MSG_") || !name.EndsWith("__"))
		{
			return name;
		}
		string key = name;
		string key2 = key.Substring(6, key.Length - 2 - 6);
		foreach (string loc in new string[4] { "ru", locale, "en", "en_US" }.Where((string x) => x != null).Distinct())
		{
			if (!(BrowserProfiles.ReadJson(Path.Combine(verDir, "_locales", loc, "messages.json")) is JsonObject msgs))
			{
				continue;
			}
			foreach (KeyValuePair<string, JsonNode> item in msgs)
			{
				item.Deconstruct(out key, out var value);
				string k = key;
				JsonNode v = value;
				if (string.Equals(k, key2, StringComparison.OrdinalIgnoreCase))
				{
					string m = v?["message"]?.ToString();
					if (m != null && m.Length > 0)
					{
						key = m;
						return key;
					}
				}
			}
		}
		return name;
	}

	public static List<ExtensionInfo> FirefoxExtensions(string dir)
	{
		List<ExtensionInfo> list = new List<ExtensionInfo>();
		foreach (JsonNode a in BrowserProfiles.ReadJson(Path.Combine(dir, "extensions.json"))?["addons"]?.AsArray() ?? new JsonArray())
		{
			if (!(a?["type"]?.ToString() != "extension") && !(a["location"]?.ToString() != "app-profile"))
			{
				string name = a["defaultLocale"]?["name"]?.ToString() ?? a["id"]?.ToString() ?? "";
				list.Add(new ExtensionInfo
				{
					Id = (a["id"]?.ToString() ?? ""),
					Name = name,
					Version = a["version"]?.ToString(),
					Enabled = (a["active"]?.GetValue<bool>() ?? false),
					Url = "https://addons.mozilla.org/ru/firefox/search/?q=" + Uri.EscapeDataString(name)
				});
			}
		}
		return list.OrderBy((ExtensionInfo x) => x.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
	}

	public static string TabsHtml(string title, TabsExport t)
	{
		StringBuilder sb = new StringBuilder($"<!doctype html><meta charset=utf-8><title>{WebUtility.HtmlEncode(title)}</title><style>{"body{font:14px/1.5 system-ui,Segoe UI,sans-serif;max-width:960px;margin:24px auto;padding:0 16px;color:#1d1d1f;background:#fff}@media(prefers-color-scheme:dark){body{color:#e6e6e6;background:#18181b}a{color:#8ab4f8}}h1{font-size:22px}h2{font-size:17px;margin-top:28px}ol{padding-left:22px}li{margin:2px 0;word-break:break-all}.m{opacity:.6;font-size:12px}.card{border:1px solid #8884;border-radius:10px;padding:12px 16px;margin:12px 0}"}</style><h1>{WebUtility.HtmlEncode(title)}</h1>");
		long? sourceDate = t.SourceDate;
		if (sourceDate.HasValue)
		{
			long d = sourceDate.GetValueOrDefault();
			StringBuilder stringBuilder = sb;
			StringBuilder stringBuilder2 = stringBuilder;
			StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(25, 1, stringBuilder);
			handler.AppendLiteral("<p class=m>Сессия от ");
			handler.AppendFormatted(DateTimeOffset.FromUnixTimeMilliseconds(d).ToLocalTime(), "dd.MM.yyyy HH:mm");
			handler.AppendLiteral("</p>");
			stringBuilder2.Append(ref handler);
		}
		if (t.Note != null)
		{
			StringBuilder stringBuilder = sb;
			StringBuilder stringBuilder3 = stringBuilder;
			StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(15, 1, stringBuilder);
			handler.AppendLiteral("<p class=m>");
			handler.AppendFormatted(WebUtility.HtmlEncode(t.Note));
			handler.AppendLiteral("</p>");
			stringBuilder3.Append(ref handler);
		}
		int i = 0;
		foreach (WindowInfo w in t.Windows)
		{
			StringBuilder stringBuilder = sb;
			StringBuilder stringBuilder4 = stringBuilder;
			StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(30, 2, stringBuilder);
			handler.AppendLiteral("<h2>Окно ");
			handler.AppendFormatted(++i);
			handler.AppendLiteral(" · вкладок: ");
			handler.AppendFormatted(w.Tabs.Count);
			handler.AppendLiteral("</h2><ol>");
			stringBuilder4.Append(ref handler);
			foreach (TabInfo tab in w.Tabs)
			{
				stringBuilder = sb;
				StringBuilder stringBuilder5 = stringBuilder;
				handler = new StringBuilder.AppendInterpolatedStringHandler(46, 4, stringBuilder);
				handler.AppendLiteral("<li>");
				handler.AppendFormatted(tab.Pinned ? "\ud83d\udccc " : "");
				handler.AppendLiteral("<a href=\"");
				handler.AppendFormatted(WebUtility.HtmlEncode(tab.Url));
				handler.AppendLiteral("\">");
				handler.AppendFormatted(WebUtility.HtmlEncode(string.IsNullOrWhiteSpace(tab.Title) ? tab.Url : tab.Title));
				handler.AppendLiteral("</a> <span class=m>");
				handler.AppendFormatted(WebUtility.HtmlEncode(tab.Url));
				handler.AppendLiteral("</span></li>");
				stringBuilder5.Append(ref handler);
			}
			sb.Append("</ol>");
		}
		return sb.ToString();
	}

	public static string ExtensionsHtml(string title, List<ExtensionInfo> list)
	{
		StringBuilder sb = new StringBuilder($"<!doctype html><meta charset=utf-8><title>{WebUtility.HtmlEncode(title)}</title><style>{"body{font:14px/1.5 system-ui,Segoe UI,sans-serif;max-width:960px;margin:24px auto;padding:0 16px;color:#1d1d1f;background:#fff}@media(prefers-color-scheme:dark){body{color:#e6e6e6;background:#18181b}a{color:#8ab4f8}}h1{font-size:22px}h2{font-size:17px;margin-top:28px}ol{padding-left:22px}li{margin:2px 0;word-break:break-all}.m{opacity:.6;font-size:12px}.card{border:1px solid #8884;border-radius:10px;padding:12px 16px;margin:12px 0}"}</style><h1>{WebUtility.HtmlEncode(title)}</h1><p class=m>Ссылки ведут в магазин расширений — так их можно поставить заново в любом браузере.</p><ol>");
		foreach (ExtensionInfo e in list)
		{
			StringBuilder stringBuilder = sb.Append("<li>").Append((e.Url != null) ? $"<a href=\"{WebUtility.HtmlEncode(e.Url)}\">{WebUtility.HtmlEncode(e.Name)}</a>" : WebUtility.HtmlEncode(e.Name));
			StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(30, 3, stringBuilder);
			handler.AppendLiteral(" <span class=m>");
			handler.AppendFormatted(WebUtility.HtmlEncode(e.Version ?? ""));
			handler.AppendFormatted(e.Enabled ? "" : " · выключено");
			handler.AppendLiteral(" · ");
			handler.AppendFormatted(WebUtility.HtmlEncode(e.Id));
			handler.AppendLiteral("</span></li>");
			stringBuilder.Append(ref handler);
		}
		return sb.Append("</ol>").ToString();
	}

	public static string IndexHtml(BackupManifest m)
	{
		StringBuilder sb = new StringBuilder("<!doctype html><meta charset=utf-8><title>Бэкап браузеров</title><style>body{font:14px/1.5 system-ui,Segoe UI,sans-serif;max-width:960px;margin:24px auto;padding:0 16px;color:#1d1d1f;background:#fff}@media(prefers-color-scheme:dark){body{color:#e6e6e6;background:#18181b}a{color:#8ab4f8}}h1{font-size:22px}h2{font-size:17px;margin-top:28px}ol{padding-left:22px}li{margin:2px 0;word-break:break-all}.m{opacity:.6;font-size:12px}.card{border:1px solid #8884;border-radius:10px;padding:12px 16px;margin:12px 0}</style><h1>Бэкап браузеров</h1>");
		StringBuilder stringBuilder = sb;
		StringBuilder stringBuilder2 = stringBuilder;
		StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(29, 3, stringBuilder);
		handler.AppendLiteral("<p class=m>Создан ");
		handler.AppendFormatted(DateTimeOffset.FromUnixTimeMilliseconds(m.CreatedAt).ToLocalTime(), "dd.MM.yyyy HH:mm");
		handler.AppendLiteral(" на ");
		handler.AppendFormatted(WebUtility.HtmlEncode(m.Machine));
		handler.AppendLiteral(" (");
		handler.AppendFormatted(WebUtility.HtmlEncode(m.User));
		handler.AppendLiteral(")</p>");
		stringBuilder2.Append(ref handler);
		foreach (ManifestProfile p in m.Profiles)
		{
			stringBuilder = sb;
			StringBuilder stringBuilder3 = stringBuilder;
			handler = new StringBuilder.AppendInterpolatedStringHandler(32, 2, stringBuilder);
			handler.AppendLiteral("<div class=card><h2>");
			handler.AppendFormatted(WebUtility.HtmlEncode(p.Browser));
			handler.AppendLiteral(" · ");
			handler.AppendFormatted(WebUtility.HtmlEncode(p.Name));
			handler.AppendLiteral("</h2><ul>");
			stringBuilder3.Append(ref handler);
			foreach (string e in p.Exports)
			{
				string label = e switch
				{
					"bookmarks.html" => $"Закладки ({p.Stats.Bookmarks}) — импортируйте в любой браузер", 
					"tabs.html" => $"Открытые вкладки ({p.Stats.Tabs})", 
					"history.csv" => $"История ({p.Stats.History} адресов), CSV", 
					"extensions.html" => $"Расширения ({p.Stats.Extensions})", 
					_ => null, 
				};
				if (label != null)
				{
					stringBuilder = sb;
					StringBuilder stringBuilder4 = stringBuilder;
					handler = new StringBuilder.AppendInterpolatedStringHandler(25, 3, stringBuilder);
					handler.AppendLiteral("<li><a href=\"");
					handler.AppendFormatted(Uri.EscapeDataString(p.Folder));
					handler.AppendLiteral("/");
					handler.AppendFormatted(e);
					handler.AppendLiteral("\">");
					handler.AppendFormatted(WebUtility.HtmlEncode(label));
					handler.AppendLiteral("</a></li>");
					stringBuilder4.Append(ref handler);
				}
			}
			sb.Append("</ul></div>");
		}
		if (m.PasswordCsv.Count > 0)
		{
			sb.Append("<div class=card><h2>Пароли (CSV)</h2><p>Импорт: Chrome — chrome://password-manager/settings → «Импорт паролей»; Edge — edge://wallet/passwords → «Импорт»; Firefox — about:logins → ⋯ → «Импорт из файла»; Яндекс — browser://passwords → ⋯ → «Импорт». После импорта удалите CSV: пароли в нём открытым текстом.</p><ul>");
			foreach (CsvEntry c in m.PasswordCsv)
			{
				stringBuilder = sb;
				StringBuilder stringBuilder5 = stringBuilder;
				handler = new StringBuilder.AppendInterpolatedStringHandler(34, 2, stringBuilder);
				handler.AppendLiteral("<li><a href=\"passwords/");
				handler.AppendFormatted(Uri.EscapeDataString(c.File));
				handler.AppendLiteral("\">");
				handler.AppendFormatted(WebUtility.HtmlEncode(c.Browser));
				handler.AppendLiteral("</a></li>");
				stringBuilder5.Append(ref handler);
			}
			sb.Append("</ul></div>");
		}
		return sb.ToString();
	}

	public static string Json<T>(T v)
	{
		return JsonSerializer.Serialize(v, OmniDesk.Core.Json.Pretty);
	}
}
