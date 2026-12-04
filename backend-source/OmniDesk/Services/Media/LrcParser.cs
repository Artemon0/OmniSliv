using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace OmniDesk.Services.Media;

public static class LrcParser
{
	public sealed record Word(double Start, double End, string Text);

	public sealed class Line
	{
		public double Start;

		public double End;

		public bool WordTimed;

		public List<Word> Words = new List<Word>();
	}

	private static readonly Regex LineTime = new Regex("\\[(\\d{1,3}):(\\d{1,2})(?:[.:](\\d{1,3}))?\\]");

	private static readonly Regex WordTime = new Regex("<(\\d{1,3}):(\\d{1,2})(?:[.:](\\d{1,3}))?>");

	private static readonly Regex OffsetTag = new Regex("^\\s*\\[offset:\\s*([+-]?\\d+)\\s*\\]", RegexOptions.IgnoreCase | RegexOptions.Multiline);

	private static readonly Regex Vowels = new Regex("[aeiouyаеёиоуыэюяäöüéèêáíóúåæø]+", RegexOptions.IgnoreCase);

	public static bool HasTimes(string text)
	{
		return LineTime.IsMatch(text);
	}

	private static double T(Match m)
	{
		string frac = (m.Groups[3].Success ? m.Groups[3].Value : "0");
		return (double)(int.Parse(m.Groups[1].Value) * 60 + int.Parse(m.Groups[2].Value)) + double.Parse("0." + frac, CultureInfo.InvariantCulture);
	}

	public static string StripCredits(string lrc)
	{
		return string.Join('\n', from l in lrc.Split('\n')
			where !Regex.IsMatch(l, "^\\s*(\\[[^\\]]*\\])*\\s*(作词|作曲|编曲|制作人|混音|母带|和声|吉他|贝斯|鼓|录音|监制|出品|OP|SP|Lyricist|Composer|Producer|Arranger)\\s*[:：]")
			select l);
	}

