using System;
using System.CodeDom.Compiler;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Threading;
using OmniDesk.Core;
using OmniDesk.Linux;

namespace OmniDesk.Services;

public sealed class InputHooks : IDisposable
{
	public delegate bool MouseHandler(int msg, int x, int y, uint data, bool injected);

	public delegate bool KeyHandler(int vk, bool down, bool injected);

	private delegate nint HookProc(int code, nint wParam, nint lParam);

	private struct MsLlHookStruct
	{
		public int X;

		public int Y;

		public uint MouseData;

		public uint Flags;

		public uint Time;

		public nint ExtraInfo;
	}

	private struct KbdLlHookStruct
	{
		public uint VkCode;

		public uint ScanCode;

		public uint Flags;

		public uint Time;

		public nint ExtraInfo;
	}

	private struct Msg
	{
		public nint Hwnd;

		public uint Message;

		public nint WParam;

		public nint LParam;

		public uint Time;

		public int X;

		public int Y;
	}

	public const int WmMouseMove = 512;

	public const int WmLButtonDown = 513;

	public const int WmLButtonUp = 514;

	public const int WmRButtonDown = 516;

	public const int WmRButtonUp = 517;

	public const int WmMButtonDown = 519;

	public const int WmMButtonUp = 520;

	public const int WmMouseWheel = 522;

	public const int WmXButtonDown = 523;

	public const int WmXButtonUp = 524;

	public const int WmMouseHWheel = 526;

	private readonly MouseHandler? _mouse;

	private readonly KeyHandler? _key;

	private HookProc? _mp;

	private HookProc? _kp;

	private uint _threadId;

	private volatile bool _stopPoll;

	public InputHooks(MouseHandler? mouse, KeyHandler? key)
	{
		InputHooks inputHooks = this;
		_mouse = mouse;
		_key = key;
		if (!OperatingSystem.IsWindows())
		{
			if (_mouse != null && LinuxX11.Available)
			{
				Thread thread = new Thread(PollLinux);
				thread.IsBackground = true;
				thread.Name = "input-poll";
				thread.Start();
			}
			return;
		}
		ManualResetEventSlim ready = new ManualResetEventSlim();
		Thread thread2 = new Thread(() =>
		{
			inputHooks._threadId = GetCurrentThreadId();
			nint moduleHandleW = GetModuleHandleW(null);
			nint num = 0;
			nint num2 = 0;
			if (inputHooks._mouse != null)
			{
				inputHooks._mp = inputHooks.MouseProc;
				num = SetWindowsHookExW(14, inputHooks._mp, moduleHandleW, 0u);
			}
			if (inputHooks._key != null)
			{
				inputHooks._kp = inputHooks.KeyProc;
				num2 = SetWindowsHookExW(13, inputHooks._kp, moduleHandleW, 0u);
			}
			if ((inputHooks._mouse != null && num == 0) || (inputHooks._key != null && num2 == 0))
			{
				Log.Error($"Перехват ввода не установлен (ошибка {Marshal.GetLastWin32Error()})");
			}
			ready.Set();
			Msg msg;
			while (GetMessageW(out msg, 0, 0u, 0u) > 0)
			{
			}
			if (num != 0)
			{
				UnhookWindowsHookEx(num);
			}
			if (num2 != 0)
			{
				UnhookWindowsHookEx(num2);
			}
		});
		thread2.IsBackground = true;
		thread2.Name = "input-hooks";
		thread2.Priority = ThreadPriority.Highest;
		thread2.Start();
		ready.Wait(3000);
	}

	public static string ButtonOf(int msg, uint data)
	{
		switch (msg)
		{
		case 513:
		case 514:
			return "left";
		case 516:
		case 517:
			return "right";
		case 519:
		case 520:
			return "middle";
		default:
			return (data >> 16 == 2) ? "x2" : "x1";
		}
	}

	private nint MouseProc(int code, nint wParam, nint lParam)
	{
		if (code >= 0)
		{
			MsLlHookStruct m = Marshal.PtrToStructure<MsLlHookStruct>(lParam);
			bool injected = (m.Flags & 1) != 0 || m.ExtraInfo == InputSim.Tag;
			try
			{
				if (_mouse((int)wParam, m.X, m.Y, m.MouseData, injected))
				{
					return 1;
				}
			}
			catch (Exception ex)
			{
				Log.Error("Перехват мыши", ex);
			}
		}
		return CallNextHookEx(0, code, wParam, lParam);
	}

