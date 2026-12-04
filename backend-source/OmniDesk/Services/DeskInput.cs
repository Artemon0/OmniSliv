using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class DeskInput(EventHub hub) : IHostedService
{
	private delegate nint HookProc(int code, nint wParam, nint lParam);

	private delegate bool EnumProc(nint hwnd, nint lParam);

	private struct Pt
	{
		public int X;

		public int Y;
	}

	private struct Rect
	{
		public int Left;

		public int Top;

		public int Right;

		public int Bottom;
	}

	private struct MsLlHookStruct
	{
		public Pt Pt;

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

	private static readonly bool AcceptInjected = Environment.GetEnvironmentVariable("OMNI_DESK_INJECTED") == "1";

	private readonly object _gate = new object();

	private nint[] _wins = Array.Empty<nint>();

	private Rect[] _icons = Array.Empty<Rect>();

	private bool _iconsKnown;

	private nint _captured;

	private nint _hover;

	private long _lastMove;

	private Thread? _thread;

	private uint _threadId;

	private HookProc? _proc;

	private Timer? _iconTimer;

	private const int WhMouseLl = 14;

	private const int GwlExStyle = -20;

	private const int DwmwaCloaked = 14;

	private const int GaRoot = 2;

	private const long WsExTransparent = 32L;

	private const long WsExLayered = 524288L;

	private const long WsExNoRedirectionBitmap = 2097152L;

	private const uint WmQuit = 18u;

	private const uint WmMouseMove = 512u;

	private const uint WmLButtonDown = 513u;

	private const uint WmLButtonUp = 514u;

	private const uint WmRButtonDown = 516u;

	private const uint WmRButtonUp = 517u;

	private const uint WmMButtonDown = 519u;

	private const uint WmMButtonUp = 520u;

	private const uint WmMouseWheel = 522u;

	private const uint LlmhfInjected = 1u;

	private const uint LvmGetItemCount = 4100u;

	private const uint LvmGetItemRect = 4110u;

	private const uint SmtoAbortIfHung = 2u;

	private const uint ProcessVmOperation = 8u;

	private const uint ProcessVmRead = 16u;

	private const uint ProcessVmWrite = 32u;

	private const uint MemCommit = 4096u;

	private const uint MemReserve = 8192u;

	private const uint MemRelease = 32768u;

	private const uint PageReadWrite = 4u;

	private static readonly nint PerMonitorAwareV2 = -4;

	public Task StartAsync(CancellationToken ct)
	{
		return Task.CompletedTask;
	}

	public Task StopAsync(CancellationToken ct)
	{
		SetWindows(Array.Empty<long>());
		return Task.CompletedTask;
	}

	public object SetWindows(long[] hwnds)
	{
		lock (_gate)
		{
			_wins = (from h in hwnds
				select (nint)h into h
				where IsWindow(h)
				select h).ToArray();
			if (_wins.Length != 0 && _thread == null)
			{
				Start();
			}
			else if (_wins.Length == 0 && _thread != null)
			{
				Stop();
			}
		}
		return new
		{
			ok = true,
			hook = (_wins.Length != 0)
		};
	}

	private void Start()
	{
		ManualResetEventSlim ready = new ManualResetEventSlim();
		_thread = new Thread(() =>
		{
			SetThreadDpiAwarenessContext(PerMonitorAwareV2);
			_threadId = GetCurrentThreadId();
			_proc = Proc;
			nint num = SetWindowsHookExW(14, _proc, GetModuleHandleW(null), 0u);
			if (num == 0)
			{
				Log.Error($"Перехват мыши для виджетов не установлен (ошибка {Marshal.GetLastWin32Error()})");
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
			Name = "desk-input",
			Priority = ThreadPriority.Highest
		};
		_thread.Start();
		ready.Wait(2000);
		_iconTimer = new Timer((object? _) =>
		{
			RefreshIcons();
		}, null, 0, 2000);
	}

	private void Stop()
	{
		_iconTimer?.Dispose();
		_iconTimer = null;
		if (_threadId != 0)
		{
			PostThreadMessageW(_threadId, 18u, 0, 0);
		}
		_thread = null;
		_threadId = 0u;
		_captured = 0;
	}

	private nint Proc(int code, nint wParam, nint lParam)
	{
		if (code < 0)
		{
			return CallNextHookEx(0, code, wParam, lParam);
		}
		uint msg = (uint)wParam;
		MsLlHookStruct info = Marshal.PtrToStructure<MsLlHookStruct>(lParam);
		if ((info.Flags & 1) != 0 && !AcceptInjected)
		{
			return CallNextHookEx(0, code, wParam, lParam);
		}
		try
		{
			(string, string) tuple;
			switch (msg)
			{
			case 512u:
				Move(info.Pt);
				return CallNextHookEx(0, code, wParam, lParam);
			case 513u:
				tuple = ("down", "left");
				break;
			case 514u:
				tuple = ("up", "left");
				break;
			case 516u:
				tuple = ("down", "right");
				break;
			case 517u:
				tuple = ("up", "right");
				break;
			case 519u:
				tuple = ("down", "middle");
				break;
			case 520u:
				tuple = ("up", "middle");
				break;
			case 522u:
				tuple = ("wheel", "");
				break;
			default:
				tuple = ("", "");
				break;
			}
			var (kind, button) = tuple;
			if (kind == "")
			{
				return CallNextHookEx(0, code, wParam, lParam);
			}
			nint target = ((_captured != 0) ? _captured : Hit(info.Pt));
			if (target == 0)
			{
				return CallNextHookEx(0, code, wParam, lParam);
			}
			if (kind == "down")
			{
				_captured = target;
			}
			else if (kind == "up")
			{
				_captured = 0;
			}
			_hover = target;
			int delta = ((kind == "wheel") ? ((short)(info.MouseData >> 16)) : 0);
			hub.Publish("desk.mouse", new
			{
				hwnd = (long)target,
				kind = kind,
				button = button,
				x = info.Pt.X,
				y = info.Pt.Y,
				delta = delta
			});
			return 1;
		}
		catch
		{
			return CallNextHookEx(0, code, wParam, lParam);
		}
	}

	private void Move(Pt p)
	{
		long now = Environment.TickCount64;
		if (_captured != 0)
		{
			if (now - _lastMove >= 8)
			{
				_lastMove = now;
				hub.Publish("desk.mouse", new
				{
					hwnd = (long)_captured,
					kind = "move",
					button = "",
					x = p.X,
					y = p.Y,
					delta = 0
				});
			}
			return;
		}
		nint win = Under(p);
		if (win == 0 || now - _lastMove >= 8)
		{
			if (win != 0 && !DesktopAt(p, win))
			{
				win = 0;
			}
			if (_hover != 0 && _hover != win)
			{
				hub.Publish("desk.mouse", new
				{
					hwnd = (long)_hover,
					kind = "leave",
					button = "",
					x = p.X,
					y = p.Y,
					delta = 0
				});
			}
			_hover = win;
			if (win != 0)
			{
				_lastMove = now;
				hub.Publish("desk.mouse", new
				{
					hwnd = (long)win,
					kind = "move",
					button = "",
					x = p.X,
					y = p.Y,
					delta = 0
				});
			}
		}
	}

	private nint Under(Pt p)
	{
		nint[] wins = _wins;
		foreach (nint w in wins)
		{
			if (IsWindowVisible(w) && GetWindowRect(w, out var r) && p.X >= r.Left && p.X < r.Right && p.Y >= r.Top && p.Y < r.Bottom)
			{
				return w;
			}
		}
		return 0;
	}

	private nint Hit(Pt p)
	{
		nint win = Under(p);
		if (win == 0 || !_iconsKnown || !DesktopAt(p, win))
		{
			return 0;
		}
		Rect[] icons = _icons;
		for (int i = 0; i < icons.Length; i++)
		{
			Rect r = icons[i];
			if (p.X >= r.Left && p.X < r.Right && p.Y >= r.Top && p.Y < r.Bottom)
			{
				return 0;
			}
		}
		return win;
	}

	private static bool DesktopAt(Pt p, nint self)
	{
		bool result = false;
		nint picked = -1;
		EnumWindows((nint h, nint _) =>
		{
			if (!IsWindowVisible(h) || IsIconic(h) || !GetWindowRect(h, out var rect))
			{
				return true;
			}
			if (p.X < rect.Left || p.X >= rect.Right || p.Y < rect.Top || p.Y >= rect.Bottom)
			{
				return true;
			}
			long windowLongPtrW = GetWindowLongPtrW(h, -20);
			if ((windowLongPtrW & 0x20) != 0L)
			{
				return true;
			}
			if (DwmGetWindowAttribute(h, 14, out var value, 4) == 0 && value != 0)
			{
				return true;
			}
			string text = ClassOf(h);
			bool flag = ((text == "XamlExplorerHostIslandWindow" || text == "Windows.UI.Core.CoreWindow") ? true : false);
			if (flag && (windowLongPtrW & 0x200000) != 0L)
			{
				return true;
			}
			if ((windowLongPtrW & 0x80000) != 0L && h != self)
			{
				if (picked == -1)
				{
					picked = GetAncestor(WindowFromPoint(p), 2);
				}
				if (picked != h)
				{
					return true;
				}
			}
			bool flag2 = h == self;
			bool flag3 = flag2;
			if (!flag3)
			{
				flag = ((text == "Progman" || text == "WorkerW") ? true : false);
				flag3 = flag;
			}
			result = flag3;
			return false;
		}, 0);
		return result;
	}

	private static string ClassOf(nint hwnd)
	{
		char[] buf = new char[64];
		int n = GetClassNameW(hwnd, buf, buf.Length);
		return new string(buf, 0, Math.Max(0, n));
	}

	private void RefreshIcons()
	{
		nint prev = SetThreadDpiAwarenessContext(PerMonitorAwareV2);
		nint proc = 0;
		nint mem = 0;
		try
		{
			nint lv = DesktopListView();
			if (lv == 0)
			{
				_icons = Array.Empty<Rect>();
				_iconsKnown = true;
				return;
			}
			if (!IsWindowVisible(lv))
			{
				_icons = Array.Empty<Rect>();
				_iconsKnown = true;
				return;
			}
			GetWindowThreadProcessId(lv, out var pid);
			proc = OpenProcess(56u, inherit: false, pid);
			if (proc == 0)
			{
				_iconsKnown = false;
				return;
			}
			mem = VirtualAllocEx(proc, 0, 64, 12288u, 4u);
			if (mem == 0)
			{
				_iconsKnown = false;
				return;
			}
			if (SendMessageTimeoutW(lv, 4100u, 0, 0, 2u, 200u, out var cnt) == 0)
			{
				_iconsKnown = false;
				return;
			}
			int count = Math.Min((int)cnt, 1000);
			List<Rect> list = new List<Rect>(count);
			byte[] buf = new byte[16];
			for (int i = 0; i < count; i++)
			{
				Array.Clear(buf);
				if (!WriteProcessMemory(proc, mem, buf, 16, out var written))
				{
					break;
				}
				if (SendMessageTimeoutW(lv, 4110u, i, mem, 2u, 200u, out var ok) != 0 && ok != 0)
				{
					if (!ReadProcessMemory(proc, mem, buf, 16, out written))
					{
						break;
					}
					Rect r = MemoryMarshal.Read<Rect>(buf);
					Pt[] pts = new Pt[2]
					{
						new Pt
						{
							X = r.Left,
							Y = r.Top
						},
						new Pt
						{
							X = r.Right,
							Y = r.Bottom
						}
					};
					MapWindowPoints(lv, 0, pts, 2);
					list.Add(new Rect
					{
						Left = pts[0].X,
						Top = pts[0].Y,
						Right = pts[1].X,
						Bottom = pts[1].Y
					});
				}
			}
			_icons = list.ToArray();
			_iconsKnown = true;
		}
		catch (Exception ex)
		{
			_iconsKnown = false;
			Log.Info("Значки рабочего стола не прочитаны: " + ex.Message);
		}
		finally
		{
			if (mem != 0)
			{
				VirtualFreeEx(proc, mem, 0, 32768u);
			}
			if (proc != 0)
			{
				CloseHandle(proc);
			}
			SetThreadDpiAwarenessContext(prev);
		}
	}

	private static nint DesktopListView()
	{
		nint progman = FindWindowW("Progman", null);
		nint dv = ((progman == 0) ? 0 : FindWindowExW(progman, 0, "SHELLDLL_DefView", null));
		if (dv == 0)
		{
			nint found = 0;
			EnumWindows((nint h, nint _) =>
			{
				nint num = FindWindowExW(h, 0, "SHELLDLL_DefView", null);
				if (num == 0)
				{
					return true;
				}
				found = num;
				return false;
			}, 0);
			dv = found;
		}
		if (dv != 0)
		{
			return FindWindowExW(dv, 0, "SysListView32", null);
		}
		return 0;
	}

	[DllImport("user32.dll", SetLastError = true)]
	private static extern nint SetWindowsHookExW(int id, HookProc proc, nint module, uint thread);

	[DllImport("user32.dll")]
	private static extern bool EnumWindows(EnumProc proc, nint lParam);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern int GetClassNameW(nint hwnd, char[] buf, int max);

	[DllImport("user32.dll")]
	private static extern int MapWindowPoints(nint from, nint to, [In][Out] Pt[] pts, int count);

	[DllImport("kernel32.dll")]
	private static extern bool WriteProcessMemory(nint proc, nint addr, byte[] buf, nint size, out nint written);

	[DllImport("kernel32.dll")]
	private static extern bool ReadProcessMemory(nint proc, nint addr, byte[] buf, nint size, out nint read);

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

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static bool IsWindow(nint hwnd)
	{
		int __retVal_native = __PInvoke(hwnd);
		return __retVal_native != 0;
		[DllImport("user32.dll", EntryPoint = "IsWindow", ExactSpelling = true)]
		static extern int __PInvoke(nint __hwnd_native);
	}

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static bool IsWindowVisible(nint hwnd)
	{
		int __retVal_native = __PInvoke(hwnd);
		return __retVal_native != 0;
		[DllImport("user32.dll", EntryPoint = "IsWindowVisible", ExactSpelling = true)]
		static extern int __PInvoke(nint __hwnd_native);
	}

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	[return: MarshalAs(UnmanagedType.Bool)]
	private unsafe static bool GetWindowRect(nint hwnd, out Rect rect)
	{
		rect = default;
		int __retVal_native;
		fixed (Rect* __rect_native = &rect)
		{
			__retVal_native = __PInvoke(hwnd, __rect_native);
		}
		return __retVal_native != 0;
		[DllImport("user32.dll", EntryPoint = "GetWindowRect", ExactSpelling = true)]
		unsafe static extern int __PInvoke(nint __hwnd_native, Rect* __rect_native);
	}

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static bool IsIconic(nint hwnd)
	{
		int __retVal_native = __PInvoke(hwnd);
		return __retVal_native != 0;
		[DllImport("user32.dll", EntryPoint = "IsIconic", ExactSpelling = true)]
		static extern int __PInvoke(nint __hwnd_native);
	}

	[DllImport("user32.dll", ExactSpelling = true)]
	private static extern nint WindowFromPoint(Pt p);

	[DllImport("user32.dll", ExactSpelling = true)]
	private static extern nint GetAncestor(nint hwnd, int flags);

	[DllImport("user32.dll", ExactSpelling = true)]
	private static extern long GetWindowLongPtrW(nint hwnd, int index);

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	private unsafe static int DwmGetWindowAttribute(nint hwnd, int attr, out int value, int size)
	{
		value = 0;
		int __retVal;
		fixed (int* __value_native = &value)
		{
			__retVal = __PInvoke(hwnd, attr, __value_native, size);
		}
		return __retVal;
		[DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute", ExactSpelling = true)]
		unsafe static extern int __PInvoke(nint __hwnd_native, int __attr_native, int* __value_native, int __size_native);
	}

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	private unsafe static nint FindWindowW(string? cls, string? title)
	{
		nint __retVal;
		fixed (char* ptr = &Utf16StringMarshaller.GetPinnableReference(title))
		{
			void* __title_native = ptr;
			fixed (char* ptr2 = &Utf16StringMarshaller.GetPinnableReference(cls))
			{
				void* __cls_native = ptr2;
				__retVal = __PInvoke((ushort*)__cls_native, (ushort*)__title_native);
			}
		}
		return __retVal;
		[DllImport("user32.dll", EntryPoint = "FindWindowW", ExactSpelling = true)]
		unsafe static extern nint __PInvoke(ushort* __cls_native, ushort* __title_native);
	}

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	private unsafe static nint FindWindowExW(nint parent, nint after, string? cls, string? title)
	{
		nint __retVal;
		fixed (char* ptr = &Utf16StringMarshaller.GetPinnableReference(title))
		{
			void* __title_native = ptr;
			fixed (char* ptr2 = &Utf16StringMarshaller.GetPinnableReference(cls))
			{
				void* __cls_native = ptr2;
				__retVal = __PInvoke(parent, after, (ushort*)__cls_native, (ushort*)__title_native);
			}
		}
		return __retVal;
		[DllImport("user32.dll", EntryPoint = "FindWindowExW", ExactSpelling = true)]
		unsafe static extern nint __PInvoke(nint __parent_native, nint __after_native, ushort* __cls_native, ushort* __title_native);
	}

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	private unsafe static nint SendMessageTimeoutW(nint hwnd, uint msg, nint w, nint l, uint flags, uint timeout, out nint result)
	{
		result = 0;
		nint __retVal;
		fixed (nint* __result_native = &result)
		{
			__retVal = __PInvoke(hwnd, msg, w, l, flags, timeout, __result_native);
		}
		return __retVal;
		[DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW", ExactSpelling = true)]
		unsafe static extern nint __PInvoke(nint __hwnd_native, uint __msg_native, nint __w_native, nint __l_native, uint __flags_native, uint __timeout_native, nint* __result_native);
	}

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

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	private static nint OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint pid)
	{
		int __inherit_native = (inherit ? 1 : 0);
		return __PInvoke(access, __inherit_native, pid);
		[DllImport("kernel32.dll", EntryPoint = "OpenProcess", ExactSpelling = true)]
		static extern nint __PInvoke(uint __access_native, int __inherit_native, uint __pid_native);
	}

	[DllImport("kernel32.dll", ExactSpelling = true)]
	private static extern nint VirtualAllocEx(nint proc, nint addr, nint size, uint type, uint protect);

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static bool VirtualFreeEx(nint proc, nint addr, nint size, uint type)
	{
		int __retVal_native = __PInvoke(proc, addr, size, type);
		return __retVal_native != 0;
		[DllImport("kernel32.dll", EntryPoint = "VirtualFreeEx", ExactSpelling = true)]
		static extern int __PInvoke(nint __proc_native, nint __addr_native, nint __size_native, uint __type_native);
	}

	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.13.11305")]
	[SkipLocalsInit]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static bool CloseHandle(nint h)
	{
		int __retVal_native = __PInvoke(h);
		return __retVal_native != 0;
		[DllImport("kernel32.dll", EntryPoint = "CloseHandle", ExactSpelling = true)]
		static extern int __PInvoke(nint __h_native);
	}
}
