using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using OmniDesk.Core;
using Renci.SshNet;
using Renci.SshNet.Common;
using Renci.SshNet.Sftp;

namespace OmniDesk.Services.Servers;

public sealed class SshService(ServerStore store, EventHub hub) : IDisposable
{
	public sealed record TestBody(string? Password, string? Passphrase, bool Save = false);

	private sealed record OpenMsg(string? T, string? Profile, int Cols, int Rows, string? Password, string? Passphrase, bool Save);

	private sealed record CtlMsg(string? T, int Cols, int Rows);

	private sealed class SftpSession(string id, ServerProfile profile, Creds creds, SftpClient client)
	{
		public readonly string Id = id;

		public readonly ServerProfile Profile = profile;

		public readonly Creds Creds = creds;

		public SftpClient Client = client;

		public readonly SemaphoreSlim Gate = new SemaphoreSlim(1, 1);

		public DateTime Last = DateTime.UtcNow;
	}

	public sealed record SftpOpenBody(string Profile, string? Password, string? Passphrase, bool Save = false);

	public sealed record SftpPathBody(string Path, string? To = null, string? Mode = null, bool Recursive = false);

	public sealed record SftpPathsBody(List<string> Paths);

	public sealed record WriteBody(string Path, string Text, bool Bom = false);

	private sealed class Transfer(string id, string sid, string kind)
	{
		public readonly string Id = id;

		public readonly string Sid = sid;

		public readonly string Kind = kind;

		public readonly CancellationTokenSource Cts = new CancellationTokenSource();

		public long Total;

		public long Done;

		public int Files;

		public int FilesDone;

		public string Current = "";

		private long _lastPublish;

		public bool Due()
		{
			long now = Environment.TickCount64;
			if (now - _lastPublish < 150)
			{
				return false;
			}
			_lastPublish = now;
			return true;
		}
	}

	public sealed record UploadBody(List<string> Paths, string Dir, string? Id);

	public sealed record DownloadBody(List<string> Paths, string Dest, string? Id);

	private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(15L);

	private static readonly TimeSpan KeepAlive = TimeSpan.FromSeconds(30L);

	private int _terminals;

	private readonly ConcurrentDictionary<string, SftpSession> _sftp = new ConcurrentDictionary<string, SftpSession>();

	private Timer? _sweeper;

	private const long MaxEdit = 5242880L;

	private readonly ConcurrentDictionary<string, Transfer> _transfers = new ConcurrentDictionary<string, Transfer>();

	public int Terminals => _terminals;

	public bool Busy => !_transfers.IsEmpty;

	private Creds Resolve(ServerProfile p, Creds? c)
	{
		return new Creds((!string.IsNullOrEmpty(c?.Password)) ? c.Password : store.Password(p.Id), (!string.IsNullOrEmpty(c?.Passphrase)) ? c.Passphrase : store.Passphrase(p.Id), c?.Save ?? false);
	}

