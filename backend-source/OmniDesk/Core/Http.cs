using System;
using System.Net;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace OmniDesk.Core;

public static class Http
{
	public static readonly HttpClient Client = Create(TimeSpan.FromSeconds(60L));

	public static readonly HttpClient Streaming = Create(Timeout.InfiniteTimeSpan);

	private static HttpClient Create(TimeSpan timeout)
	{
		SocketsHttpHandler handler = new SocketsHttpHandler
		{
			AutomaticDecompression = DecompressionMethods.All,
			PooledConnectionLifetime = TimeSpan.FromMinutes(5L)
		};
		HttpClient c = new HttpClient(handler)
		{
			Timeout = timeout
		};
		c.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) OmniDesk/0.1");
		return c;
	}

	public static async Task<JsonNode> GetJson(string url, CancellationToken ct = default(CancellationToken), Action<HttpRequestMessage>? configure = null)
	{
		using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, url);
		configure?.Invoke(req);
		using HttpResponseMessage res = await Client.SendAsync(req, ct);
		string body = await res.Content.ReadAsStringAsync(ct);
		if (!res.IsSuccessStatusCode)
		{
			throw new ApiException($"HTTP {(int)res.StatusCode}: {Trim(body)}", 502);
		}
		return JsonNode.Parse(body) ?? throw new ApiException("Пустой ответ сервера", 502);
	}

	public static string Trim(string s, int max = 300)
	{
		if (s.Length > max)
		{
			return s.Substring(0, max) + "…";
		}
		return s;
	}
}
