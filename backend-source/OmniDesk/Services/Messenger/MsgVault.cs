using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using OmniDesk.Core;

namespace OmniDesk.Services.Messenger;

public sealed class MsgVault : IDisposable
{
	private static readonly byte[] DpapiEntropy = "OmniDesk.Messenger.v1"u8.ToArray();

	private readonly string _dir;

	private readonly string _metaFile;

	private readonly string _filesDir;

	private readonly object _lock = new object();

	private byte[]? _enc;

	private byte[]? _idx;

	private SqliteConnection? _db;

	private byte[]? _master;

	public bool Exists => File.Exists(_metaFile);

	public bool Unlocked => _enc != null;

	public string Mode
	{
		get
		{
			if (!Exists)
			{
				return "none";
			}
			return ((string?)JsonNode.Parse(File.ReadAllText(_metaFile))?["mode"]) ?? "dpapi";
		}
	}

	private SqliteConnection Db => _db ?? throw new UnauthorizedAccessException("Мессенджер заблокирован");

	public MsgVault(string dir)
	{
		_dir = dir;
		Directory.CreateDirectory(dir);
		_metaFile = Path.Combine(dir, "vault.json");
		_filesDir = Path.Combine(dir, "files");
	}

	public void Create(string? password)
	{
		lock (_lock)
		{
			if (Exists)
			{
				throw new InvalidOperationException("Хранилище уже создано");
			}
			byte[] master = MsgCrypto.Random(32);
			WriteMeta(master, password);
			Load(master);
		}
	}

	private void WriteMeta(byte[] master, string? password)
	{
		JsonObject meta;
		if (string.IsNullOrEmpty(password))
		{
			meta = new JsonObject
			{
				["v"] = 1,
				["mode"] = "dpapi",
				["wrapped"] = MsgCrypto.B64(UserProtect.Protect(master, DpapiEntropy))
			};
		}
		else
		{
			byte[] salt = MsgCrypto.Random(16);
			byte[] k = MsgCrypto.Argon2(password, salt);
			JsonObject jsonObject = new JsonObject();
			jsonObject["v"] = 1;
			jsonObject["mode"] = "password";
			jsonObject["salt"] = MsgCrypto.B64(salt);
			jsonObject["mem"] = 65536;
			jsonObject["it"] = 3;
			jsonObject["wrapped"] = MsgCrypto.B64(MsgCrypto.Seal(k, master, "OmniMsg-vault"u8.ToArray()));
			meta = jsonObject;
			CryptographicOperations.ZeroMemory(k);
		}
		string tmp = _metaFile + ".tmp";
		File.WriteAllText(tmp, meta.ToJsonString());
		File.Move(tmp, _metaFile, overwrite: true);
	}

	public bool TryUnlockAuto()
	{
		lock (_lock)
		{
			if (Unlocked)
			{
				return true;
			}
			if (!Exists)
			{
				return false;
			}
			JsonNode meta = JsonNode.Parse(File.ReadAllText(_metaFile));
			if ((string?)meta["mode"] != "dpapi")
			{
				return false;
			}
			Load(UserProtect.Unprotect(MsgCrypto.UnB64((string?)meta["wrapped"]), DpapiEntropy));
			return true;
		}
	}

	public void Unlock(string password)
	{
		lock (_lock)
		{
			if (Unlocked)
			{
				return;
			}
			JsonNode meta = JsonNode.Parse(File.ReadAllText(_metaFile));
			if ((string?)meta["mode"] != "password")
			{
				TryUnlockAuto();
				return;
			}
			byte[] k = MsgCrypto.Argon2(password, MsgCrypto.UnB64((string?)meta["salt"]), (int)meta["mem"], (int)meta["it"]);
			byte[] master;
			try
			{
				master = MsgCrypto.Open(k, MsgCrypto.UnB64((string?)meta["wrapped"]), "OmniMsg-vault"u8.ToArray());
			}
			catch (CryptographicException)
			{
				throw new UnauthorizedAccessException("Неверный пароль");
			}
			finally
			{
				CryptographicOperations.ZeroMemory(k);
			}
			Load(master);
		}
	}

