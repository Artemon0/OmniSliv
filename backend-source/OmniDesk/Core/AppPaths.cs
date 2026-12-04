using System;
using System.IO;

namespace OmniDesk.Core;

public sealed class AppPaths
{
	public string Data { get; }

	public AppPaths()
	{
		string env = Environment.GetEnvironmentVariable("OMNI_DATA");
		Data = ((!string.IsNullOrWhiteSpace(env)) ? env : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OmniSliv"));
		Directory.CreateDirectory(Data);
	}

	public string Sub(string name)
	{
		string p = Path.Combine(Data, name);
		Directory.CreateDirectory(p);
		return p;
	}
}
