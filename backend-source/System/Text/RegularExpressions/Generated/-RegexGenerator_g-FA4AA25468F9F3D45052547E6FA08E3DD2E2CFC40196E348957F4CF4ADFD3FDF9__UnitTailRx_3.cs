using System.CodeDom.Compiler;
using System.Collections;
using System.Runtime.CompilerServices;

namespace System.Text.RegularExpressions.Generated;

[GeneratedCode("System.Text.RegularExpressions.Generator", "10.0.13.11305")]
[SkipLocalsInit]
internal sealed class _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__UnitTailRx_3 : Regex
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
				if ((uint)pos < (uint)inputSpan.Length && pos == 0)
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
				int lazyloop_capturepos = 0;
				int lazyloop_pos = 0;
				ReadOnlySpan<char> slice = inputSpan.Slice(pos);
				if (pos != 0)
				{
					UncaptureUntil(0);
					return false;
				}
				capture_starting_pos = pos;
				lazyloop_pos = pos;
				while (true)
				{
					lazyloop_capturepos = Crawlpos();
					Capture(1, capture_starting_pos, pos);
					int iteration;
					for (iteration = 0; (uint)iteration < (uint)slice.Length && char.IsWhiteSpace(slice[iteration]); iteration++)
					{
					}
					slice = slice.Slice(iteration);
					pos += iteration;
					capture_starting_pos2 = pos;
					char ch;
					if (!slice.IsEmpty && !(((ch = slice[0]) < '\u0080') ? (("\0\0\u0010\0\ufffe߿\ufffe߿"[(int)ch >> 4] & (1 << (ch & 0xF))) == 0) : (!RegexRunner.CharInClass(ch, "\0\u0018\0$%A[a{£¤¥¦°±µ¶ЁЂАѐёђ€₭₽₾"))))
					{
						int i;
						for (i = 1; (uint)i < (uint)slice.Length; i++)
						{
							if (!(((ch = slice[i]) < '\u0080') ? (("\0\0耀Ͽ\ufffe߿\ufffe߿"[(int)ch >> 4] & (1 << (ch & 0xF))) != 0) : RegexRunner.CharInClass(ch, "\0\u0010\0/:A[a{°±²\u00b4ЁЂАѐёђ")))
							{
								break;
							}
						}
						slice = slice.Slice(i);
						pos += i;
						Capture(2, capture_starting_pos2, pos);
						if (pos >= inputSpan.Length - 1 && ((uint)pos >= (uint)inputSpan.Length || inputSpan[pos] == '\n'))
						{
							break;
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
					lazyloop_pos = pos;
				}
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

	internal static readonly _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__UnitTailRx_3 Instance = new _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__UnitTailRx_3();

	private _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__UnitTailRx_3()
	{
		pattern = "^(?<num>.*?)\\s*(?<unit>[A-Za-zА-Яа-яёЁ°µ$€£¥₽][A-Za-zА-Яа-яёЁ0-9°/²³]*)$";
		roptions = RegexOptions.None;
		Regex.ValidateMatchTimeout(_003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__Utilities.s_defaultTimeout);
		internalMatchTimeout = _003CRegexGenerator_g_003EFA4AA25468F9F3D45052547E6FA08E3DD2E2CFC40196E348957F4CF4ADFD3FDF9__Utilities.s_defaultTimeout;
		factory = new RunnerFactory();
		CapNames = new Hashtable
		{
			{ "0", 0 },
			{ "num", 1 },
			{ "unit", 2 }
		};
		capslist = new string[3] { "0", "num", "unit" };
		capsize = 3;
	}
}
