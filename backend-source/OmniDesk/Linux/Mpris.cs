using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using OmniDesk.Core;

namespace OmniDesk.Linux;

internal static class Mpris
{
	public const string Prefix = "org.mpris.MediaPlayer2.";
	private const string Path = "/org/mpris/MediaPlayer2";
	private const string Player = "org.mpris.MediaPlayer2.Player";

	public record Track(string Id, string State, string Title, string Artist, string Album,
		double Position, double Duration, bool Play, bool Pause, bool Next, bool Previous, bool Seek);

	public static List<Track> Read()
	{
		var tracks = new List<Track>();
		var names = Os.Run("busctl", ["--user", "--no-pager", "--no-legend", "--acquired", "list"], 1500);
		if (names.Exit != 0) return tracks;
		foreach (var id in names.Out.Split('\n').Select(line => line.Split(' ')[0])
			.Where(id => id.StartsWith(Prefix, StringComparison.Ordinal)
				&& !id.Contains("omnisliv", StringComparison.OrdinalIgnoreCase)
				&& !id.Contains("omnidesk", StringComparison.OrdinalIgnoreCase)).Take(16))
		{
			var reply = Os.Run("busctl", ["--user", "--json=short", "call", id, Path,
				"org.freedesktop.DBus.Properties", "GetAll", "s", Player], 1200);
			if (reply.Exit != 0) continue;
			try
			{
				var properties = JsonNode.Parse(reply.Out)?["data"]?[0];
				JsonNode? Get(string key) => properties?[key]?["data"];
				var meta = Get("Metadata");
				JsonNode? Tag(string key) => meta?[key]?["data"];
				string artist = Tag("xesam:artist") is JsonArray artists ? string.Join(", ", artists.Select(a => a?.ToString())) : "";
				tracks.Add(new Track(id, Get("PlaybackStatus")?.ToString().ToLowerInvariant() ?? "stopped",
					Tag("xesam:title")?.ToString() ?? "", artist, Tag("xesam:album")?.ToString() ?? "",
					(Get("Position")?.GetValue<long>() ?? 0) / 1e6, (Tag("mpris:length")?.GetValue<long>() ?? 0) / 1e6,
					Get("CanPlay")?.GetValue<bool>() == true, Get("CanPause")?.GetValue<bool>() == true,
					Get("CanGoNext")?.GetValue<bool>() == true, Get("CanGoPrevious")?.GetValue<bool>() == true,
					Get("CanSeek")?.GetValue<bool>() == true));
			}
			catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException or ArgumentException)
			{
				// A nonconforming player must not interrupt other sessions.
				continue;
			}
		}
		return tracks;
	}

	public static bool Command(string id, string cmd, double seconds)
	{
		string action = cmd switch
		{
			"toggle" => "PlayPause", "play" => "Play", "pause" => "Pause", "stop" => "Stop",
			"next" => "Next", "prev" => "Previous", "seek" or "seekBy" => "Seek", _ => ""
		};
		if (action == "" || !id.StartsWith(Prefix, StringComparison.Ordinal)) return false;
		List<string> args = ["--user", "call", id, Path, Player, action];
		if (action == "Seek")
		{
			args.Add("x");
			args.Add(((long)(seconds * 1e6)).ToString(CultureInfo.InvariantCulture));
		}
		return Os.Run("busctl", args, 2500).Exit == 0;
	}
}
