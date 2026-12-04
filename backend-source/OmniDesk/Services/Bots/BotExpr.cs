using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using OmniDesk.Core;

namespace OmniDesk.Services.Bots;

public static class BotExpr
{
	public delegate object? Resolver(string name);

	private sealed class Parser(string src, Resolver vars)
	{
		public int Pos;

		public bool End => Pos >= src.Length;

		public void SkipWs()
		{
			while (Pos < src.Length && char.IsWhiteSpace(src[Pos]))
			{
				Pos++;
			}
		}

		private bool Eat(string op)
		{
			SkipWs();
			if (string.CompareOrdinal(src, Pos, op, 0, op.Length) != 0)
			{
				return false;
			}
			bool flag;
			switch (op)
			{
			case "<":
			case ">":
			case "!":
			case "=":
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (flag && Pos + 1 < src.Length && src[Pos + 1] == '=')
			{
				return false;
			}
			flag = ((op == "&" || op == "|") ? true : false);
			if (flag && Pos + 1 < src.Length && src[Pos + 1] == op[0])
			{
				return false;
			}
			Pos += op.Length;
			return true;
		}

		private bool EatWord(string w)
		{
			SkipWs();
			if (string.CompareOrdinal(src, Pos, w, 0, w.Length) != 0)
			{
				return false;
			}
			int end = Pos + w.Length;
			if (end < src.Length && (char.IsLetterOrDigit(src[end]) || src[end] == '_'))
			{
				return false;
			}
			Pos = end;
			return true;
		}

		public object? Ternary()
		{
			object c = Or();
			if (!Eat("?"))
			{
				return c;
			}
			object a = Ternary();
			if (!Eat(":"))
			{
				throw new BotException("Ожидалось «:» в выражении ?:");
			}
			object b = Ternary();
			if (!Truthy(c))
			{
				return b;
			}
			return a;
		}

		private object? Or()
		{
			object l = And();
			while (Eat("||") || EatWord("or") || EatWord("или"))
			{
				object r = And();
				l = (Truthy(l) ? l : r);
			}
			return l;
		}

		private object? And()
		{
			object l = Cmp();
			while (Eat("&&") || EatWord("and") || EatWord("и"))
			{
				object r = Cmp();
				l = (Truthy(l) ? r : l);
			}
			return l;
		}

		private object? Cmp()
		{
			object l = Add();
			while (true)
			{
				if (Eat("=="))
				{
					l = EqualsV(l, Add());
					continue;
				}
				if (Eat("!="))
				{
					l = !EqualsV(l, Add());
					continue;
				}
				if (Eat("<="))
				{
					l = Compare(l, Add()) <= 0;
					continue;
				}
				if (Eat(">="))
				{
					l = Compare(l, Add()) >= 0;
					continue;
				}
				if (Eat("<"))
				{
					l = Compare(l, Add()) < 0;
					continue;
				}
				if (Eat(">"))
				{
					l = Compare(l, Add()) > 0;
					continue;
				}
				if (!EatWord("contains") && !EatWord("содержит"))
				{
					break;
				}
				object r = Add();
				l = Contains(l, r);
			}
			return l;
		}

		private object? Add()
		{
			object l = Mul();
			while (true)
			{
				if (Eat("+"))
				{
					object r = Mul();
					if (!(l is string) && !(r is string))
					{
						l = ((!(l is List<object> la) || !(r is List<object> lb)) ? ((object)(Num(l) + Num(r))) : la.Concat(lb).ToList());
					}
					else
					{
						l = Str(l) + Str(r);
					}
					continue;
				}
				if (!Eat("-"))
				{
					break;
				}
				l = Num(l) - Num(Mul());
			}
			return l;
		}

		private object? Mul()
		{
			object l = Unary();
			while (true)
			{
				if (Eat("*"))
				{
					l = Num(l) * Num(Unary());
					continue;
				}
				if (Eat("/"))
				{
					l = Num(l) / Num(Unary());
					continue;
				}
				if (!Eat("%"))
				{
					break;
				}
				l = Num(l) % Num(Unary());
			}
			return l;
		}

		private object? Unary()
		{
			if (Eat("!") || EatWord("not") || EatWord("не"))
			{
				return !Truthy(Unary());
			}
			if (Eat("-"))
			{
				return 0.0 - Num(Unary());
			}
			return Postfix(Primary());
		}

		private object? Postfix(object? v)
		{
			while (true)
			{
				SkipWs();
				if (Eat("["))
				{
					object k = Ternary();
					if (!Eat("]"))
					{
						throw new BotException("Ожидалось «]»");
					}
					v = Get(v, k);
				}
				else
				{
					if (Pos >= src.Length || src[Pos] != '.' || Pos + 1 >= src.Length || (!char.IsLetter(src[Pos + 1]) && src[Pos + 1] != '_'))
					{
						break;
					}
					Pos++;
					v = Get(v, Ident());
				}
			}
			return v;
		}

		private string Ident()
		{
			int start = Pos;
			while (Pos < src.Length && (char.IsLetterOrDigit(src[Pos]) || src[Pos] == '_'))
			{
				Pos++;
			}
			string text = src;
			int num = start;
			return text.Substring(num, Pos - num);
		}

		private object? Primary()
		{
			SkipWs();
			if (End)
			{
				throw new BotException("Неожиданный конец выражения");
			}
			char c = src[Pos];
			bool flag;
			switch (c)
			{
			case '(':
			{
				Pos++;
				object v = Ternary();
				if (!Eat(")"))
				{
					throw new BotException("Ожидалось «)»");
				}
				return v;
			}
			case '[':
			{
				Pos++;
				List<object> list = new List<object>();
				if (!Eat("]"))
				{
					do
					{
						list.Add(Ternary());
					}
					while (Eat(","));
					if (!Eat("]"))
					{
						throw new BotException("Ожидалось «]»");
					}
				}
				return list;
			}
			case '"':
			case '\'':
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (flag)
			{
				return StringLit(c);
			}
			if (char.IsDigit(c) || (c == '.' && Pos + 1 < src.Length && char.IsDigit(src[Pos + 1])))
			{
				int start = Pos;
				while (Pos < src.Length && (char.IsDigit(src[Pos]) || src[Pos] == '.'))
				{
					Pos++;
				}
				string text = src;
				int num = start;
				return double.Parse(text.Substring(num, Pos - num), CultureInfo.InvariantCulture);
			}
			if (char.IsLetter(c) || c == '_' || c == '$')
			{
				int start2 = Pos;
				Pos++;
				while (Pos < src.Length && (char.IsLetterOrDigit(src[Pos]) || src[Pos] == '_'))
				{
					Pos++;
				}
				string text2 = src;
				int num = start2;
				string name = text2.Substring(num, Pos - num);
				switch (name)
				{
				case "true":
				case "да":
					return true;
				case "false":
				case "нет":
					return false;
				case "null":
					return null;
				default:
					SkipWs();
					if (Pos < src.Length && src[Pos] == '(')
					{
						Pos++;
						List<object> args = new List<object>();
						if (!Eat(")"))
						{
							do
							{
								args.Add(Ternary());
							}
							while (Eat(","));
							if (!Eat(")"))
							{
								throw new BotException("Ожидалось «)» после аргументов " + name + "()");
							}
						}
						return Call(name, args);
					}
					return vars(name);
				}
			}
			throw new BotException($"Непонятный символ «{c}» в выражении");
		}

		private string StringLit(char q)
		{
			Pos++;
			StringBuilder sb = new StringBuilder();
			while (Pos < src.Length && src[Pos] != q)
			{
				char ch = src[Pos++];
				if (ch == '\\' && Pos < src.Length)
				{
					char e = src[Pos++];
					StringBuilder stringBuilder = sb;
					stringBuilder.Append(e switch
					{
						'n' => '\n', 
						't' => '\t', 
						'r' => '\r', 
						_ => e, 
					});
				}
				else
				{
					sb.Append(ch);
				}
			}
			if (Pos >= src.Length)
			{
				throw new BotException("Незакрытая строка в выражении");
			}
			Pos++;
			return sb.ToString();
		}
	}

	private static readonly Regex TemplateRx = new Regex("\\{\\{(.+?)\\}\\}", RegexOptions.Compiled | RegexOptions.Singleline);

	public static readonly string[] Functions = new string[43]
	{
		"len(x)", "lower(s)", "upper(s)", "trim(s)", "contains(s, part)", "startsWith(s, p)", "endsWith(s, p)", "replace(s, from, to)", "match(s, regex)", "matches(s, regex)",
		"split(s, sep)", "join(list, sep)", "substr(s, from, len)", "num(x)", "int(x)", "str(x)", "round(x, digits)", "floor(x)", "ceil(x)", "abs(x)",
		"min(a, b)", "max(a, b)", "random(a, b)", "pick(list)", "now(format)", "today()", "time()", "json(x)", "parseJson(s)", "keys(obj)",
		"values(obj)", "has(obj, key)", "push(list, x)", "first(list)", "last(list)", "slice(list, from, to)", "range(n)", "default(x, def)", "env(name)", "fileName(path)",
		"ext(path)", "dir(path)", "exists(path)"
	};

	public static string Template(string? text, Resolver vars)
	{
		if (string.IsNullOrEmpty(text) || !text.Contains("{{"))
		{
			return text ?? "";
		}
		return TemplateRx.Replace(text, (Match m) =>
		{
			try
			{
				return Str(Eval(m.Groups[1].Value, vars));
			}
			catch (Exception ex)
			{
				throw new BotException("Ошибка в {{" + m.Groups[1].Value + "}}: " + ex.Message);
			}
		});
	}

	public static object? TemplateValue(string? text, Resolver vars)
	{
		if (text == null)
		{
			return null;
		}
		string t = text.Trim();
		if (t.StartsWith("{{") && t.EndsWith("}}") && t.IndexOf("{{", 2, StringComparison.Ordinal) < 0)
		{
			string text2 = t;
			return Eval(text2.Substring(2, text2.Length - 2 - 2), vars);
		}
		return Template(text, vars);
	}

	public static string Str(object? v)
	{
		if (v != null)
		{
			if (!(v is string s))
			{
				if (!(v is bool))
				{
					if (!(v is double d))
					{
						if (v is int || v is long || v is float || v is decimal)
						{
							return Convert.ToDouble(v, CultureInfo.InvariantCulture).ToString("0.##########", CultureInfo.InvariantCulture);
						}
						return JsonSerializer.Serialize(v, Json.Options);
					}
					return d.ToString((Math.Abs(d % 1.0) < 1E-12 && Math.Abs(d) < 1000000000000000.0) ? "0" : "0.##########", CultureInfo.InvariantCulture);
				}
				return ((bool)v) ? "true" : "false";
			}
			return s;
		}
		return "";
	}

	public static double Num(object? v)
	{
		if (v != null)
		{
			if (!(v is double d))
			{
				if (!(v is bool b))
				{
					if (!(v is int) && !(v is long) && !(v is float) && !(v is decimal))
					{
						if (!(v is string s))
						{
							if (v is List<object> l)
							{
								return l.Count;
							}
							return double.NaN;
						}
						double d2;
						return double.TryParse(s.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out d2) ? d2 : double.NaN;
					}
					return Convert.ToDouble(v, CultureInfo.InvariantCulture);
				}
				return b ? 1 : 0;
			}
			return d;
		}
		return 0.0;
	}

	public static bool Truthy(object? v)
	{
		if (v != null)
		{
			if (!(v is bool b))
			{
				if (!(v is double d))
				{
					if (!(v is string s))
					{
						if (!(v is List<object> l))
						{
							if (v is IDictionary<string, object> m)
							{
								return m.Count > 0;
							}
							return true;
						}
						return l.Count > 0;
					}
					return s.Length > 0 && s != "false" && s != "0";
				}
				return d != 0.0 && !double.IsNaN(d);
			}
			return b;
		}
		return false;
	}

	public static object? FromJson(JsonNode? n)
	{
		if (n != null)
		{
			if (!(n is JsonObject jsonObject))
			{
				if (!(n is JsonArray jsonArray))
				{
					if (n is JsonValue jsonValue)
					{
						JsonValue v = jsonValue;
						if (v.TryGetValue<bool>(out var b))
						{
							return b;
						}
						JsonValue v2 = jsonValue;
						if (v2.TryGetValue<double>(out var d))
						{
							return d;
						}
						JsonValue v3 = jsonValue;
						if (v3.TryGetValue<long>(out var l))
						{
							return (double)l;
						}
						JsonValue v4 = jsonValue;
						if (v4.TryGetValue<string>(out string s))
						{
							return s;
						}
						JsonValue v5 = jsonValue;
						return v5.ToJsonString();
					}
					throw new System.Runtime.CompilerServices.SwitchExpressionException(n);
				}
				JsonArray a = jsonArray;
				return a.Select(FromJson).ToList();
			}
			JsonObject o = jsonObject;
			return o.ToDictionary((KeyValuePair<string, JsonNode> kv) => kv.Key, (KeyValuePair<string, JsonNode> kv) => FromJson(kv.Value));
		}
		return null;
	}

	public static object? FromJson(JsonElement e)
	{
		return e.ValueKind switch
		{
			JsonValueKind.Object => (object?)e.EnumerateObject().ToDictionary((JsonProperty p) => p.Name, (JsonProperty p) => FromJson(p.Value)), 
			JsonValueKind.Array => e.EnumerateArray().Select(FromJson).ToList(), 
			JsonValueKind.String => e.GetString(), 
			JsonValueKind.Number => e.GetDouble(), 
			JsonValueKind.True => true, 
			JsonValueKind.False => false, 
			_ => null, 
		};
	}

	public static object? Normalize(object? v)
	{
		if (v != null && !(v is string) && !(v is bool) && !(v is double) && !(v is List<object>) && !(v is IDictionary<string, object>))
		{
			if (!(v is int) && !(v is long) && !(v is float) && !(v is decimal) && !(v is short) && !(v is uint) && !(v is ulong))
			{
				if (v is IEnumerable e && !(v is IDictionary))
				{
					return e.Cast<object>().Select(Normalize).ToList();
				}
				return FromJson(ToJson(v));
			}
			return Convert.ToDouble(v, CultureInfo.InvariantCulture);
		}
		return v;
	}

	public static JsonNode? ToJson(object? v)
	{
		if (v != null)
		{
			return JsonSerializer.SerializeToNode(v, Json.Options);
		}
		return null;
	}

	public static object? Preview(object? v, int depth = 0)
	{
		if (!(v is string s))
		{
			if (!(v is List<object> l))
			{
				if (v is IDictionary<string, object> m)
				{
					return (depth > 3) ? ((IEnumerable)"{…}") : ((IEnumerable)m.Take(40).ToDictionary((KeyValuePair<string, object> kv) => kv.Key, (KeyValuePair<string, object> kv) => Preview(kv.Value, depth + 1)));
				}
				return v;
			}
			return (depth > 3) ? ((IEnumerable)$"[{l.Count}]") : ((IEnumerable)(from x in l.Take(30)
				select Preview(x, depth + 1)).ToList());
		}
		return (s.Length > 400) ? (s.Substring(0, 400) + "…") : s;
	}

	public static object? Get(object? target, object? key)
	{
		if (!(target is IDictionary<string, object> m))
		{
			if (!(target is List<object> l))
			{
				if (!(target is string s))
				{
					if (target == null)
					{
						return null;
					}
					object n = Normalize(target);
					if ((!(n is IDictionary<string, object>) && !(n is List<object>)) || 1 == 0)
					{
						return null;
					}
					return Get(n, key);
				}
				if (key is string ks && ks == "length")
				{
					return (double)s.Length;
				}
				int i = (int)Num(key);
				if (i < 0 || i >= s.Length)
				{
					return null;
				}
				return s[i].ToString();
			}
			if (key is string ks2 && ks2 == "length")
			{
				return (double)l.Count;
			}
			int i2 = (int)Num(key);
			if (i2 < 0)
			{
				i2 += l.Count;
			}
			if (i2 < 0 || i2 >= l.Count)
			{
				return null;
			}
			return l[i2];
		}
		if (!m.TryGetValue(Str(key), out var v))
		{
			return null;
		}
		return v;
	}

	public static object? Eval(string expr, Resolver vars)
	{
		Parser p = new Parser(expr, vars);
		object v = p.Ternary();
		p.SkipWs();
		if (!p.End)
		{
			int pos = p.Pos;
			throw new BotException("Лишние символы в выражении: «" + expr.Substring(pos, expr.Length - pos) + "»");
		}
		return v;
	}

	private static bool EqualsV(object? a, object? b)
	{
		if (a == null || b == null)
		{
			object obj = a ?? b;
			if (obj == null || obj is string { Length: 0 })
			{
				return true;
			}
			return false;
		}
		if (a is double || b is double || a is bool || b is bool)
		{
			double x = Num(a);
			double y = Num(b);
			if (!double.IsNaN(x) && !double.IsNaN(y))
			{
				return Math.Abs(x - y) < 1E-09;
			}
		}
		return Str(a) == Str(b);
	}

	private static int Compare(object? a, object? b)
	{
		double x = Num(a);
		double y = Num(b);
		if (!double.IsNaN(x) && !double.IsNaN(y))
		{
			return x.CompareTo(y);
		}
		return string.Compare(Str(a), Str(b), StringComparison.CurrentCultureIgnoreCase);
	}

	private static bool Contains(object? hay, object? needle)
	{
		if (!(hay is List<object> l))
		{
			if (hay is IDictionary<string, object> m)
			{
				return m.ContainsKey(Str(needle));
			}
			return Str(hay).Contains(Str(needle), StringComparison.CurrentCultureIgnoreCase);
		}
		return l.Any((object x) => EqualsV(x, needle));
	}

	private static object? Call(string name, List<object?> a)
	{
		switch (name.ToLowerInvariant())
		{
		case "len":
		case "length":
		case "count":
		{
			object x = A(0);
			int num;
			if (x is string s)
			{
				num = s.Length;
			}
			else if (x is List<object> l2)
			{
				num = l2.Count;
			}
			else
			{
				num = ((x is IDictionary<string, object> m2) ? m2.Count : ((x != null) ? Str(x).Length : 0));
			}
			return (double)num;
		}
		case "lower":
			return S(0).ToLowerInvariant();
		case "upper":
			return S(0).ToUpperInvariant();
		case "trim":
			return S(0).Trim();
		case "contains":
			return Contains(A(0), A(1));
		case "startswith":
			return S(0).StartsWith(S(1), StringComparison.CurrentCultureIgnoreCase);
		case "endswith":
			return S(0).EndsWith(S(1), StringComparison.CurrentCultureIgnoreCase);
		case "replace":
			return S(0).Replace(S(1), S(2));
		case "matches":
			return Regex.IsMatch(S(0), S(1), RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1L));
		case "match":
		{
			Match m = Regex.Match(S(0), S(1), RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1L));
			if (!m.Success)
			{
				return null;
			}
			return m.Groups.Cast<Group>().Select((Func<Group, object>)((Group g) => g.Value)).ToList();
		}
		case "split":
			return ((IEnumerable<string>)((a.Count > 1) ? S(0).Split(S(1)) : S(0).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))).Select((Func<string, object>)((string result) => result)).ToList();
		case "join":
			return string.Join((a.Count > 1) ? S(1) : ", ", ((A(0) as List<object>) ?? new List<object>()).Select(Str));
		case "substr":
		{
			string s2 = S(0);
			int from2 = Math.Clamp((int)N(1), 0, s2.Length);
			int len = ((a.Count > 2) ? Math.Clamp((int)N(2), 0, s2.Length - from2) : (s2.Length - from2));
			return s2.Substring(from2, len);
		}
		case "num":
		case "number":
			return N(0);
		case "int":
			return Math.Truncate(N(0));
		case "str":
		case "string":
			return S(0);
		case "round":
			return Math.Round(N(0), Math.Clamp((int)N(1), 0, 10), MidpointRounding.AwayFromZero);
		case "floor":
			return Math.Floor(N(0));
		case "ceil":
			return Math.Ceiling(N(0));
		case "abs":
			return Math.Abs(N(0));
		case "min":
			return (a.Count == 1 && A(0) is List<object> l1) ? l1.Select(Num).DefaultIfEmpty(0.0).Min() : a.Select(Num).DefaultIfEmpty(0.0).Min();
		case "max":
			return (a.Count == 1 && A(0) is List<object> l3) ? l3.Select(Num).DefaultIfEmpty(0.0).Max() : a.Select(Num).DefaultIfEmpty(0.0).Max();
		case "random":
			if (a.Count == 0)
			{
				return Random.Shared.NextDouble();
			}
			return (double)Random.Shared.NextInt64((long)N(0), (long)N(1) + 1);
		case "pick":
			if (!(A(0) is List<object> { Count: >0 } pl))
			{
				return null;
			}
			return pl[Random.Shared.Next(pl.Count)];
		case "now":
			if (a.Count <= 0)
			{
				return DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
			}
			return DateTime.Now.ToString(S(0), CultureInfo.GetCultureInfo("ru-RU"));
		case "today":
			return DateTime.Now.ToString("yyyy-MM-dd");
		case "time":
			return (double)DateTimeOffset.Now.ToUnixTimeMilliseconds();
		case "json":
			return JsonSerializer.Serialize(A(0), Json.Options);
		case "parsejson":
			try
			{
				return FromJson(JsonNode.Parse(S(0)));
			}
			catch
			{
				return null;
			}
		case "keys":
			if (!(A(0) is IDictionary<string, object> { Keys: var keys }))
			{
				return new List<object>();
			}
			return ((IEnumerable<string>)keys).Select((Func<string, object>)((string k) => k)).ToList();
		case "values":
			if (!(A(0) is IDictionary<string, object> vm))
			{
				return new List<object>();
			}
			return vm.Values.ToList();
		case "has":
			return A(0) is IDictionary<string, object> hm && hm.ContainsKey(S(1));
		case "push":
			return ((A(0) as List<object>) ?? new List<object>()).Append(A(1)).ToList();
		case "first":
			if (!(A(0) is List<object> { Count: >0 } fl))
			{
				return null;
			}
			return fl[0];
		case "last":
			if (!(A(0) is List<object> { Count: >0 } ll))
			{
				return null;
			}
			return ll[ll.Count - 1];
		case "slice":
		{
			if (!(A(0) is List<object> sl))
			{
				string ss = S(0);
				int num = Math.Clamp((int)N(1), 0, ss.Length);
				return ss.Substring(num, Math.Clamp((a.Count > 2) ? ((int)N(2)) : ss.Length, 0, ss.Length) - num);
			}
			int from = Math.Clamp((int)N(1), 0, sl.Count);
			int to = Math.Clamp((a.Count > 2) ? ((int)N(2)) : sl.Count, from, sl.Count);
			return sl.GetRange(from, to - from);
		}
		case "range":
			return Enumerable.Range(0, Math.Clamp((int)N(0), 0, 100000)).Select((Func<int, object>)((int i) => (double)i)).ToList();
		case "default":
			if (A(0) != null && !(A(0) is string { Length: 0 }))
			{
				return A(0);
			}
			return A(1);
		case "env":
			return Environment.GetEnvironmentVariable(S(0)) ?? "";
		case "filename":
			return Path.GetFileName(S(0));
		case "ext":
			return Path.GetExtension(S(0)).TrimStart('.').ToLowerInvariant();
		case "dir":
			return Path.GetDirectoryName(S(0)) ?? "";
		case "exists":
			return File.Exists(Shell.Expand(S(0))) || Directory.Exists(Shell.Expand(S(0)));
		default:
			throw new BotException("Неизвестная функция " + name + "()");
		}
		object? A(int i)
		{
			if (i >= a.Count)
			{
				return null;
			}
			return a[i];
		}
		double N(int i)
		{
			return Num(A(i));
		}
		string S(int i)
		{
			return Str(A(i));
		}
	}
}
