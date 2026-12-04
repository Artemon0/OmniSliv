using System.CodeDom.Compiler;
using System.Collections;
using System.Runtime.CompilerServices;

namespace System.Text.RegularExpressions.Generated;

[GeneratedCode("System.Text.RegularExpressions.Generator", "10.0.13.11305")]
[SkipLocalsInit]
internal sealed class _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__ConversionRx_2 : Regex
{
	private sealed class RunnerFactory : RegexRunnerFactory
	{
		private sealed class Runner : RegexRunner
		{
			protected override void Scan(ReadOnlySpan<char> inputSpan)
			{
				if (TryFindNextPossibleStartingPosition(inputSpan) && !TryMatchAtCurrentPosition(inputSpan))
				{
					runtextpos = inputSpan.Length;
				}
			}

			private bool TryFindNextPossibleStartingPosition(ReadOnlySpan<char> inputSpan)
			{
				int pos = runtextpos;
				if (pos <= inputSpan.Length - 5 && pos == 0)
				{
					return true;
				}
				runtextpos = inputSpan.Length;
				return false;
			}

			private bool TryMatchAtCurrentPosition(ReadOnlySpan<char> inputSpan)
			{
				int pos = runtextpos;
				int matchStart = pos;
				int alternation_branch = 0;
				int alternation_starting_capturepos = 0;
				int alternation_starting_pos = 0;
				int capture_starting_pos = 0;
				int capture_starting_pos2 = 0;
				int lazyloop_capturepos = 0;
				int lazyloop_pos = 0;
				ReadOnlySpan<char> slice = inputSpan.Slice(pos);
				if (pos != 0)
				{
					UncaptureUntil(0);
					return false;
				}
				capture_starting_pos = pos;
				if (slice.IsEmpty || slice[0] == '\n')
				{
					UncaptureUntil(0);
					return false;
				}
				pos++;
				slice = inputSpan.Slice(pos);
				lazyloop_pos = pos;
				while (true)
				{
					lazyloop_capturepos = Crawlpos();
					Capture(1, capture_starting_pos, pos);
					int iteration;
					for (iteration = 0; (uint)iteration < (uint)slice.Length && char.IsWhiteSpace(slice[iteration]); iteration++)
					{
					}
					if (iteration == 0)
					{
						goto IL_0067;
					}
					slice = slice.Slice(iteration);
					pos += iteration;
					alternation_starting_pos = pos;
					alternation_starting_capturepos = Crawlpos();
					if ((uint)slice.Length < 2u || !slice.StartsWith("in", StringComparison.OrdinalIgnoreCase))
					{
						goto IL_0146;
					}
					alternation_branch = 0;
					pos += 2;
					slice = inputSpan.Slice(pos);
					goto IL_02cb;
					IL_0264:
					pos = alternation_starting_pos;
					slice = inputSpan.Slice(pos);
					UncaptureUntil(alternation_starting_capturepos);
					if (!slice.StartsWith("=>"))
					{
						goto IL_0067;
					}
					alternation_branch = 5;
					pos += 2;
					slice = inputSpan.Slice(pos);
					goto IL_02cb;
					IL_018d:
					pos = alternation_starting_pos;
					slice = inputSpan.Slice(pos);
					UncaptureUntil(alternation_starting_capturepos);
					if (slice.IsEmpty || (slice[0] | 0x20) != 1074)
					{
						goto IL_01d2;
					}
					alternation_branch = 2;
					pos++;
					slice = inputSpan.Slice(pos);
					goto IL_02cb;
					IL_0067:
					UncaptureUntil(lazyloop_capturepos);
					if (_003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__Utilities.s_hasTimeout)
					{
						CheckTimeout();
					}
					pos = lazyloop_pos;
					slice = inputSpan.Slice(pos);
					if (slice.IsEmpty || slice[0] == '\n')
					{
						break;
					}
					pos++;
					slice = inputSpan.Slice(pos);
					lazyloop_pos = pos;
					continue;
					IL_022b:
					pos = alternation_starting_pos;
					slice = inputSpan.Slice(pos);
					UncaptureUntil(alternation_starting_capturepos);
					if (!slice.StartsWith("->"))
					{
						goto IL_0264;
					}
					alternation_branch = 4;
					pos += 2;
					slice = inputSpan.Slice(pos);
					goto IL_02cb;
					IL_01d2:
					pos = alternation_starting_pos;
					slice = inputSpan.Slice(pos);
					UncaptureUntil(alternation_starting_capturepos);
					if ((uint)slice.Length < 2u || (slice[0] | 0x20) != 1074 || (slice[1] | 0x20) != 1086)
					{
						goto IL_022b;
					}
					alternation_branch = 3;
					pos += 2;
					slice = inputSpan.Slice(pos);
					goto IL_02cb;
					IL_0146:
					pos = alternation_starting_pos;
					slice = inputSpan.Slice(pos);
					UncaptureUntil(alternation_starting_capturepos);
					if ((uint)slice.Length < 2u || !slice.StartsWith("to", StringComparison.OrdinalIgnoreCase))
					{
						goto IL_018d;
					}
					alternation_branch = 1;
					pos += 2;
					slice = inputSpan.Slice(pos);
					goto IL_02cb;
					IL_02cb:
					while (true)
					{
						int i;
						for (i = 0; (uint)i < (uint)slice.Length && char.IsWhiteSpace(slice[i]); i++)
						{
						}
						if (i != 0)
						{
							slice = slice.Slice(i);
							pos += i;
							capture_starting_pos2 = pos;
							int j;
							for (j = 0; (uint)j < (uint)slice.Length && !char.IsWhiteSpace(slice[j]); j++)
							{
							}
							if (j != 0)
							{
								slice = slice.Slice(j);
								pos += j;
								Capture(2, capture_starting_pos2, pos);
								if (pos >= inputSpan.Length - 1 && ((uint)pos >= (uint)inputSpan.Length || inputSpan[pos] == '\n'))
								{
									runtextpos = pos;
									Capture(0, matchStart, pos);
									return true;
								}
							}
						}
						if (_003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__Utilities.s_hasTimeout)
						{
							CheckTimeout();
						}
						switch (alternation_branch)
						{
						case 5:
							break;
						case 0:
							goto IL_0146;
						case 1:
							goto IL_018d;
						case 2:
							goto IL_01d2;
						case 3:
							goto IL_022b;
						case 4:
							goto IL_0264;
						default:
							continue;
						}
						break;
					}
					goto IL_0067;
				}
				UncaptureUntil(0);
				return false;
				[MethodImpl(MethodImplOptions.AggressiveInlining)]
				void UncaptureUntil(int capturePosition)
				{
					while (Crawlpos() > capturePosition)
					{
						Uncapture();
					}
				}
			}
		}

		protected override RegexRunner CreateInstance()
		{
			return new Runner();
		}
	}

	internal static readonly _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__ConversionRx_2 Instance = new _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__ConversionRx_2();

	private _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__ConversionRx_2()
	{
		pattern = "^(?<expr>.+?)\\s+(?:in|to|в|во|->|=>)\\s+(?<to>[^\\s]+)$";
		roptions = RegexOptions.IgnoreCase;
		Regex.ValidateMatchTimeout(_003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__Utilities.s_defaultTimeout);
		internalMatchTimeout = _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__Utilities.s_defaultTimeout;
		factory = new RunnerFactory();
		CapNames = new Hashtable
		{
			{ "0", 0 },
			{ "expr", 1 },
			{ "to", 2 }
		};
		capslist = new string[3] { "0", "expr", "to" };
		capsize = 3;
	}
}
