namespace OmniDesk.Services;

public sealed record PasswordOptions(string Mode = "memorable", int Words = 5, string Separator = "-", bool Capitalize = true, int Digits = 3, bool Symbol = true, int Length = 20, bool Upper = true, bool Lower = true, bool Numbers = true, bool Symbols = true, bool NoAmbiguous = true, int Count = 8);
