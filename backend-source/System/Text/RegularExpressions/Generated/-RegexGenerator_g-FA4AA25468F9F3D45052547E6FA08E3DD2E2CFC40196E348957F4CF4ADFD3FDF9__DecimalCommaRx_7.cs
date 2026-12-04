using System.CodeDom.Compiler;
using System.Runtime.CompilerServices;

namespace System.Text.RegularExpressions.Generated;

[GeneratedCode("System.Text.RegularExpressions.Generator", "10.0.13.11305")]
[SkipLocalsInit]
internal sealed class _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__DecimalCommaRx_7 : Regex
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
					int i = inputSpan.Slice(pos).IndexOf(',');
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
				ReadOnlySpan<char> slice = inputSpan.Slice(pos);
				slice = inputSpan.Slice(pos);
				int positivelookbehind_starting_pos = pos;
				if (_003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__Utilities.s_hasTimeout)
				{
					CheckTimeout();
				}
				if ((uint)(pos - 1) >= inputSpan.Length || !char.IsDigit(inputSpan[pos - 1]))
				{
					return false;
				}
				pos--;
				pos = positivelookbehind_starting_pos;
				slice = inputSpan.Slice(pos);
				if (slice.IsEmpty || slice[0] != ',')
				{
					return false;
				}
				pos++;
				slice = inputSpan.Slice(pos);
				int positivelookahead_starting_pos = pos;
				if (_003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__Utilities.s_hasTimeout)
				{
					CheckTimeout();
				}
				if (slice.IsEmpty || !char.IsDigit(slice[0]))
				{
					return false;
				}
				pos = positivelookahead_starting_pos;
				slice = inputSpan.Slice(pos);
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

	internal static readonly _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__DecimalCommaRx_7 Instance = new _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__DecimalCommaRx_7();

	private _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__DecimalCommaRx_7()
	{
		pattern = "(?<=\\d),(?=\\d)";
		roptions = RegexOptions.None;
		Regex.ValidateMatchTimeout(_003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__Utilities.s_defaultTimeout);
		internalMatchTimeout = _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__Utilities.s_defaultTimeout;
		factory = new RunnerFactory();
		capsize = 1;
	}
}
