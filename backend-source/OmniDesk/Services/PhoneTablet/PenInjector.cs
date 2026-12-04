using System;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Threading;
using OmniDesk.Core;

namespace OmniDesk.Services.PhoneTablet;

internal sealed class PenInjector : IDisposable
{
	public enum Kind
	{
		Hover,
		Down,
		Move,
		Up,
		Leave
	}

	public readonly record struct Sample(Kind Kind, int X, int Y, double Pressure, int TiltX, int TiltY, bool Eraser, bool Barrel, bool Mouse);

	[StructLayout(LayoutKind.Explicit, Size = 152)]
	private struct PointerTypeInfo
	{
		[FieldOffset(0)]
		public uint Type;

		[FieldOffset(8)]
		public uint PointerType;

		[FieldOffset(12)]
		public uint PointerId;

		[FieldOffset(16)]
		public uint FrameId;

		[FieldOffset(20)]
		public uint PointerFlags;

		[FieldOffset(24)]
		public nint SourceDevice;

		[FieldOffset(32)]
		public nint HwndTarget;

		[FieldOffset(40)]
		public int X;

		[FieldOffset(44)]
		public int Y;

		[FieldOffset(48)]
		public int HimetricX;

		[FieldOffset(52)]
		public int HimetricY;

		[FieldOffset(56)]
		public int RawX;

		[FieldOffset(60)]
		public int RawY;

		[FieldOffset(64)]
		public int HimetricRawX;

		[FieldOffset(68)]
		public int HimetricRawY;

		[FieldOffset(72)]
		public uint Time;

		[FieldOffset(76)]
		public uint HistoryCount;

		[FieldOffset(80)]
		public int InputData;

		[FieldOffset(84)]
		public uint KeyStates;

		[FieldOffset(88)]
		public ulong PerformanceCount;

		[FieldOffset(96)]
		public uint ButtonChangeType;

		[FieldOffset(104)]
		public uint PenFlags;

		[FieldOffset(108)]
		public uint PenMask;

		[FieldOffset(112)]
		public uint Pressure;

		[FieldOffset(116)]
		public uint Rotation;

		[FieldOffset(120)]
		public int TiltX;

		[FieldOffset(124)]
		public int TiltY;
	}

	private readonly BlockingCollection<Sample> _queue = new BlockingCollection<Sample>(new ConcurrentQueue<Sample>(), 4096);

	private readonly Thread? _thread;

	private nint _device;

	private volatile string? _penError;

	private bool _penDown;

	private bool _inRange;

	private bool _mouseDown;

	private bool _mouseRight;

	private bool _wasMouse;

	private const uint PT_PEN = 3u;

	private const uint FLAG_NEW = 1u;

	private const uint FLAG_INRANGE = 2u;

	private const uint FLAG_INCONTACT = 4u;

	private const uint FLAG_FIRSTBUTTON = 16u;

	private const uint FLAG_SECONDBUTTON = 32u;

	private const uint FLAG_PRIMARY = 8192u;

	private const uint FLAG_CONFIDENCE = 16384u;

	private const uint FLAG_DOWN = 65536u;

	private const uint FLAG_UPDATE = 131072u;

	private const uint FLAG_UP = 262144u;

	private const uint PEN_BARREL = 1u;

	private const uint PEN_INVERTED = 2u;

	private const uint PEN_ERASER = 4u;

	private const uint MASK_PRESSURE = 1u;

	private const uint MASK_TILT_X = 4u;

	private const uint MASK_TILT_Y = 8u;

	private static readonly bool Full = Environment.GetEnvironmentVariable("OMNI_PEN_STYLE") == "full";

	private Sample _last;

	public bool? PenAvailable { get; private set; }

	public string? PenError => _penError;

	public long Injected { get; private set; }

	public long Failed { get; private set; }

	public int LastWin32 { get; private set; }

	public PenInjector()
	{
		if (!OperatingSystem.IsWindows())
		{
			_queue.CompleteAdding();
			return;
		}
		_thread = new Thread(Loop)
		{
			IsBackground = true,
			Name = "tablet-pen",
			Priority = ThreadPriority.AboveNormal
		};
		_thread.Start();
	}

