using System.Collections.Generic;

namespace OmniDesk.Services;

public sealed record Giveaway(string Id, string Source, string Title, string? Description, string? Image, string Url, string? InfoUrl, string Platform, List<string> Platforms, string Type, string? Worth, double WorthValue, long? Start, long? End, bool Upcoming, List<string> Genres, string? Instructions, long FirstSeen, string? Claim = null, bool Direct = true, string? AppUrl = null, string? StoreUrl = null, bool Verified = true, string Kind = "keep");
