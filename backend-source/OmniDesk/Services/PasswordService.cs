using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace OmniDesk.Services;

public sealed class PasswordService
{
	private static readonly string[] Adjectives = Split("able agile amber ancient angry bold brave bright brisk calm candid cheerful chilly clever cosmic crimson crisp curious daring dazzling\neager early electric elegant epic fancy fast fearless fiery fluffy frosty funky fuzzy gentle giant glad global golden graceful grand\nhappy hasty hidden honest humble icy jolly juicy keen kind lazy little lively lonely loud lucky lunar magic major mellow merry mighty\nmisty modern noble odd orange patient perfect pink plain polite proud purple quick quiet rapid rare ready red regal rich rocky royal\nrusty salty sandy savage scarlet secret sharp shiny silent silver simple sleepy slow smart smooth snowy soft solar solid sonic spicy\nsteady stormy strong sunny super sweet swift tall tame tidy tiny tough tropical trusty turbo urban vast velvet violet vivid warm\nwild windy wise witty yellow young zany zesty brisk cozy dusty emerald ivory jade lemon minty neon oaken pearl quartz ruby sapphire");

	private static readonly string[] Nouns = Split("apple anchor arrow badger banana beacon bear beaver bison blossom breeze bridge cactus camel candle canyon castle cat cedar cheetah\ncherry cloud clover coffee comet compass coral cougar crane crystal dolphin dragon eagle ember falcon feather fern fire fjord flame\nforest fox galaxy garden gecko glacier goose granite harbor hawk hedgehog heron hippo honey horizon island jaguar jelly jungle kiwi\nkoala lagoon lantern lemur leopard lion lizard llama lobster lotus lynx mango maple meadow meteor mirror monkey moon moose mountain\nnebula needle oasis ocean octopus olive orbit orchid otter owl panda panther parrot peach pebble pelican penguin pepper phoenix piano\npigeon pilot pine planet plum pony prairie puffin pumpkin python quasar rabbit raccoon radar rain raven reef rhino river robin rocket\nsaturn shark sparrow sphinx spider squirrel star storm sun swan tiger tomato tornado tortoise tower tulip turtle unicorn valley violin\nvolcano walrus waterfall whale willow wizard wolf yak zebra biscuit cookie donut muffin noodle pancake pretzel taco waffle wombat yeti");

	private static readonly string[] Verbs = Split("bakes blinks builds catches chases climbs collects cooks counts dances digs dives draws dreams drinks drives eats explores fetches\nfinds flies follows gathers glows grabs grows guards hides hops hugs hunts jumps juggles kicks knits laughs leaps lifts listens loves\nmakes melts mixes moves opens paints plants plays pours pulls pushes races reads rides rings roars rolls runs sails saves scans sees\nsends sews shakes shines sings skates skips sleeps slides smiles sneaks spins splashes steals stirs surfs swims swings talks throws\ntosses travels trims visits waits walks washes watches waves whistles wins wishes writes yawns zooms");

	private const string SymbolSet = "!@#$%&*?+=";

	private static string[] Split(string s)
	{
		return s.Split(new char[4] { ' ', '\n', '\r', '\t' }, StringSplitOptions.RemoveEmptyEntries).Distinct().ToArray();
	}

	private static string Pick(string[] list)
	{
		return list[RandomNumberGenerator.GetInt32(list.Length)];
	}

	public object Generate(PasswordOptions o)
	{
		int count = Math.Clamp(o.Count, 1, 50);
		List<object> items = new List<object>();
		double entropy = 0.0;
		for (int i = 0; i < count; i++)
		{
			string pwd;
			(pwd, entropy) = o.Mode switch
			{
				"random" => Random(o), 
				"passphrase" => Passphrase(o), 
				"pin" => Pin(o), 
				_ => Memorable(o), 
			};
			items.Add(pwd);
		}
		return new
		{
			passwords = items,
			entropy = Math.Round(entropy, 1),
			strength = Strength(entropy),
			crackTime = CrackTime(entropy)
		};
	}

