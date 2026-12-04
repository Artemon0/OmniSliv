using System;
using System.Collections.Generic;
using System.Linq;
using OmniDesk.Core;

namespace OmniDesk.Linux;

public static class LinuxInput
{
	private static readonly Dictionary<int, (nuint Sym, int Ev)> Map = Build();

	public static readonly Dictionary<int, int> EvToVk = (from kv in Map
		group kv by kv.Value.Ev).ToDictionary((IGrouping<int, KeyValuePair<int, (nuint Sym, int Ev)>> g) => g.Key, (IGrouping<int, KeyValuePair<int, (nuint Sym, int Ev)>> g) => g.OrderByDescending((KeyValuePair<int, (nuint Sym, int Ev)> kv) => kv.Key).First().Key);

	private static bool UseX11
	{
		get
		{
			if (!LinuxX11.Available || Os.Wayland)
			{
				if (LinuxX11.Available)
				{
					return !Os.Has("ydotool");
				}
				return false;
			}
			return true;
		}
	}

	private static Dictionary<int, (nuint, int)> Build()
	{
		Dictionary<int, (nuint, int)> m = new Dictionary<int, (nuint, int)>
		{
			[8] = (65288u, 14),
			[9] = (65289u, 15),
			[13] = (65293u, 28),
			[19] = (65299u, 119),
			[20] = (65509u, 58),
			[27] = (65307u, 1),
			[32] = (32u, 57),
			[33] = (65365u, 104),
			[34] = (65366u, 109),
			[35] = (65367u, 107),
			[36] = (65360u, 102),
			[37] = (65361u, 105),
			[38] = (65362u, 103),
			[39] = (65363u, 106),
			[40] = (65364u, 108),
			[44] = (65377u, 99),
			[45] = (65379u, 110),
			[46] = (65535u, 111),
			[16] = (65505u, 42),
			[17] = (65507u, 29),
			[18] = (65513u, 56),
			[160] = (65505u, 42),
			[161] = (65506u, 54),
			[162] = (65507u, 29),
			[163] = (65508u, 97),
			[164] = (65513u, 56),
			[165] = (65027u, 100),
			[91] = (65515u, 125),
			[92] = (65516u, 126),
			[93] = (65383u, 127),
			[106] = (65450u, 55),
			[107] = (65451u, 78),
			[109] = (65453u, 74),
			[110] = (65454u, 83),
			[111] = (65455u, 98),
			[144] = (65407u, 69),
			[145] = (65300u, 70),
			[173] = (269025042u, 113),
			[174] = (269025041u, 114),
			[175] = (269025043u, 115),
			[176] = (269025047u, 163),
			[177] = (269025046u, 165),
			[178] = (269025045u, 166),
			[179] = (269025044u, 164),
			[186] = (59u, 39),
			[187] = (61u, 13),
			[188] = (44u, 51),
			[189] = (45u, 12),
			[190] = (46u, 52),
			[191] = (47u, 53),
			[192] = (96u, 41),
			[219] = (91u, 26),
			[220] = (92u, 43),
			[221] = (93u, 27),
			[222] = (39u, 40)
		};
		int[] letters = new int[26]
		{
			30, 48, 46, 32, 18, 33, 34, 35, 23, 36,
			37, 38, 50, 49, 24, 25, 16, 19, 31, 20,
			22, 47, 17, 45, 21, 44
		};
		for (int i = 0; i < 26; i++)
		{
			m[65 + i] = ((nuint)(97 + i), letters[i]);
		}
		int[] digits = new int[10] { 11, 2, 3, 4, 5, 6, 7, 8, 9, 10 };
		for (int j = 0; j < 10; j++)
		{
			m[48 + j] = ((nuint)(48 + j), digits[j]);
		}
		int[] numpad = new int[10] { 82, 79, 80, 81, 75, 76, 77, 71, 72, 73 };
		for (int k = 0; k < 10; k++)
		{
			m[96 + k] = ((nuint)(65456 + k), numpad[k]);
		}
		int[] fkeys = new int[24]
		{
			59, 60, 61, 62, 63, 64, 65, 66, 67, 68,
			87, 88, 183, 184, 185, 186, 187, 188, 189, 190,
			191, 192, 193, 194
		};
		for (int l = 0; l < 24; l++)
		{
			m[112 + l] = ((nuint)(65470 + l), fkeys[l]);
		}
		return m;
	}

	private static void Ydotool(params string[] args)
	{
		if (!Os.Has("ydotool"))
		{
			throw new ApiException("В Wayland для управления мышью и клавиатурой нужен ydotool (sudo apt install ydotool, служба ydotoold)", 501);
		}
		if (Os.Run("ydotool", args).Exit != 0)
		{
			throw new ApiException("ydotool не сработал — запущена ли служба ydotoold и есть ли доступ к /dev/uinput?", 501);
		}
	}

	public static void Key(int vk, bool down)
	{
		if (Map.TryGetValue(vk, out (nuint, int) k))
		{
			if (UseX11)
			{
				LinuxX11.Key(k.Item1, down);
				return;
			}
			Ydotool("key", $"{k.Item2}:{(down ? 1 : 0)}");
		}
	}

	public static void Char(char ch)
	{
		if (UseX11)
		{
			LinuxX11.Char(ch);
			return;
		}
		Ydotool("type", "--", ch.ToString());
	}

	public static void Text(string text)
	{
		if (UseX11)
		{
			foreach (char ch in text)
			{
				LinuxX11.Char(ch);
			}
		}
		else
		{
			Ydotool("type", "--", text);
		}
	}

	public static void Button(string button, bool down)
	{
		if (UseX11)
		{
			LinuxX11.Button(button switch
			{
				"right" => 3u, 
				"middle" => 2u, 
				"x1" => 8u, 
				"x2" => 9u, 
				_ => 1u, 
			}, down);
			return;
		}
		int code = (button switch
		{
			"right" => 1, 
			"middle" => 2, 
			"x1" => 3, 
			"x2" => 4, 
			_ => 0, 
		}) | (down ? 64 : 128);
		Ydotool("click", $"0x{code:X2}");
	}

	public static void Wheel(int delta, bool horizontal)
	{
		int steps = Math.Max(1, Math.Abs(delta) / 120);
		if (UseX11)
		{
			uint b;
			if (horizontal)
			{
				b = ((delta > 0) ? 7u : 6u);
			}
			else
			{
				b = ((delta > 0) ? 4u : 5u);
			}
			for (int i = 0; i < steps; i++)
			{
				LinuxX11.Button(b, down: true);
				LinuxX11.Button(b, down: false);
			}
		}
		else
		{
			int v = ((delta > 0) ? 1 : (-1)) * steps;
			Ydotool("mousemove", "--wheel", "-x", horizontal ? v.ToString() : "0", "-y", horizontal ? "0" : v.ToString());
		}
	}

	public static void MoveBy(int dx, int dy)
	{
		if (UseX11)
		{
			LinuxX11.MoveBy(dx, dy);
			return;
		}
		Ydotool("mousemove", "-x", dx.ToString(), "-y", dy.ToString());
	}

	public static void MoveTo(int x, int y)
	{
		if (UseX11)
		{
			LinuxX11.MoveTo(x, y);
			return;
		}
		Ydotool("mousemove", "--absolute", "-x", x.ToString(), "-y", y.ToString());
	}

	public static (int X, int Y) Cursor()
	{
		if (!LinuxX11.Available)
		{
			return (X: 0, Y: 0);
		}
		return LinuxX11.Cursor();
	}
}
