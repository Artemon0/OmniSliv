using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Threading;
using OmniDesk.Core;
using OmniDesk.Linux;

namespace OmniDesk.Services;

public static class InputSim
{
	private struct MouseInput
	{
		public int Dx;

		public int Dy;

		public uint Data;

		public uint Flags;

		public uint Time;

		public nint Extra;
	}

	private struct KeybdInput
	{
		public ushort Vk;

		public ushort Scan;

		public uint Flags;

		public uint Time;

		public nint Extra;
	}

	[StructLayout(LayoutKind.Explicit, Size = 40)]
	private struct Input
	{
		[FieldOffset(0)]
		public uint Type;

		[FieldOffset(8)]
		public MouseInput Mi;

		[FieldOffset(8)]
		public KeybdInput Ki;
	}

	private struct Point
	{
		public int X;

		public int Y;
	}

	public static readonly nint Tag = 219988252;

	private static readonly int[] Modifiers = new int[8] { 160, 161, 162, 163, 164, 165, 91, 92 };

	public static int[] ParseCombo(string text)
	{
		List<int> mods = new List<int>();
		List<int> keys = new List<int>();
		string[] array = text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		int num;
		foreach (string raw in array)
		{
			switch (raw.ToLowerInvariant())
			{
			case "ctrl":
			case "lctrl":
			case "control":
				num = 162;
				break;
			case "rctrl":
				num = 163;
				break;
			case "lalt":
			case "alt":
				num = 164;
				break;
			case "ralt":
			case "altgr":
				num = 165;
				break;
			case "shift":
			case "lshift":
				num = 160;
				break;
			case "rshift":
				num = 161;
				break;
			case "lwin":
			case "win":
				num = 91;
				break;
			case "rwin":
				num = 92;
				break;
			default:
				num = 0;
				break;
			}
			int mod = num;
			if (mod != 0)
			{
				mods.Add(mod);
				continue;
			}
			int vk = HotkeyService.VkOf(raw);
			if (vk == 0)
			{
				throw new ApiException("Неизвестная клавиша: " + raw);
			}
			keys.Add(vk);
		}
		if (mods.Count + keys.Count == 0)
		{
			throw new ApiException("Не задана клавиша");
		}
		List<int> list = mods;
		List<int> list2 = keys;
		num = 0;
		int[] array2 = new int[list.Count + list2.Count];
		Span<int> span = CollectionsMarshal.AsSpan(list);
		span.CopyTo(new Span<int>(array2).Slice(num, span.Length));
		num += span.Length;
		Span<int> span2 = CollectionsMarshal.AsSpan(list2);
		span2.CopyTo(new Span<int>(array2).Slice(num, span2.Length));
		num += span2.Length;
		return array2;
	}

	public static void MouseButton(string button, bool down) => MouseButton(button, down, false);

	internal static void MouseButton(string button, bool down, bool checkResult)
	{
		if (!OperatingSystem.IsWindows())
		{
			LinuxInput.Button(button, down);
			return;
		}
		var (flags, data) = button switch
		{
			"right" => (down ? 8u : 16u, 0u), 
			"middle" => (down ? 32u : 64u, 0u), 
			"x1" => (down ? 128u : 256u, 1u), 
			"x2" => (down ? 128u : 256u, 2u), 
			_ => (down ? 2u : 4u, 0u), 
		};
		Send(new Input
		{
			Type = 0u,
			Mi = new MouseInput
			{
				Flags = flags,
				Data = data,
				Extra = Tag
			}
		}, checkResult);
	}

	public static void Wheel(int delta, bool horizontal)
	{
		if (!OperatingSystem.IsWindows())
		{
			LinuxInput.Wheel(delta, horizontal);
			return;
		}
		Send(new Input
		{
			Type = 0u,
			Mi = new MouseInput
			{
				Flags = (horizontal ? 4096u : 2048u),
				Data = (uint)delta,
				Extra = Tag
			}
		});
	}

	public static void MoveBy(int dx, int dy) => MoveBy(dx, dy, false);

	internal static void MoveBy(int dx, int dy, bool checkResult)
	{
		if (!OperatingSystem.IsWindows())
		{
			LinuxInput.MoveBy(dx, dy);
			return;
		}
		Send(new Input
		{
			Type = 0u,
			Mi = new MouseInput
			{
				Dx = dx,
				Dy = dy,
				Flags = 1u,
				Extra = Tag
			}
		}, checkResult);
	}

