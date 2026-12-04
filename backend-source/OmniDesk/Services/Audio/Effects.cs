using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;

namespace OmniDesk.Services.Audio;

public static class Effects
{
	private static readonly string[] OnOff = new string[2] { "выкл", "вкл" };

	public static readonly EffectDef[] Defs = new EffectDef[18]
	{
		new EffectDef("gate", "Шумовой гейт", "door-closed", "Закрывает микрофон, когда вы молчите: не слышно клавиатуры и фона.", new ParamDef[5]
		{
			new ParamDef("threshold", "Порог", -80.0, 0.0, 1.0, -50.0, "дБ"),
			new ParamDef("attack", "Атака", 0.1, 50.0, 0.1, 2.0, "мс"),
			new ParamDef("hold", "Удержание", 0.0, 500.0, 5.0, 120.0, "мс"),
			new ParamDef("release", "Затухание", 5.0, 1000.0, 5.0, 150.0, "мс"),
			new ParamDef("range", "Глубина", -90.0, 0.0, 1.0, -70.0, "дБ")
		}),
		new EffectDef("denoise", "Шумоподавление", "wind", "Убирает постоянный фон: вентилятор, гул, шум улицы (спектральное вычитание).", new ParamDef[2]
		{
			new ParamDef("amount", "Сила", 0.0, 100.0, 1.0, 60.0, "%"),
			new ParamDef("floor", "Остаток шума", -40.0, 0.0, 1.0, -24.0, "дБ")
		}),
		new EffectDef("gain", "Усиление", "volume-2", "Громкость голоса до и после эффектов.", new ParamDef[1]
		{
			new ParamDef("gain", "Усиление", -24.0, 30.0, 0.5, 0.0, "дБ")
		}),
		new EffectDef("eq", "Эквалайзер", "sliders-horizontal", "Срез гула, низ, середина, верх.", new ParamDef[9]
		{
			new ParamDef("hp", "Срез низа", 20.0, 600.0, 1.0, 70.0, "Гц"),
			new ParamDef("lowGain", "Низ", -18.0, 18.0, 0.5, 0.0, "дБ"),
			new ParamDef("lowFreq", "Частота низа", 40.0, 500.0, 1.0, 160.0, "Гц"),
			new ParamDef("midGain", "Середина", -18.0, 18.0, 0.5, 0.0, "дБ"),
			new ParamDef("midFreq", "Частота середины", 200.0, 6000.0, 10.0, 1500.0, "Гц"),
			new ParamDef("midQ", "Ширина (Q)", 0.3, 6.0, 0.1, 1.0),
			new ParamDef("highGain", "Верх", -18.0, 18.0, 0.5, 0.0, "дБ"),
			new ParamDef("highFreq", "Частота верха", 1500.0, 16000.0, 50.0, 6500.0, "Гц"),
			new ParamDef("lp", "Срез верха", 1500.0, 20000.0, 50.0, 20000.0, "Гц")
		}),
		new EffectDef("pitch", "Высота и тембр", "audio-lines", "Высота голоса и форманты независимо: женский/мужской/детский голос без «бурундука».", new ParamDef[5]
		{
			new ParamDef("semitones", "Высота тона", -24.0, 24.0, 0.1, 0.0, "пт"),
			new ParamDef("formant", "Форманты (тембр)", -12.0, 12.0, 0.1, 0.0, "пт"),
			new ParamDef("mode", "Режим", 0.0, 2.0, 1.0, 0.0, "", new string[3] { "голос", "робот", "шёпот" }),
			new ParamDef("mix", "Смесь", 0.0, 100.0, 1.0, 100.0, "%"),
			new ParamDef("quality", "Качество", 0.0, 2.0, 1.0, 1.0, "", new string[3] { "быстро (16 мс)", "баланс (19 мс)", "качество (37 мс)" })
		}),
		new EffectDef("band", "Полоса частот", "radio", "Оставляет только полосу: рация, телефон, старое радио.", new ParamDef[4]
		{
			new ParamDef("low", "Нижняя граница", 50.0, 3000.0, 10.0, 300.0, "Гц"),
			new ParamDef("high", "Верхняя граница", 800.0, 16000.0, 50.0, 3400.0, "Гц"),
			new ParamDef("steep", "Крутизна", 1.0, 4.0, 1.0, 2.0),
			new ParamDef("resonance", "Резонанс", 0.0, 12.0, 0.5, 3.0, "дБ")
		}),
		new EffectDef("ring", "Кольцевая модуляция", "bot", "Металлический «роботизированный» звук.", new ParamDef[2]
		{
			new ParamDef("freq", "Частота", 5.0, 2000.0, 1.0, 70.0, "Гц"),
			new ParamDef("mix", "Смесь", 0.0, 100.0, 1.0, 60.0, "%")
		}),
		new EffectDef("distortion", "Перегруз", "zap", "Перегрузка: от лёгкого «лампового» тепла до мегафона и демона.", new ParamDef[5]
		{
			new ParamDef("drive", "Драйв", 0.0, 40.0, 0.5, 12.0, "дБ"),
			new ParamDef("mode", "Тип", 0.0, 3.0, 1.0, 0.0, "", new string[4] { "мягкий", "жёсткий", "фузз", "ламповый" }),
			new ParamDef("tone", "Тон", 500.0, 16000.0, 50.0, 5000.0, "Гц"),
			new ParamDef("mix", "Смесь", 0.0, 100.0, 1.0, 100.0, "%"),
			new ParamDef("output", "Выход", -30.0, 6.0, 0.5, -6.0, "дБ")
		}),
		new EffectDef("crush", "Биткрашер", "binary", "Цифровая грязь: меньше бит и частоты — ретро, рации, роботы.", new ParamDef[3]
		{
			new ParamDef("bits", "Бит", 2.0, 16.0, 1.0, 8.0),
			new ParamDef("rate", "Частота", 1000.0, 48000.0, 100.0, 12000.0, "Гц"),
			new ParamDef("mix", "Смесь", 0.0, 100.0, 1.0, 100.0, "%")
		}),
		new EffectDef("chorus", "Хорус", "users", "Несколько голосов в унисон — «пришелец», «хор», объём.", new ParamDef[5]
		{
			new ParamDef("rate", "Скорость", 0.05, 5.0, 0.05, 0.8, "Гц"),
			new ParamDef("depth", "Глубина", 0.5, 10.0, 0.1, 3.0, "мс"),
			new ParamDef("delay", "Задержка", 5.0, 30.0, 0.5, 12.0, "мс"),
			new ParamDef("voices", "Голосов", 1.0, 4.0, 1.0, 2.0),
			new ParamDef("mix", "Смесь", 0.0, 100.0, 1.0, 50.0, "%")
		}),
		new EffectDef("flanger", "Флэнжер", "waves-horizontal", "Реактивный «шум самолёта» и космос.", new ParamDef[4]
		{
			new ParamDef("rate", "Скорость", 0.05, 5.0, 0.05, 0.25, "Гц"),
			new ParamDef("depth", "Глубина", 0.1, 6.0, 0.1, 2.0, "мс"),
			new ParamDef("feedback", "Обратная связь", -95.0, 95.0, 1.0, 55.0, "%"),
			new ParamDef("mix", "Смесь", 0.0, 100.0, 1.0, 50.0, "%")
		}),
		new EffectDef("tremolo", "Тремоло", "activity", "Пульсация громкости — дрожащий голос, призрак.", new ParamDef[2]
		{
			new ParamDef("rate", "Скорость", 0.5, 20.0, 0.1, 6.0, "Гц"),
			new ParamDef("depth", "Глубина", 0.0, 100.0, 1.0, 50.0, "%")
		}),
		new EffectDef("echo", "Эхо", "repeat", "Повторы голоса: горы, стадион, громкоговоритель.", new ParamDef[4]
		{
			new ParamDef("time", "Время", 20.0, 1500.0, 5.0, 280.0, "мс"),
			new ParamDef("feedback", "Повторы", 0.0, 95.0, 1.0, 35.0, "%"),
			new ParamDef("tone", "Тон повторов", 500.0, 16000.0, 50.0, 5000.0, "Гц"),
			new ParamDef("mix", "Смесь", 0.0, 100.0, 1.0, 30.0, "%")
		}),
		new EffectDef("reverb", "Реверберация", "church", "Комната, зал, пещера, собор.", new ParamDef[5]
		{
			new ParamDef("size", "Размер", 0.0, 100.0, 1.0, 60.0, "%"),
			new ParamDef("damp", "Глухость", 0.0, 100.0, 1.0, 40.0, "%"),
			new ParamDef("predelay", "Предзадержка", 0.0, 200.0, 1.0, 15.0, "мс"),
			new ParamDef("wet", "Эффект", 0.0, 100.0, 1.0, 30.0, "%"),
			new ParamDef("dry", "Голос", 0.0, 100.0, 1.0, 100.0, "%")
		}),
		new EffectDef("noise", "Помехи", "tv", "Шипение эфира и треск — для рации и старого радио.", new ParamDef[3]
		{
			new ParamDef("level", "Уровень", -80.0, -10.0, 1.0, -48.0, "дБ"),
			new ParamDef("color", "Тип", 0.0, 2.0, 1.0, 0.0, "", new string[3] { "шипение", "розовый", "треск" }),
			new ParamDef("gated", "Только когда говорите", 0.0, 1.0, 1.0, 1.0, "", OnOff)
		}),
		new EffectDef("compressor", "Компрессор", "gauge", "Выравнивает громкость: тихое громче, крики тише.", new ParamDef[6]
		{
			new ParamDef("threshold", "Порог", -60.0, 0.0, 0.5, -22.0, "дБ"),
			new ParamDef("ratio", "Степень", 1.0, 20.0, 0.1, 3.5),
			new ParamDef("attack", "Атака", 0.1, 100.0, 0.1, 5.0, "мс"),
			new ParamDef("release", "Восстановление", 10.0, 1000.0, 5.0, 120.0, "мс"),
			new ParamDef("knee", "Мягкость", 0.0, 12.0, 0.5, 6.0, "дБ"),
			new ParamDef("makeup", "Компенсация", 0.0, 24.0, 0.5, 6.0, "дБ")
		}),
		new EffectDef("limiter", "Лимитер", "shield", "Не даёт голосу перегрузить микрофон собеседника.", new ParamDef[2]
		{
			new ParamDef("ceiling", "Потолок", -12.0, 0.0, 0.1, -1.0, "дБ"),
			new ParamDef("release", "Восстановление", 10.0, 500.0, 5.0, 60.0, "мс")
		}),
		new EffectDef("model", "Голосовая модель (ONNX)", "brain", "Подключаемая нейромодель: аудио → аудио (экспорт RVC/своей модели в ONNX). См. README.", new ParamDef[5]
		{
			new ParamDef("path", "Файл .onnx", 0.0, 0.0, 0.0, 0.0, "", null, Text: true),
			new ParamDef("rate", "Частота модели", 8000.0, 48000.0, 1000.0, 16000.0, "Гц"),
			new ParamDef("block", "Блок", 50.0, 1000.0, 10.0, 200.0, "мс"),
			new ParamDef("mix", "Смесь", 0.0, 100.0, 1.0, 100.0, "%"),
			new ParamDef("gain", "Выход", -24.0, 24.0, 0.5, 0.0, "дБ")
		})
	};

