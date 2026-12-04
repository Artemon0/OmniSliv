using System;
using System.CodeDom.Compiler;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Threading;
using OmniDesk.Core;

namespace OmniDesk.Services.Recorder;

public sealed class ClickHook(EventHub hub) : IDisposable
{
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

	private Thread? _thread;

	private uint _threadId;

	private HookProc? _proc;

	private volatile bool _cursor;

	private long _lastMove;

	public bool Active => _thread != null;

	public void Set(bool clicks, bool cursor)
	{
		_cursor = cursor;
		if ((clicks | cursor) && _thread == null)
		{
			Start();
		}
		else if (!clicks && !cursor && _thread != null)
		{
			Stop();
		}
	}

	private void Start()
	{
		ManualResetEventSlim ready = new ManualResetEventSlim();
		_thread = new Thread(() =>
		{
			SetThreadDpiAwarenessContext(-4);
			_threadId = GetCurrentThreadId();
			_proc = Proc;
			nint num = SetWindowsHookExW(14, _proc, GetModuleHandleW(null), 0u);
			if (num == 0)
			{
				Log.Error($"Запись экрана: перехват мыши не установлен ({Marshal.GetLastWin32Error()})");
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
		})
		{
			IsBackground = true,
			Name = "rec-clicks"
		};
		_thread.Start();
		ready.Wait(2000);
	}

	private void Stop()
	{
		if (_threadId != 0)
		{
			PostThreadMessageW(_threadId, 18u, 0, 0);
		}
		_thread = null;
		_threadId = 0u;
	}

	private nint Proc(int code, nint w, nint l)
	{
		if (code >= 0)
		{
			uint msg = (uint)w;
			MsLlHookStruct data = Marshal.PtrToStructure<MsLlHookStruct>(l);
			string b = msg switch
			{
				513u => "left", 
				516u => "right", 
				519u => "middle", 
				_ => null, 
			};
			if (b != null)
			{
				ThreadPool.QueueUserWorkItem((object? _) =>
				{
					hub.Publish("recorder.click", new
					{
						x = data.X,
						y = data.Y,
						b = b
					});
				});
			}
			else if (msg == 512 && _cursor && Environment.TickCount64 - _lastMove >= 16)
			{
				_lastMove = Environment.TickCount64;
				ThreadPool.QueueUserWorkItem((object? _) =>
				{
					hub.Publish("recorder.cursor", new
					{
						x = data.X,
						y = data.Y
					});
				});
			}
		}
		return CallNextHookEx(0, code, w, l);
	}

	public void Dispose()
	{
		Stop();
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

	[DllImport("user32.dll", ExactSpelling = true)]
	private static extern nint SetThreadDpiAwarenessContext(nint ctx);

	[DllImport("kernel32.dll", ExactSpelling = true)]
	private static extern uint GetCurrentThreadId();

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
}
