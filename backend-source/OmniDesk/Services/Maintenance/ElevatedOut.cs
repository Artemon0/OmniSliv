using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using OmniDesk.Core;

namespace OmniDesk.Services.Maintenance;

public sealed class ElevatedOut(string file)
{
	private readonly object _gate = new object();

	private void Write(JsonObject o)
	{
		lock (_gate)
		{
			File.AppendAllText(file, o.ToJsonString() + "\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
		}
	}

	public void Text(string text)
	{
		Write(new JsonObject
		{
			["k"] = "text",
			["text"] = text
		});
	}

	public void Progress(double percent, string? text = null)
	{
		Write(new JsonObject
		{
			["k"] = "progress",
			["p"] = Math.Round(percent, 1),
			["text"] = text
		});
	}

	public void Result(object data)
	{
		Write(new JsonObject
		{
			["k"] = "result",
			["data"] = JsonSerializer.SerializeToNode(data, Json.Options)
		});
	}

	public void Error(string text)
	{
		Write(new JsonObject
		{
			["k"] = "error",
			["text"] = text
		});
	}
}