	public void Post(Sample s)
	{
		if (!_queue.IsAddingCompleted)
		{
			_queue.TryAdd(s);
		}
	}

	private void Loop()
	{
		SetThreadDpiAwarenessContext(-4);
		try
		{
			foreach (Sample s in _queue.GetConsumingEnumerable())
			{
				try
				{
					if (s.Mouse || PenAvailable == false)
					{
						if (_inRange || _penDown)
						{
							PenLeave();
						}
						Mouse(s);
						continue;
					}
					if (_wasMouse)
					{
						MouseRelease();
					}
					if (!Pen(s))
					{
						MouseFrom(s);
					}
				}
				catch (Exception ex)
				{
					Log.Error("Планшет: ввод", ex);
				}
			}
		}
		finally
		{
			try
			{
				if (_penDown || _inRange)
				{
					PenLeave();
				}
				MouseRelease();
			}
			catch
			{
			}
			if (_device != 0)
			{
				DestroySyntheticPointerDevice(_device);
			}
		}
	}

	private bool EnsureDevice()
	{
		if (_device != 0)
		{
			return true;
		}
		if (PenAvailable == false)
		{
			return false;
		}
		try
		{
			_device = CreateSyntheticPointerDevice(3u, 1u, 1u);
			if (_device == 0)
			{
				throw new InvalidOperationException($"код {Marshal.GetLastWin32Error()}");
			}
			PenAvailable = true;
			return true;
		}
		catch (Exception ex) when ((ex is EntryPointNotFoundException || ex is InvalidOperationException || ex is DllNotFoundException) ? true : false)
		{
			PenAvailable = false;
			_penError = "Синтетическое перо недоступно в этой версии Windows — работает режим мыши";
			Log.Error("Планшет: CreateSyntheticPointerDevice", ex);
			return false;
		}
	}

	private bool Pen(Sample s)
	{
		if (!EnsureDevice())
		{
			return false;
		}
		uint change = 0u;
		uint flags;
		switch (s.Kind)
		{
		case Kind.Hover:
			if (_penDown)
			{
				Inject(s, 262146u, Full ? 2u : 0u, 0u);
				_penDown = false;
			}
			flags = (uint)(0x20002 | ((Full && !_inRange) ? 1 : 0));
			_inRange = true;
			break;
		case Kind.Down:
			if (!_inRange)
			{
				Inject(s, 0x20002u | (Full ? 1u : 0u), 0u, 0u);
				_inRange = true;
			}
			if (_penDown)
			{
				flags = 6 | Button(s) | 0x20000;
				break;
			}
			flags = 6 | Button(s) | 0x10000;
			change = (Full ? ((!s.Barrel) ? 1u : 3u) : 0u);
			_penDown = true;
			break;
		case Kind.Move:
			if (_penDown)
			{
				flags = 6 | Button(s) | 0x20000;
				break;
			}
			goto case Kind.Down;
		case Kind.Up:
			if (!_penDown)
			{
				return true;
			}
			flags = 262146u;
			change = (Full ? (s.Barrel ? 4u : 2u) : 0u);
			_penDown = false;
			break;
		default:
			PenLeave();
			return true;
		}
		Kind kind = s.Kind;
		bool flag = (uint)(kind - 1) <= 1u;
		uint pressure = (flag ? ((uint)Math.Clamp(Math.Round(s.Pressure * 1024.0), 1.0, 1024.0)) : 0u);
		if (!Inject(s, flags, change, pressure))
		{
			int err = Marshal.GetLastWin32Error();
			if (err == 5)
			{
				_penError = "Окно запущено от имени администратора — Windows не даёт рисовать в нём. Запустите программу без прав администратора";
				return true;
			}
			Log.Info($"Планшет: InjectSyntheticPointerInput отклонён (код {err}) — переключаюсь на мышь");
			PenAvailable = false;
			_penDown = (_inRange = false);
			_penError = $"Windows отклонила ввод пера (код {err}) — включён режим мыши, без нажима";
			return false;
		}
		_penError = null;
		return true;
	}

