using System.CodeDom.Compiler;
using System.Runtime.CompilerServices;

namespace System.Text.RegularExpressions.Generated;

[GeneratedCode("System.Text.RegularExpressions.Generator", "10.0.13.11305")]
[SkipLocalsInit]
internal sealed class _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__VersionRx_9 : Regex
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
				int charloop_starting_pos = 0;
				int charloop_ending_pos = 0;
				int charloop_starting_pos2 = 0;
				int charloop_ending_pos2 = 0;
				int loop_iteration = 0;
				int stackpos = 0;
				int startingStackpos = 0;
				ReadOnlySpan<char> slice = inputSpan.Slice(pos);
				slice = inputSpan.Slice(pos);
				int positivelookbehind_starting_pos = pos;
				if (_003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__Utilities.s_hasTimeout)
				{
					CheckTimeout();
				}
				int atomic_stackpos = stackpos;
				if ((uint)(pos - 1) >= inputSpan.Length || inputSpan[pos - 1] != '-')
				{
					return false;
				}
				pos--;
				charloop_starting_pos = pos;
				int iteration;
				for (iteration = 0; pos > iteration && char.IsAsciiLetterLower(inputSpan[pos - iteration - 1]); iteration++)
				{
				}
				if (iteration == 0)
				{
					return false;
				}
				pos -= iteration;
				charloop_ending_pos = pos;
				charloop_starting_pos--;
				while (pos != 0)
				{
					if (_003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__Utilities.s_hasTimeout)
					{
						CheckTimeout();
					}
					if (charloop_starting_pos <= charloop_ending_pos)
					{
						return false;
					}
					pos = ++charloop_ending_pos;
				}
				stackpos = atomic_stackpos;
				pos = positivelookbehind_starting_pos;
				slice = inputSpan.Slice(pos);
				charloop_starting_pos2 = pos;
				int i;
				for (i = 0; (uint)i < (uint)slice.Length && char.IsDigit(slice[i]); i++)
				{
				}
				if (i == 0)
				{
					return false;
				}
				slice = slice.Slice(i);
				pos += i;
				charloop_ending_pos2 = pos;
				charloop_starting_pos2++;
				while (true)
				{
					startingStackpos = stackpos;
					loop_iteration = 0;
					while (true)
					{
						_003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__Utilities.StackPush(ref runstack, ref stackpos, pos);
						loop_iteration++;
						if (!slice.IsEmpty && slice[0] == '.')
						{
							pos++;
							slice = inputSpan.Slice(pos);
							int j;
							for (j = 0; (uint)j < (uint)slice.Length && char.IsDigit(slice[j]); j++)
							{
							}
							if (j != 0)
							{
								slice = slice.Slice(j);
								pos += j;
								if (loop_iteration == 0)
								{
									continue;
								}
								goto IL_01e6;
							}
						}
						if (--loop_iteration < 0)
						{
							break;
						}
						pos = runstack[--stackpos];
						slice = inputSpan.Slice(pos);
						goto IL_01e6;
						IL_01e6:
						stackpos = startingStackpos;
						runtextpos = pos;
						Capture(0, matchStart, pos);
						return true;
					}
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
				}
				return false;
			}
		}

		protected override RegexRunner CreateInstance()
		{
			return new Runner();
		}
	}

	internal static readonly _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__VersionRx_9 Instance = new _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__VersionRx_9();

	private _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__VersionRx_9()
	{
		pattern = "(?<=^[a-z]+-)\\d+(?:\\.\\d+)?";
		roptions = RegexOptions.None;
		Regex.ValidateMatchTimeout(_003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__Utilities.s_defaultTimeout);
		internalMatchTimeout = _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__Utilities.s_defaultTimeout;
		factory = new RunnerFactory();
		capsize = 1;
	}
}
