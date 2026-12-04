using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Text.RegularExpressions.Generated;
using System.Threading.Tasks;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class CalculatorService(CurrencyService currency)
{
	private enum T
	{
		Num,
		Id,
		Op,
		LParen,
		RParen,
		Comma,
		End
	}

	private readonly record struct Tok(T Type, string Text, double Num = 0.0);

	private readonly record struct Val(double Value, bool Percent = false);

	private sealed class Parser(List<Tok> toks, Dictionary<string, double> vars, bool degrees)
	{
		private int _pos;

		private Tok Peek => toks[_pos];

		private Tok Next()
		{
			return toks[_pos++];
		}

		private bool IsOp(string op)
		{
			if (Peek.Type == T.Op)
			{
				return Peek.Text == op;
			}
			return false;
		}

		private bool IsId(string id)
		{
			if (Peek.Type == T.Id)
			{
				return string.Equals(Peek.Text, id, StringComparison.OrdinalIgnoreCase);
			}
			return false;
		}

		public void ExpectEnd()
		{
			if (Peek.Type != T.End)
			{
				throw new ApiException("Лишний фрагмент: «" + Peek.Text + "»");
			}
		}

		public Val ParseExpression()
		{
			return ParseBitOr();
		}

		private Val ParseBitOr()
		{
			Val l = ParseXor();
			while (IsOp("|") || IsId("or"))
			{
				Next();
				Val r = ParseXor();
				l = new Val(ToLong(l.Value) | ToLong(r.Value));
			}
			return l;
		}

		private Val ParseXor()
		{
			Val l = ParseBitAnd();
			while (IsId("xor"))
			{
				Next();
				Val r = ParseBitAnd();
				l = new Val(ToLong(l.Value) ^ ToLong(r.Value));
			}
			return l;
		}

		private Val ParseBitAnd()
		{
			Val l = ParseShift();
			while (IsOp("&") || IsId("and"))
			{
				Next();
				Val r = ParseShift();
				l = new Val(ToLong(l.Value) & ToLong(r.Value));
			}
			return l;
		}

		private Val ParseShift()
		{
			Val l = ParseAdd();
			while (IsOp("<<") || IsOp(">>"))
			{
				string op = Next().Text;
				Val r = ParseAdd();
				l = new Val((op == "<<") ? (ToLong(l.Value) << (int)ToLong(r.Value)) : (ToLong(l.Value) >> (int)ToLong(r.Value)));
			}
			return l;
		}

		private Val ParseAdd()
		{
			Val l = ParseMul();
			while (IsOp("+") || IsOp("-"))
			{
				string op = Next().Text;
				Val r = ParseMul();
				double rv = (r.Percent ? (l.Value * r.Value / 100.0) : r.Value);
				l = new Val((op == "+") ? (l.Value + rv) : (l.Value - rv));
			}
			return l;
		}

		private Val ParseMul()
		{
			Val l = ParseUnary();
			while (true)
			{
				if (IsOp("*") || IsOp("/") || IsId("mod"))
				{
					string op = Next().Text.ToLowerInvariant();
					Val r = ParseUnary();
					double rv = (r.Percent ? (r.Value / 100.0) : r.Value);
					Val val;
					if (!(op == "*"))
					{
						if (op == "/")
						{
							if (rv == 0.0)
							{
								throw new ApiException("Деление на ноль");
							}
							val = new Val(l.Value / rv);
						}
						else
						{
							val = new Val(Mod(l.Value, rv));
						}
					}
					else
					{
						val = new Val(l.Value * rv);
					}
					l = val;
				}
				else if (IsOp("%") && IsModuloContext())
				{
					Next();
					Val r2 = ParseUnary();
					l = new Val(Mod(l.Value, r2.Value));
				}
				else
				{
					T type = Peek.Type;
					bool flag = (((uint)type <= 1u || type == T.LParen) ? true : false);
					if (!flag || IsId("mod") || IsId("xor") || IsId("and") || IsId("or"))
					{
						break;
					}
					Val r3 = ParseUnary();
					l = new Val(l.Value * (r3.Percent ? (r3.Value / 100.0) : r3.Value));
				}
			}
			return l;
		}

		private bool IsModuloContext()
		{
			Tok next = toks[_pos + 1];
			T type = next.Type;
			if ((type != T.Num && type != T.LParen) || 1 == 0)
			{
				if (next.Type == T.Id)
				{
					return !string.Equals(next.Text, "of", StringComparison.OrdinalIgnoreCase);
				}
				return false;
			}
			return true;
		}

		private static double Mod(double a, double b)
		{
			if (b != 0.0)
			{
				return a - b * Math.Floor(a / b);
			}
			throw new ApiException("Деление на ноль");
		}

		private Val ParseUnary()
		{
			if (IsOp("-"))
			{
				Next();
				Val v = ParseUnary();
				return v with
				{
					Value = 0.0 - v.Value
				};
			}
			if (IsOp("+"))
			{
				Next();
				return ParseUnary();
			}
			if (IsOp("~") || IsId("not"))
			{
				Next();
				return new Val(~ToLong(ParseUnary().Value));
			}
			return ParsePower();
		}

		private Val ParsePower()
		{
			Val b = ParsePostfix();
			if (IsOp("^"))
			{
				Next();
				Val e = ParseUnary();
				return new Val(Math.Pow(b.Value, e.Value));
			}
			return b;
		}

		private Val ParsePostfix()
		{
			Val v = ParsePrimary();
			while (true)
			{
				if (IsOp("!"))
				{
					Next();
					v = new Val(Factorial(v.Value));
					continue;
				}
				if (!IsOp("%") || IsModuloContext())
				{
					break;
				}
				Next();
				v = new Val(v.Value, Percent: true);
			}
			return v;
		}

		private Val ParsePrimary()
		{
			Tok t = Next();
			switch (t.Type)
			{
			case T.Num:
				return new Val(t.Num);
			case T.LParen:
			{
				Val v = ParseExpression();
				if (Peek.Type != T.RParen)
				{
					throw new ApiException("Не хватает закрывающей скобки");
				}
				Next();
				return v;
			}
			case T.Id:
			{
				string name = t.Text;
				if (Functions.ContainsKey(name) && Peek.Type == T.LParen)
				{
					Next();
					List<double> args = new List<double>();
					if (Peek.Type != T.RParen)
					{
						do
						{
							Val a = ParseExpression();
							args.Add(a.Percent ? (a.Value / 100.0) : a.Value);
						}
						while (Peek.Type == T.Comma && Next().Type == T.Comma);
					}
					if (Peek.Type != T.RParen)
					{
						throw new ApiException("Не хватает закрывающей скобки");
					}
					Next();
					return new Val(Call(name.ToLowerInvariant(), args));
				}
				bool flag = Functions.ContainsKey(name);
				bool flag2 = flag;
				if (flag2)
				{
					T type = Peek.Type;
					bool flag3 = (uint)type <= 1u;
					flag2 = flag3;
				}
				if (flag2)
				{
					Val a2 = ParsePower();
					string f = name.ToLowerInvariant();
					int num = 1;
					List<double> list = new List<double>(num);
					CollectionsMarshal.SetCount(list, num);
					Span<double> span = CollectionsMarshal.AsSpan(list);
					int index = 0;
					span[index] = a2.Value;
					return new Val(Call(f, list));
				}
				switch (name.ToLowerInvariant())
				{
				case "pi":
					return new Val(Math.PI);
				case "e":
					return new Val(Math.E);
				case "tau":
					return new Val(Math.PI * 2.0);
				case "phi":
					return new Val((1.0 + Math.Sqrt(5.0)) / 2.0);
				case "inf":
					return new Val(double.PositiveInfinity);
				default:
				{
					if (vars.TryGetValue(name, out var val))
					{
						return new Val(val);
					}
					throw new ApiException("Неизвестная переменная или функция «" + name + "»");
				}
				}
			}
			case T.End:
				throw new ApiException("Выражение оборвалось");
			default:
				throw new ApiException("Неожиданный символ «" + t.Text + "»");
			}
		}

		private double ToRad(double x)
		{
			if (!degrees)
			{
				return x;
			}
			return x * Math.PI / 180.0;
		}

		private double FromRad(double x)
		{
			if (!degrees)
			{
				return x;
			}
			return x * 180.0 / Math.PI;
		}

		private double Call(string f, List<double> a)
		{
			var (min, max) = Functions[f];
			if (a.Count < min || a.Count > max)
			{
				throw new ApiException(f + ": неверное число аргументов");
			}
			switch (f)
			{
			case "sin":
				return Math.Sin(ToRad(a[0]));
			case "cos":
				return Math.Cos(ToRad(a[0]));
			case "tan":
			case "tg":
				return Math.Tan(ToRad(a[0]));
			case "cot":
			case "ctg":
				return 1.0 / Math.Tan(ToRad(a[0]));
			case "asin":
			case "arcsin":
				return FromRad(Math.Asin(a[0]));
			case "acos":
			case "arccos":
				return FromRad(Math.Acos(a[0]));
			case "atan":
			case "arctg":
				return FromRad(Math.Atan(a[0]));
			case "atan2":
				return FromRad(Math.Atan2(a[0], a[1]));
			case "sinh":
				return Math.Sinh(a[0]);
			case "cosh":
				return Math.Cosh(a[0]);
			case "tanh":
				return Math.Tanh(a[0]);
			case "sqrt":
				if (!(a[0] < 0.0))
				{
					return Math.Sqrt(a[0]);
				}
				throw new ApiException("Корень из отрицательного числа");
			case "cbrt":
				return Math.Cbrt(a[0]);
			case "root":
				return Math.Pow(a[0], 1.0 / a[1]);
			case "abs":
				return Math.Abs(a[0]);
			case "exp":
				return Math.Exp(a[0]);
			case "ln":
				return Math.Log(a[0]);
			case "log":
				return (a.Count == 2) ? Math.Log(a[0], a[1]) : Math.Log10(a[0]);
			case "lg":
			case "log10":
				return Math.Log10(a[0]);
			case "log2":
				return Math.Log2(a[0]);
			case "floor":
				return Math.Floor(a[0]);
			case "ceil":
				return Math.Ceiling(a[0]);
			case "round":
				return Math.Round(a[0], (a.Count == 2) ? ((int)a[1]) : 0, MidpointRounding.AwayFromZero);
			case "trunc":
				return Math.Truncate(a[0]);
			case "sign":
				return Math.Sign(a[0]);
			case "frac":
				return a[0] - Math.Truncate(a[0]);
			case "min":
				return a.Min();
			case "max":
				return a.Max();
			case "sum":
				return a.Sum();
			case "avg":
			case "mean":
				return a.Average();
			case "median":
				return Median(a);
			case "pow":
				return Math.Pow(a[0], a[1]);
			case "hypot":
				return Math.Sqrt(a[0] * a[0] + a[1] * a[1]);
			case "gcd":
				return Gcd(ToLong(a[0]), ToLong(a[1]));
			case "lcm":
				return (double)Math.Abs(ToLong(a[0]) * ToLong(a[1])) / (double)Gcd(ToLong(a[0]), ToLong(a[1]));
			case "mod":
				return Mod(a[0], a[1]);
			case "fact":
				return Factorial(a[0]);
			case "gamma":
				return Gamma(a[0]);
			case "ncr":
			case "comb":
				return Factorial(a[0]) / (Factorial(a[1]) * Factorial(a[0] - a[1]));
			case "npr":
			case "perm":
				return Factorial(a[0]) / Factorial(a[0] - a[1]);
			case "rand":
			case "random":
				return a.Count switch
				{
					0 => Random.Shared.NextDouble(), 
					1 => Math.Floor(Random.Shared.NextDouble() * a[0]), 
					_ => Math.Floor(a[0] + Random.Shared.NextDouble() * (a[1] - a[0] + 1.0)), 
				};
			case "deg":
				return a[0] * 180.0 / Math.PI;
			case "rad":
				return a[0] * Math.PI / 180.0;
			case "clamp":
				return Math.Clamp(a[0], a[1], a[2]);
			default:
				throw new ApiException("Неизвестная функция " + f);
			}
		}

		private static double Median(List<double> a)
		{
			List<double> s = a.OrderBy((double x) => x).ToList();
			if (s.Count % 2 != 1)
			{
				return (s[s.Count / 2 - 1] + s[s.Count / 2]) / 2.0;
			}
			return s[s.Count / 2];
		}

		private static long Gcd(long a, long b)
		{
			a = Math.Abs(a);
			b = Math.Abs(b);
			while (b != 0L)
			{
				long num = b;
				b = a % b;
				a = num;
			}
			return a;
		}

		private static long ToLong(double v)
		{
			if (v != Math.Floor(v))
			{
				throw new ApiException("Побитовые операции работают только с целыми");
			}
			return (long)v;
		}

		private static double Factorial(double n)
		{
			if (n < 0.0)
			{
				throw new ApiException("Факториал отрицательного числа");
			}
			if (n != Math.Floor(n))
			{
				return Gamma(n + 1.0);
			}
			if (n > 170.0)
			{
				return double.PositiveInfinity;
			}
			double r = 1.0;
			for (int i = 2; (double)i <= n; i++)
			{
				r *= (double)i;
			}
			return r;
		}

		private static double Gamma(double x)
		{
			if (x < 0.5)
			{
				return Math.PI / (Math.Sin(Math.PI * x) * Gamma(1.0 - x));
			}
			x--;
			double[] g = new double[9] { 0.9999999999998099, 676.5203681218851, -1259.1392167224028, 771.3234287776531, -176.6150291621406, 12.507343278686905, -0.13857109526572012, 9.984369578019572E-06, 1.5056327351493116E-07 };
			double a = g[0];
			double t = x + 7.5;
			for (int i = 1; i < 9; i++)
			{
				a += g[i] / (x + (double)i);
			}
			return Math.Sqrt(Math.PI * 2.0) * Math.Pow(t, x + 0.5) * Math.Exp(0.0 - t) * a;
		}
	}

	private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	private readonly Dictionary<string, double> _vars = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

	private readonly object _lock = new object();

	private static readonly Dictionary<string, string> CurrencySymbols = new Dictionary<string, string>
	{
		["$"] = "usd",
		["€"] = "eur",
		["£"] = "gbp",
		["¥"] = "jpy",
		["₽"] = "rub",
		["руб"] = "rub",
		["рубль"] = "rub",
		["рублей"] = "rub",
		["доллар"] = "usd",
		["долларов"] = "usd",
		["евро"] = "eur"
	};

	private static readonly HashSet<string> Reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "pi", "e", "tau", "phi", "mod", "xor", "and", "or", "not", "inf" };

	private static readonly Dictionary<string, (int min, int max)> Functions = new Dictionary<string, (int, int)>(StringComparer.OrdinalIgnoreCase)
	{
		["sin"] = (1, 1),
		["cos"] = (1, 1),
		["tan"] = (1, 1),
		["tg"] = (1, 1),
		["cot"] = (1, 1),
		["ctg"] = (1, 1),
		["asin"] = (1, 1),
		["acos"] = (1, 1),
		["atan"] = (1, 1),
		["arcsin"] = (1, 1),
		["arccos"] = (1, 1),
		["arctg"] = (1, 1),
		["atan2"] = (2, 2),
		["sinh"] = (1, 1),
		["cosh"] = (1, 1),
		["tanh"] = (1, 1),
		["sqrt"] = (1, 1),
		["cbrt"] = (1, 1),
		["root"] = (2, 2),
		["abs"] = (1, 1),
		["exp"] = (1, 1),
		["ln"] = (1, 1),
		["log"] = (1, 2),
		["lg"] = (1, 1),
		["log10"] = (1, 1),
		["log2"] = (1, 1),
		["floor"] = (1, 1),
		["ceil"] = (1, 1),
		["round"] = (1, 2),
		["trunc"] = (1, 1),
		["sign"] = (1, 1),
		["frac"] = (1, 1),
		["min"] = (1, 64),
		["max"] = (1, 64),
		["sum"] = (1, 64),
		["avg"] = (1, 64),
		["mean"] = (1, 64),
		["median"] = (1, 64),
		["pow"] = (2, 2),
		["hypot"] = (2, 2),
		["gcd"] = (2, 2),
		["lcm"] = (2, 2),
		["mod"] = (2, 2),
		["fact"] = (1, 1),
		["gamma"] = (1, 1),
		["ncr"] = (2, 2),
		["comb"] = (2, 2),
		["npr"] = (2, 2),
		["perm"] = (2, 2),
		["rand"] = (0, 2),
		["random"] = (0, 2),
		["deg"] = (1, 1),
		["rad"] = (1, 1),
		["clamp"] = (3, 3)
	};

	public async Task<CalcResult> Evaluate(string input, bool degrees = false)
	{
		string src = (input ?? "").Trim();
		if (src.Length == 0)
		{
			return new CalcResult(Ok: false, src, null, "", null, null, null, null, "Пустое выражение");
		}
		try
		{
			Match conv = ConversionRx().Match(src);
			if (conv.Success)
			{
				CalcResult r = await TryConvert(src, conv.Groups["expr"].Value.Trim(), conv.Groups["to"].Value.Trim(), degrees);
				if (r != null)
				{
					return r;
				}
			}
			Match pct = PercentOfRx().Match(src);
			if (pct.Success)
			{
				double a = Eval(pct.Groups[1].Value, degrees);
				double b = Eval(pct.Groups[2].Value, degrees);
				return Number(src, a / 100.0 * b);
			}
			Match assign = AssignRx().Match(src);
			if (assign.Success && !IsReserved(assign.Groups[1].Value))
			{
				double v = Eval(assign.Groups[2].Value, degrees);
				lock (_lock)
				{
					_vars[assign.Groups[1].Value] = v;
				}
				CalcResult res = Number(src, v);
				return res with
				{
					Display = assign.Groups[1].Value + " = " + res.Display,
					Kind = "assign"
				};
			}
			double value = Eval(src, degrees);
			return Number(src, value);
		}
		catch (Exception ex)
		{
			return new CalcResult(Ok: false, src, null, "", null, null, null, null, ex.Message);
		}
	}

	public Dictionary<string, double> Variables()
	{
		lock (_lock)
		{
			return new Dictionary<string, double>(_vars);
		}
	}

	public void ClearVariables()
	{
		lock (_lock)
		{
			_vars.Clear();
		}
	}

	private CalcResult Number(string src, double v)
	{
		lock (_lock)
		{
			_vars["ans"] = v;
		}
		string hex = null;
		string bin = null;
		string oct = null;
		if (double.IsFinite(v) && Math.Abs(v) < 9007199254740992.0 && v == Math.Floor(v))
		{
			long l = (long)v;
			hex = "0x" + Convert.ToString(l, 16).ToUpperInvariant();
			bin = "0b" + Convert.ToString(l, 2);
			oct = "0o" + Convert.ToString(l, 8);
		}
		return new CalcResult(Ok: true, src, v, Format(v), hex, bin, oct);
	}

	public static string Format(double v)
	{
		if (double.IsNaN(v))
		{
			return "NaN";
		}
		if (double.IsPositiveInfinity(v))
		{
			return "∞";
		}
		if (double.IsNegativeInfinity(v))
		{
			return "-∞";
		}
		double abs = Math.Abs(v);
		if (abs != 0.0 && (abs >= 1000000000000000.0 || abs < 1E-09))
		{
			return v.ToString("0.##########E+0", Inv);
		}
		string s = double.Parse(v.ToString("G12", Inv), Inv).ToString("#,0.##########", Inv);
		return s.Replace(",", " ");
	}

	[GeneratedCode("System.Text.RegularExpressions.Generator", "10.0.13.11305")]
	private static Regex ConversionRx()
	{
		return _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__ConversionRx_2.Instance;
	}

	[GeneratedCode("System.Text.RegularExpressions.Generator", "10.0.13.11305")]
	private static Regex UnitTailRx()
	{
		return _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__UnitTailRx_3.Instance;
	}

	[GeneratedCode("System.Text.RegularExpressions.Generator", "10.0.13.11305")]
	private static Regex PercentOfRx()
	{
		return _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__PercentOfRx_4.Instance;
	}

	[GeneratedCode("System.Text.RegularExpressions.Generator", "10.0.13.11305")]
	private static Regex AssignRx()
	{
		return _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__AssignRx_5.Instance;
	}

	private async Task<CalcResult?> TryConvert(string src, string left, string toUnit, bool degrees)
	{
		Match m = UnitTailRx().Match(left);
		if (!m.Success)
		{
			return null;
		}
		string numPart = m.Groups["num"].Value.Trim();
		string fromUnit = m.Groups["unit"].Value;
		double amount = ((numPart.Length == 0) ? 1.0 : Eval(numPart, degrees));
		UnitDef from = Units.Find(fromUnit);
		UnitDef to = Units.Find(toUnit);
		if (from != null && to != null)
		{
			if (from.Category != to.Category)
			{
				throw new ApiException("Нельзя перевести " + from.Category + " в " + to.Category);
			}
			double baseVal = from.ToBase(amount);
			double result = to.FromBase(baseVal);
			lock (_lock)
			{
				_vars["ans"] = result;
			}
			return new CalcResult(Ok: true, src, result, Format(result) + " " + toUnit, null, null, null, toUnit, null, "unit");
		}
		string cf = NormalizeCurrency(fromUnit);
		string ct = NormalizeCurrency(toUnit);
		if (cf != null && ct != null)
		{
			double? rate = await currency.Rate(cf, ct);
			if (!rate.HasValue)
			{
				return null;
			}
			double result2 = amount * rate.Value;
			lock (_lock)
			{
				_vars["ans"] = result2;
			}
			return new CalcResult(Ok: true, src, result2, Format(Math.Round(result2, 4)) + " " + ct.ToUpperInvariant(), null, null, null, ct.ToUpperInvariant(), null, "currency");
		}
		return null;
	}

	private static string? NormalizeCurrency(string s)
	{
		if (CurrencySymbols.TryGetValue(s.ToLowerInvariant(), out string c))
		{
			return c;
		}
		if (CurrencySymbols.TryGetValue(s, out c))
		{
			return c;
		}
		if (!Regex.IsMatch(s, "^[A-Za-z]{3,5}$"))
		{
			return null;
		}
		return s.ToLowerInvariant();
	}

	private static bool IsReserved(string name)
	{
		if (!Reserved.Contains(name))
		{
			return Functions.ContainsKey(name);
		}
		return true;
	}

	private double Eval(string expr, bool degrees)
	{
		string s = Normalize(expr);
		Dictionary<string, double> vars;
		lock (_lock)
		{
			vars = new Dictionary<string, double>(_vars, StringComparer.OrdinalIgnoreCase);
		}
		Parser p = new Parser(Tokenize(s), vars, degrees);
		Val v = p.ParseExpression();
		p.ExpectEnd();
		return v.Value;
	}

	[GeneratedCode("System.Text.RegularExpressions.Generator", "10.0.13.11305")]
	private static Regex FuncCallRx()
	{
		return _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__FuncCallRx_6.Instance;
	}

	[GeneratedCode("System.Text.RegularExpressions.Generator", "10.0.13.11305")]
	private static Regex DecimalCommaRx()
	{
		return _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__DecimalCommaRx_7.Instance;
	}

	private static string Normalize(string s)
	{
		s = s.Replace('×', '*').Replace('·', '*').Replace('÷', '/')
			.Replace('−', '-')
			.Replace('–', '-')
			.Replace("**", "^")
			.Replace("π", " pi ");
		s = s.Replace('√', '§');
		if (!FuncCallRx().IsMatch(s))
		{
			s = DecimalCommaRx().Replace(s, ".");
		}
		return s.Replace(";", ",");
	}

	private static List<Tok> Tokenize(string s)
	{
		List<Tok> list = new List<Tok>();
		int i = 0;
		while (i < s.Length)
		{
			char c = s[i];
			if (char.IsWhiteSpace(c))
			{
				i++;
				continue;
			}
			int num;
			if (char.IsDigit(c) || (c == '.' && i + 1 < s.Length && char.IsDigit(s[i + 1])))
			{
				if (c == '0' && i + 1 < s.Length && "xXbBoO".Contains(s[i + 1]))
				{
					int radix = char.ToLower(s[i + 1]) switch
					{
						'x' => 16, 
						'b' => 2, 
						_ => 8, 
					};
					int j;
					for (j = i + 2; j < s.Length && (Uri.IsHexDigit(s[j]) || s[j] == '_'); j++)
					{
					}
					num = i + 2;
					string digits = s.Substring(num, j - num).Replace("_", "");
					if (digits.Length == 0)
					{
						throw new ApiException("Неверное число");
					}
					num = i;
					list.Add(new Tok(T.Num, s.Substring(num, j - num), Convert.ToInt64(digits, radix)));
					i = j;
					continue;
				}
				int k;
				for (k = i; k < s.Length && (char.IsDigit(s[k]) || s[k] == '.' || s[k] == '_'); k++)
				{
				}
				if (k < s.Length && (s[k] == 'e' || s[k] == 'E') && k + 1 < s.Length && (char.IsDigit(s[k + 1]) || ((s[k + 1] == '-' || s[k + 1] == '+') && k + 2 < s.Length && char.IsDigit(s[k + 2]))))
				{
					for (k += 2; k < s.Length && char.IsDigit(s[k]); k++)
					{
					}
				}
				num = i;
				string text = s.Substring(num, k - num).Replace("_", "");
				if (!double.TryParse(text, NumberStyles.Float, Inv, out var num2))
				{
					throw new ApiException("Неверное число «" + text + "»");
				}
				list.Add(new Tok(T.Num, text, num2));
				i = k;
				continue;
			}
			if (!char.IsLetter(c))
			{
				switch (c)
				{
				case '_':
					break;
				case '§':
					list.Add(new Tok(T.Id, "sqrt"));
					i++;
					continue;
				case '(':
					list.Add(new Tok(T.LParen, "("));
					i++;
					continue;
				case ')':
					list.Add(new Tok(T.RParen, ")"));
					i++;
					continue;
				case ',':
					list.Add(new Tok(T.Comma, ","));
					i++;
					continue;
				default:
				{
					bool flag = i + 1 < s.Length;
					bool flag2 = flag;
					if (flag2)
					{
						string text2 = s.Substring(i, 2);
						bool flag3 = ((text2 == "<<" || text2 == ">>") ? true : false);
						flag2 = flag3;
					}
					if (flag2)
					{
						list.Add(new Tok(T.Op, s.Substring(i, 2)));
						i += 2;
						continue;
					}
					if ("+-*/^!%&|~".Contains(c))
					{
						list.Add(new Tok(T.Op, c.ToString()));
						i++;
						continue;
					}
					throw new ApiException($"Неожиданный символ «{c}»");
				}
				}
			}
			int l;
			for (l = i; l < s.Length && (char.IsLetterOrDigit(s[l]) || s[l] == '_'); l++)
			{
			}
			num = i;
			list.Add(new Tok(T.Id, s.Substring(num, l - num)));
			i = l;
		}
		list.Add(new Tok(T.End, ""));
		return list;
	}
}
