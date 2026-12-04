namespace OmniDesk.Services.Audio;

public sealed record EffectDef(string Type, string Title, string Icon, string Hint, ParamDef[] Params);