	private nint KeyProc(int code, nint wParam, nint lParam)
	{
		if (code >= 0)
		{
			KbdLlHookStruct k = Marshal.PtrToStructure<KbdLlHookStruct>(lParam);
			bool injected = (k.Flags & 0x10) != 0 || k.ExtraInfo == InputSim.Tag;
			long num = wParam;
			bool flag = ((num == 256 || num == 260) ? true : false);
			bool down = flag;
			try
			{
				if (_key((int)(k.VkCode & 0xFF), down, injected))
				{
					return 1;
				}
			}
			catch (Exception ex)
			{
				Log.Error("Перехват клавиатуры", ex);
			}
		}
		return CallNextHookEx(0, code, wParam, lParam);
	}

	private void PollLinux()
	{
		(int X, int Y, uint Mask) tuple = LinuxX11.Pointer();
		int px = tuple.X;
		int py = tuple.Y;
		uint pm = tuple.Mask;
		(uint, int, int)[] buttons = new (uint, int, int)[3]
		{
			(256u, 513, 514),
			(1024u, 516, 517),
			(512u, 519, 520)
		};
		while (!_stopPoll)
		{
			Thread.Sleep(10);
			var (x, y, m) = LinuxX11.Pointer();
			try
			{
				if (x != px || y != py)
				{
					_mouse(512, x, y, 0u, injected: false);
				}
				(uint, int, int)[] array = buttons;
				for (int i = 0; i < array.Length; i++)
				{
					var (mask, down, up) = array[i];
					if ((m & mask) != (pm & mask))
					{
						_mouse(((m & mask) != 0) ? down : up, x, y, 0u, injected: false);
					}
				}
			}
			catch (Exception ex)
			{
				Log.Error("Опрос мыши", ex);
			}
			pm = m;
			py = y;
			px = x;
		}
	}

	public void Dispose()
	{
		_stopPoll = true;
		if (_threadId != 0)
		{
			PostThreadMessageW(_threadId, 18u, 0, 0);
		}
		_threadId = 0u;
	}

	[DllImport("user32.dll", SetLastError = true)]
	private static extern nint SetWindowsHookExW(int id, HookProc proc, nint module, uint thread);

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static bool UnhookWindowsHookEx(nint hook)
	{
		int __retVal_native = __PInvoke(hook);
		return __retVal_native != 0;
		[DllImport("user32.dll", EntryPoint = "UnhookWindowsHookEx", ExactSpelling = true)]
		static extern int __PInvoke(nint __hook_native);
	}

	[DllImport("user32.dll", ExactSpelling = true)]
	private static extern nint CallNextHookEx(nint hook, int code, nint wParam, nint lParam);

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	private unsafe static int GetMessageW(out Msg msg, nint hwnd, uint min, uint max)
	{
		msg = default;
		int __retVal;
		fixed (Msg* __msg_native = &msg)
		{
			__retVal = __PInvoke(__msg_native, hwnd, min, max);
		}
		return __retVal;
		[DllImport("user32.dll", EntryPoint = "GetMessageW", ExactSpelling = true)]
		unsafe static extern int __PInvoke(Msg* __msg_native, nint __hwnd_native, uint __min_native, uint __max_native);
	}

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static bool PostThreadMessageW(uint thread, uint msg, nint w, nint l)
	{
		int __retVal_native = __PInvoke(thread, msg, w, l);
		return __retVal_native != 0;
		[DllImport("user32.dll", EntryPoint = "PostThreadMessageW", ExactSpelling = true)]
		static extern int __PInvoke(uint __thread_native, uint __msg_native, nint __w_native, nint __l_native);
	}

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	private unsafe static nint GetModuleHandleW(string? name)
	{
		nint __retVal;
		fixed (char* ptr = &Utf16StringMarshaller.GetPinnableReference(name))
		{
			void* __name_native = ptr;
			__retVal = __PInvoke((ushort*)__name_native);
		}
		return __retVal;
		[DllImport("kernel32.dll", EntryPoint = "GetModuleHandleW", ExactSpelling = true)]
		unsafe static extern nint __PInvoke(ushort* __name_native);
	}

	[DllImport("kernel32.dll", ExactSpelling = true)]
	private static extern uint GetCurrentThreadId();
}