	public void Rewrap(string? newPassword)
	{
		lock (_lock)
		{
			if (!Unlocked)
			{
				throw new InvalidOperationException("Хранилище заблокировано");
			}
			WriteMeta(_master, newPassword);
		}
	}

	private void Load(byte[] master)
	{
		_master = master;
		_enc = MsgCrypto.Hkdf(master, new byte[32], "OmniMsg-vault-enc", 32);
		_idx = MsgCrypto.Hkdf(master, new byte[32], "OmniMsg-vault-idx", 32);
		Directory.CreateDirectory(_filesDir);
		_db = new SqliteConnection(new SqliteConnectionStringBuilder
		{
			DataSource = Path.Combine(_dir, "msg.db"),
			Pooling = false
		}.ToString());
		_db.Open();
		Exec("PRAGMA secure_delete=ON;\nPRAGMA journal_mode=DELETE;\nCREATE TABLE IF NOT EXISTS kv(k TEXT PRIMARY KEY, v BLOB NOT NULL);\nCREATE TABLE IF NOT EXISTS msgs(k TEXT PRIMARY KEY, chat TEXT NOT NULL, v BLOB NOT NULL);\nCREATE INDEX IF NOT EXISTS msgs_chat ON msgs(chat);");
	}

	public void Lock()
	{
		lock (_lock)
		{
			_db?.Dispose();
			_db = null;
			SqliteConnection.ClearAllPools();
			if (_master != null)
			{
				CryptographicOperations.ZeroMemory(_master);
			}
			if (_enc != null)
			{
				CryptographicOperations.ZeroMemory(_enc);
			}
			if (_idx != null)
			{
				CryptographicOperations.ZeroMemory(_idx);
			}
			_master = (_enc = (_idx = null));
		}
	}

	public void Wipe()
	{
		Lock();
		lock (_lock)
		{
			foreach (string f in Directory.Exists(_dir) ? Directory.EnumerateFiles(_dir, "*", SearchOption.AllDirectories).ToList() : new List<string>())
			{
				try
				{
					long len = new FileInfo(f).Length;
					using (FileStream fs = new FileStream(f, FileMode.Open, FileAccess.Write))
					{
						byte[] z = new byte[Math.Min(len, 1048576L)];
						for (long p = 0L; p < len; p += z.Length)
						{
							fs.Write(z, 0, (int)Math.Min(z.Length, len - p));
						}
					}
					File.Delete(f);
				}
				catch
				{
				}
			}
			try
			{
				Directory.Delete(_dir, recursive: true);
			}
			catch
			{
			}
			Directory.CreateDirectory(_dir);
		}
	}

	private void Exec(string sql, params (string, object)[] ps)
	{
		using SqliteCommand cmd = Db.CreateCommand();
		cmd.CommandText = sql;
		for (int i = 0; i < ps.Length; i++)
		{
			var (k, v) = ps[i];
			cmd.Parameters.AddWithValue(k, v);
		}
		cmd.ExecuteNonQuery();
	}

	private string Key(string name)
	{
		return Convert.ToHexString(MsgCrypto.Hmac(_idx ?? throw new UnauthorizedAccessException("Мессенджер заблокирован"), Encoding.UTF8.GetBytes(name)), 0, 16);
	}

	private byte[] Enc(string k, byte[] plain)
	{
		return MsgCrypto.Seal(_enc, plain, Encoding.ASCII.GetBytes(k));
	}

	private byte[] Dec(string k, byte[] data)
	{
		return MsgCrypto.Open(_enc, data, Encoding.ASCII.GetBytes(k));
	}

	public T? Get<T>(string name)
	{
		lock (_lock)
		{
			string k = Key("kv:" + name);
			using SqliteCommand cmd = Db.CreateCommand();
			cmd.CommandText = "SELECT v FROM kv WHERE k=$k";
			cmd.Parameters.AddWithValue("$k", k);
			return (cmd.ExecuteScalar() is byte[] b) ? JsonSerializer.Deserialize<T>(Dec(k, b), MsgJson.Options) : default(T);
		}
	}

