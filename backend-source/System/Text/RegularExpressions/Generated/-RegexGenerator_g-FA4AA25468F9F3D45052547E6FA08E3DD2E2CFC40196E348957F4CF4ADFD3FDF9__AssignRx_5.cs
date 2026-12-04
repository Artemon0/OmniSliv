using System.CodeDom.Compiler;
using System.Runtime.CompilerServices;

namespace System.Text.RegularExpressions.Generated;

[GeneratedCode("System.Text.RegularExpressions.Generator", "10.0.13.11305")]
[SkipLocalsInit]
internal sealed class _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__AssignRx_5 : Regex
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
				if (pos <= inputSpan.Length - 3 && pos == 0)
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
				ReadOnlySpan<char> slice = inputSpan.Slice(pos);
				if (pos != 0)
				{
					UncaptureUntil(0);
					return false;
				}
				int iteration;
				for (iteration = 0; (uint)iteration < (uint)slice.Length && char.IsWhiteSpace(slice[iteration]); iteration++)
				{
				}
				slice = slice.Slice(iteration);
				pos += iteration;
				capture_starting_pos = pos;
				ulong charMinusLowUInt64;
				if (slice.IsEmpty || (long)((ulong)(-261993005120L << (int)(charMinusLowUInt64 = (uint)(slice[0] - 65))) & (charMinusLowUInt64 - 64)) >= 0L)
				{
					UncaptureUntil(0);
					return false;
				}
				int iteration2 = slice.Slice(1).IndexOfAnyExcept(_003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__Utilities.s_asciiWordChars);
				if (iteration2 < 0)
				{
					iteration2 = slice.Length - 1;
				}
				slice = slice.Slice(iteration2);
				pos += iteration2;
				pos++;
				slice = inputSpan.Slice(pos);
				Capture(1, capture_starting_pos, pos);
				int i;
				for (i = 0; (uint)i < (uint)slice.Length && char.IsWhiteSpace(slice[i]); i++)
				{
				}
				slice = slice.Slice(i);
				pos += i;
				if (slice.IsEmpty || slice[0] != '=')
				{
					UncaptureUntil(0);
					return false;
				}
				pos++;
				slice = inputSpan.Slice(pos);
				charloop_starting_pos = pos;
				int j;
				for (j = 0; (uint)j < (uint)slice.Length && char.IsWhiteSpace(slice[j]); j++)
				{
				}
				slice = slice.Slice(j);
				pos += j;
				charloop_ending_pos = pos;
				while (true)
				{
					charloop_capture_pos = Crawlpos();
					capture_starting_pos2 = pos;
					if (!slice.IsEmpty && slice[0] != '=')
					{
						pos++;
						slice = inputSpan.Slice(pos);
						charloop_starting_pos2 = pos;
						int iteration4 = slice.IndexOf('\n');
						if (iteration4 < 0)
						{
							iteration4 = slice.Length;
						}
						slice = slice.Slice(iteration4);
						pos += iteration4;
						charloop_ending_pos2 = pos;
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
					if (charloop_starting_pos >= charloop_ending_pos || (charloop_ending_pos = inputSpan.Slice(charloop_starting_pos, charloop_ending_pos - charloop_starting_pos).LastIndexOfAnyExcept('=')) < 0)
					{
						break;
					}
					charloop_ending_pos += charloop_starting_pos;
					pos = charloop_ending_pos;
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

	internal static readonly _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__AssignRx_5 Instance = new _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__AssignRx_5();

	private _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__AssignRx_5()
	{
		pattern = "^\\s*([A-Za-z_][A-Za-z0-9_]*)\\s*=\\s*([^=].*)$";
		roptions = RegexOptions.None;
		Regex.ValidateMatchTimeout(_003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__Utilities.s_defaultTimeout);
		internalMatchTimeout = _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__Utilities.s_defaultTimeout;
		factory = new RunnerFactory();
		capsize = 3;
	}
}
