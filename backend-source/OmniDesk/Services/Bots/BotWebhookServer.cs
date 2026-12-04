using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using OmniDesk.Core;

namespace OmniDesk.Services.Bots;

public sealed class BotWebhookServer
{
	private readonly ConcurrentDictionary<string, (BotRuntime Rt, BotNode Node)> _hooks = new ConcurrentDictionary<string, (BotRuntime, BotNode)>();

	private TcpListener? _listener;

	private CancellationTokenSource? _cts;

	public int Port { get; private set; }

	public bool Lan { get; private set; }

	public void Register(string key, BotRuntime rt, BotNode node, int port, bool lan)
	{
		_hooks[key] = (rt, node);
		if (_listener != null && (Port != port || Lan != lan))
		{
			Stop();
		}
		if (_listener == null)
		{
			Listen(port, lan);
		}
	}

	public void Unregister(BotRuntime rt)
	{
		foreach (KeyValuePair<string, (BotRuntime, BotNode)> hook in _hooks)
		{
			hook.Deconstruct(out var key, out var value);
			string k = key;
			(BotRuntime, BotNode) v = value;
			if (v.Item1 == rt)
			{
				_hooks.TryRemove(k, out value);
			}
		}
		if (_hooks.IsEmpty)
		{
			Stop();
		}
	}

	private void Listen(int port, bool lan)
	{
		TcpListener l = new TcpListener(lan ? IPAddress.Any : IPAddress.Loopback, port);
		l.Start();
		_listener = l;
		Port = port;
		Lan = lan;
		_cts = new CancellationTokenSource();
		CancellationToken ct = _cts.Token;
		Task.Run(async () =>
		{
			while (!ct.IsCancellationRequested)
			{
				TcpClient client;
				try
				{
					client = await l.AcceptTcpClientAsync(ct);
				}
				catch
				{
					break;
				}
				Handle(client, ct);
			}
		}, ct);
	}

	public void Stop()
	{
		_cts?.Cancel();
		try
		{
			_listener?.Stop();
		}
		catch
		{
		}
		_listener = null;
	}

