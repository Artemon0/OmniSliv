using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using OmniDesk.Core;

namespace OmniDesk.Services.Audio;

internal sealed class OnnxVoiceFx : Effect, IDisposable
{
	private string _path = "";

	private int _rate = 16000;

	private int _blockMs = 200;

	private float _mix = 1f;

	private float _gain = 1f;

	private volatile InferenceSession? _session;

	private string _inputName = "";

	private int _rank = 2;

	private StreamResampler? _down;

	private StreamResampler? _up;

	private readonly Queue<float> _in = new Queue<float>();

	private readonly Queue<float> _out = new Queue<float>();

	private readonly object _lock = new object();

	private readonly AutoResetEvent _signal = new AutoResetEvent(initialState: false);

	private Thread? _worker;

	private volatile bool _stop;

	private bool _primed;

	private DelayLine _dry = new DelayLine(144000);

	private float[] _tmp = new float[4096];

	public string? Error { get; private set; }

	private int BlockIn => _rate * _blockMs / 1000;

	private int Block48 => 48000 * _blockMs / 1000;

	public override int Latency
	{
		get
		{
			if (_session != null)
			{
				return Block48 * 2;
			}
			return 0;
		}
	}

	public override void Configure(Func<string, double> p, Func<string, string> s)
	{
		_mix = (float)(p("mix") / 100.0);
		_gain = Dsp.DbToLin(p("gain"));
		int rate = (int)Math.Clamp(p("rate"), 8000.0, 48000.0);
		int block = (int)Math.Clamp(p("block"), 50.0, 1000.0);
		string path = s("path");
		if (path == _path && rate == _rate && block == _blockMs)
		{
			return;
		}
		_rate = rate;
		_blockMs = block;
		lock (_lock)
		{
			_down = new StreamResampler(48000, _rate, 1);
			_up = new StreamResampler(_rate, 48000, 1);
			_in.Clear();
			_out.Clear();
			_primed = false;
		}
		if (!(path != _path))
		{
			return;
		}
		_path = path;
		InferenceSession old = _session;
		_session = null;
		old?.Dispose();
		if (!string.IsNullOrWhiteSpace(path))
		{
			Task.Run(() =>
			{
				Load(path);
			});
		}
	}

	private void Load(string path)
	{
		try
		{
			if (!File.Exists(path))
			{
				throw new FileNotFoundException("Файл модели не найден", path);
			}
			SessionOptions opts = new SessionOptions
			{
				GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
				IntraOpNumThreads = Math.Max(1, Environment.ProcessorCount / 2)
			};
			InferenceSession session = new InferenceSession(path, opts);
			KeyValuePair<string, NodeMetadata> input = session.InputMetadata.First();
			_inputName = input.Key;
			_rank = Math.Clamp(input.Value.Dimensions.Length, 1, 3);
			if (path != _path)
			{
				session.Dispose();
				return;
			}
			_session = session;
			Error = null;
			Log.Info($"Голосовая модель загружена: {Path.GetFileName(path)}, вход {_inputName} ранга {_rank}");
			if (_worker == null)
			{
				_worker = new Thread(Work)
				{
					IsBackground = true,
					Name = "voice-model",
					Priority = ThreadPriority.AboveNormal
				};
				_worker.Start();
			}
		}
		catch (Exception ex)
		{
			Error = ex.Message;
			Log.Error("Голосовая модель", ex);
		}
	}

	public override void Process(Span<float> x)
	{
		InferenceSession session = _session;
		if (session == null)
		{
			return;
		}
		if (_tmp.Length < x.Length * 4)
		{
			_tmp = new float[x.Length * 4];
		}
		lock (_lock)
		{
			int n = _down.Process(x, x.Length, _tmp);
			for (int i = 0; i < n; i++)
			{
				_in.Enqueue(_tmp[i]);
			}
			if (!_primed && _out.Count >= Block48 * 3 / 2)
			{
				_primed = true;
			}
			for (int j = 0; j < x.Length; j++)
			{
				_dry.Write(x[j]);
				float wet = ((_primed && _out.Count > 0) ? (_out.Dequeue() * _gain) : 0f);
				if (_primed && _out.Count == 0)
				{
					_primed = false;
				}
				float dry = _dry.Read(Block48 * 2);
				x[j] = dry * (1f - _mix) + wet * _mix;
			}
		}
		if (_in.Count >= BlockIn)
		{
			_signal.Set();
		}
	}

	private void Work()
	{
		float[] block = Array.Empty<float>();
		float[] back = new float[16384];
		while (!_stop)
		{
			_signal.WaitOne(500);
			InferenceSession session = _session;
			if (session == null)
			{
				continue;
			}
			while (true)
			{
				lock (_lock)
				{
					if (_in.Count < BlockIn)
					{
						break;
					}
					if (block.Length != BlockIn)
					{
						block = new float[BlockIn];
					}
					for (int i = 0; i < block.Length; i++)
					{
						block[i] = _in.Dequeue();
					}
					goto IL_00a9;
				}
				IL_00a9:
				float[] result;
				try
				{
					int[] dims = _rank switch
					{
						1 => new int[1] { block.Length }, 
						3 => new int[3] { 1, 1, block.Length }, 
						_ => new int[2] { 1, block.Length }, 
					};
					DenseTensor<float> tensor = new DenseTensor<float>(block, dims);
					using IDisposableReadOnlyCollection<DisposableNamedOnnxValue> res = session.Run(new _003C_003Ez__ReadOnlySingleElementList<NamedOnnxValue>(NamedOnnxValue.CreateFromTensor(_inputName, tensor)));
					result = res.First().AsEnumerable<float>().ToArray();
				}
				catch (Exception ex)
				{
					Error = ex.Message;
					Log.Error("Голосовая модель: инференс", ex);
					_session = null;
					break;
				}
				lock (_lock)
				{
					if (back.Length < result.Length * 8)
					{
						back = new float[result.Length * 8];
					}
					int n = _up.Process(result, result.Length, back);
					for (int j = 0; j < n; j++)
					{
						_out.Enqueue(back[j]);
					}
					while (_out.Count > Block48 * 6)
					{
						_out.Dequeue();
					}
				}
			}
		}
	}

	public void Dispose()
	{
		_stop = true;
		_signal.Set();
		_session?.Dispose();
		_session = null;
	}
}
