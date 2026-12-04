using System.CodeDom.Compiler;
using System.Runtime.CompilerServices;

namespace System.Text.RegularExpressions.Generated;

[GeneratedCode("System.Text.RegularExpressions.Generator", "10.0.13.11305")]
[SkipLocalsInit]
internal sealed class _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__CodeRx_11 : Regex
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
				if (pos <= inputSpan.Length - 4)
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
				int charloop_starting_pos = 0;
				int charloop_ending_pos = 0;
				ReadOnlySpan<char> slice = inputSpan.Slice(pos);
				slice = inputSpan.Slice(pos);
				int negativelookbehind__starting_pos = pos;
				if (_003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__Utilities.s_hasTimeout)
				{
					CheckTimeout();
				}
				char ch;
				if ((uint)(pos - 1) < inputSpan.Length && !(((ch = inputSpan[pos - 1]) < '\u0080') ? (("\0\0\bϿ\0\0\0\0"[(int)ch >> 4] & (1 << (ch & 0xF))) == 0) : (!RegexRunner.CharInClass(ch, "\0\u0002\u0001#$\t"))))
				{
					pos--;
					UncaptureUntil(0);
					return false;
				}
				pos = negativelookbehind__starting_pos;
				slice = inputSpan.Slice(pos);
				capture_starting_pos = pos;
				charloop_starting_pos = pos;
				int iteration;
				for (iteration = 0; iteration < 8 && (uint)iteration < (uint)slice.Length && char.IsDigit(slice[iteration]); iteration++)
				{
				}
				if (iteration < 4)
				{
					UncaptureUntil(0);
					return false;
				}
				slice = slice.Slice(iteration);
				pos += iteration;
				charloop_ending_pos = pos;
				charloop_starting_pos += 4;
				int negativelookahead__starting_pos;
				while (true)
				{
					charloop_capture_pos = Crawlpos();
					Capture(1, capture_starting_pos, pos);
					slice = inputSpan.Slice(pos);
					negativelookahead__starting_pos = pos;
					if (_003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__Utilities.s_hasTimeout)
					{
						CheckTimeout();
					}
					if (slice.IsEmpty || !char.IsDigit(slice[0]))
					{
						break;
					}
					UncaptureUntil(charloop_capture_pos);
					if (_003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__Utilities.s_hasTimeout)
					{
						CheckTimeout();
					}
					if (charloop_starting_pos >= charloop_ending_pos)
					{
						UncaptureUntil(0);
						return false;
					}
					pos = --charloop_ending_pos;
					slice = inputSpan.Slice(pos);
				}
				pos = negativelookahead__starting_pos;
				slice = inputSpan.Slice(pos);
				runtextpos = pos;
				Capture(0, matchStart, pos);
				return true;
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

	internal static readonly _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__CodeRx_11 Instance = new _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__CodeRx_11();

	private _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__CodeRx_11()
	{
		pattern = "(?<![\\d#])(\\d{4,8})(?!\\d)";
		roptions = RegexOptions.None;
		Regex.ValidateMatchTimeout(_003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__Utilities.s_defaultTimeout);
		internalMatchTimeout = _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__Utilities.s_defaultTimeout;
		factory = new RunnerFactory();
		capsize = 2;
	}
}
