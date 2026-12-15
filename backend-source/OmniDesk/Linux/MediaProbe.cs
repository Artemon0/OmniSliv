using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using OmniDesk.Core;

namespace OmniDesk.Linux;

internal static class MediaProbe
{
    internal static JsonNode? Read(string file)
    {
        if (!File.Exists(file) || !Os.Has("ffprobe")) return null;
        var probe = Os.Run("ffprobe", ["-v", "error", "-protocol_whitelist", "file", "-show_entries",
            "format=duration:format_tags=title,artist,album_artist,album,composer", "-of", "json", Path.GetFullPath(file)], 8000);
        if (probe.Exit != 0) return null;
        try { return JsonNode.Parse(probe.Out)?["format"]; }
        catch (JsonException) { return null; }
    }
}