	public static List<Line> Parse(string lrc, double scale)
	{
		Match om = OffsetTag.Match(lrc);
		double off = ((om != null && om.Success) ? ((double)int.Parse(om.Groups[1].Value) / 1000.0) : 0.0);
		List<(double, string)> raw = new List<(double, string)>();
		string[] array = lrc.Replace("\r", "").Split('\n');
		foreach (string rawLine in array)
		{
			int pos = 0;
			List<double> times = new List<double>();
			int num;
			while (true)
			{
				Match m = LineTime.Match(rawLine, pos);
				if (m == null || !m.Success)
				{
					break;
				}
				num = pos;
				if (rawLine.Substring(num, m.Index - num).Trim().Length != 0)
				{
					break;
				}
				times.Add(T(m));
				pos = m.Index + m.Length;
			}
			string text = rawLine;
			num = pos;
			string text2 = text.Substring(num, text.Length - num);
			foreach (double t in times)
			{
				raw.Add((t, text2));
			}
		}
		raw.Sort(((double t, string text) a, (double t, string text) b) => a.t.CompareTo(b.t));
		List<Line> lines = new List<Line>();
		for (int i2 = 0; i2 < raw.Count; i2++)
		{
			(double, string) tuple = raw[i2];
			double t2 = tuple.Item1;
			string text3 = tuple.Item2;
			string plain = WordTime.Replace(text3, "").Trim();
			if (plain.Length == 0)
			{
				continue;
			}
			double start = Math.Max(0.0, (t2 - off) * scale);
			double next = ((i2 + 1 < raw.Count) ? Math.Max(0.0, (raw[i2 + 1].Item1 - off) * scale) : double.PositiveInfinity);
			Line line = new Line
			{
				Start = start
			};
			MatchCollection wm = WordTime.Matches(text3);
			if (wm.Count > 0)
			{
				List<(double, string)> parts = new List<(double, string)>();
				string head = text3.Substring(0, wm[0].Index);
				if (head.Trim().Length > 0)
				{
					parts.Add((start, head));
				}
				for (int k = 0; k < wm.Count; k++)
				{
					int end = ((k + 1 < wm.Count) ? wm[k + 1].Index : text3.Length);
					int num = wm[k].Index + wm[k].Length;
					string seg = text3.Substring(num, end - num);
					double t3 = Math.Max(0.0, (T(wm[k]) - off) * scale);
					if (seg.Length > 0)
					{
						parts.Add((t3, seg));
					}
					else if (parts.Count > 0 && k == wm.Count - 1)
					{
						next = Math.Min(next, t3);
					}
				}
				if (parts.Count > 0)
				{
					parts[0] = (parts[0].Item1, parts[0].Item2.TrimStart());
					parts[parts.Count - 1] = (parts[parts.Count - 1].Item1, parts[parts.Count - 1].Item2.TrimEnd());
					double num2;
					if (!double.IsInfinity(next))
					{
						num2 = Math.Min(next, parts[parts.Count - 1].Item1 + Math.Max(1.2, (double)Syllables(parts[parts.Count - 1].Item2) * 0.9));
					}
					else
					{
						num2 = parts[parts.Count - 1].Item1 + Math.Max(0.6, (double)Syllables(parts[parts.Count - 1].Item2) * 0.35);
					}
					double lastEnd = num2;
					for (int k2 = 0; k2 < parts.Count; k2++)
					{
						line.Words.Add(new Word(parts[k2].Item1, (k2 + 1 < parts.Count) ? parts[k2 + 1].Item1 : Math.Max(lastEnd, parts[k2].Item1 + 0.15), parts[k2].Item2));
					}
					line.WordTimed = true;
					List<Word> words = line.Words;
					line.End = words[words.Count - 1].End;
					lines.Add(line);
					continue;
				}
			}
			int syl = ((IEnumerable<string>)plain.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Sum((Func<string, int>)Syllables);
			double natural = Math.Clamp((double)syl * 0.55 + 0.4, 1.5, 14.0);
			line.End = Math.Min(start + natural, double.IsInfinity(next) ? (start + natural) : next);
			if (line.End - start < 0.3)
			{
				line.End = start + 0.3;
			}
			line.Words = Interpolate(plain, start, line.End);
			lines.Add(line);
		}
		return lines;
	}

	public static List<Line> Plain(string text, double duration)
	{
		List<string> rows = (from l in text.Replace("\r", "").Split('\n')
			select l.Trim()).ToList();
		while (rows.Count > 0)
		{
			if (rows[rows.Count - 1].Length != 0)
			{
				break;
			}
			rows.RemoveAt(rows.Count - 1);
		}
		List<Line> lines = new List<Line>();
		if (duration <= 0.0)
		{
			duration = 180.0;
		}
		List<double> weights = rows.Select((string r) => (r.Length != 0) ? ((double)Math.Max(2, ((IEnumerable<string>)r.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Sum((Func<string, int>)Syllables))) : 4.0).ToList();
		double total = weights.Sum();
		if (total <= 0.0)
		{
			return lines;
		}
		double t = duration * 0.07;
		double span = duration * 0.88;
		for (int i = 0; i < rows.Count; i++)
		{
			double len = span * weights[i] / total;
			if (rows[i].Length > 0)
			{
				lines.Add(new Line
				{
					Start = t,
					End = t + len,
					Words = Interpolate(rows[i], t, t + len)
				});
			}
			t += len;
		}
		return lines;
	}

	private static List<Word> Interpolate(string text, double start, double end)
	{
		string[] words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
		double[] weights = words.Select((string w) => (double)Syllables(w) + 0.35).ToArray();
		double total = weights.Sum();
		List<Word> res = new List<Word>(words.Length);
		double t = start;
		for (int i = 0; i < words.Length; i++)
		{
			double len = (end - start) * weights[i] / total;
			res.Add(new Word(t, t + len, (i + 1 < words.Length) ? (words[i] + " ") : words[i]));
			t += len;
		}
		return res;
	}

	private static int Syllables(string w)
	{
		int n = Vowels.Matches(w).Count;
		if (n == 0)
		{
			n = (w.Any(char.IsLetter) ? 1 : 0);
		}
		n = Math.Max(n, w.Count((char c) => (c >= '\u3040' && c <= '鿿') || (c >= '가' && c <= '\ud7af')));
		return Math.Max(n, 1);
	}
}
