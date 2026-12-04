namespace OmniDesk.Services;

public sealed record CalcResult(bool Ok, string Input, double? Value, string Display, string? Hex = null, string? Bin = null, string? Oct = null, string? Unit = null, string? Error = null, string Kind = "number");