	private static IEnumerable<string> DefaultKeys()
	{
		string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".ssh");
		string[] array = new string[3] { "id_ed25519", "id_ecdsa", "id_rsa" };
		foreach (string n in array)
		{
			string f = Path.Combine(dir, n);
			if (File.Exists(f))
			{
				yield return f;
			}
		}
	}

	private Renci.SshNet.ConnectionInfo BuildInfo(ServerProfile p, Creds c)
	{
		List<AuthenticationMethod> methods = new List<AuthenticationMethod>();
		if (p.Auth == "key")
		{
			string[] files = (string.IsNullOrEmpty(p.KeyPath) ? DefaultKeys().ToArray() : new string[1] { p.KeyPath });
			if (files.Length == 0)
			{
				throw new ApiException("Не указан файл ключа, и в папке .ssh ключей нет");
			}
			List<IPrivateKeySource> keys = new List<IPrivateKeySource>();
			string[] array = files;
			foreach (string f in array)
			{
				if (!File.Exists(f))
				{
					throw new ApiException("Файл ключа не найден: " + f);
				}
				try
				{
					keys.Add(string.IsNullOrEmpty(c.Passphrase) ? new PrivateKeyFile(f) : new PrivateKeyFile(f, c.Passphrase));
				}
				catch (SshPassPhraseNullOrEmptyException)
				{
					throw new NeedAuthException("passphrase", "Ключ " + Path.GetFileName(f) + " защищён фразой-паролем");
				}
				catch (SshException ex2) when (ex2.Message.Contains("passphrase", StringComparison.OrdinalIgnoreCase) || ex2 is SshPassPhraseNullOrEmptyException)
				{
					throw new NeedAuthException("passphrase", "Неверная фраза-пароль ключа");
				}
				catch (SshException ex3)
				{
					throw new ApiException("Ключ " + Path.GetFileName(f) + " не читается: " + ex3.Message);
				}
				catch (CryptographicException)
				{
					throw new NeedAuthException("passphrase", "Неверная фраза-пароль ключа");
				}
			}
			methods.Add(new PrivateKeyAuthenticationMethod(p.User, keys.ToArray()));
			if (!string.IsNullOrEmpty(c.Password))
			{
				AddPassword(methods, p.User, c.Password);
			}
		}
		else
		{
			if (string.IsNullOrEmpty(c.Password))
			{
				throw new NeedAuthException("password", "Введите пароль");
			}
			AddPassword(methods, p.User, c.Password);
		}
		return new Renci.SshNet.ConnectionInfo(p.Host, p.Port, p.User, methods.ToArray())
		{
			Timeout = ConnectTimeout,
			Encoding = Encoding.UTF8
		};
	}

	private static void AddPassword(List<AuthenticationMethod> methods, string user, string password)
	{
		methods.Add(new PasswordAuthenticationMethod(user, password));
		KeyboardInteractiveAuthenticationMethod ki = new KeyboardInteractiveAuthenticationMethod(user);
		ki.AuthenticationPrompt += (object? _, AuthenticationPromptEventArgs e) =>
		{
			foreach (AuthenticationPrompt current in e.Prompts)
			{
				if (!current.IsEchoed)
				{
					current.Response = password;
				}
			}
		};
		methods.Add(ki);
	}

	private T Connect<T>(ServerProfile p, Creds c, Func<Renci.SshNet.ConnectionInfo, T> create) where T : BaseClient
	{
		Renci.SshNet.ConnectionInfo info = BuildInfo(p, c);
		T client = create(info);
		HostKeyInfo rejected = null;
		client.HostKeyReceived += (object? _, HostKeyEventArgs e) =>
		{
			HostKeyInfo hostKeyInfo = store.CheckHost(p.Host, p.Port, e.HostKeyName, e.FingerPrintSHA256, e.HostKey);
			e.CanTrust = hostKeyInfo.Status == "trusted";
			if (!e.CanTrust)
			{
				rejected = hostKeyInfo;
			}
		};
		client.KeepAliveInterval = KeepAlive;
		try
		{
			client.Connect();
		}
		catch (Exception ex)
		{
			client.Dispose();
			if (rejected != null)
			{
				throw new HostKeyException(rejected);
			}
			Exception ex2;
			if (!(ex is SshAuthenticationException))
			{
				if (!(ex is SshOperationTimeoutException))
				{
					if (!(ex is SocketException { SocketErrorCode: var socketErrorCode } se))
					{
						if (ex is SshConnectionException sc)
						{
							ex2 = new ApiException("Соединение разорвано: " + sc.Message);
						}
						else
						{
							ex2 = ((!(ex is ApiException) && !(ex is NeedAuthException)) ? new ApiException("Не подключиться: " + ex.Message) : ex);
						}
					}
					else
					{
						string message;
						switch (socketErrorCode)
						{
						case SocketError.ConnectionRefused:
							message = $"{p.Host}:{p.Port} — соединение отклонено (порт закрыт или SSH не запущен)";
							break;
						case SocketError.HostNotFound:
						case SocketError.NoData:
							message = "Адрес " + p.Host + " не найден";
							break;
						case SocketError.TimedOut:
							message = $"Сервер {p.Host}:{p.Port} не отвечает";
							break;
						default:
							message = $"Не подключиться к {p.Host}:{p.Port}: {se.Message}";
							break;
						}
						ex2 = new ApiException(message);
					}
				}
				else
				{
					ex2 = new ApiException($"Сервер {p.Host}:{p.Port} не ответил за {ConnectTimeout.TotalSeconds:0} с");
				}
			}
			else
			{
				ex2 = new NeedAuthException("password", (p.Auth == "key") ? "Сервер не принял ключ. Можно войти по паролю" : "Неверный пароль или пользователь");
			}
			throw ex2;
		}
		if (c.Save)
		{
			if (!string.IsNullOrEmpty(c.Password))
			{
				store.SavePassword(p.Id, c.Password);
			}
			if (!string.IsNullOrEmpty(c.Passphrase))
			{
				store.SavePassphrase(p.Id, c.Passphrase);
			}
		}
		store.Touch(p.Id);
		return client;
	}

	private static object? Problem(Exception ex)
	{
		if (!(ex is HostKeyException hk))
		{
			if (ex is NeedAuthException na)
			{
				return new
				{
					auth = new
					{
						need = na.Need,
						message = na.Message
					}
				};
			}
			return null;
		}
		return new
		{
			hostkey = hk.Info
		};
	}

	public async Task<object> Test(string id, TestBody b)
	{
		ServerProfile p = store.Get(id);
		return await Task.Run(() =>
		{
			object obj2 = default;
			try
			{
				using SshClient sshClient = Connect(p, Resolve(p, new Creds(b.Password, b.Passphrase, b.Save)), (Renci.SshNet.ConnectionInfo i) => new SshClient(i));
				string system = null;
				try
				{
					using SshCommand sshCommand = sshClient.CreateCommand("uname -srmo 2>/dev/null || ver");
					sshCommand.CommandTimeout = TimeSpan.FromSeconds(8L);
					system = sshCommand.Execute().Trim();
				}
				catch
				{
				}
				string serverVersion = sshClient.ConnectionInfo.ServerVersion;
				sshClient.Disconnect();
				return new
				{
					ok = true,
					system = system,
					server = serverVersion
				};
			}
			catch (Exception ex) when (((Func<bool>)delegate
			{
				// Could not convert BlockContainer to single expression
				obj2 = Problem(ex);
				return obj2 != null;
			}).Invoke())
			{
				return obj2;
			}
		});
	}

	public async Task TerminalSocket(HttpContext ctx)
	{
		if (!ctx.WebSockets.IsWebSocketRequest)
		{
			ctx.Response.StatusCode = 400;
			return;
		}
		WebSocket ws = await ctx.WebSockets.AcceptWebSocketAsync();
		SemaphoreSlim sendLock;
		try
		{
			CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ctx.RequestAborted);
			try
			{
				sendLock = new SemaphoreSlim(1, 1);
				SshClient client = null;
				ShellStream shell = null;
				Interlocked.Increment(ref _terminals);
				try
				{
					try
					{
						string first = await ReceiveText(ws, cts.Token);
						OpenMsg open = ((first == null) ? null : JsonSerializer.Deserialize<OpenMsg>(first, Json.Options));
						if (open?.Profile == null)
						{
							await SendJson(new
							{
								t = "error",
								message = "Нет подключения"
							});
							goto end_IL_01c7;
						}
						ServerProfile p;
						try
						{
							p = store.Get(open.Profile);
						}
						catch (ApiException ex)
						{
							await SendJson(new
							{
								t = "error",
								message = ex.Message,
								fatal = true
							});
							goto end_IL_01c7;
						}
						await SendJson(new
						{
							t = "status",
							s = "connecting",
							message = $"Подключение к {p.User}@{p.Host}:{p.Port}…"
						});
						try
						{
							Creds creds = Resolve(p, new Creds(open.Password, open.Passphrase, open.Save));
							client = await Task.Run(() => Connect(p, creds, (Renci.SshNet.ConnectionInfo i) => new SshClient(i)), cts.Token);
							Dictionary<TerminalModes, uint> modes = new Dictionary<TerminalModes, uint>
							{
								[TerminalModes.ECHO] = 1u,
								[TerminalModes.IUTF8] = 1u
							};
							shell = client.CreateShellStream("xterm-256color", (uint)Math.Clamp(open.Cols, 10, 1000), (uint)Math.Clamp(open.Rows, 4, 500), 0u, 0u, 65536, modes);
						}
						catch (Exception ex2) when ((ex2 is HostKeyException || ex2 is NeedAuthException) ? true : false)
						{
							await SendJson((ex2 is HostKeyException hk) ? ((object)new
							{
								t = "hostkey",
								info = hk.Info
							}) : ((object)new
							{
								t = "auth",
								need = ((NeedAuthException)ex2).Need,
								message = ex2.Message
							}));
							goto end_IL_01c7;
						}
						catch (Exception ex3) when (!(ex3 is OperationCanceledException))
						{
							await SendJson(new
							{
								t = "error",
								message = ex3.Message
							});
							goto end_IL_01c7;
						}
						await SendJson(new
						{
							t = "status",
							s = "connected",
							server = client.ConnectionInfo.ServerVersion
						});
						TaskCompletionSource closed = new TaskCompletionSource();
						shell.Closed += (object? _, EventArgs _) =>
						{
							closed.TrySetResult();
						};
						client.ErrorOccurred += (object? _, ExceptionEventArgs _) =>
						{
							closed.TrySetResult();
						};
						Task pump = Task.Run(async () =>
						{
							byte[] buf = new byte[32768];
							try
							{
								while (!cts.IsCancellationRequested)
								{
									int n = await shell.ReadAsync(buf, cts.Token);
									if (n <= 0)
									{
										break;
									}
									await sendLock.WaitAsync(cts.Token);
									try
									{
										await ws.SendAsync(buf.AsMemory(0, n), WebSocketMessageType.Binary, endOfMessage: true, cts.Token);
									}
									finally
									{
										sendLock.Release();
									}
								}
							}
							catch
							{
							}
							closed.TrySetResult();
						});
						Task input = Task.Run(async () =>
						{
							byte[] buf = new byte[16384];
							try
							{
								while (ws.State == WebSocketState.Open)
								{
									using MemoryStream ms = new MemoryStream();
									WebSocketReceiveResult r;
									do
									{
										r = await ws.ReceiveAsync(buf, ctx.RequestAborted);
										if (r.MessageType == WebSocketMessageType.Close)
										{
											return;
										}
										ms.Write(buf, 0, r.Count);
									}
									while (!r.EndOfMessage);
									if (r.MessageType == WebSocketMessageType.Binary)
									{
										shell.Write(ms.GetBuffer(), 0, (int)ms.Length);
										shell.Flush();
									}
									else
									{
										CtlMsg msg = JsonSerializer.Deserialize<CtlMsg>(ms.ToArray(), Json.Options);
										if (msg?.T == "resize" && msg.Cols > 0 && msg.Rows > 0)
										{
											shell.ChangeWindowSize((uint)Math.Clamp(msg.Cols, 10, 1000), (uint)Math.Clamp(msg.Rows, 4, 500), 0u, 0u);
										}
									}
								}
							}
							catch
							{
							}
						});
						await Task.WhenAny(closed.Task, input);
						if (closed.Task.IsCompleted && !input.IsCompleted)
						{
							bool alive = client.IsConnected;
							await SendJson(new
							{
								t = "status",
								s = "closed",
								message = (alive ? "Сеанс завершён" : "Соединение с сервером потеряно"),
								lost = !alive
							});
							await sendLock.WaitAsync();
							try
							{
								if (ws.State == WebSocketState.Open)
								{
									await ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None);
								}
							}
							catch
							{
							}
							finally
							{
								sendLock.Release();
							}
							await Task.WhenAny(input, Task.Delay(2000));
						}
						cts.Cancel();
						try
						{
							await pump;
						}
						catch
						{
						}
						goto end_IL_017f;
						end_IL_01c7:;
					}
					catch (Exception ex4) when ((ex4 is OperationCanceledException || ex4 is WebSocketException) ? true : false)
					{
						goto end_IL_017f;
					}
					catch (Exception ex5)
					{
						Log.Error("Серверы: терминал", ex5);
						await SendJson(new
						{
							t = "error",
							message = ex5.Message
						});
						goto end_IL_017f;
					}
					return;
					end_IL_017f:;
				}
				finally
				{
					Interlocked.Decrement(ref _terminals);
					try
					{
						shell?.Dispose();
					}
					catch
					{
					}
					try
					{
						client?.Disconnect();
					}
					catch
					{
					}
					try
					{
						client?.Dispose();
					}
					catch
					{
					}
					WebSocketState state = ws.State;
					if ((state == WebSocketState.Open || state == WebSocketState.CloseReceived) ? true : false)
					{
						try
						{
							await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None);
						}
						catch
						{
						}
					}
				}
			}
			finally
			{
				if (cts != null)
				{
					((IDisposable)cts).Dispose();
				}
			}
		}
		finally
		{
			if (ws != null)
			{
				((IDisposable)ws).Dispose();
			}
		}
		async Task SendJson(object o)
		{
			await sendLock.WaitAsync();
			try
			{
				if (ws.State == WebSocketState.Open)
				{
					await ws.SendAsync(JsonSerializer.SerializeToUtf8Bytes(o, Json.Options), WebSocketMessageType.Text, endOfMessage: true, CancellationToken.None);
				}
			}
			catch
			{
			}
			finally
			{
				sendLock.Release();
			}
		}
	}

	private static async Task<string?> ReceiveText(WebSocket ws, CancellationToken ct)
	{
		byte[] buf = new byte[8192];
		using MemoryStream ms = new MemoryStream();
		WebSocketReceiveResult r;
		do
		{
			r = await ws.ReceiveAsync(buf, ct);
			if (r.MessageType == WebSocketMessageType.Close)
			{
				return null;
			}
			ms.Write(buf, 0, r.Count);
			if (ms.Length > 65536)
			{
				return null;
			}
		}
		while (!r.EndOfMessage);
		return Encoding.UTF8.GetString(ms.ToArray());
	}

	public async Task<object> SftpOpen(SftpOpenBody b)
	{
		ServerProfile p = store.Get(b.Profile);
		Creds creds = Resolve(p, new Creds(b.Password, b.Passphrase, b.Save));
		object pr = default;
		try
		{
			SftpClient client = await Task.Run(() => Connect(p, creds, (Renci.SshNet.ConnectionInfo i) => new SftpClient(i)
			{
				OperationTimeout = TimeSpan.FromSeconds(60L)
			}));
			SftpSession s = new SftpSession(Guid.NewGuid().ToString("N").Substring(0, 12), p, creds with
			{
				Save = false
			}, client);
			_sftp[s.Id] = s;
			if (_sweeper == null)
			{
				_sweeper = new Timer((object? _) =>
				{
					Sweep();
				}, null, TimeSpan.FromMinutes(5L), TimeSpan.FromMinutes(5L));
			}
			string home = client.WorkingDirectory;
			string start = home;
			if (!string.IsNullOrEmpty(p.StartDir))
			{
				try
				{
					if (client.Exists(p.StartDir))
					{
						start = p.StartDir;
					}
				}
				catch
				{
				}
			}
			return new
			{
				sid = s.Id,
				home = home,
				start = start
			};
		}
		catch (Exception ex) when (((Func<bool>)delegate
		{
			// Could not convert BlockContainer to single expression
			pr = Problem(ex);
			return pr != null;
		}).Invoke())
		{
			return pr;
		}
	}

	private void Sweep()
	{
		foreach (SftpSession s in _sftp.Values)
		{
			if (DateTime.UtcNow - s.Last > TimeSpan.FromMinutes(30L) && !_transfers.Values.Any((Transfer t) => t.Sid == s.Id))
			{
				SftpClose(s.Id);
			}
		}
	}

	public object SftpClose(string sid)
	{
		if (_sftp.TryRemove(sid, out SftpSession s))
		{
			foreach (Transfer t in _transfers.Values.Where((Transfer transfer) => transfer.Sid == sid))
			{
				t.Cts.Cancel();
			}
			try
			{
				s.Client.Dispose();
			}
			catch
			{
			}
		}
		return new
		{
			ok = true
		};
	}

	private async Task<SftpSession> Sess(string sid)
	{
		if (!_sftp.TryGetValue(sid, out SftpSession s))
		{
			throw new ApiException("SFTP-сессия закрыта — откройте вкладку заново", 410);
		}
		s.Last = DateTime.UtcNow;
		if (s.Client.IsConnected)
		{
			return s;
		}
		await s.Gate.WaitAsync();
		try
		{
			if (s.Client.IsConnected)
			{
				return s;
			}
			try
			{
				s.Client.Dispose();
			}
			catch
			{
			}
			SftpSession sftpSession = s;
			sftpSession.Client = await Task.Run(() => Connect(s.Profile, s.Creds, (Renci.SshNet.ConnectionInfo i) => new SftpClient(i)
			{
				OperationTimeout = TimeSpan.FromSeconds(60L)
			}));
			return s;
		}
		catch (HostKeyException)
		{
			throw new ApiException("Ключ сервера изменился — переоткройте вкладку", 409);
		}
		catch (NeedAuthException ex2)
		{
			throw new ApiException(ex2.Message, 401);
		}
		finally
		{
			s.Gate.Release();
		}
	}

	private static async Task<T> Io<T>(Func<T> f)
	{
		try
		{
			return await Task.Run(f);
		}
		catch (SftpPathNotFoundException)
		{
			throw new ApiException("Нет такого файла или папки", 404);
		}
		catch (SftpPermissionDeniedException)
		{
			throw new ApiException("Нет прав доступа", 403);
		}
		catch (SshException ex3) when (!(ex3 is SshConnectionException))
		{
			throw new ApiException(ex3.Message);
		}
	}

	private static string Mode(SftpFileAttributes a)
	{
		int m = 0;
		if (a.OwnerCanRead)
		{
			m |= 0x100;
		}
		if (a.OwnerCanWrite)
		{
			m |= 0x80;
		}
		if (a.OwnerCanExecute)
		{
			m |= 0x40;
		}
		if (a.GroupCanRead)
		{
			m |= 0x20;
		}
		if (a.GroupCanWrite)
		{
			m |= 0x10;
		}
		if (a.GroupCanExecute)
		{
			m |= 8;
		}
		if (a.OthersCanRead)
		{
			m |= 4;
		}
		if (a.OthersCanWrite)
		{
			m |= 2;
		}
		if (a.OthersCanExecute)
		{
			m |= 1;
		}
		if (a.IsUIDBitSet)
		{
			m |= 0x800;
		}
		if (a.IsGroupIDBitSet)
		{
			m |= 0x400;
		}
		if (a.IsStickyBitSet)
		{
			m |= 0x200;
		}
		return Convert.ToString(m, 8).PadLeft(3, '0');
	}

	private static string Perms(SftpFileAttributes a)
	{
		_003C_003Ey__InlineArray10<object> buffer = default;
		buffer[0] = (a.IsDirectory ? 'd' : (a.IsSymbolicLink ? 'l' : '-'));
		buffer[1] = (a.OwnerCanRead ? 'r' : '-');
		buffer[2] = (a.OwnerCanWrite ? 'w' : '-');
		buffer[3] = (a.OwnerCanExecute ? 'x' : '-');
		buffer[4] = (a.GroupCanRead ? 'r' : '-');
		buffer[5] = (a.GroupCanWrite ? 'w' : '-');
		buffer[6] = (a.GroupCanExecute ? 'x' : '-');
		buffer[7] = (a.OthersCanRead ? 'r' : '-');
		buffer[8] = (a.OthersCanWrite ? 'w' : '-');
		buffer[9] = (a.OthersCanExecute ? 'x' : '-');
		return string.Concat((ReadOnlySpan<object?>)buffer);
	}

	private static string Join(string dir, string name)
	{
		if (!dir.EndsWith('/'))
		{
			return dir + "/" + name;
		}
		return dir + name;
	}

	public async Task<object> List(string sid, string? path)
	{
		SftpSession s = await Sess(sid);
		string dir = (string.IsNullOrWhiteSpace(path) ? s.Client.WorkingDirectory : path);
		return await Io((Func<object>)(() =>
		{
			List<object> list = new List<object>();
			foreach (ISftpFile current in s.Client.ListDirectory(dir))
			{
				string name = current.Name;
				if ((!(name == ".") && !(name == "..")) || 1 == 0)
				{
					bool isDirectory = current.IsDirectory;
					if (current.IsSymbolicLink)
					{
						try
						{
							isDirectory = s.Client.GetAttributes(current.FullName).IsDirectory;
						}
						catch
						{
						}
					}
					list.Add(new
					{
						name = current.Name,
						path = current.FullName,
						dir = isDirectory,
						link = current.IsSymbolicLink,
						size = current.Length,
						mtime = new DateTimeOffset(current.LastWriteTimeUtc).ToUnixTimeMilliseconds(),
						mode = Mode(current.Attributes),
						perms = Perms(current.Attributes),
						uid = current.UserId,
						gid = current.GroupId
					});
				}
			}
			return new
			{
				path = dir,
				items = list
			};
		}));
	}

	public async Task<object> Mkdir(string sid, SftpPathBody b)
	{
		SftpSession s = await Sess(sid);
		return await Io((Func<object>)(() =>
		{
			s.Client.CreateDirectory(b.Path);
			return new
			{
				ok = true
			};
		}));
	}

	public async Task<object> Rename(string sid, SftpPathBody b)
	{
		if (string.IsNullOrWhiteSpace(b.To))
		{
			throw new ApiException("Не указано новое имя");
		}
		SftpSession s = await Sess(sid);
		return await Io((Func<object>)(() =>
		{
			if (s.Client.Exists(b.To))
			{
				throw new ApiException("Файл или папка с таким именем уже есть");
			}
			s.Client.RenameFile(b.Path, b.To);
			return new
			{
				ok = true
			};
		}));
	}

	public async Task<object> Delete(string sid, SftpPathsBody b)
	{
		SftpSession s = await Sess(sid);
		return await Io((Func<object>)(() =>
		{
			foreach (string current in b.Paths)
			{
				if ((current == "/" || (current != null && current.Length == 0) || current == "." || current == "..") ? true : false)
				{
					throw new ApiException("Корень удалить нельзя");
				}
				DeleteTree(s.Client, current);
			}
			return new
			{
				ok = true,
				count = b.Paths.Count
			};
		}));
	}

	private static void DeleteTree(SftpClient c, string path)
	{
		string cut = path.TrimEnd('/');
		string parent = (cut.Contains('/') ? cut.Substring(0, cut.LastIndexOf('/')) : ".");
		string text = cut;
		int num = cut.LastIndexOf('/') + 1;
		string name = text.Substring(num, text.Length - num);
		ISftpFile entry = c.ListDirectory((parent.Length == 0) ? "/" : parent).FirstOrDefault((ISftpFile f) => f.Name == name) ?? throw new SftpPathNotFoundException(path);
		if (entry.IsDirectory && !entry.IsSymbolicLink)
		{
			DeleteDir(c, entry.FullName);
		}
		else
		{
			c.DeleteFile(entry.FullName);
		}
	}

	private static void DeleteDir(SftpClient c, string path)
	{
		foreach (ISftpFile f in c.ListDirectory(path))
		{
			string name = f.Name;
			if ((!(name == ".") && !(name == "..")) || 1 == 0)
			{
				if (f.IsDirectory && !f.IsSymbolicLink)
				{
					DeleteDir(c, f.FullName);
				}
				else
				{
					c.DeleteFile(f.FullName);
				}
			}
		}
		c.DeleteDirectory(path);
	}

	public async Task<object> Chmod(string sid, SftpPathBody b)
	{
		string m = (b.Mode ?? "").Trim();
		if (m.Length == 4 && m[0] == '0')
		{
			string text = m;
			m = text.Substring(1, text.Length - 1);
		}
		if (m.Length != 3 || m.Any((char ch) => (ch < '0' || ch > '7') ? true : false))
		{
			throw new ApiException("Права — три цифры от 0 до 7, например 644 или 755");
		}
		short mode = short.Parse(m);
		SftpSession s = await Sess(sid);
		return await Io((Func<object>)(() =>
		{
			int n = 0;
			Apply(b.Path);
			return new
			{
				ok = true,
				count = n
			};
			void Apply(string p)
			{
				s.Client.ChangePermissions(p, mode);
				n++;
				if (b.Recursive)
				{
					SftpFileAttributes a = s.Client.GetAttributes(p);
					if (a.IsDirectory)
					{
						foreach (ISftpFile f in s.Client.ListDirectory(p))
						{
							string name = f.Name;
							bool flag = ((name == "." || name == "..") ? true : false);
							if (!flag && !f.IsSymbolicLink)
							{
								Apply(f.FullName);
							}
						}
					}
				}
			}
		}));
	}

	public async Task<object> ReadText(string sid, string path)
	{
		SftpSession s = await Sess(sid);
		return await Io((Func<object>)(() =>
		{
			SftpFileAttributes attributes = s.Client.GetAttributes(path);
			if (attributes.IsDirectory)
			{
				throw new ApiException("Это папка");
			}
			if (attributes.Size > 5242880)
			{
				throw new ApiException($"Файл больше {5L} МБ — скачайте его");
			}
			byte[] array = s.Client.ReadAllBytes(path);
			if (((ReadOnlySpan<byte>)array.AsSpan(0, Math.Min(array.Length, 8000))).IndexOf((byte)0) >= 0)
			{
				throw new ApiException("Это двоичный файл — его можно только скачать");
			}
			bool flag = array.Length >= 3 && array[0] == 239 && array[1] == 187 && array[2] == 191;
			string text = Encoding.UTF8.GetString(array, flag ? 3 : 0, array.Length - (flag ? 3 : 0));
			return new
			{
				path = path,
				text = text,
				size = attributes.Size,
				bom = flag,
				crlf = text.Contains("\r\n"),
				mtime = new DateTimeOffset(attributes.LastWriteTimeUtc).ToUnixTimeMilliseconds()
			};
		}));
	}

	public async Task<object> WriteText(string sid, WriteBody b)
	{
		SftpSession s = await Sess(sid);
		return await Io((Func<object>)(() =>
		{
			byte[] bytes = Encoding.UTF8.GetBytes(b.Text ?? "");
			using MemoryStream memoryStream = new MemoryStream();
			if (b.Bom)
			{
				memoryStream.Write("\ufeff"u8);
			}
			memoryStream.Write(bytes);
			memoryStream.Position = 0L;
			s.Client.UploadFile(memoryStream, b.Path, canOverride: true);
			return new
			{
				ok = true,
				size = memoryStream.Length
			};
		}));
	}

	private void Report(Transfer t, string state, string? error = null)
	{
		hub.Publish("servers.transfer", new
		{
			id = t.Id,
			sid = t.Sid,
			kind = t.Kind,
			state = state,
			name = t.Current,
			done = t.Done,
			total = t.Total,
			files = t.Files,
			filesDone = t.FilesDone,
			error = error
		});
	}

	public async Task<object> Upload(string sid, UploadBody b)
	{
		SftpSession s = await Sess(sid);
		Transfer t = new Transfer(string.IsNullOrEmpty(b.Id) ? Guid.NewGuid().ToString("N").Substring(0, 10) : b.Id, sid, "up");
		List<(string local, string remote)> plan = new List<(string, string)>();
		List<string> dirs = new List<string>();
		foreach (string src in b.Paths)
		{
			if (File.Exists(src))
			{
				plan.Add((src, Join(b.Dir, Path.GetFileName(src))));
				continue;
			}
			if (!Directory.Exists(src))
			{
				throw new ApiException("Не найдено: " + src);
			}
			string root = Join(b.Dir, Path.GetFileName(src.TrimEnd(new char[2] { '\\', '/' })));
			dirs.Add(root);
			foreach (string d in Directory.EnumerateDirectories(src, "*", SearchOption.AllDirectories))
			{
				dirs.Add(Join(root, Path.GetRelativePath(src, d).Replace('\\', '/')));
			}
			foreach (string f in Directory.EnumerateFiles(src, "*", SearchOption.AllDirectories))
			{
				plan.Add((f, Join(root, Path.GetRelativePath(src, f).Replace('\\', '/'))));
			}
		}
		t.Files = plan.Count;
		t.Total = plan.Sum(((string local, string remote) x) => new FileInfo(x.local).Length);
		_transfers[t.Id] = t;
		Report(t, "run");
		Task.Run(async () =>
		{
			_ = 1;
			try
			{
				foreach (string d2 in dirs)
				{
					if (!s.Client.Exists(d2))
					{
						s.Client.CreateDirectory(d2);
					}
				}
				foreach (var item in plan)
				{
					string local = item.local;
					string remote = item.remote;
					t.Cts.Token.ThrowIfCancellationRequested();
					t.Current = Path.GetFileName(local);
					long before = t.Done;
					await using FileStream fs = new FileStream(local, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
					await s.Client.UploadFileAsync(fs, remote, canOverride: true, new Progress<UploadFileProgressReport>((UploadFileProgressReport r) =>
					{
						t.Done = before + (long)r.TotalBytesUploaded;
						if (t.Due())
						{
							Report(t, "run");
						}
					}), t.Cts.Token);
					t.Done = before + fs.Length;
					t.FilesDone++;
					s.Last = DateTime.UtcNow;
				}
				Report(t, "done");
			}
			catch (OperationCanceledException)
			{
				Report(t, "canceled");
			}
			catch (Exception ex2)
			{
				Report(t, "error", (ex2 is SftpPermissionDeniedException) ? "Нет прав на запись в эту папку" : ex2.Message);
			}
			finally
			{
				_transfers.TryRemove(t.Id, out Transfer _);
			}
		});
		return new
		{
			id = t.Id,
			files = t.Files,
			total = t.Total
		};
	}

	public async Task<object> Download(string sid, DownloadBody b)
	{
		if (string.IsNullOrWhiteSpace(b.Dest) || !Directory.Exists(b.Dest))
		{
			throw new ApiException("Папка для сохранения не найдена");
		}
		SftpSession s = await Sess(sid);
		Transfer t = new Transfer(string.IsNullOrEmpty(b.Id) ? Guid.NewGuid().ToString("N").Substring(0, 10) : b.Id, sid, "down");
		List<(string remote, string local, long size)> plan = await Io(() =>
		{
			List<(string remote, string local, long size)> list = new List<(string, string, long)>();
			foreach (string current in b.Paths)
			{
				SftpFileAttributes attributes = s.Client.GetAttributes(current);
				string text = current.TrimEnd('/');
				int num = current.TrimEnd('/').LastIndexOf('/') + 1;
				string path = SafeName(text.Substring(num, text.Length - num));
				if (attributes.IsDirectory)
				{
					Walk(current, Unique(Path.Combine(b.Dest, path)));
				}
				else
				{
					list.Add((current, Unique(Path.Combine(b.Dest, path)), attributes.Size));
				}
			}
			return list;
			void Walk(string remote, string local)
			{
				foreach (ISftpFile f in s.Client.ListDirectory(remote))
				{
					string name = f.Name;
					if ((!(name == ".") && !(name == "..")) || 1 == 0)
					{
						string l = Path.Combine(local, SafeName(f.Name));
						if (f.IsDirectory)
						{
							Walk(f.FullName, l);
						}
						else if (f.IsRegularFile || f.IsSymbolicLink)
						{
							list.Add((f.FullName, l, f.Length));
						}
					}
				}
			}
		});
		t.Files = plan.Count;
		t.Total = plan.Sum(((string remote, string local, long size) x) => x.size);
		_transfers[t.Id] = t;
		Report(t, "run");
		Task.Run(async () =>
		{
			string partial = null;
			try
			{
				foreach (var item in plan)
				{
					string remote = item.remote;
					string local = item.local;
					t.Cts.Token.ThrowIfCancellationRequested();
					t.Current = Path.GetFileName(local);
					Directory.CreateDirectory(Path.GetDirectoryName(local));
					long before = t.Done;
					partial = local;
					await using (FileStream fs = new FileStream(local, FileMode.Create, FileAccess.Write, FileShare.None))
					{
						await s.Client.DownloadFileAsync(remote, fs, new Progress<DownloadFileProgressReport>((DownloadFileProgressReport r) =>
						{
							t.Done = before + (long)r.TotalBytesDownloaded;
							if (t.Due())
							{
								Report(t, "run");
							}
						}), t.Cts.Token);
					}
					partial = null;
					t.Done = before + new FileInfo(local).Length;
					t.FilesDone++;
					s.Last = DateTime.UtcNow;
				}
				Report(t, "done");
			}
			catch (OperationCanceledException)
			{
				DropPartial(partial);
				Report(t, "canceled");
			}
			catch (Exception ex2)
			{
				DropPartial(partial);
				Report(t, "error", ex2.Message);
			}
			finally
			{
				_transfers.TryRemove(t.Id, out Transfer _);
			}
		});
		return new
		{
			id = t.Id,
			files = t.Files,
			total = t.Total,
			dest = b.Dest
		};
	}

	private static void DropPartial(string? f)
	{
		if (f != null)
		{
			try
			{
				File.Delete(f);
			}
			catch
			{
			}
		}
	}

	private static string SafeName(string n)
	{
		char[] bad = Path.GetInvalidFileNameChars();
		string s = new string(n.Select((char c) => (!bad.Contains(c)) ? c : '_').ToArray()).TrimEnd(new char[2] { '.', ' ' });
		if (s.Length != 0)
		{
			return s;
		}
		return "_";
	}

	private static string Unique(string path)
	{
		if (!File.Exists(path) && !Directory.Exists(path))
		{
			return path;
		}
		string dir = Path.GetDirectoryName(path);
		string name = Path.GetFileNameWithoutExtension(path);
		string ext = Path.GetExtension(path);
		int i = 2;
		string p;
		while (true)
		{
			p = Path.Combine(dir, $"{name} ({i}){ext}");
			if (!File.Exists(p) && !Directory.Exists(p))
			{
				break;
			}
			i++;
		}
		return p;
	}

	public object Cancel(string id)
	{
		if (_transfers.TryGetValue(id, out Transfer t))
		{
			t.Cts.Cancel();
		}
		return new
		{
			ok = true
		};
	}

	public object Status()
	{
		return new
		{
			terminals = _terminals,
			sftp = _sftp.Count,
			transfers = _transfers.Count
		};
	}

	public void Dispose()
	{
		_sweeper?.Dispose();
		foreach (string id in _sftp.Keys.ToList())
		{
			SftpClose(id);
		}
	}
}