	public static void Key(int vk, bool down)
	{
		if (!OperatingSystem.IsWindows())
		{
			LinuxInput.Key(vk, down);
			return;
		}
		uint flags = ((!down) ? 2u : 0u);
		bool flag;
		switch (vk)
		{
		case 33:
		case 34:
		case 35:
		case 36:
		case 37:
		case 38:
		case 39:
		case 40:
		case 41:
		case 42:
		case 43:
		case 44:
		case 45:
		case 46:
		case 91:
		case 92:
		case 93:
		case 111:
		case 144:
		case 163:
		case 165:
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (flag)
		{
			flags |= 1;
		}
		Send(new Input
		{
			Type = 1u,
			Ki = new KeybdInput
			{
				Vk = (ushort)vk,
				Scan = (ushort)MapVirtualKeyW((uint)vk, 0u),
				Flags = flags,
				Extra = Tag
			}
		});
	}

	public static void Char(char ch)
	{
		if (!OperatingSystem.IsWindows())
		{
			LinuxInput.Char(ch);
			return;
		}
		switch (ch)
		{
		case '\n':
			Key(13, down: true);
			Key(13, down: false);
			return;
		case '\r':
			return;
		case '\t':
			Key(9, down: true);
			Key(9, down: false);
			return;
		}
		Send(new Input
		{
			Type = 1u,
			Ki = new KeybdInput
			{
				Scan = ch,
				Flags = 4u,
				Extra = Tag
			}
		});
		Send(new Input
		{
			Type = 1u,
			Ki = new KeybdInput
			{
				Scan = ch,
				Flags = 6u,
				Extra = Tag
			}
		});
	}

	public static void MoveTo(int x, int y)
	{
		if (!OperatingSystem.IsWindows())
		{
			LinuxInput.MoveTo(x, y);
		}
		else
		{
			SetCursorPos(x, y);
		}
	}

	public static (int X, int Y) Cursor()
	{
		if (!OperatingSystem.IsWindows())
		{
			return LinuxInput.Cursor();
		}
		GetCursorPos(out var p);
		return (X: p.X, Y: p.Y);
	}

	public static bool InFailSafeCorner()
	{
		var (x, y) = Cursor();
		if (x >= 0 && x <= 1)
		{
			if (y >= 0)
			{
				return y <= 1;
			}
			return false;
		}
		return false;
	}

	public static int ForegroundPid()
	{
		if (!OperatingSystem.IsWindows())
		{
			if (!LinuxX11.Available)
			{
				return 0;
			}
			return LinuxX11.Active()?.Pid ?? 0;
		}
		nint hwnd = GetForegroundWindow();
		if (hwnd == 0)
		{
			return 0;
		}
		GetWindowThreadProcessId(hwnd, out var pid);
		return (int)pid;
	}

	public static void WaitModifiersUp(CancellationToken ct)
	{
		if (!OperatingSystem.IsWindows())
		{
			Thread.Sleep(150);
			return;
		}
		long until = Environment.TickCount64 + 1500;
		while (Environment.TickCount64 < until && !ct.IsCancellationRequested && Modifiers.Any((int m) => (GetAsyncKeyState(m) & 0x8000) != 0))
		{
			Thread.Sleep(10);
		}
	}

	public static void DpiAware()
	{
		if (OperatingSystem.IsWindows())
		{
			SetThreadDpiAwarenessContext(-4);
		}
	}

	private static void Send(Input input, bool checkResult = false)
	{
		uint sent = SendInput(1u, new Input[1] { input }, Marshal.SizeOf<Input>());
		if (checkResult && sent != 1)
			throw new ApiException("Windows отклонила ввод. Разблокируйте ПК и проверьте управление в обычном окне.");
	}

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	private unsafe static uint SendInput(uint count, [In] Input[] inputs, int size)
	{
		uint __retVal;
		fixed (Input* ptr = &ArrayMarshaller<Input, Input>.ManagedToUnmanagedIn.GetPinnableReference(inputs))
		{
			void* __inputs_native = ptr;
			__retVal = __PInvoke(count, (Input*)__inputs_native, size);
		}
		return __retVal;
		[DllImport("user32.dll", EntryPoint = "SendInput", ExactSpelling = true)]
		unsafe static extern uint __PInvoke(uint __count_native, Input* __inputs_native, int __size_native);
	}

	[DllImport("user32.dll", ExactSpelling = true)]
	private static extern uint MapVirtualKeyW(uint code, uint type);

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static bool SetCursorPos(int x, int y)
	{
		int __retVal_native = __PInvoke(x, y);
		return __retVal_native != 0;
		[DllImport("user32.dll", EntryPoint = "SetCursorPos", ExactSpelling = true)]
		static extern int __PInvoke(int __x_native, int __y_native);
	}

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	[return: MarshalAs(UnmanagedType.Bool)]
	private unsafe static bool GetCursorPos(out Point p)
	{
		p = default;
		int __retVal_native;
		fixed (Point* __p_native = &p)
		{
			__retVal_native = __PInvoke(__p_native);
		}
		return __retVal_native != 0;
		[DllImport("user32.dll", EntryPoint = "GetCursorPos", ExactSpelling = true)]
		unsafe static extern int __PInvoke(Point* __p_native);
	}

	[DllImport("user32.dll", ExactSpelling = true)]
	private static extern short GetAsyncKeyState(int vk);

	[DllImport("user32.dll", ExactSpelling = true)]
	private static extern nint GetForegroundWindow();

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	private unsafe static uint GetWindowThreadProcessId(nint hwnd, out uint pid)
	{
		pid = 0u;
		uint __retVal;
		fixed (uint* __pid_native = &pid)
		{
			__retVal = __PInvoke(hwnd, __pid_native);
		}
		return __retVal;
		[DllImport("user32.dll", EntryPoint = "GetWindowThreadProcessId", ExactSpelling = true)]
		unsafe static extern uint __PInvoke(nint __hwnd_native, uint* __pid_native);
	}

	[DllImport("user32.dll", ExactSpelling = true)]
	private static extern nint SetThreadDpiAwarenessContext(nint context);

	[DllImport("winmm.dll", ExactSpelling = true)]
	internal static extern uint timeBeginPeriod(uint period);

	[DllImport("winmm.dll", ExactSpelling = true)]
	internal static extern uint timeEndPeriod(uint period);
}
