namespace OmniDesk.Services.Audio;

public sealed record ParamDef(string Key, string Title, double Min, double Max, double Step, double Def, string Unit = "", string[]? Options = null, bool Text = false);
