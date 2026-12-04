using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class CloudService(SecretStore secrets)
{
	private sealed class Auth
	{
		public string? Access;

		public string? Refresh;

		public long Expires;

		public string? ClientId;

		public string? ClientSecret;
	}

	public static readonly string[] Providers = new string[4] { "yandex", "gdrive", "dropbox", "onedrive" };

	private static readonly Dictionary<string, string> TokenUrls = new Dictionary<string, string>
	{
		["gdrive"] = "https://oauth2.googleapis.com/token",
		["yandex"] = "https://oauth.yandex.ru/token",
		["dropbox"] = "https://api.dropbox.com/oauth2/token",
		["onedrive"] = "https://login.microsoftonline.com/common/oauth2/v2.0/token"
	};

	public object LocalFolders()
	{
		string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
		List<LocalCloudFolder> res = new List<LocalCloudFolder>();
		Add("onedrive", "OneDrive", Environment.GetEnvironmentVariable("OneDrive"));
		Add("onedrive", "OneDrive (личный)", Environment.GetEnvironmentVariable("OneDriveConsumer"));
		Add("onedrive", "OneDrive (рабочий)", Environment.GetEnvironmentVariable("OneDriveCommercial"));
		if (OperatingSystem.IsWindows())
		{
			Add("yandex", "Яндекс Диск", Registry.GetValue("HKEY_CURRENT_USER\\Software\\Yandex\\Yandex.Disk.2", "RootFolder", null)?.ToString());
		}
		Add("yandex", "Яндекс Диск", Path.Combine(home, "Yandex.Disk"));
		Add("yandex", "Яндекс Диск", Path.Combine(home, "YandexDisk"));
		Add("icloud", "iCloud Drive", Path.Combine(home, "iCloudDrive"));
		Add("mega", "MEGA", Path.Combine(home, "MEGA"));
		Add("mega", "MEGAsync", Path.Combine(home, "Documents", "MEGAsync"));
		string[] array = new string[2]
		{
			Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Dropbox\\info.json"),
			Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Dropbox\\info.json")
		};
		foreach (string info in array)
		{
			try
			{
				if (File.Exists(info))
				{
					JsonNode j = JsonNode.Parse(File.ReadAllText(info));
					Add("dropbox", "Dropbox", j?["personal"]?["path"]?.GetValue<string>());
					Add("dropbox", "Dropbox (business)", j?["business"]?["path"]?.GetValue<string>());
				}
			}
			catch
			{
			}
		}
		Add("dropbox", "Dropbox", Path.Combine(home, "Dropbox"));
		DriveInfo[] drives = DriveInfo.GetDrives();
		foreach (DriveInfo d in drives)
		{
			try
			{
				if (d.IsReady)
				{
					string[] array2 = new string[2] { "My Drive", "Мой диск" };
					foreach (string sub in array2)
					{
						Add("gdrive", "Google Drive", Path.Combine(d.RootDirectory.FullName, sub));
					}
				}
			}
			catch
			{
			}
		}
		Add("gdrive", "Google Drive", Path.Combine(home, "Google Drive"));
		return res;
		void Add(string provider, string name, string? path)
		{
			if (!string.IsNullOrWhiteSpace(path) && Directory.Exists(path) && !res.Any((LocalCloudFolder r) => string.Equals(r.Path, path, StringComparison.OrdinalIgnoreCase)))
			{
				res.Add(new LocalCloudFolder(provider, name, path));
			}
		}
	}

	public object Status()
	{
		return Providers.Select((string p) =>
		{
			Auth auth = LoadAuth(p);
			return new
			{
				provider = p,
				connected = (!string.IsNullOrEmpty(auth.Access) || !string.IsNullOrEmpty(auth.Refresh)),
				permanent = !string.IsNullOrEmpty(auth.Refresh)
			};
		}).ToList();
	}

	private Auth LoadAuth(string provider)
	{
		string raw = secrets.Get("cloud." + provider);
		if (string.IsNullOrWhiteSpace(raw))
		{
			return new Auth();
		}
		if (raw.TrimStart().StartsWith('{'))
		{
			try
			{
				JsonNode j = JsonNode.Parse(raw);
				return new Auth
				{
					Access = j.Str("access"),
					Refresh = j.Str("refresh"),
					Expires = j.Long("expires").GetValueOrDefault(),
					ClientId = j.Str("clientId"),
					ClientSecret = j.Str("clientSecret")
				};
			}
			catch
			{
			}
		}
		return new Auth
		{
			Access = raw.Trim()
		};
	}

	private void SaveAuth(string provider, Auth a)
	{
		secrets.Set("cloud." + provider, JsonSerializer.Serialize(new
		{
			access = a.Access,
			refresh = a.Refresh,
			expires = a.Expires,
			clientId = a.ClientId,
			clientSecret = a.ClientSecret
		}));
	}

	public void SetToken(string provider, string? token)
	{
		if (!Providers.Contains(provider))
		{
			throw new ApiException("Неизвестное облако");
		}
		secrets.Set("cloud." + provider, string.IsNullOrWhiteSpace(token) ? null : token.Trim());
	}

	public void SetAuth(string provider, string? access, string? refresh, long? expiresIn, string? clientId, string? clientSecret)
	{
		if (!Providers.Contains(provider))
		{
			throw new ApiException("Неизвестное облако");
		}
		if (string.IsNullOrWhiteSpace(access) && string.IsNullOrWhiteSpace(refresh))
		{
			secrets.Set("cloud." + provider, null);
			return;
		}
		SaveAuth(provider, new Auth
		{
			Access = access?.Trim(),
			Refresh = (string.IsNullOrWhiteSpace(refresh) ? null : refresh.Trim()),
			Expires = ((expiresIn.HasValue && expiresIn.GetValueOrDefault() > 0) ? (DateTimeOffset.UtcNow.ToUnixTimeSeconds() + expiresIn.Value) : 0),
			ClientId = (string.IsNullOrWhiteSpace(clientId) ? null : clientId.Trim()),
			ClientSecret = (string.IsNullOrWhiteSpace(clientSecret) ? null : clientSecret.Trim())
		});
	}

	private async Task<string> EnsureAccess(string provider, CancellationToken ct)
	{
		Auth a = LoadAuth(provider);
		if (string.IsNullOrEmpty(a.Access) && string.IsNullOrEmpty(a.Refresh))
		{
			throw new ApiException("Облако не подключено: укажите токен доступа", 401);
		}
		long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
		bool needRefresh = !string.IsNullOrEmpty(a.Refresh) && (string.IsNullOrEmpty(a.Access) || (a.Expires > 0 && now > a.Expires - 60));
		bool flag = needRefresh;
		bool flag2 = flag;
		if (flag2)
		{
			flag2 = await Refresh(provider, a, ct);
		}
		if (flag2)
		{
			SaveAuth(provider, a);
		}
		return a.Access ?? throw new ApiException("Не удалось получить токен доступа облака", 401);
	}

	private async Task<bool> Refresh(string provider, Auth a, CancellationToken ct)
	{
		if (string.IsNullOrEmpty(a.Refresh) || !TokenUrls.TryGetValue(provider, out string url))
		{
			return false;
		}
		Dictionary<string, string> form = new Dictionary<string, string>
		{
			["grant_type"] = "refresh_token",
			["refresh_token"] = a.Refresh
		};
		if (!string.IsNullOrEmpty(a.ClientId))
		{
			form["client_id"] = a.ClientId;
		}
		if (!string.IsNullOrEmpty(a.ClientSecret))
		{
			form["client_secret"] = a.ClientSecret;
		}
		if (provider == "onedrive")
		{
			form["scope"] = "Files.ReadWrite offline_access";
		}
		try
		{
			using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, url)
			{
				Content = new FormUrlEncodedContent(form)
			};
			using HttpResponseMessage res = await Http.Client.SendAsync(req, ct);
			string body = await res.Content.ReadAsStringAsync(ct);
			if (!res.IsSuccessStatusCode)
			{
				Log.Error("Не удалось обновить токен " + provider + ": " + Http.Trim(body));
				return false;
			}
			JsonNode j = JsonNode.Parse(body);
			string access = j.Str("access_token");
			if (string.IsNullOrEmpty(access))
			{
				return false;
			}
			a.Access = access;
			long? num = j.Long("expires_in");
			if (num.HasValue)
			{
				long exp = num.GetValueOrDefault();
				a.Expires = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + exp;
			}
			string nr = j.Str("refresh_token");
			if (nr != null && nr.Length > 0)
			{
				a.Refresh = nr;
			}
			return true;
		}
		catch (Exception ex)
		{
			Log.Error("Обновление токена " + provider, ex);
			return false;
		}
	}

	private string Token(string provider)
	{
		return LoadAuth(provider).Access ?? throw new ApiException("Облако не подключено: укажите токен доступа", 401);
	}

	private HttpRequestMessage Req(string provider, HttpMethod m, string url)
	{
		HttpRequestMessage r = new HttpRequestMessage(m, url);
		string t = Token(provider);
		r.Headers.Authorization = ((provider == "yandex") ? new AuthenticationHeaderValue("OAuth", t) : new AuthenticationHeaderValue("Bearer", t));
		return r;
	}

	private async Task<JsonNode> Send(HttpRequestMessage req, CancellationToken ct)
	{
		using (req)
		{
			using HttpResponseMessage res = await Http.Client.SendAsync(req, ct);
			string body = await res.Content.ReadAsStringAsync(ct);
			if (!res.IsSuccessStatusCode)
			{
				throw new ApiException($"Облако ответило {(int)res.StatusCode}: {Http.Trim(body)}", 502);
			}
			return string.IsNullOrWhiteSpace(body) ? new JsonObject() : JsonNode.Parse(body);
		}
	}

	private static string Root(string provider)
	{
		if (!(provider == "yandex"))
		{
			if (provider == "dropbox")
			{
				return "";
			}
			return "root";
		}
		return "disk:/";
	}

	public async Task<object> List(string provider, string? path, CancellationToken ct)
	{
		await EnsureAccess(provider, ct);
		path = (string.IsNullOrEmpty(path) ? Root(provider) : path);
		List<CloudItem> items = new List<CloudItem>();
		switch (provider)
		{
		case "yandex":
			foreach (JsonNode it4 in (await Send(Req(provider, HttpMethod.Get, "https://cloud-api.yandex.net/v1/disk/resources?path=" + Uri.EscapeDataString(path) + "&limit=500&sort=name"), ct))["_embedded"]?["items"]?.AsArray() ?? new JsonArray())
			{
				items.Add(new CloudItem(it4.Str("path"), it4.Str("name"), it4.Str("type") == "dir", it4.Long("size").GetValueOrDefault(), it4.Str("modified"), it4.Str("path")));
			}
			break;
		case "dropbox":
		{
			HttpRequestMessage req = Req(provider, HttpMethod.Post, "https://api.dropboxapi.com/2/files/list_folder");
			req.Content = new StringContent(JsonSerializer.Serialize(new
			{
				path = path,
				limit = 2000
			}), Encoding.UTF8, "application/json");
			foreach (JsonNode it3 in (await Send(req, ct))["entries"]?.AsArray() ?? new JsonArray())
			{
				items.Add(new CloudItem(it3.Str("path_lower"), it3.Str("name"), it3.Str(".tag") == "folder", it3.Long("size").GetValueOrDefault(), it3.Str("server_modified"), it3.Str("path_display")));
			}
			break;
		}
		case "gdrive":
		{
			string q = Uri.EscapeDataString("'" + path + "' in parents and trashed = false");
			foreach (JsonNode it2 in (await Send(Req(provider, HttpMethod.Get, "https://www.googleapis.com/drive/v3/files?q=" + q + "&pageSize=1000&orderBy=folder,name&fields=files(id,name,mimeType,size,modifiedTime)"), ct))["files"]?.AsArray() ?? new JsonArray())
			{
				items.Add(new CloudItem(it2.Str("id"), it2.Str("name"), it2.Str("mimeType") == "application/vnd.google-apps.folder", it2.Long("size").GetValueOrDefault(), it2.Str("modifiedTime"), it2.Str("id")));
			}
			break;
		}
		case "onedrive":
		{
			string url = ((path == "root") ? "https://graph.microsoft.com/v1.0/me/drive/root/children?$top=999" : ("https://graph.microsoft.com/v1.0/me/drive/items/" + Uri.EscapeDataString(path) + "/children?$top=999"));
			foreach (JsonNode it in (await Send(Req(provider, HttpMethod.Get, url), ct))["value"]?.AsArray() ?? new JsonArray())
			{
				items.Add(new CloudItem(it.Str("id"), it.Str("name"), it?["folder"] != null, it.Long("size").GetValueOrDefault(), it.Str("lastModifiedDateTime"), it.Str("id")));
			}
			break;
		}
		default:
			throw new ApiException("Неизвестное облако");
		}
		return new
		{
			provider = provider,
			path = path,
			items = (from i in items
				orderby i.IsDir descending, i.Name
				select i).ToList()
		};
	}

	public async Task<object> Quota(string provider, CancellationToken ct)
	{
		await EnsureAccess(provider, ct);
		switch (provider)
		{
		case "yandex":
		{
			JsonNode j2 = await Send(Req(provider, HttpMethod.Get, "https://cloud-api.yandex.net/v1/disk"), ct);
			return new
			{
				total = j2.Long("total_space"),
				used = j2.Long("used_space"),
				user = j2["user"]?.Str("display_name")
			};
		}
		case "dropbox":
		{
			HttpRequestMessage req = Req(provider, HttpMethod.Post, "https://api.dropboxapi.com/2/users/get_space_usage");
			req.Content = new StringContent("null", Encoding.UTF8, "application/json");
			JsonNode j4 = await Send(req, ct);
			return new
			{
				total = j4["allocation"].Long("allocated"),
				used = j4.Long("used"),
				user = (string)null
			};
		}
		case "gdrive":
		{
			JsonNode j3 = await Send(Req(provider, HttpMethod.Get, "https://www.googleapis.com/drive/v3/about?fields=storageQuota,user"), ct);
			return new
			{
				total = j3["storageQuota"].Long("limit"),
				used = j3["storageQuota"].Long("usage"),
				user = j3["user"]?.Str("displayName")
			};
		}
		case "onedrive":
		{
			JsonNode j = await Send(Req(provider, HttpMethod.Get, "https://graph.microsoft.com/v1.0/me/drive"), ct);
			return new
			{
				total = j["quota"].Long("total"),
				used = j["quota"].Long("used"),
				user = j["owner"]?["user"]?.Str("displayName")
			};
		}
		default:
			throw new ApiException("Неизвестное облако");
		}
	}

	public async Task<string> Download(string provider, string id, string name, string destDir, CancellationToken ct)
	{
		await EnsureAccess(provider, ct);
		destDir = FileSystemService.CheckPath(destDir);
		Directory.CreateDirectory(destDir);
		string target = FileSystemService.UniquePath(Path.Combine(destDir, name));
		HttpRequestMessage req;
		switch (provider)
		{
		case "yandex":
		{
			JsonNode j = await Send(Req(provider, HttpMethod.Get, "https://cloud-api.yandex.net/v1/disk/resources/download?path=" + Uri.EscapeDataString(id)), ct);
			req = new HttpRequestMessage(HttpMethod.Get, j.Str("href"));
			break;
		}
		case "dropbox":
			req = Req(provider, HttpMethod.Post, "https://content.dropboxapi.com/2/files/download");
			req.Headers.Add("Dropbox-API-Arg", AsciiJson(new
			{
				path = id
			}));
			break;
		case "gdrive":
			req = Req(provider, HttpMethod.Get, "https://www.googleapis.com/drive/v3/files/" + Uri.EscapeDataString(id) + "?alt=media");
			break;
		case "onedrive":
			req = Req(provider, HttpMethod.Get, "https://graph.microsoft.com/v1.0/me/drive/items/" + Uri.EscapeDataString(id) + "/content");
			break;
		default:
			throw new ApiException("Неизвестное облако");
		}
		using (req)
		{
			using HttpResponseMessage res = await Http.Streaming.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
			if (!res.IsSuccessStatusCode)
			{
				throw new ApiException($"Загрузка не удалась: HTTP {(int)res.StatusCode}", 502);
			}
			await using FileStream fs = File.Create(target);
			await res.Content.CopyToAsync(fs, ct);
		}
		return target;
	}

	public async Task<object> Upload(string provider, string localPath, string? folder, CancellationToken ct)
	{
		await EnsureAccess(provider, ct);
		localPath = FileSystemService.CheckPath(localPath);
		if (!File.Exists(localPath))
		{
			throw new ApiException("Файл не найден");
		}
		string name = Path.GetFileName(localPath);
		folder = (string.IsNullOrEmpty(folder) ? Root(provider) : folder);
		object result;
		await using (FileStream fs = File.OpenRead(localPath))
		{
			switch (provider)
			{
			case "yandex":
			{
				string remote = folder.TrimEnd('/') + "/" + name;
				JsonNode j = await Send(Req(provider, HttpMethod.Get, "https://cloud-api.yandex.net/v1/disk/resources/upload?path=" + Uri.EscapeDataString(remote) + "&overwrite=true"), ct);
				using (HttpRequestMessage put = new HttpRequestMessage(HttpMethod.Put, j.Str("href"))
				{
					Content = new StreamContent(fs)
				})
				{
					using HttpResponseMessage res = await Http.Streaming.SendAsync(put, ct);
					if (!res.IsSuccessStatusCode)
					{
						throw new ApiException($"Яндекс Диск: HTTP {(int)res.StatusCode}", 502);
					}
					result = new
					{
						path = remote
					};
				}
				break;
			}
			case "dropbox":
			{
				if (fs.Length > 157286400)
				{
					throw new ApiException("Dropbox: файлы больше 150 МБ пока не поддерживаются");
				}
				string remote = ((folder == "") ? "" : folder.TrimEnd('/')) + "/" + name;
				HttpRequestMessage req3 = Req(provider, HttpMethod.Post, "https://content.dropboxapi.com/2/files/upload");
				req3.Headers.Add("Dropbox-API-Arg", AsciiJson(new
				{
					path = remote,
					mode = "overwrite",
					autorename = false
				}));
				req3.Content = new StreamContent(fs);
				req3.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
				await Send(req3, ct);
				result = new
				{
					path = remote
				};
				break;
			}
			case "gdrive":
			{
				HttpRequestMessage req2 = Req(provider, HttpMethod.Post, "https://www.googleapis.com/upload/drive/v3/files?uploadType=multipart&fields=id,name");
				StringContent meta = new StringContent(JsonSerializer.Serialize(new
				{
					name = name,
					parents = new string[1] { folder }
				}), Encoding.UTF8, "application/json");
				StreamContent file = new StreamContent(fs);
				file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
				MultipartContent multipart = new MultipartContent("related") { meta, file };
				req2.Content = multipart;
				result = new
				{
					path = (await Send(req2, ct)).Str("id")
				};
				break;
			}
			case "onedrive":
			{
				if (fs.Length > 262144000)
				{
					throw new ApiException("OneDrive: файлы больше 250 МБ пока не поддерживаются");
				}
				string url = ((folder == "root") ? ("https://graph.microsoft.com/v1.0/me/drive/root:/" + Uri.EscapeDataString(name) + ":/content") : $"https://graph.microsoft.com/v1.0/me/drive/items/{Uri.EscapeDataString(folder)}:/{Uri.EscapeDataString(name)}:/content");
				HttpRequestMessage req = Req(provider, HttpMethod.Put, url);
				req.Content = new StreamContent(fs);
				result = new
				{
					path = (await Send(req, ct)).Str("id")
				};
				break;
			}
			default:
				throw new ApiException("Неизвестное облако");
			}
		}
		return result;
	}

	private static StringContent Json(object o)
	{
		return new StringContent(JsonSerializer.Serialize(o), Encoding.UTF8, "application/json");
	}

	private static (string parent, string name) Split(string id)
	{
		string s = id.TrimEnd('/');
		int i = s.LastIndexOf('/');
		if (i >= 0)
		{
			string item = s.Substring(0, i);
			string text = s;
			int num = i + 1;
			return (parent: item, name: text.Substring(num, text.Length - num));
		}
		return (parent: "", name: s);
	}

	public async Task<object> Delete(string provider, string id, CancellationToken ct)
	{
		await EnsureAccess(provider, ct);
		switch (provider)
		{
		case "yandex":
			await Send(Req(provider, HttpMethod.Delete, "https://cloud-api.yandex.net/v1/disk/resources?path=" + Uri.EscapeDataString(id) + "&permanently=false"), ct);
			break;
		case "dropbox":
		{
			HttpRequestMessage req2 = Req(provider, HttpMethod.Post, "https://api.dropboxapi.com/2/files/delete_v2");
			req2.Content = Json(new
			{
				path = id
			});
			await Send(req2, ct);
			break;
		}
		case "gdrive":
		{
			HttpRequestMessage req = Req(provider, HttpMethod.Patch, "https://www.googleapis.com/drive/v3/files/" + Uri.EscapeDataString(id));
			req.Content = Json(new
			{
				trashed = true
			});
			await Send(req, ct);
			break;
		}
		case "onedrive":
			await Send(Req(provider, HttpMethod.Delete, "https://graph.microsoft.com/v1.0/me/drive/items/" + Uri.EscapeDataString(id)), ct);
			break;
		default:
			throw new ApiException("Неизвестное облако");
		}
		return new
		{
			ok = true
		};
	}

	public async Task<object> Rename(string provider, string id, string name, CancellationToken ct)
	{
		await EnsureAccess(provider, ct);
		name = (name ?? "").Trim();
		if (name.Length == 0 || name.Contains('/') || name.Contains('\\'))
		{
			throw new ApiException("Недопустимое имя");
		}
		switch (provider)
		{
		case "yandex":
		{
			string parent2 = Split(id).parent;
			string dest = ((parent2.Length == 0) ? "disk:" : parent2) + "/" + name;
			await Send(Req(provider, HttpMethod.Post, $"https://cloud-api.yandex.net/v1/disk/resources/move?from={Uri.EscapeDataString(id)}&path={Uri.EscapeDataString(dest)}&overwrite=false"), ct);
			return new
			{
				id = dest
			};
		}
		case "dropbox":
		{
			string parent = Split(id).parent;
			string dest = parent + "/" + name;
			HttpRequestMessage req3 = Req(provider, HttpMethod.Post, "https://api.dropboxapi.com/2/files/move_v2");
			req3.Content = Json(new
			{
				from_path = id,
				to_path = dest
			});
			await Send(req3, ct);
			return new
			{
				id = dest.ToLowerInvariant()
			};
		}
		case "gdrive":
		{
			HttpRequestMessage req2 = Req(provider, HttpMethod.Patch, "https://www.googleapis.com/drive/v3/files/" + Uri.EscapeDataString(id));
			req2.Content = Json(new { name });
			await Send(req2, ct);
			return new { id };
		}
		case "onedrive":
		{
			HttpRequestMessage req = Req(provider, HttpMethod.Patch, "https://graph.microsoft.com/v1.0/me/drive/items/" + Uri.EscapeDataString(id));
			req.Content = Json(new { name });
			await Send(req, ct);
			return new { id };
		}
		default:
			throw new ApiException("Неизвестное облако");
		}
	}

	public async Task<object> Copy(string provider, string id, string name, CancellationToken ct)
	{
		await EnsureAccess(provider, ct);
		name = (name ?? "").Trim();
		if (name.Length == 0)
		{
			throw new ApiException("Введите имя копии");
		}
		switch (provider)
		{
		case "yandex":
		{
			string parent2 = Split(id).parent;
			string dest = ((parent2.Length == 0) ? "disk:" : parent2) + "/" + name;
			await Send(Req(provider, HttpMethod.Post, $"https://cloud-api.yandex.net/v1/disk/resources/copy?from={Uri.EscapeDataString(id)}&path={Uri.EscapeDataString(dest)}&overwrite=false"), ct);
			return new
			{
				id = dest
			};
		}
		case "dropbox":
		{
			string parent = Split(id).parent;
			string dest = parent + "/" + name;
			HttpRequestMessage req3 = Req(provider, HttpMethod.Post, "https://api.dropboxapi.com/2/files/copy_v2");
			req3.Content = Json(new
			{
				from_path = id,
				to_path = dest
			});
			await Send(req3, ct);
			return new
			{
				id = dest.ToLowerInvariant()
			};
		}
		case "gdrive":
		{
			HttpRequestMessage req2 = Req(provider, HttpMethod.Post, "https://www.googleapis.com/drive/v3/files/" + Uri.EscapeDataString(id) + "/copy?fields=id");
			req2.Content = Json(new { name });
			return new
			{
				id = (await Send(req2, ct)).Str("id")
			};
		}
		case "onedrive":
		{
			HttpRequestMessage req = Req(provider, HttpMethod.Post, "https://graph.microsoft.com/v1.0/me/drive/items/" + Uri.EscapeDataString(id) + "/copy");
			req.Content = Json(new { name });
			await Send(req, ct);
			return new
			{
				ok = true
			};
		}
		default:
			throw new ApiException("Неизвестное облако");
		}
	}

	public async Task<object> CreateFolder(string provider, string? parent, string name, CancellationToken ct)
	{
		await EnsureAccess(provider, ct);
		name = (name ?? "").Trim();
		if (name.Length == 0 || name.Contains('/') || name.Contains('\\'))
		{
			throw new ApiException("Недопустимое имя папки");
		}
		parent = (string.IsNullOrEmpty(parent) ? Root(provider) : parent);
		switch (provider)
		{
		case "yandex":
		{
			string dest = parent.TrimEnd('/') + "/" + name;
			await Send(Req(provider, HttpMethod.Put, "https://cloud-api.yandex.net/v1/disk/resources?path=" + Uri.EscapeDataString(dest)), ct);
			return new
			{
				id = dest
			};
		}
		case "dropbox":
		{
			string dest = ((parent == "") ? "" : parent.TrimEnd('/')) + "/" + name;
			HttpRequestMessage req2 = Req(provider, HttpMethod.Post, "https://api.dropboxapi.com/2/files/create_folder_v2");
			req2.Content = Json(new
			{
				path = dest
			});
			await Send(req2, ct);
			return new
			{
				id = dest.ToLowerInvariant()
			};
		}
		case "gdrive":
		{
			HttpRequestMessage req3 = Req(provider, HttpMethod.Post, "https://www.googleapis.com/drive/v3/files?fields=id");
			req3.Content = Json(new
			{
				name = name,
				mimeType = "application/vnd.google-apps.folder",
				parents = new string[1] { parent }
			});
			return new
			{
				id = (await Send(req3, ct)).Str("id")
			};
		}
		case "onedrive":
		{
			string url = ((parent == "root") ? "https://graph.microsoft.com/v1.0/me/drive/root/children" : ("https://graph.microsoft.com/v1.0/me/drive/items/" + Uri.EscapeDataString(parent) + "/children"));
			HttpRequestMessage req = Req(provider, HttpMethod.Post, url);
			req.Content = Json(new
			{
				name = name,
				folder = new { }
			});
			return new
			{
				id = (await Send(req, ct)).Str("id")
			};
		}
		default:
			throw new ApiException("Неизвестное облако");
		}
	}

	private static string AsciiJson(object o)
	{
		string s = JsonSerializer.Serialize(o);
		StringBuilder sb = new StringBuilder();
		string text = s;
		for (int i = 0; i < text.Length; i++)
		{
			char c = text[i];
			sb.Append((c > '\u007f') ? $"\\u{c:x4}" : c.ToString());
		}
		return sb.ToString();
	}
}
