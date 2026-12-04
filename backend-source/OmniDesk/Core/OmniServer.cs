using System;
using System.Net;
using System.Net.Http;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Threading.Tasks;

namespace OmniDesk.Core;

public static class OmniServer
{
	private const string UnconfiguredHost = "omnisliv.invalid";
	public static string Url { get; } = ReadServerUrl();
	public static string? PinnedSpkiSha256 => null;

	private static string ReadServerUrl()
	{
		string? value = Environment.GetEnvironmentVariable("OMNISLIV_SERVER_URL");
		if (string.IsNullOrWhiteSpace(value)) return $"https://{UnconfiguredHost}";
		if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps ||
			uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0)
		{
			throw new InvalidOperationException("OMNISLIV_SERVER_URL должен содержать адрес HTTPS без логина, запроса или фрагмента.");
		}

		return uri.AbsoluteUri.TrimEnd('/');
	}

	public static bool ValidateCertificate(object? sender, X509Certificate? cert, X509Chain? chain, SslPolicyErrors errors) =>
		errors == SslPolicyErrors.None;

	public static HttpClient CreateClient(TimeSpan timeout)
	{
		var transport = new SocketsHttpHandler
		{
			AutomaticDecompression = DecompressionMethods.All,
			PooledConnectionLifetime = TimeSpan.FromMinutes(5)
		};
		return new HttpClient(new UnconfiguredServerHandler(transport)) { Timeout = timeout };
	}

	private sealed class UnconfiguredServerHandler(HttpMessageHandler inner) : DelegatingHandler(inner)
	{
		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			if (request.RequestUri?.Host == UnconfiguredHost)
				throw new HttpRequestException("Сервер OmniSliv не настроен.");
			return base.SendAsync(request, cancellationToken);
		}
	}
}