	public void Put<T>(string name, T value)
	{
		lock (_lock)
		{
			string k = Key("kv:" + name);
			Exec("INSERT OR REPLACE INTO kv(k, v) VALUES($k, $v)", ("$k", k), ("$v", Enc(k, JsonSerializer.SerializeToUtf8Bytes(value, MsgJson.Options))));
		}
	}

	public void Del(string name)
	{
		lock (_lock)
		{
			Exec("DELETE FROM kv WHERE k=$k", ("$k", Key("kv:" + name)));
		}
	}

	public void PutMsg(string chat, string id, object msg)
	{
		lock (_lock)
		{
			string k = Key("m:" + chat + ":" + id);
			Exec("INSERT OR REPLACE INTO msgs(k, chat, v) VALUES($k, $c, $v)", ("$k", k), ("$c", Key("c:" + chat)), ("$v", Enc(k, JsonSerializer.SerializeToUtf8Bytes(msg, MsgJson.Options))));
		}
	}

	public T? GetMsg<T>(string chat, string id)
	{
		lock (_lock)
		{
			string k = Key("m:" + chat + ":" + id);
			using SqliteCommand cmd = Db.CreateCommand();
			cmd.CommandText = "SELECT v FROM msgs WHERE k=$k";
			cmd.Parameters.AddWithValue("$k", k);
			return (cmd.ExecuteScalar() is byte[] b) ? JsonSerializer.Deserialize<T>(Dec(k, b), MsgJson.Options) : default(T);
		}
	}

	public List<T> Msgs<T>(string chat)
	{
		lock (_lock)
		{
			using SqliteCommand cmd = Db.CreateCommand();
			cmd.CommandText = "SELECT k, v FROM msgs WHERE chat=$c ORDER BY rowid";
			cmd.Parameters.AddWithValue("$c", Key("c:" + chat));
			List<T> list = new List<T>();
			using SqliteDataReader r = cmd.ExecuteReader();
			while (r.Read())
			{
				try
				{
					list.Add(JsonSerializer.Deserialize<T>(Dec(r.GetString(0), (byte[])r[1]), MsgJson.Options));
				}
				catch (CryptographicException)
				{
				}
			}
			return list;
		}
	}

	public void DelMsg(string chat, string id)
	{
		lock (_lock)
		{
			Exec("DELETE FROM msgs WHERE k=$k", ("$k", Key("m:" + chat + ":" + id)));
		}
	}

	public void DelChat(string chat)
	{
		lock (_lock)
		{
			Exec("DELETE FROM msgs WHERE chat=$c", ("$c", Key("c:" + chat)));
		}
	}

	public string SaveFile(byte[] plain)
	{
		string id = Convert.ToHexString(MsgCrypto.Random(16)).ToLowerInvariant();
		byte[] data = MsgCrypto.Seal(_enc ?? throw new UnauthorizedAccessException("Мессенджер заблокирован"), plain, Encoding.ASCII.GetBytes("f:" + id));
		File.WriteAllBytes(Path.Combine(_filesDir, id), data);
		return id;
	}

	public byte[] ReadFile(string id)
	{
		if (id.Length != 32 || !id.All(Uri.IsHexDigit))
		{
			throw new FileNotFoundException();
		}
		return MsgCrypto.Open(_enc ?? throw new UnauthorizedAccessException("Мессенджер заблокирован"), File.ReadAllBytes(Path.Combine(_filesDir, id)), Encoding.ASCII.GetBytes("f:" + id));
	}

	public void DeleteFile(string? id)
	{
		if (string.IsNullOrEmpty(id) || id.Length != 32 || !id.All(Uri.IsHexDigit))
		{
			return;
		}
		string p = Path.Combine(_filesDir, id);
		try
		{
			if (File.Exists(p))
			{
				long len = new FileInfo(p).Length;
				File.WriteAllBytes(p, new byte[len]);
				File.Delete(p);
			}
		}
		catch
		{
		}
	}

	public void Dispose()
	{
		Lock();
	}
}