	public static readonly Dictionary<string, EffectDef> ByType = Defs.ToDictionary((EffectDef d) => d.Type);

	public static Effect? Create(string type)
	{
		return type switch
		{
			"gate" => (Effect?)new GateFx(), 
			"denoise" => new DenoiseFx(), 
			"gain" => new GainFx(), 
			"eq" => new EqFx(), 
			"pitch" => new PitchFx(), 
			"band" => new BandFx(), 
			"ring" => new RingFx(), 
			"distortion" => new DistortionFx(), 
			"crush" => new CrushFx(), 
			"chorus" => new ChorusFx(), 
			"flanger" => new FlangerFx(), 
			"tremolo" => new TremoloFx(), 
			"echo" => new EchoFx(), 
			"reverb" => new ReverbFx(), 
			"noise" => new NoiseFx(), 
			"compressor" => new CompressorFx(), 
			"limiter" => new LimiterFx(), 
			"model" => new OnnxVoiceFx(), 
			_ => null, 
		};
	}

	public static (Func<string, double> Num, Func<string, string> Str) Reader(ChainItem item)
	{
		EffectDef def = ByType.GetValueOrDefault(item.Type);
		return (Num: Num, Str: Str);
		double Num(string k)
		{
			if (item.Params[k] is JsonValue v)
			{
				if (v.TryGetValue<double>(out var d))
				{
					return d;
				}
				if (v.TryGetValue<string>(out string s) && double.TryParse(s, CultureInfo.InvariantCulture, out d))
				{
					return d;
				}
				if (v.TryGetValue<bool>(out var b))
				{
					return b ? 1 : 0;
				}
			}
			return (def?.Params.FirstOrDefault((ParamDef p) => p.Key == k)?.Def).GetValueOrDefault();
		}
		string Str(string k)
		{
			if (!(item.Params[k] is JsonValue v) || !v.TryGetValue<string>(out string s))
			{
				return "";
			}
			return s;
		}
	}
}
