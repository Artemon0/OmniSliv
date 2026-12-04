using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using OmniDesk.Core;
using QRCoder;

namespace OmniDesk.Services;

public static class Qr
{
	public static string Svg(string text, string dark = "#000000", string light = "#ffffff", int quiet = 3)
	{
		if (string.IsNullOrEmpty(text))
		{
			throw new ApiException("Пустой текст для QR-кода");
		}
		if (text.Length > 2000)
		{
			throw new ApiException("Слишком длинный текст для QR-кода");
		}
		using QRCodeGenerator gen = new QRCodeGenerator();
		using QRCodeData data = gen.CreateQrCode(text, QRCodeGenerator.ECCLevel.M, forceUtf8: true);
		List<BitArray> m = data.ModuleMatrix;
		int skip = Math.Max(0, 4 - quiet);
		int n = m.Count - skip * 2;
		StringBuilder sb = new StringBuilder();
		for (int y = 0; y < n; y++)
		{
			BitArray row = m[y + skip];
			for (int x = 0; x < n; x++)
			{
				if (row[x + skip])
				{
					int run;
					for (run = 1; x + run < n && row[x + run + skip]; run++)
					{
					}
					StringBuilder stringBuilder = sb;
					StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(8, 4, stringBuilder);
					handler.AppendLiteral("M");
					handler.AppendFormatted(x);
					handler.AppendLiteral(" ");
					handler.AppendFormatted(y);
					handler.AppendLiteral("h");
					handler.AppendFormatted(run);
					handler.AppendLiteral("v1h-");
					handler.AppendFormatted(run);
					handler.AppendLiteral("z");
					stringBuilder.Append(ref handler);
					x += run - 1;
				}
			}
		}
		return $"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 {n} {n}\" shape-rendering=\"crispEdges\"><rect width=\"{n}\" height=\"{n}\" fill=\"{light}\"/><path fill=\"{dark}\" d=\"{sb}\"/></svg>";
	}
}
