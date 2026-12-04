using System;
using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;

namespace OmniDesk.Core;

public sealed class EventHub
{
	private readonly ConcurrentDictionary<Guid, Channel<string>> _clients = new ConcurrentDictionary<Guid, Channel<string>>();

	public int ClientCount => _clients.Count;

	public Func<string?, string, bool>? NotifyFilter { get; set; }

	public event Action<string, string, string?, string, bool>? Notified;

	public void Publish(string type, object? data = null)
	{
		if (_clients.IsEmpty)
		{
			return;
		}
		string json = JsonSerializer.Serialize(new
		{
			type = type,
			data = data,
			ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
		}, Json.Options);
		foreach (Channel<string> ch in _clients.Values)
		{
			ch.Writer.TryWrite(json);
		}
	}

	public void Notify(string title, string body, string? module = null, string kind = "info", object? extra = null)
	{
		bool show = true;
		try
		{
			show = NotifyFilter?.Invoke(module, kind) ?? true;
		}
		catch
		{
		}
		try
		{
			Notified?.Invoke(title, body, module, kind, show);
		}
		catch
		{
		}
		if (show)
		{
			Publish("notify", new { title, body, module, kind, extra });
		}
	}

	public async Task HandleAsync(HttpContext ctx)
	{
		if (!ctx.WebSockets.IsWebSocketRequest)
		{
			ctx.Response.StatusCode = 400;
			return;
		}
		WebSocket ws = await ctx.WebSockets.AcceptWebSocketAsync();
		try
		{
			Guid id = Guid.NewGuid();
			Channel<string> ch = Channel.CreateBounded<string>(new BoundedChannelOptions(2000)
			{
				FullMode = BoundedChannelFullMode.DropOldest
			});
			_clients[id] = ch;
			CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ctx.RequestAborted);
			try
			{
				Task sender = Task.Run(async () =>
				{
					_ = 2;
					try
					{
						await foreach (string msg in ch.Reader.ReadAllAsync(cts.Token))
						{
							if (ws.State != WebSocketState.Open)
							{
								break;
							}
							await ws.SendAsync(Encoding.UTF8.GetBytes(msg), WebSocketMessageType.Text, endOfMessage: true, cts.Token);
						}
					}
					catch
					{
					}
				});
				byte[] buf = new byte[4096];
				try
				{
					_ = 1;
					try
					{
						while (ws.State == WebSocketState.Open && !cts.IsCancellationRequested && (await ws.ReceiveAsync(buf, cts.Token)).MessageType != WebSocketMessageType.Close)
						{
						}
					}
					catch
					{
					}
				}
				finally
				{
					_clients.TryRemove(id, out Channel<string> _);
					ch.Writer.TryComplete();
					cts.Cancel();
					try
					{
						await sender;
					}
					catch
					{
					}
					if (ws.State == WebSocketState.Open)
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
	}
}