	private (string, double) Memorable(PasswordOptions o)
	{
		int n = Math.Clamp(o.Words, 2, 10);
		string[][] pattern = new string[5][] { Adjectives, Nouns, Verbs, Adjectives, Nouns };
		List<string> words = new List<string>();
		double bits = 0.0;
		for (int i = 0; i < n; i++)
		{
			string[] list = pattern[i % pattern.Length];
			if (i == n - 1 && list == Adjectives)
			{
				list = Nouns;
			}
			string w = Pick(list);
			bits += Math.Log2(list.Length);
			string item;
			if (!o.Capitalize)
			{
				item = w;
			}
			else
			{
				ReadOnlySpan<char> readOnlySpan = new ReadOnlySpan<char>(char.ToUpperInvariant(w[0]));
				string text = w;
				item = string.Concat(readOnlySpan, text.Substring(1, text.Length - 1));
			}
			words.Add(item);
		}
		StringBuilder sb = new StringBuilder(string.Join(o.Separator, words));
		int digits = Math.Clamp(o.Digits, 0, 6);
		if (digits > 0)
		{
			sb.Append(o.Separator);
			for (int j = 0; j < digits; j++)
			{
				sb.Append(RandomNumberGenerator.GetInt32(10));
			}
			bits += (double)digits * Math.Log2(10.0);
		}
		if (o.Symbol)
		{
			sb.Append("!@#$%&*?+="[RandomNumberGenerator.GetInt32("!@#$%&*?+=".Length)]);
			bits += Math.Log2("!@#$%&*?+=".Length);
		}
		return (sb.ToString(), bits);
	}

	private static (string, double) Passphrase(PasswordOptions o)
	{
		string[] all = Adjectives.Concat(Nouns).Concat(Verbs).Distinct()
			.ToArray();
		int n = Math.Clamp(o.Words, 3, 12);
		IEnumerable<string> words = from _ in Enumerable.Range(0, n)
			select Pick(all) into w
			select (!o.Capitalize) ? w : (char.ToUpperInvariant(w[0]) + w.Substring(1, w.Length - 1));
		return (string.Join(o.Separator, words), (double)n * Math.Log2(all.Length));
	}

	private static (string, double) Random(PasswordOptions o)
	{
		List<string> sets = new List<string>();
		if (o.Lower)
		{
			sets.Add("abcdefghijklmnopqrstuvwxyz");
		}
		if (o.Upper)
		{
			sets.Add("ABCDEFGHIJKLMNOPQRSTUVWXYZ");
		}
		if (o.Numbers)
		{
			sets.Add("0123456789");
		}
		if (o.Symbols)
		{
			sets.Add("!@#$%^&*()-_=+[]{};:,.<>/?~");
		}
		if (sets.Count == 0)
		{
			sets.Add("abcdefghijklmnopqrstuvwxyz");
		}
		if (o.NoAmbiguous)
		{
			sets = sets.Select((string s) => new string(s.Where((char c) => !"Il1O0o|`'\"".Contains(c)).ToArray())).ToList();
		}
		string all = string.Concat(sets);
		int len = Math.Clamp(o.Length, 4, 256);
		char[] chars = new char[len];
		for (int i = 0; i < len; i++)
		{
			chars[i] = ((i < sets.Count) ? sets[i][RandomNumberGenerator.GetInt32(sets[i].Length)] : all[RandomNumberGenerator.GetInt32(all.Length)]);
		}
		RandomNumberGenerator.Shuffle(chars.AsSpan());
		return (new string(chars), (double)len * Math.Log2(all.Length));
	}

	private static (string, double) Pin(PasswordOptions o)
	{
		int len = Math.Clamp(o.Length, 4, 32);
		StringBuilder sb = new StringBuilder();
		for (int i = 0; i < len; i++)
		{
			sb.Append(RandomNumberGenerator.GetInt32(10));
		}
		return (sb.ToString(), (double)len * Math.Log2(10.0));
	}

	private static string Strength(double bits)
	{
		if (!(bits < 36.0))
		{
			if (!(bits < 50.0))
			{
				if (!(bits < 64.0))
				{
					if (bits < 80.0)
					{
						return "сильный";
					}
					return "очень сильный";
				}
				return "хороший";
			}
			return "средний";
		}
		return "слабый";
	}

	private static string CrackTime(double bits)
	{
		double seconds = Math.Pow(2.0, bits - 1.0) / 100000000000.0;
		if (seconds < 1.0)
		{
			return "мгновенно";
		}
		if (seconds < 60.0)
		{
			return $"{seconds:N0} с";
		}
		if (seconds < 3600.0)
		{
			return $"{seconds / 60.0:N0} мин";
		}
		if (seconds < 86400.0)
		{
			return $"{seconds / 3600.0:N0} ч";
		}
		if (seconds < 31557600.0)
		{
			return $"{seconds / 86400.0:N0} дн";
		}
		double years = seconds / 31557600.0;
		if (!(years > 1000000000000.0))
		{
			if (years > 1000000.0)
			{
				return $"{years:0.#e+0} лет";
			}
			return $"{years:N0} лет";
		}
		return "дольше возраста Вселенной";
	}
}
