using System.Text;
using System.Text.Json;

namespace OmniDesk.Services.Messenger;

public static class MsgJson
{
	public static readonly JsonSerializerOptions Options = new JsonSerializerOptions(JsonSerializerDefaults.Web);

	public static byte[] Bytes(object o)
	{
		return JsonSerializer.SerializeToUtf8Bytes(o, Options);
	}

	public static T? Parse<T>(byte[] b)
	{
		return JsonSerializer.Deserialize<T>(b, Options);
	}

	public static string Text(byte[] b)
	{
		return Encoding.UTF8.GetString(b);
	}
}
