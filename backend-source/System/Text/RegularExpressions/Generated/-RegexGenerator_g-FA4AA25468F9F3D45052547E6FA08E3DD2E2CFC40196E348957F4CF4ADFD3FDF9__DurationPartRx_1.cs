using System.CodeDom.Compiler;
using System.Runtime.CompilerServices;

namespace System.Text.RegularExpressions.Generated;

[GeneratedCode("System.Text.RegularExpressions.Generator", "10.0.13.11305")]
[SkipLocalsInit]
internal sealed class _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__DurationPartRx_1 : Regex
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
				if ((uint)pos < (uint)inputSpan.Length)
				{
					int i = inputSpan.Slice(pos).IndexOfAnyDigit();
					if (i >= 0)
					{
						runtextpos = pos + i;
						return true;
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
				int charloop_capture_pos = 0;
				int charloop_capture_pos2 = 0;
				int charloop_starting_pos = 0;
				int charloop_ending_pos = 0;
				int charloop_starting_pos2 = 0;
				int charloop_ending_pos2 = 0;
				int charloop_starting_pos3 = 0;
				int charloop_ending_pos3 = 0;
				int loop_iteration = 0;
				int loop_iteration2 = 0;
				int stackpos = 0;
				int startingStackpos = 0;
				ReadOnlySpan<char> slice = inputSpan.Slice(pos);
				capture_starting_pos = pos;
				charloop_starting_pos = pos;
				int iteration;
				for (iteration = 0; (uint)iteration < (uint)slice.Length && char.IsDigit(slice[iteration]); iteration++)
				{
				}
				if (iteration == 0)
				{
					UncaptureUntil(0);
					return false;
				}
				slice = slice.Slice(iteration);
				pos += iteration;
				charloop_ending_pos = pos;
				charloop_starting_pos++;
				while (true)
				{
					charloop_capture_pos = Crawlpos();
					loop_iteration = 0;
					while (true)
					{
						_003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__Utilities.StackPush(ref runstack, ref stackpos, Crawlpos(), pos);
						loop_iteration++;
						if (!slice.IsEmpty && (slice[0] | 2) == 46)
						{
							pos++;
							slice = inputSpan.Slice(pos);
							charloop_starting_pos2 = pos;
							int i;
							for (i = 0; (uint)i < (uint)slice.Length && char.IsDigit(slice[i]); i++)
							{
							}
							if (i != 0)
							{
								slice = slice.Slice(i);
								pos += i;
								charloop_ending_pos2 = pos;
								charloop_starting_pos2++;
								goto IL_01aa;
							}
						}
						goto IL_01ca;
						IL_01aa:
						_003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__Utilities.StackPush(ref runstack, ref stackpos, charloop_starting_pos2, charloop_ending_pos2, Crawlpos());
						if (loop_iteration == 0)
						{
							continue;
						}
						goto IL_021f;
						IL_021f:
						Capture(1, capture_starting_pos, pos);
						charloop_starting_pos3 = pos;
						int j;
						for (j = 0; (uint)j < (uint)slice.Length && char.IsWhiteSpace(slice[j]); j++)
						{
						}
						slice = slice.Slice(j);
						pos += j;
						charloop_ending_pos3 = pos;
						while (true)
						{
							charloop_capture_pos2 = Crawlpos();
							startingStackpos = stackpos;
							loop_iteration2 = 0;
							while (true)
							{
								_003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__Utilities.StackPush(ref runstack, ref stackpos, Crawlpos(), pos);
								loop_iteration2++;
								int capture_starting_pos2 = pos;
								int alternation_starting_pos = pos;
								char ch;
								if (!slice.IsEmpty && !(((ch = slice[0]) < '\u0080') ? (("\0\0\0\0Ā\0Ā\0"[(int)ch >> 4] & (1 << (ch & 0xF))) == 0) : (!RegexRunner.CharInClass(ch, "\0\b\0HIhiЧШчш"))))
								{
									pos++;
									slice = inputSpan.Slice(pos);
								}
								else
								{
									pos = alternation_starting_pos;
									slice = inputSpan.Slice(pos);
									if ((uint)slice.Length >= 3u && !(((ch = slice[0]) != 'Ч') & (ch != 'ч')) && (slice[1] | 0x20) == 1072 && !(((ch = slice[2]) != 'С') & (ch != 'с')))
									{
										pos += 3;
										slice = inputSpan.Slice(pos);
									}
									else
									{
										pos = alternation_starting_pos;
										slice = inputSpan.Slice(pos);
										if (!slice.IsEmpty && !(((ch = slice[0]) < '\u0080') ? (("\0\0\0\0\u2000\0\u2000\0"[(int)ch >> 4] & (1 << (ch & 0xF))) == 0) : (!RegexRunner.CharInClass(ch, "\0\b\0MNmnМНмн"))))
										{
											pos++;
											slice = inputSpan.Slice(pos);
										}
										else
										{
											pos = alternation_starting_pos;
											slice = inputSpan.Slice(pos);
											if ((uint)slice.Length >= 3u && (slice[0] | 0x20) == 1084 && (slice[1] | 0x20) == 1080 && (slice[2] | 0x20) == 1085)
											{
												pos += 3;
												slice = inputSpan.Slice(pos);
											}
											else
											{
												pos = alternation_starting_pos;
												slice = inputSpan.Slice(pos);
												if ((uint)slice.Length >= 3u && slice.StartsWith("min", StringComparison.OrdinalIgnoreCase))
												{
													pos += 3;
													slice = inputSpan.Slice(pos);
												}
												else
												{
													pos = alternation_starting_pos;
													slice = inputSpan.Slice(pos);
													if (!slice.IsEmpty && !(((ch = slice[0]) < '\u0080') ? (("\0\0\0\0\0\b\0\b"[(int)ch >> 4] & (1 << (ch & 0xF))) == 0) : (!RegexRunner.CharInClass(ch, "\0\b\0STstСТст"))))
													{
														pos++;
														slice = inputSpan.Slice(pos);
													}
													else
													{
														pos = alternation_starting_pos;
														slice = inputSpan.Slice(pos);
														if ((uint)slice.Length >= 3u && !(((ch = slice[0]) != 'С') & (ch != 'с')) && (slice[1] | 0x20) == 1077 && (slice[2] | 0x20) == 1082)
														{
															pos += 3;
															slice = inputSpan.Slice(pos);
														}
														else
														{
															pos = alternation_starting_pos;
															slice = inputSpan.Slice(pos);
															if ((uint)slice.Length < 3u || !slice.StartsWith("sec", StringComparison.OrdinalIgnoreCase))
															{
																if (--loop_iteration2 < 0)
																{
																	break;
																}
																pos = runstack[--stackpos];
																UncaptureUntil(runstack[--stackpos]);
																slice = inputSpan.Slice(pos);
																goto IL_0605;
															}
															pos += 3;
															slice = inputSpan.Slice(pos);
														}
													}
												}
											}
										}
									}
								}
								Capture(2, capture_starting_pos2, pos);
								if (loop_iteration2 == 0)
								{
									continue;
								}
								goto IL_0605;
								IL_0605:
								stackpos = startingStackpos;
								runtextpos = pos;
								Capture(0, matchStart, pos);
								return true;
							}
							UncaptureUntil(charloop_capture_pos2);
							if (_003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__Utilities.s_hasTimeout)
							{
								CheckTimeout();
							}
							if (charloop_starting_pos3 >= charloop_ending_pos3)
							{
								break;
							}
							pos = --charloop_ending_pos3;
							slice = inputSpan.Slice(pos);
						}
						if (_003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__Utilities.s_hasTimeout)
						{
							CheckTimeout();
						}
						if (loop_iteration != 0)
						{
							UncaptureUntil(runstack[--stackpos]);
							_003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__Utilities.StackPop(runstack, ref stackpos, out charloop_ending_pos2, out charloop_starting_pos2);
							if (_003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__Utilities.s_hasTimeout)
							{
								CheckTimeout();
							}
							if (charloop_starting_pos2 < charloop_ending_pos2)
							{
								pos = --charloop_ending_pos2;
								slice = inputSpan.Slice(pos);
								goto IL_01aa;
							}
							goto IL_01ca;
						}
						break;
						IL_01ca:
						if (--loop_iteration < 0)
						{
							break;
						}
						pos = runstack[--stackpos];
						UncaptureUntil(runstack[--stackpos]);
						slice = inputSpan.Slice(pos);
						goto IL_021f;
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

	internal static readonly _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__DurationPartRx_1 Instance = new _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__DurationPartRx_1();

	private _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__DurationPartRx_1()
	{
		pattern = "(\\d+(?:[.,]\\d+)?)\\s*(h|ч|час|m|м|мин|min|s|с|сек|sec)?";
		roptions = RegexOptions.IgnoreCase;
		Regex.ValidateMatchTimeout(_003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__Utilities.s_defaultTimeout);
		internalMatchTimeout = _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__Utilities.s_defaultTimeout;
		factory = new RunnerFactory();
		capsize = 3;
	}
}
