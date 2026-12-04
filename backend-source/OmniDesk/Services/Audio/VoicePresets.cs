using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;

namespace OmniDesk.Services.Audio;

public static class VoicePresets
{
	public static readonly VoicePreset[] All = new VoicePreset[53]
	{
		P("clean", "Без эффектов", "Базовые", "mic", "Чистый голос (только «Чистка голоса», если включена)."),
		P("female", "Девушка", "Базовые", "user-round", "Мужской голос → женский: тон выше, форманты чуть выше — без «бурундука».", Pitch(5.0, 2.6), Fx("eq", ("hp", 120.0), ("lowGain", -2.0), ("highGain", 2.5), ("highFreq", 6000.0))),
		P("male", "Парень", "Базовые", "user", "Женский голос → мужской: ниже и «шире».", Pitch(-5.0, -2.4), Fx("eq", ("lowGain", 3.0), ("lowFreq", 140.0), ("highGain", -1.0))),
		P("child", "Ребёнок", "Базовые", "baby", "Высокий голос с маленьким «ртом».", Pitch(7.0, 4.2), Fx("eq", ("hp", 160.0), ("highGain", 2.0))),
		P("anime", "Аниме-тян", "Базовые", "sparkles", "Звонкий и милый голос персонажа из аниме.", Pitch(8.0, 5.8), Fx("eq", ("hp", 180.0), ("midGain", 2.0), ("midFreq", 2500.0), ("highGain", 4.0), ("highFreq", 7000.0)), Fx("compressor", ("threshold", -22.0), ("ratio", 4.0), ("makeup", 5.0)), Reverb(20.0, 12.0, 40.0, 5.0)),
		P("deep", "Низкий бас", "Базовые", "arrow-down-to-line", "Глубокий голос диктора без искажений.", Pitch(-3.0, -1.2), Fx("eq", ("lowGain", 4.0), ("lowFreq", 120.0), ("midGain", -2.0), ("midFreq", 450.0)), Fx("compressor", ("threshold", -24.0), ("ratio", 3.0), ("makeup", 5.0))),
		P("announcer", "Радиоведущий", "Базовые", "radio-tower", "Плотный «эфирный» голос: тёплый низ, яркий верх, ровная громкость.", Pitch(-1.0, -0.5), Fx("eq", ("hp", 60.0), ("lowGain", 4.0), ("lowFreq", 110.0), ("midGain", -2.5), ("midFreq", 400.0), ("highGain", 3.5), ("highFreq", 7000.0)), Fx("compressor", ("threshold", -28.0), ("ratio", 5.0), ("attack", 3.0), ("release", 100.0), ("makeup", 9.0))),
		P("old", "Старик", "Базовые", "glasses", "Дрожащий, чуть хриплый голос.", Pitch(-2.0, -1.0), Fx("tremolo", ("rate", 6.5), ("depth", 22.0)), Fx("eq", ("hp", 160.0), ("midGain", 3.0), ("midFreq", 2200.0)), Fx("distortion", ("drive", 4.0), ("mode", 3.0), ("mix", 25.0), ("output", -2.0))),
		P("whisper", "Шёпот", "Базовые", "message-circle", "Без голосовых связок — только дыхание.", Pitch(0.0, 0.0, 100.0, 2), Fx("eq", ("hp", 300.0), ("highGain", 5.0), ("highFreq", 4000.0)), Fx("gain", ("gain", 4.0))),
		P("chipmunk", "Бурундук", "Смешные", "squirrel", "Ускоренная плёнка: тон и форманты вверх на октаву.", Pitch(12.0, 12.0)),
		P("cartoon", "Мультяшка", "Смешные", "rabbit", "Звонкий мультяшный голос.", Pitch(9.0, 5.5), Fx("compressor", ("threshold", -20.0), ("ratio", 3.0), ("makeup", 4.0))),
		P("goblin", "Гоблин", "Смешные", "footprints", "Скрипучий вредный ворчун с хрипом.", Pitch(4.0, 3.2), Fx("distortion", ("drive", 16.0), ("mode", 3.0), ("mix", 45.0), ("tone", 4200.0), ("output", -4.0)), Fx("tremolo", ("rate", 8.5), ("depth", 28.0)), Fx("eq", ("hp", 200.0), ("midGain", 4.0), ("midFreq", 1800.0))),
		P("gnome", "Гном", "Смешные", "pickaxe", "Маленький ворчун: невысокий тон, крошечный «рот».", Pitch(3.0, 7.0), Fx("distortion", ("drive", 5.0), ("mode", 3.0), ("mix", 25.0), ("output", -2.0))),
		P("helium", "Гелий", "Смешные", "party-popper", "Как вдохнул гелий: тон почти тот же, форманты взлетают.", Pitch(1.0, 9.0)),
		P("drunk", "Заплетающийся язык", "Смешные", "wine", "Неустойчивый качающийся голос с плавающим тремоло.", Pitch(-1.0, -0.8), Fx("tremolo", ("rate", 2.2), ("depth", 55.0)), Fx("chorus", ("rate", 0.8), ("depth", 4.5), ("voices", 2.0), ("mix", 40.0)), Fx("flanger", ("rate", 0.18), ("depth", 3.0), ("feedback", 35.0), ("mix", 30.0))),
		P("slowmo", "Замедленная плёнка", "Смешные", "snail", "Тон и форманты вниз — «тормозящая» запись.", Pitch(-8.0, -8.0)),
		P("demon", "Демон", "Монстры", "flame", "Низкий рык из преисподней.", Pitch(-8.0, -5.0), Fx("distortion", ("drive", 12.0), ("mode", 3.0), ("mix", 40.0), ("tone", 3500.0), ("output", -4.0)), Fx("eq", ("lowGain", 4.0), ("lowFreq", 110.0)), Reverb(80.0, 22.0, 30.0, 20.0)),
		P("vader", "Шлем ситха", "Монстры", "shield-alert", "Тяжёлое дыхание в шлеме, глухой бас и резонанс брони.", Pitch(-7.0, -4.5), Fx("band", ("low", 120.0), ("high", 3800.0), ("steep", 2.0), ("resonance", 5.0)), Fx("distortion", ("drive", 8.0), ("mode", 1.0), ("mix", 35.0), ("output", -3.0)), Fx("flanger", ("rate", 0.15), ("depth", 1.2), ("feedback", 60.0), ("mix", 30.0)), Reverb(40.0, 15.0, 60.0, 10.0)),
		P("monster", "Монстр", "Монстры", "skull", "Огромное чудовище: на октаву ниже, с хрипом.", Pitch(-12.0, -7.0), Fx("distortion", ("drive", 16.0), ("mode", 2.0), ("mix", 45.0), ("tone", 2500.0), ("output", -6.0)), Reverb(70.0, 18.0)),
		P("giant", "Великан", "Монстры", "mountain", "Огромный, но без хрипа: голос «сверху».", Pitch(-9.0, -6.0), Fx("eq", ("lowGain", 3.0)), Reverb(85.0, 25.0, 30.0, 35.0)),
		P("orc", "Орк", "Монстры", "swords", "Грубый воин: ниже, с рычащим перегрузом.", Pitch(-4.0, -3.0), Fx("distortion", ("drive", 14.0), ("mode", 3.0), ("mix", 50.0), ("tone", 4000.0), ("output", -5.0)), Fx("eq", ("lowGain", 3.0), ("midGain", 2.0), ("midFreq", 900.0))),
		P("villain", "Тёмный лорд", "Монстры", "crown", "Зловещий голос злодея в зале.", Pitch(-5.0, -3.0), Fx("compressor", ("threshold", -26.0), ("ratio", 4.0), ("makeup", 6.0)), Reverb(75.0, 28.0, 35.0, 30.0)),
		P("vampire", "Вампир", "Монстры", "moon", "Аристократичный, бархатный низкий голос из древнего замка.", Pitch(-3.0, -1.8), Fx("eq", ("lowGain", 4.0), ("lowFreq", 100.0), ("highGain", -2.0)), Fx("compressor", ("threshold", -26.0), ("ratio", 4.0), ("makeup", 6.0)), Reverb(88.0, 38.0, 25.0, 30.0), Fx("echo", ("time", 320.0), ("feedback", 25.0), ("mix", 18.0), ("tone", 2800.0))),
		P("ghost", "Призрак", "Монстры", "ghost", "Шёпот из пустоты с дрожью и эхом.", Pitch(2.0, 3.0, 65.0, 2), Fx("tremolo", ("rate", 4.5), ("depth", 35.0)), Fx("echo", ("time", 360.0), ("feedback", 40.0), ("mix", 30.0), ("tone", 3000.0)), Reverb(95.0, 45.0, 20.0, 40.0)),
		P("zombie", "Зомби", "Монстры", "biohazard", "Сиплый хрип мертвеца.", Pitch(-3.0, -2.0, 70.0, 2), Fx("distortion", ("drive", 18.0), ("mode", 2.0), ("mix", 50.0), ("tone", 2500.0), ("output", -6.0)), Fx("tremolo", ("rate", 3.0), ("depth", 25.0))),
		P("robot", "Робот", "Роботы и ИИ", "bot", "Классический монотонный робот.", Pitch(0.0, 0.0, 100.0, 1, 0), Fx("ring", ("freq", 55.0), ("mix", 35.0)), Fx("flanger", ("rate", 0.1), ("depth", 0.6), ("feedback", 70.0), ("mix", 30.0))),
		P("vocoder", "Кибер-вокодер", "Роботы и ИИ", "cpu", "Синтезаторный электронный вокал будущего.", Pitch(0.0, 0.0, 100.0, 1), Fx("chorus", ("rate", 2.2), ("depth", 6.0), ("voices", 4.0), ("mix", 60.0)), Fx("ring", ("freq", 110.0), ("mix", 40.0)), Fx("flanger", ("rate", 0.3), ("depth", 1.5), ("feedback", 55.0), ("mix", 35.0)), Reverb(45.0, 20.0, 30.0)),
		P("droid", "Дроид", "Роботы и ИИ", "cpu", "Металлический голос с кольцевой модуляцией.", Fx("ring", ("freq", 320.0), ("mix", 70.0)), Fx("flanger", ("rate", 0.08), ("depth", 0.4), ("feedback", 85.0), ("mix", 40.0)), Fx("eq", ("hp", 200.0))),
		P("cyborg", "Киборг", "Роботы и ИИ", "scan-face", "Человек с электроникой внутри: голос + цифровая грязь.", Pitch(-1.0, -1.0), Fx("crush", ("bits", 9.0), ("rate", 16000.0), ("mix", 45.0)), Fx("chorus", ("rate", 0.3), ("depth", 1.5), ("voices", 2.0), ("mix", 35.0)), Fx("flanger", ("rate", 0.2), ("depth", 0.5), ("feedback", 60.0), ("mix", 25.0))),
		P("ai", "Нейросеть", "Роботы и ИИ", "sparkles", "Гладкий синтетический голос ассистента.", Pitch(1.0, 0.5), Fx("chorus", ("rate", 0.2), ("depth", 1.0), ("voices", 2.0), ("mix", 30.0)), Fx("eq", ("highGain", 3.0), ("highFreq", 8000.0)), Reverb(25.0, 12.0, 60.0, 5.0)),
		P("retro", "8-бит", "Роботы и ИИ", "gamepad-2", "Голос из старой приставки.", Pitch(3.0, 2.0), Fx("crush", ("bits", 5.0), ("rate", 8000.0), ("mix", 85.0)), Fx("band", ("low", 200.0), ("high", 5000.0), ("steep", 2.0), ("resonance", 0.0))),
		P("alien", "Пришелец", "Фантастика", "orbit", "Неземной голос: выше, хором и с модуляцией.", Pitch(4.0, 6.0), Fx("chorus", ("rate", 1.2), ("depth", 5.0), ("voices", 3.0), ("mix", 50.0)), Fx("ring", ("freq", 30.0), ("mix", 30.0)), Fx("flanger", ("rate", 0.3), ("depth", 2.0), ("feedback", 50.0), ("mix", 30.0))),
		P("god", "Голос с небес", "Фантастика", "sun", "Могущественный голос с многоголосным эхом и огромным пространством.", Pitch(-4.0, -2.5), Fx("chorus", ("rate", 0.3), ("depth", 3.0), ("voices", 3.0), ("mix", 40.0)), Fx("echo", ("time", 260.0), ("feedback", 35.0), ("mix", 25.0), ("tone", 6000.0)), Reverb(95.0, 40.0, 15.0, 35.0), Fx("eq", ("lowGain", 5.0), ("lowFreq", 90.0), ("highGain", 3.0), ("highFreq", 8000.0))),
		P("astronaut", "Космонавт", "Фантастика", "rocket", "Связь с орбитой: узкая полоса и шипение эфира.", Fx("band", ("low", 350.0), ("high", 3200.0), ("steep", 3.0), ("resonance", 4.0)), Fx("distortion", ("drive", 8.0), ("mode", 1.0), ("mix", 40.0), ("output", -4.0)), Fx("noise", ("level", -50.0), ("color", 0.0), ("gated", 1.0)), Reverb(20.0, 10.0, 70.0, 2.0)),
		P("angel", "Ангел", "Фантастика", "feather", "Светлый голос в соборе, с хором.", Pitch(3.0, 2.0), Fx("chorus", ("rate", 0.4), ("depth", 4.0), ("voices", 3.0), ("mix", 45.0)), Reverb(100.0, 45.0, 15.0, 45.0)),
		P("underwater", "Под водой", "Фантастика", "fish", "Глухо, с бульканьем.", Fx("eq", ("lp", 900.0), ("lowGain", 4.0)), Fx("flanger", ("rate", 0.6), ("depth", 3.0), ("feedback", 40.0), ("mix", 45.0)), Fx("chorus", ("rate", 2.0), ("depth", 4.0), ("voices", 2.0), ("mix", 40.0)), Reverb(50.0, 30.0, 80.0, 10.0)),
		P("elf", "Эльф", "Фантастика", "leaf", "Лёгкий высокий голос с волшебным эхом.", Pitch(3.0, 3.5), Fx("echo", ("time", 220.0), ("feedback", 25.0), ("mix", 18.0), ("tone", 7000.0)), Reverb(60.0, 25.0, 30.0, 20.0)),
		P("anonymous", "Анонимус", "Эфир", "user-x", "Загадочный модулированный голос хакера с лёгким эхом.", Pitch(-4.0, -2.5), Fx("flanger", ("rate", 0.4), ("depth", 1.8), ("feedback", 40.0), ("mix", 35.0)), Fx("echo", ("time", 120.0), ("feedback", 25.0), ("mix", 20.0), ("tone", 4000.0)), Fx("eq", ("hp", 150.0), ("highGain", -3.0))),
		P("witness", "Свидетель из ТВ", "Эфир", "eye-off", "Голос свидетеля с изменением тона до полной неузнаваемости.", Pitch(-6.0, -4.0), Fx("ring", ("freq", 45.0), ("mix", 25.0)), Fx("band", ("low", 250.0), ("high", 3000.0), ("steep", 3.0)), Fx("distortion", ("drive", 6.0), ("mode", 0.0), ("mix", 30.0), ("output", -2.0))),
		P("radio", "Рация", "Эфир", "radio", "Портативная рация: узко, с перегрузом и шипением.", Fx("band", ("low", 450.0), ("high", 2700.0), ("steep", 3.0), ("resonance", 6.0)), Fx("distortion", ("drive", 18.0), ("mode", 1.0), ("mix", 70.0), ("tone", 3000.0), ("output", -6.0)), Fx("noise", ("level", -44.0), ("color", 0.0), ("gated", 1.0)), Fx("compressor", ("threshold", -20.0), ("ratio", 6.0), ("makeup", 6.0))),
		P("tank", "Танковая связь", "Эфир", "shield", "Ларингофон и радиосвязь сквозь рёв мотора и броню.", Fx("band", ("low", 500.0), ("high", 2200.0), ("steep", 4.0), ("resonance", 8.0)), Fx("distortion", ("drive", 24.0), ("mode", 2.0), ("mix", 75.0), ("tone", 2500.0), ("output", -8.0)), Fx("noise", ("level", -42.0), ("color", 1.0), ("gated", 1.0)), Fx("compressor", ("threshold", -18.0), ("ratio", 8.0), ("makeup", 8.0))),
		P("phone", "Телефон", "Эфир", "phone", "Звонок по старой линии.", Fx("band", ("low", 300.0), ("high", 3400.0), ("steep", 3.0), ("resonance", 3.0)), Fx("crush", ("bits", 12.0), ("rate", 8000.0), ("mix", 60.0)), Fx("distortion", ("drive", 6.0), ("mode", 0.0), ("mix", 40.0), ("output", -3.0))),
		P("megaphone", "Мегафон", "Эфир", "megaphone", "Громкоговоритель на площади.", Fx("band", ("low", 550.0), ("high", 4500.0), ("steep", 2.0), ("resonance", 8.0)), Fx("distortion", ("drive", 22.0), ("mode", 2.0), ("mix", 70.0), ("tone", 4500.0), ("output", -8.0)), Fx("echo", ("time", 95.0), ("feedback", 20.0), ("mix", 14.0), ("tone", 4000.0))),
		P("vinyl", "Старый патефон", "Эфир", "disc", "Антикварная граммофонная пластинка: срез, шорох и теплота.", Fx("band", ("low", 400.0), ("high", 3600.0), ("steep", 3.0), ("resonance", 2.0)), Fx("distortion", ("drive", 14.0), ("mode", 3.0), ("mix", 60.0), ("output", -4.0)), Fx("noise", ("level", -38.0), ("color", 2.0), ("gated", 0.0)), Fx("tremolo", ("rate", 1.8), ("depth", 15.0))),
		P("oldradio", "Старое радио", "Эфир", "radio-receiver", "Ламповый приёмник 40-х: треск и узкий звук.", Fx("band", ("low", 250.0), ("high", 4200.0), ("steep", 2.0), ("resonance", 2.0)), Fx("distortion", ("drive", 10.0), ("mode", 3.0), ("mix", 50.0), ("output", -4.0)), Fx("noise", ("level", -42.0), ("color", 2.0), ("gated", 0.0))),
		P("pilot", "Пилот", "Эфир", "plane", "Голос из кабины: связь и гул.", Fx("band", ("low", 400.0), ("high", 3000.0), ("steep", 2.0), ("resonance", 5.0)), Fx("distortion", ("drive", 12.0), ("mode", 1.0), ("mix", 50.0), ("output", -5.0)), Fx("noise", ("level", -50.0), ("color", 1.0), ("gated", 0.0)), Fx("compressor", ("threshold", -22.0), ("ratio", 5.0), ("makeup", 6.0))),
		P("room", "Комната", "Пространство", "house", "Небольшая жилая комната.", Reverb(30.0, 18.0, 50.0, 5.0)),
		P("bathroom", "Ванная", "Пространство", "bath", "Кафель и звонкие отражения.", Reverb(35.0, 35.0, 5.0, 2.0)),
		P("hall", "Концертный зал", "Пространство", "theater", "Большой зал с мягким хвостом.", Reverb(78.0, 32.0, 35.0, 25.0)),
		P("cave", "Пещера", "Пространство", "mountain-snow", "Каменные своды и далёкое эхо.", Reverb(95.0, 42.0, 20.0, 30.0), Fx("echo", ("time", 420.0), ("feedback", 30.0), ("mix", 22.0), ("tone", 3500.0))),
		P("cathedral", "Собор", "Пространство", "church", "Огромное пространство с долгим хвостом.", Reverb(100.0, 50.0, 10.0, 45.0)),
		P("canyon", "Эхо в горах", "Пространство", "mountain", "Чёткие повторы, затухающие вдали.", Fx("echo", ("time", 480.0), ("feedback", 45.0), ("mix", 38.0), ("tone", 3000.0)), Reverb(40.0, 12.0, 50.0, 10.0)),
		P("stadium", "Стадион", "Пространство", "trophy", "Объявление на стадионе.", Fx("band", ("low", 300.0), ("high", 6000.0), ("steep", 1.0), ("resonance", 4.0)), Fx("echo", ("time", 180.0), ("feedback", 35.0), ("mix", 25.0), ("tone", 4000.0)), Reverb(90.0, 35.0, 30.0, 50.0))
	};

