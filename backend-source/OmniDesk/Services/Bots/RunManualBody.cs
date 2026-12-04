using System.Text.Json.Nodes;

namespace OmniDesk.Services.Bots;

public sealed record RunManualBody(string? NodeId = null, JsonObject? Vars = null, bool Wait = false);
