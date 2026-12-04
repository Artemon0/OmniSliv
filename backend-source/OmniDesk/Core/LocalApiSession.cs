using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;

namespace OmniDesk.Core;

internal sealed class LocalApiSession
{
	private const int TokenLength = 48;
	private readonly byte[] _tokenBytes;

	private LocalApiSession(string token)
	{
		Token = token;
		_tokenBytes = Encoding.ASCII.GetBytes(token);
	}

	public string Token { get; }

	public static LocalApiSession? FromLauncher()
	{
		string? token = Environment.GetEnvironmentVariable("OMNI_TOKEN");
		return IsSessionToken(token) ? new LocalApiSession(token!) : null;
	}

	public async Task Authenticate(HttpContext context, Func<Task> next)
	{
		if (HttpMethods.IsOptions(context.Request.Method) || context.Request.Path == "/api/health")
		{
			await next();
			return;
		}

		string? token = context.Request.Headers["X-Omni-Token"].FirstOrDefault()
			?? context.Request.Query["token"].FirstOrDefault();
		if (!IsSessionToken(token) ||
			!CryptographicOperations.FixedTimeEquals(_tokenBytes, Encoding.ASCII.GetBytes(token!)))
		{
			context.Response.StatusCode = StatusCodes.Status401Unauthorized;
			await context.Response.WriteAsJsonAsync(new { error = "unauthorized" });
			return;
		}

		await next();
	}

	private static bool IsSessionToken(string? token) =>
		token is { Length: TokenLength } && token.All(Uri.IsHexDigit);
}