	private static uint Button(Sample s)
	{
		if (Full)
		{
			if (!s.Barrel)
			{
				return 16u;
			}
			return 32u;
		}
		return 0u;
	}

	private void PenLeave(Sample? at = null)
	{
		Sample s = at ?? _last;
		if (_penDown)
		{
			Inject(s, 262146u, 2u, 0u);
			_penDown = false;
		}
		if (_inRange)
		{
			Inject(s, 131072u, 0u, 0u);
			_inRange = false;
		}
	}

	private unsafe bool Inject(Sample s, uint flags, uint change, uint pressure)
	{
		_last = s;
		PointerTypeInfo info = new PointerTypeInfo
		{
			Type = 3u
		};
		info.PointerType = 3u;
		info.PointerFlags = flags | 0x2000 | (uint)(Full ? 16384 : 0);
		info.X = s.X;
		info.Y = s.Y;
		info.ButtonChangeType = change;
		info.PenFlags = (s.Barrel ? 1u : 0u) | (uint)(s.Eraser ? (2 | (((flags & 4) != 0) ? 4 : 0)) : 0);
		info.PenMask = 13u;
		info.Pressure = pressure;
		info.TiltX = Math.Clamp(s.TiltX, -90, 90);
		info.TiltY = Math.Clamp(s.TiltY, -90, 90);
		bool ok = InjectSyntheticPointerInput(_device, &info, 1u);
		if (ok)
		{
			Injected++;
			if (Injected == 1)
			{
				Log.Info($"Планшет: перо — первая точка принята Windows ({s.X},{s.Y}, флаги 0x{info.PointerFlags:X})");
			}
		}
		else
		{
			Failed++;
			int err = Marshal.GetLastWin32Error();
			if (err != LastWin32)
			{
				LastWin32 = err;
				Log.Info($"Планшет: перо — Windows отклонила точку ({s.X},{s.Y}, флаги 0x{info.PointerFlags:X}), код {err}");
			}
			Marshal.SetLastPInvokeError(err);
		}
		return ok;
	}

	private void MouseFrom(Sample s)
	{
		Mouse(s with
		{
			Mouse = true
		});
	}

	private void Mouse(Sample s)
	{
		_wasMouse = true;
		if (s.Kind != Kind.Leave)
		{
			SetCursorPos(s.X, s.Y);
		}
		switch (s.Kind)
		{
		case Kind.Down:
			if (!_mouseDown)
			{
				_mouseRight = s.Barrel;
				InputSim.MouseButton(_mouseRight ? "right" : "left", down: true);
				_mouseDown = true;
			}
			break;
		case Kind.Hover:
		case Kind.Up:
		case Kind.Leave:
			if (_mouseDown)
			{
				InputSim.MouseButton(_mouseRight ? "right" : "left", down: false);
				_mouseDown = false;
			}
			break;
		case Kind.Move:
			break;
		}
	}

	private void MouseRelease()
	{
		if (_mouseDown)
		{
			InputSim.MouseButton(_mouseRight ? "right" : "left", down: false);
		}
		_mouseDown = false;
		_wasMouse = false;
	}

	public void Dispose()
	{
		_queue.CompleteAdding();
		_thread?.Join(1000);
	}

	[DllImport("user32.dll", SetLastError = true)]
	private static extern nint CreateSyntheticPointerDevice(uint type, uint maxCount, uint mode);

	[DllImport("user32.dll", SetLastError = true)]
	private unsafe static extern bool InjectSyntheticPointerInput(nint device, PointerTypeInfo* info, uint count);

	[DllImport("user32.dll")]
	private static extern void DestroySyntheticPointerDevice(nint device);

	[DllImport("user32.dll")]
	private static extern bool SetCursorPos(int x, int y);

	[DllImport("user32.dll")]
	private static extern nint SetThreadDpiAwarenessContext(nint context);
}