	private static ChainItem Fx(string type, params (string Key, double Value)[] p)
	{
		JsonObject o = new JsonObject();
		for (int i = 0; i < p.Length; i++)
		{
			(string Key, double Value) tuple = p[i];
			string k = tuple.Key;
			double v = tuple.Value;
			o[k] = v;
		}
		return new ChainItem
		{
			Type = type,
			Params = o
		};
	}

	private static VoicePreset P(string id, string name, string cat, string icon, string hint, params ChainItem[] chain)
	{
		return new VoicePreset
		{
			Id = id,
			Name = name,
			Category = cat,
			Icon = icon,
			Hint = hint,
			Builtin = true,
			Chain = chain.ToList()
		};
	}

	private static ChainItem Pitch(double st, double formant, double mix = 100.0, int mode = 0, int quality = 1)
	{
		return Fx("pitch", ("semitones", st), ("formant", formant), ("mix", mix), ("mode", mode), ("quality", quality));
	}

	private static ChainItem Reverb(double size, double wet, double damp = 40.0, double pre = 15.0, double dry = 100.0)
	{
		return Fx("reverb", ("size", size), ("wet", wet), ("damp", damp), ("predelay", pre), ("dry", dry));
	}

	public static List<ChainItem> Cleanup(VoiceConfig c)
	{
		List<ChainItem> list = new List<ChainItem>();
		if (Math.Abs(c.InputGain) > 0.05)
		{
			list.Add(Fx("gain", ("gain", c.InputGain)));
		}
		if (c.Hpf)
		{
			list.Add(Fx("eq", ("hp", 80.0)));
		}
		if (c.Denoise)
		{
			list.Add(Fx("denoise", ("amount", c.DenoiseAmount), ("floor", -26.0)));
		}
		if (c.Gate)
		{
			list.Add(Fx("gate", ("threshold", c.GateThreshold), ("release", 180.0), ("hold", 150.0)));
		}
		if (c.Compressor)
		{
			list.Add(Fx("compressor", ("threshold", -24.0), ("ratio", 3.0), ("makeup", 5.0)));
		}
		return list;
	}

	public static List<ChainItem> Final(VoiceConfig c)
	{
		int num = 2;
		List<ChainItem> list = new List<ChainItem>(num);
		CollectionsMarshal.SetCount(list, num);
		Span<ChainItem> span = CollectionsMarshal.AsSpan(list);
		int num2 = 0;
		span[num2] = Fx("gain", ("gain", c.OutputGain));
		num2++;
		span[num2] = Fx("limiter", ("ceiling", -1.0), ("release", 60.0));
		return list;
	}
}