	private async Task Handle(TcpClient client, CancellationToken ct)
	{
		using (client)
		{
			using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
			timeout.CancelAfter(TimeSpan.FromSeconds(40L));
			NetworkStream stream = client.GetStream();
			int status = 200;
			string body = "{\"ok\":true}";
			string ctype = "application/json; charset=utf-8";
			try
			{
				(string, string, Dictionary<string, string>, byte[]) tuple = await ReadRequest(stream, timeout.Token);
				string method = tuple.Item1;
				string target = tuple.Item2;
				Dictionary<string, string> headers = tuple.Item3;
				byte[] payload = tuple.Item4;
				string path = target.Split('?')[0];
				string text;
				if (!path.StartsWith("/hook/"))
				{
					text = "";
				}
				else
				{
					string text2 = path;
					text = Uri.UnescapeDataString(text2.Substring(6, text2.Length - 6).Trim('/'));
				}
				string key = text;
				string text3;
				Dictionary<string, object> query;
				object json;
				bool flag2;
				bool flag3;
				if (_hooks.TryGetValue(key, out (BotRuntime, BotNode) hook))
				{
					text3 = Encoding.UTF8.GetString(payload);
					query = new Dictionary<string, object>();
					if (target.Contains('?'))
					{
						string text2 = target;
						int num = target.IndexOf('?') + 1;
						string[] array = text2.Substring(num, text2.Length - num).Split('&', StringSplitOptions.RemoveEmptyEntries);
						foreach (string pair in array)
						{
							string[] kv = pair.Split('=', 2);
							query[Uri.UnescapeDataString(kv[0])] = ((kv.Length > 1) ? Uri.UnescapeDataString(kv[1].Replace('+', ' ')) : "");
						}
					}
					json = null;
					bool flag = text3.Length > 0;
					flag2 = flag;
					if (flag2)
					{
						string text2 = text3.TrimStart();
						if (text2 != null)
						{
							int num = text2.Length;
							if (num >= 1)
							{
								char c = text2[0];
								if (c == '[' || c == '{')
								{
									flag3 = true;
									goto IL_028e;
								}
							}
						}
						flag3 = false;
						goto IL_028e;
					}
					goto IL_0292;
				}
				status = 404;
				body = "{\"error\":\"not found\"}";
				goto end_IL_0092;
				IL_0292:
				if (flag2)
				{
					try
					{
						json = BotExpr.FromJson(JsonNode.Parse(text3));
					}
					catch
					{
					}
				}
				Dictionary<string, object> ev = new Dictionary<string, object>
				{
					["source"] = "webhook",
					["method"] = method,
					["path"] = path,
					["query"] = query,
					["body"] = text3,
					["json"] = json,
					["headers"] = ((IEnumerable<KeyValuePair<string, string>>)headers).ToDictionary((Func<KeyValuePair<string, string>, string>)((KeyValuePair<string, string> h) => h.Key), (Func<KeyValuePair<string, string>, object>)((KeyValuePair<string, string> h) => h.Value))
				};
				Task<BotRun> task = hook.Item1.Fire(hook.Item2, ev);
				if (task == null)
				{
					status = 503;
					body = "{\"error\":\"busy\"}";
				}
				else if (hook.Item2.PB("wait"))
				{
					object res = (await task.WaitAsync(TimeSpan.FromSeconds(30L), timeout.Token))?.Result;
					if (res is string s)
					{
						body = s;
						string text2 = s.TrimStart();
						if (text2 != null)
						{
							int num = text2.Length;
							if (num >= 1)
							{
								char c = text2[0];
								if (c == '[' || c == '{')
								{
									flag3 = true;
									goto IL_0487;
								}
							}
						}
						flag3 = false;
						goto IL_0487;
					}
					if (res != null)
					{
						body = JsonSerializer.Serialize(res, Json.Options);
					}
				}
				goto end_IL_0092;
				IL_0487:
				ctype = (flag3 ? ctype : "text/plain; charset=utf-8");
				goto end_IL_0092;
				IL_028e:
				flag2 = flag3;
				goto IL_0292;
				end_IL_0092:;
			}
			catch (TimeoutException)
			{
				status = 504;
				body = "{\"error\":\"timeout\"}";
			}
			catch (Exception ex2)
			{
				status = 400;
				body = JsonSerializer.Serialize(new
				{
					error = ex2.Message
				});
			}
			try
			{
				byte[] bytes = Encoding.UTF8.GetBytes(body);
				string head = $"HTTP/1.1 {status} {((status == 200) ? "OK" : "Error")}\r\nContent-Type: {ctype}\r\nContent-Length: {bytes.Length}\r\nConnection: close\r\nAccess-Control-Allow-Origin: *\r\n\r\n";
				await stream.WriteAsync(Encoding.ASCII.GetBytes(head), ct);
				await stream.WriteAsync(bytes, ct);
			}
			catch
			{
			}
		}
	}

	private static async Task<(string Method, string Target, Dictionary<string, string> Headers, byte[] Body)> ReadRequest(Stream s, CancellationToken ct)
	{
		List<byte> buf = new List<byte>(4096);
		byte[] one = new byte[4096];
		int headerEnd = -1;
		while (headerEnd < 0)
		{
			int n = await s.ReadAsync(one, ct);
			if (n == 0)
			{
				throw new IOException("Соединение закрыто");
			}
			buf.AddRange(one.AsSpan(0, n).ToArray());
			if (buf.Count > 65536)
			{
				throw new IOException("Слишком большие заголовки");
			}
			for (int i = 3; i < buf.Count; i++)
			{
				if (buf[i - 3] == 13 && buf[i - 2] == 10 && buf[i - 1] == 13 && buf[i] == 10)
				{
					headerEnd = i + 1;
					break;
				}
			}
		}
		string head = Encoding.UTF8.GetString(buf.GetRange(0, headerEnd).ToArray());
		string[] lines = head.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
		string[] first = lines[0].Split(' ');
		Dictionary<string, string> headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		foreach (string l in lines.Skip(1))
		{
			int i2 = l.IndexOf(':');
			if (i2 > 0)
			{
				string key = l.Substring(0, i2).Trim();
				string text = l;
				int num = i2 + 1;
				headers[key] = text.Substring(num, text.Length - num).Trim();
			}
		}
		int len = ((headers.TryGetValue("Content-Length", out string cl) && int.TryParse(cl, out var c)) ? Math.Clamp(c, 0, 4194304) : 0);
		List<byte> body = buf.Skip(headerEnd).ToList();
		while (body.Count < len)
		{
			int n2 = await s.ReadAsync(one, ct);
			if (n2 == 0)
			{
				break;
			}
			body.AddRange(one.AsSpan(0, n2).ToArray());
		}
		return (Method: first[0], Target: (first.Length > 1) ? first[1] : "/", Headers: headers, Body: body.Take(len).ToArray());
	}
}
