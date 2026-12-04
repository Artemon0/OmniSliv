using System.CodeDom.Compiler;
using System.Runtime.CompilerServices;

namespace System.Text.RegularExpressions.Generated;

[GeneratedCode("System.Text.RegularExpressions.Generator", "10.0.13.11305")]
[SkipLocalsInit]
internal sealed class _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__SpecialRx_10 : Regex
{
	private sealed class RunnerFactory : RegexRunnerFactory
	{
		private sealed class Runner : RegexRunner
		{
			protected override void Scan(ReadOnlySpan<char> inputSpan)
			{
				while (TryFindNextPossibleStartingPosition(inputSpan) && !TryMatchAtCurrentPosition(inputSpan) && runtextpos != inputSpan.Length)
				{
					runtextpos++;
					if (_003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__Utilities.s_hasTimeout)
					{
						CheckTimeout();
					}
				}
			}

			private bool TryFindNextPossibleStartingPosition(ReadOnlySpan<char> inputSpan)
			{
				int pos = runtextpos;
				if (pos <= inputSpan.Length - 3)
				{
					ReadOnlySpan<char> span = inputSpan.Slice(pos);
					int i;
					for (i = 0; i < span.Length - 2; i++)
					{
						int indexOfPos = span.Slice(i + 2).IndexOfAny(_003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__Utilities.s_ascii_16E04800);
						if (indexOfPos < 0)
						{
							break;
						}
						i += indexOfPos;
						uint charMinusLowUInt32;
						if ((int)((uint)(-2004166656 << (int)(short)(charMinusLowUInt32 = (ushort)(span[i + 1] - 97))) & (charMinusLowUInt32 - 32)) < 0 && (int)((uint)(-1466674176 << (int)(short)(charMinusLowUInt32 = (ushort)(span[i] - 97))) & (charMinusLowUInt32 - 32)) < 0)
						{
							runtextpos = pos + i;
							return true;
						}
					}
				}
				runtextpos = inputSpan.Length;
				return false;
			}

			private bool TryMatchAtCurrentPosition(ReadOnlySpan<char> inputSpan)
			{
				int pos = runtextpos;
				int matchStart = pos;
				ReadOnlySpan<char> slice = inputSpan.Slice(pos);
				if (slice.IsEmpty)
				{
					return false;
				}
				switch (slice[0])
				{
				case 't':
					if ((uint)slice.Length < 2u)
					{
						return false;
					}
					switch (slice[1])
					{
					case 't':
						if ((uint)slice.Length < 3u || slice[2] != 's')
						{
							return false;
						}
						pos += 3;
						slice = inputSpan.Slice(pos);
						break;
					case 'r':
						if (!slice.Slice(2).StartsWith("anscrib"))
						{
							return false;
						}
						pos += 9;
						slice = inputSpan.Slice(pos);
						break;
					default:
						return false;
					}
					break;
				case 'i':
					if (!slice.Slice(1).StartsWith("mage"))
					{
						return false;
					}
					pos += 5;
					slice = inputSpan.Slice(pos);
					break;
				case 'v':
					if (!slice.Slice(1).StartsWith("eo"))
					{
						return false;
					}
					pos += 3;
					slice = inputSpan.Slice(pos);
					break;
				case 'l':
					if ((uint)slice.Length < 2u)
					{
						return false;
					}
					switch (slice[1])
					{
					case 'i':
						if (!slice.Slice(2).StartsWith("ve"))
						{
							return false;
						}
						pos += 4;
						slice = inputSpan.Slice(pos);
						break;
					case 'e':
						if (!slice.Slice(2).StartsWith("arnlm"))
						{
							return false;
						}
						pos += 7;
						slice = inputSpan.Slice(pos);
						break;
					default:
						return false;
					}
					break;
				case 'a':
					if ((uint)slice.Length < 2u)
					{
						return false;
					}
					switch (slice[1])
					{
					case 'u':
						if (!slice.Slice(2).StartsWith("dio"))
						{
							return false;
						}
						pos += 5;
						slice = inputSpan.Slice(pos);
						break;
					case 'q':
						if ((uint)slice.Length < 3u || slice[2] != 'a')
						{
							return false;
						}
						pos += 3;
						slice = inputSpan.Slice(pos);
						break;
					default:
						return false;
					}
					break;
				case 'e':
					if (!slice.Slice(1).StartsWith("mbed"))
					{
						return false;
					}
					pos += 5;
					slice = inputSpan.Slice(pos);
					break;
				case 'r':
					if (!slice.Slice(1).StartsWith("obotics"))
					{
						return false;
					}
					pos += 8;
					slice = inputSpan.Slice(pos);
					break;
				case 'c':
					if (!slice.Slice(1).StartsWith("omputer-use"))
					{
						return false;
					}
					pos += 12;
					slice = inputSpan.Slice(pos);
					break;
				case 'n':
					if (!slice.Slice(1).StartsWith("ano"))
					{
						return false;
					}
					pos += 4;
					slice = inputSpan.Slice(pos);
					break;
				default:
					return false;
				}
				runtextpos = pos;
				Capture(0, matchStart, pos);
				return true;
			}
		}

		protected override RegexRunner CreateInstance()
		{
			return new Runner();
		}
	}

	internal static readonly _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__SpecialRx_10 Instance = new _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__SpecialRx_10();

	private _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__SpecialRx_10()
	{
		pattern = "tts|image|imagen|veo|live|audio|embed|transcrib|robotics|computer-use|aqa|learnlm|nano";
		roptions = RegexOptions.None;
		Regex.ValidateMatchTimeout(_003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__Utilities.s_defaultTimeout);
		internalMatchTimeout = _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__Utilities.s_defaultTimeout;
		factory = new RunnerFactory();
		capsize = 1;
	}
}
