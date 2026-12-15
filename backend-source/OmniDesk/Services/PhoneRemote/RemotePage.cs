namespace OmniDesk.Services.PhoneRemote;

internal static class RemotePage
{
	public const string Gone = "<!doctype html>\n<html lang=\"ru\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width, initial-scale=1\"><meta name=\"referrer\" content=\"no-referrer\">\n<title>Пульт ПК</title>\n<style>body{margin:0;font:16px/1.5 system-ui,-apple-system,\"Segoe UI\",Roboto,sans-serif;background:#0e1016;color:#eef0f6;display:grid;place-items:center;min-height:100vh;padding:24px;box-sizing:border-box;text-align:center}\n.b{max-width:420px}.i{font-size:46px}p{color:#9aa1b2}</style></head>\n<body><div class=\"b\"><div class=\"i\">\ud83d\udd12</div><h2>Пульт не сопряжён</h2><p>Ссылка устарела или телефон отвязали на компьютере. Откройте на ПК OmniDesk → «Пульт с телефона» и отсканируйте новый QR-код.</p></div></body></html>";

	public static readonly string Html = ReadHtml();

    private static string ReadHtml()
    {
        using var stream = typeof(RemotePage).Assembly.GetManifestResourceStream("OmniSliv.Remote.html")
            ?? throw new System.InvalidOperationException("Не найден интерфейс пульта");
        using var reader = new System.IO.StreamReader(stream);
        return reader.ReadToEnd();
    }
}
