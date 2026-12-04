using System.CodeDom.Compiler;
using System.Runtime.CompilerServices;

namespace System.Text.RegularExpressions.Generated;

[GeneratedCode("System.Text.RegularExpressions.Generator", "10.0.13.11305")]
[SkipLocalsInit]
internal sealed class _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__PercentOfRx_4 : Regex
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
				if (pos <= inputSpan.Length - 6 && pos == 0)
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
				int capture_starting_pos = 0;
				int capture_starting_pos2 = 0;
				int charloop_capture_pos = 0;
				int charloop_capture_pos2 = 0;
				int charloop_starting_pos = 0;
				int charloop_ending_pos = 0;
				int charloop_starting_pos2 = 0;
				int charloop_ending_pos2 = 0;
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
					if (!slice.IsEmpty && slice[0] == '%')
					{
						int iteration;
						for (iteration = 1; (uint)iteration < (uint)slice.Length && char.IsWhiteSpace(slice[iteration]); iteration++)
						{
						}
						slice = slice.Slice(iteration);
						pos += iteration;
						if (!slice.IsEmpty)
						{
							char c = slice[0];
							if ((uint)c <= 111u)
							{
								if ((c != 'O' && c != 'o') || (uint)slice.Length < 2u || (slice[1] | 0x20) != 102)
								{
									goto IL_0073;
								}
								pos += 2;
								slice = inputSpan.Slice(pos);
							}
							else
							{
								char ch;
								if ((c != 'О' && c != 'о') || (uint)slice.Length < 2u || (((ch = slice[1]) != 'Т') & (ch != 'т')))
								{
									goto IL_0073;
								}
								pos += 2;
								slice = inputSpan.Slice(pos);
							}
							charloop_starting_pos = pos;
							int i;
							for (i = 0; (uint)i < (uint)slice.Length && char.IsWhiteSpace(slice[i]); i++)
							{
							}
							if (i != 0)
							{
								slice = slice.Slice(i);
								pos += i;
								charloop_ending_pos = pos;
								charloop_starting_pos++;
								while (true)
								{
									charloop_capture_pos = Crawlpos();
									capture_starting_pos2 = pos;
									charloop_starting_pos2 = pos;
									int iteration2 = slice.IndexOf('\n');
									if (iteration2 < 0)
									{
										iteration2 = slice.Length;
									}
									if (iteration2 != 0)
									{
										slice = slice.Slice(iteration2);
										pos += iteration2;
										charloop_ending_pos2 = pos;
										charloop_starting_pos2++;
										while (true)
										{
											charloop_capture_pos2 = Crawlpos();
											Capture(2, capture_starting_pos2, pos);
											if (pos < inputSpan.Length - 1 || ((uint)pos < (uint)inputSpan.Length && inputSpan[pos] != '\n'))
											{
												UncaptureUntil(charloop_capture_pos2);
												if (_003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__Utilities.s_hasTimeout)
												{
													CheckTimeout();
												}
												if (charloop_starting_pos2 >= charloop_ending_pos2)
												{
													break;
												}
												pos = --charloop_ending_pos2;
												slice = inputSpan.Slice(pos);
												continue;
											}
											runtextpos = pos;
											Capture(0, matchStart, pos);
											return true;
										}
									}
									UncaptureUntil(charloop_capture_pos);
									if (_003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__Utilities.s_hasTimeout)
									{
										CheckTimeout();
									}
									if (charloop_starting_pos >= charloop_ending_pos || (charloop_ending_pos = inputSpan.Slice(charloop_starting_pos, charloop_ending_pos - charloop_starting_pos).LastIndexOfAnyExcept('\n')) < 0)
									{
										break;
									}
									charloop_ending_pos += charloop_starting_pos;
									pos = charloop_ending_pos;
									slice = inputSpan.Slice(pos);
								}
							}
						}
					}
					goto IL_0073;
					IL_0073:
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
					lazyloop_pos = slice.IndexOfAny('\n', '%');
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

	internal static readonly _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__PercentOfRx_4 Instance = new _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__PercentOfRx_4();

	private _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__PercentOfRx_4()
	{
		pattern = "^(.+?)%\\s*(?:of|от)\\s+(.+)$";
		roptions = RegexOptions.IgnoreCase;
		Regex.ValidateMatchTimeout(_003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__Utilities.s_defaultTimeout);
		internalMatchTimeout = _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__Utilities.s_defaultTimeout;
		factory = new RunnerFactory();
		capsize = 3;
	}
}
