using System.CodeDom.Compiler;
using System.Runtime.CompilerServices;

namespace System.Text.RegularExpressions.Generated;

[GeneratedCode("System.Text.RegularExpressions.Generator", "10.0.13.11305")]
[SkipLocalsInit]
internal sealed class _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__PlanRx_0 : Regex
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
				if (pos <= inputSpan.Length - 40)
				{
					ReadOnlySpan<char> span = inputSpan.Slice(pos);
					int i;
					for (i = 0; i < span.Length - 39; i++)
					{
						int indexOfPos = span.Slice(i + 8).IndexOf('-');
						if (indexOfPos < 0)
						{
							break;
						}
						i += indexOfPos;
						if ((uint)(i + 18) >= (uint)span.Length)
						{
							break;
						}
						if (span[i + 13] == '-' && span[i + 18] == '-')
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
				int capture_starting_pos = 0;
				int capture_starting_pos2 = 0;
				int charloop_capture_pos = 0;
				int charloop_starting_pos = 0;
				int charloop_ending_pos = 0;
				int lazyloop_capturepos = 0;
				int lazyloop_pos = 0;
				int loop_iteration = 0;
				int stackpos = 0;
				int startingStackpos = 0;
				ReadOnlySpan<char> slice = inputSpan.Slice(pos);
				capture_starting_pos = pos;
				if ((uint)slice.Length < 36u || !char.IsAsciiHexDigit(slice[0]) || !char.IsAsciiHexDigit(slice[1]) || !char.IsAsciiHexDigit(slice[2]) || !char.IsAsciiHexDigit(slice[3]) || !char.IsAsciiHexDigit(slice[4]) || !char.IsAsciiHexDigit(slice[5]) || !char.IsAsciiHexDigit(slice[6]) || !char.IsAsciiHexDigit(slice[7]) || slice[8] != '-' || !char.IsAsciiHexDigit(slice[9]) || !char.IsAsciiHexDigit(slice[10]) || !char.IsAsciiHexDigit(slice[11]) || !char.IsAsciiHexDigit(slice[12]) || slice[13] != '-' || !char.IsAsciiHexDigit(slice[14]) || !char.IsAsciiHexDigit(slice[15]) || !char.IsAsciiHexDigit(slice[16]) || !char.IsAsciiHexDigit(slice[17]) || slice[18] != '-' || !char.IsAsciiHexDigit(slice[19]) || !char.IsAsciiHexDigit(slice[20]) || !char.IsAsciiHexDigit(slice[21]) || !char.IsAsciiHexDigit(slice[22]) || slice[23] != '-' || !char.IsAsciiHexDigit(slice[24]) || !char.IsAsciiHexDigit(slice[25]) || !char.IsAsciiHexDigit(slice[26]) || !char.IsAsciiHexDigit(slice[27]) || !char.IsAsciiHexDigit(slice[28]) || !char.IsAsciiHexDigit(slice[29]) || !char.IsAsciiHexDigit(slice[30]) || !char.IsAsciiHexDigit(slice[31]) || !char.IsAsciiHexDigit(slice[32]) || !char.IsAsciiHexDigit(slice[33]) || !char.IsAsciiHexDigit(slice[34]) || !char.IsAsciiHexDigit(slice[35]))
				{
					UncaptureUntil(0);
					return false;
				}
				pos += 36;
				slice = inputSpan.Slice(pos);
				Capture(1, capture_starting_pos, pos);
				int iteration;
				for (iteration = 0; (uint)iteration < (uint)slice.Length && char.IsWhiteSpace(slice[iteration]); iteration++)
				{
				}
				if (iteration == 0)
				{
					UncaptureUntil(0);
					return false;
				}
				slice = slice.Slice(iteration);
				pos += iteration;
				if (slice.IsEmpty || slice[0] != '(')
				{
					UncaptureUntil(0);
					return false;
				}
				pos++;
				slice = inputSpan.Slice(pos);
				capture_starting_pos2 = pos;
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
					Capture(2, capture_starting_pos2, pos);
					if (!slice.IsEmpty && slice[0] == ')')
					{
						pos++;
						slice = inputSpan.Slice(pos);
						charloop_starting_pos = pos;
						int i;
						for (i = 0; (uint)i < (uint)slice.Length && char.IsWhiteSpace(slice[i]); i++)
						{
						}
						slice = slice.Slice(i);
						pos += i;
						charloop_ending_pos = pos;
						while (true)
						{
							charloop_capture_pos = Crawlpos();
							startingStackpos = stackpos;
							loop_iteration = 0;
							while (true)
							{
								_003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__Utilities.StackPush(ref runstack, ref stackpos, Crawlpos(), pos);
								loop_iteration++;
								int capture_starting_pos3 = pos;
								if (!slice.IsEmpty && slice[0] == '*')
								{
									pos++;
									slice = inputSpan.Slice(pos);
									Capture(3, capture_starting_pos3, pos);
									if (loop_iteration == 0)
									{
										continue;
									}
								}
								else
								{
									if (--loop_iteration < 0)
									{
										break;
									}
									pos = runstack[--stackpos];
									UncaptureUntil(runstack[--stackpos]);
									slice = inputSpan.Slice(pos);
								}
								stackpos = startingStackpos;
								runtextpos = pos;
								Capture(0, matchStart, pos);
								return true;
							}
							UncaptureUntil(charloop_capture_pos);
							if (_003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__Utilities.s_hasTimeout)
							{
								CheckTimeout();
							}
							if (charloop_starting_pos >= charloop_ending_pos)
							{
								break;
							}
							pos = --charloop_ending_pos;
							slice = inputSpan.Slice(pos);
						}
					}
					UncaptureUntil(lazyloop_capturepos);
					if (_003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__Utilities.s_hasTimeout)
					{
						CheckTimeout();
					}
					pos = lazyloop_pos;
					slice = inputSpan.Slice(pos);
					if (slice.IsEmpty || slice[0] == '\n')
					{
						UncaptureUntil(0);
						return false;
					}
					pos++;
					slice = inputSpan.Slice(pos);
					lazyloop_pos = slice.IndexOfAny('\n', ')');
					if ((uint)lazyloop_pos >= (uint)slice.Length || slice[lazyloop_pos] == '\n')
					{
						break;
					}
					pos += lazyloop_pos;
					slice = inputSpan.Slice(pos);
					lazyloop_pos = pos;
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

	internal static readonly _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__PlanRx_0 Instance = new _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__PlanRx_0();

	private _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__PlanRx_0()
	{
		pattern = "([0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})\\s+\\((.+?)\\)\\s*(\\*)?";
		roptions = RegexOptions.None;
		Regex.ValidateMatchTimeout(_003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__Utilities.s_defaultTimeout);
		internalMatchTimeout = _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__Utilities.s_defaultTimeout;
		factory = new RunnerFactory();
		capsize = 4;
	}
}
