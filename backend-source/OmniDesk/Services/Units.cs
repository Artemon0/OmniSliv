using System;
using System.Collections.Generic;

namespace OmniDesk.Services;

public static class Units
{
	private static readonly Dictionary<string, UnitDef> Exact;

	private static readonly Dictionary<string, UnitDef> Lower;

	private static void Add(string cat, double factor, params string[] names)
	{
		foreach (string n in names)
		{
			UnitDef u = new UnitDef(cat, factor);
			Exact[n] = u;
			Lower.TryAdd(n, u);
		}
	}

	static Units()
	{
		Exact = new Dictionary<string, UnitDef>(StringComparer.Ordinal);
		Lower = new Dictionary<string, UnitDef>(StringComparer.OrdinalIgnoreCase);
		Add("длина", 1.0, "m", "м", "meter", "meters", "метр");
		Add("длина", 1000.0, "km", "км");
		Add("длина", 0.01, "cm", "см");
		Add("длина", 0.001, "mm", "мм");
		Add("длина", 1E-06, "um", "µm", "мкм");
		Add("длина", 1E-09, "nm", "нм");
		Add("длина", 1609.344, "mi", "mile", "miles", "миля", "мили", "миль");
		Add("длина", 0.9144, "yd", "yard", "ярд");
		Add("длина", 0.3048, "ft", "foot", "feet", "фут");
		Add("длина", 0.0254, "in", "inch", "inches", "дюйм");
		Add("длина", 1852.0, "nmi");
		Add("длина", 9460730472580800.0, "ly");
		Add("масса", 1.0, "kg", "кг");
		Add("масса", 0.001, "g", "г", "gram", "грамм");
		Add("масса", 1E-06, "mg", "мг");
		Add("масса", 1000.0, "t", "т", "ton", "тонна");
		Add("масса", 0.45359237, "lb", "lbs", "pound", "фунт");
		Add("масса", 0.028349523125, "oz", "унция");
		Add("масса", 6.35029318, "st");
		Add("масса", 0.0002, "ct", "карат");
		Add("время", 0.001, "ms", "мс");
		Add("время", 1.0, "s", "sec", "secs", "с", "сек");
		Add("время", 60.0, "min", "mins", "мин");
		Add("время", 3600.0, "h", "hr", "hrs", "hour", "hours", "ч", "час");
		Add("время", 86400.0, "d", "day", "days", "дн", "день", "сут");
		Add("время", 604800.0, "wk", "week", "weeks", "нед");
		Add("время", 2629746.0, "mo", "month", "months", "мес");
		Add("время", 31556952.0, "yr", "year", "years", "год", "лет");
		Add("данные", 0.125, "bit", "b", "бит");
		Add("данные", 1.0, "B", "byte", "bytes", "байт");
		Add("данные", 1000.0, "KB", "kb", "кб", "КБ");
		Add("данные", 1000000.0, "MB", "mb", "мб", "МБ");
		Add("данные", 1000000000.0, "GB", "gb", "гб", "ГБ");
		Add("данные", 1000000000000.0, "TB", "tb", "тб", "ТБ");
		Add("данные", 1000000000000000.0, "PB", "pb");
		Add("данные", 1024.0, "KiB", "kib");
		Add("данные", 1048576.0, "MiB", "mib");
		Add("данные", 1073741824.0, "GiB", "gib");
		Add("данные", 1099511627776.0, "TiB", "tib");
		Add("данные", 125.0, "Kb", "kbit");
		Add("данные", 125000.0, "Mb", "mbit", "мбит");
		Add("данные", 125000000.0, "Gb", "gbit", "гбит");
		Add("площадь", 1.0, "m2", "m²", "м2", "м²");
		Add("площадь", 1000000.0, "km2", "km²", "км2", "км²");
		Add("площадь", 0.0001, "cm2", "cm²", "см2");
		Add("площадь", 1E-06, "mm2", "mm²");
		Add("площадь", 10000.0, "ha", "га");
		Add("площадь", 100.0, "ar", "сотка", "соток");
		Add("площадь", 4046.8564224, "acre", "acres");
		Add("площадь", 0.09290304, "ft2", "ft²");
		Add("площадь", 0.00064516, "in2", "in²");
		Add("объём", 1.0, "l", "L", "liter", "litre", "л");
		Add("объём", 0.001, "ml", "mL", "мл", "cm3", "cc");
		Add("объём", 1000.0, "m3", "m³", "м3");
		Add("объём", 3.785411784, "gal", "gallon");
		Add("объём", 0.946352946, "qt");
		Add("объём", 0.473176473, "pt");
		Add("объём", 0.2365882365, "cup");
		Add("объём", 0.0295735295625, "floz");
		Add("объём", 0.01478676478125, "tbsp");
		Add("объём", 0.00492892159375, "tsp");
		Add("скорость", 1.0, "m/s", "mps", "м/с");
		Add("скорость", 5.0 / 18.0, "km/h", "kmh", "kph", "км/ч");
		Add("скорость", 0.44704, "mph");
		Add("скорость", 0.514444, "kn", "knot", "knots", "узел");
		Add("скорость", 0.3048, "ft/s", "fps");
		Add("скорость", 343.0, "mach");
		Add("энергия", 1.0, "J", "j", "Дж");
		Add("энергия", 1000.0, "kJ", "kj", "кДж");
		Add("энергия", 4.184, "cal", "кал");
		Add("энергия", 4184.0, "kcal", "ккал");
		Add("энергия", 3600.0, "Wh", "wh");
		Add("энергия", 3600000.0, "kWh", "kwh", "кВтч");
		Add("энергия", 1.602176634E-19, "eV", "ev");
		Add("энергия", 1055.06, "btu", "BTU");
		Add("мощность", 1.0, "W", "w", "Вт");
		Add("мощность", 1000.0, "kW", "kw", "кВт");
		Add("мощность", 745.7, "hp", "лс");
		Add("давление", 1.0, "Pa", "pa", "Па");
		Add("давление", 1000.0, "kPa", "kpa", "кПа");
		Add("давление", 1000000.0, "MPa", "mpa", "МПа");
		Add("давление", 100000.0, "bar", "бар");
		Add("давление", 101325.0, "atm", "атм");
		Add("давление", 6894.757, "psi");
		Add("давление", 133.322, "mmHg", "mmhg", "torr");
		Add("угол", 1.0, "rad", "рад");
		Add("угол", Math.PI / 180.0, "deg", "°", "град");
		Add("угол", Math.PI / 200.0, "grad", "gon");
		Add("угол", Math.PI * 2.0, "turn", "оборот");
		Add("частота", 1.0, "Hz", "hz", "Гц");
		Add("частота", 1000.0, "kHz", "khz", "кГц");
		Add("частота", 1000000.0, "MHz", "mhz", "МГц");
		Add("частота", 1000000000.0, "GHz", "ghz", "ГГц");
		Temp(new string[6] { "C", "c", "°C", "°c", "celsius", "цельсий" }, (double c) => c + 273.15, (double k) => k - 273.15);
		Temp(new string[6] { "F", "f", "°F", "°f", "fahrenheit", "фаренгейт" }, (double f) => (f - 32.0) * 5.0 / 9.0 + 273.15, (double k) => (k - 273.15) * 9.0 / 5.0 + 32.0);
		Temp(new string[3] { "K", "kelvin", "кельвин" }, (double k) => k, (double k) => k);
		static void Temp(string[] names, Func<double, double> to, Func<double, double> from)
		{
			foreach (string n in names)
			{
				UnitDef u = new UnitDef("температура", 1.0, 0.0, to, from);
				Exact[n] = u;
				Lower.TryAdd(n, u);
			}
		}
	}

	public static UnitDef? Find(string name)
	{
		if (!Exact.TryGetValue(name, out UnitDef u))
		{
			if (!Lower.TryGetValue(name, out u))
			{
				return null;
			}
			return u;
		}
		return u;
	}
}
