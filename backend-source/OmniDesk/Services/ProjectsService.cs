using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using OmniDesk.Core;

namespace OmniDesk.Services;

public sealed class ProjectsService(DocStore store, ProcessRunner runner)
{
	private List<IdeInfo>? _ides;

	public object Detect(string path)
	{
		path = FileSystemService.CheckPath(path);
		if (!Directory.Exists(path))
		{
			throw new ApiException("Папка не найдена", 404);
		}
		List<string> types = new List<string>();
		List<ProjectCommand> cmds = new List<ProjectCommand>();
		if (Has("package.json"))
		{
			string pm;
			if (Has("pnpm-lock.yaml"))
			{
				pm = "pnpm";
			}
			else if (Has("yarn.lock"))
			{
				pm = "yarn";
			}
			else
			{
				pm = ((Has("bun.lockb") || Has("bun.lock")) ? "bun" : "npm");
			}
			try
			{
				JsonNode pkg = JsonNode.Parse(File.ReadAllText(Path.Combine(path, "package.json")));
				HashSet<string> deps = new HashSet<string>();
				string[] array = new string[2] { "dependencies", "devDependencies" };
				string key;
				JsonNode value;
				foreach (string k in array)
				{
					if (!(pkg[k] is JsonObject o))
					{
						continue;
					}
					foreach (KeyValuePair<string, JsonNode> item2 in o)
					{
						item2.Deconstruct(out key, out value);
						string name = key;
						deps.Add(name);
					}
				}
				List<string> list = types;
				string item;
				if (deps.Contains("next"))
				{
					item = "Next.js";
				}
				else if (deps.Contains("electron"))
				{
					item = "Electron";
				}
				else if (deps.Contains("@angular/core"))
				{
					item = "Angular";
				}
				else if (deps.Contains("vue"))
				{
					item = "Vue";
				}
				else if (deps.Contains("svelte"))
				{
					item = "Svelte";
				}
				else if (deps.Contains("react"))
				{
					item = "React";
				}
				else
				{
					item = (deps.Contains("vite") ? "Vite" : "Node.js");
				}
				list.Add(item);
				cmds.Add(new ProjectCommand("install", pm + " install"));
				if (pkg["scripts"] is JsonObject scripts)
				{
					foreach (KeyValuePair<string, JsonNode> item3 in scripts)
					{
						item3.Deconstruct(out key, out value);
						string name2 = key;
						cmds.Add(new ProjectCommand(name2, pm + " run " + (Os.IsLinux ? "'" + name2.Replace("'", "'\\''") + "'" : name2)));
					}
				}
			}
			catch
			{
				types.Add("Node.js");
			}
		}
		if (Has("deno.json") || Has("deno.jsonc"))
		{
			types.Add("Deno");
			cmds.Add(new ProjectCommand("dev", "deno task dev"));
		}
		if (Has("Cargo.toml"))
		{
			types.Add("Rust");
			cmds.AddRange(new _003C_003Ez__ReadOnlyArray<ProjectCommand>(new ProjectCommand[5]
			{
				new ProjectCommand("run", "cargo run"),
				new ProjectCommand("build", "cargo build --release"),
				new ProjectCommand("test", "cargo test"),
				new ProjectCommand("check", "cargo check"),
				new ProjectCommand("clippy", "cargo clippy")
			}));
		}
		if (Any("*.sln") || Any("*.slnx") || Any("*.csproj") || Any("*.fsproj"))
		{
			types.Add(".NET");
			if (Any("*.csproj") || Any("*.fsproj"))
			{
				cmds.AddRange(new _003C_003Ez__ReadOnlyArray<ProjectCommand>(new ProjectCommand[2]
				{
					new ProjectCommand("run", "dotnet run"),
					new ProjectCommand("watch", "dotnet watch run")
				}));
			}
			cmds.AddRange(new _003C_003Ez__ReadOnlyArray<ProjectCommand>(new ProjectCommand[3]
			{
				new ProjectCommand("build", "dotnet build"),
				new ProjectCommand("test", "dotnet test"),
				new ProjectCommand("restore", "dotnet restore")
			}));
		}
		if (Has("pom.xml"))
		{
			types.Add("Java (Maven)");
			string mvn = Os.IsLinux ? (Has("mvnw") ? "./mvnw" : "mvn") : (Has("mvnw.cmd") ? "mvnw.cmd" : "mvn");
			cmds.AddRange(new _003C_003Ez__ReadOnlyArray<ProjectCommand>(new ProjectCommand[3]
			{
				new ProjectCommand("compile", mvn + " compile"),
				new ProjectCommand("package", mvn + " package"),
				new ProjectCommand("test", mvn + " test")
			}));
			if (File.ReadAllText(Path.Combine(path, "pom.xml")).Contains("spring-boot"))
			{
				cmds.Add(new ProjectCommand("spring-boot", mvn + " spring-boot:run"));
			}
		}
		if (Has("build.gradle") || Has("build.gradle.kts"))
		{
			types.Add(Has("build.gradle.kts") ? "Kotlin/Java (Gradle)" : "Java (Gradle)");
			string g = Os.IsLinux ? (Has("gradlew") ? "./gradlew" : "gradle") : (Has("gradlew.bat") ? "gradlew.bat" : "gradle");
			cmds.AddRange(new _003C_003Ez__ReadOnlyArray<ProjectCommand>(new ProjectCommand[3]
			{
				new ProjectCommand("build", g + " build"),
				new ProjectCommand("run", g + " run"),
				new ProjectCommand("test", g + " test")
			}));
		}
		if (Has("go.mod"))
		{
			types.Add("Go");
			cmds.AddRange(new _003C_003Ez__ReadOnlyArray<ProjectCommand>(new ProjectCommand[3]
			{
				new ProjectCommand("run", "go run ."),
				new ProjectCommand("build", "go build ./..."),
				new ProjectCommand("test", "go test ./...")
			}));
		}
		if (Has("pyproject.toml") || Has("requirements.txt") || Any("*.py"))
		{
			types.Add("Python");
			string py = Os.IsLinux ? (Has(".venv/bin/python") ? ".venv/bin/python" : "python3") : (Directory.Exists(Path.Combine(path, ".venv")) ? ".venv\\Scripts\\python.exe" : "python");
			if (Has("manage.py"))
			{
				cmds.Add(new ProjectCommand("runserver", py + " manage.py runserver"));
			}
			string[] array2 = new string[4] { "main.py", "app.py", "run.py", "bot.py" };
			foreach (string entry in array2)
			{
				if (Has(entry))
				{
					cmds.Add(new ProjectCommand(Path.GetFileNameWithoutExtension(entry), py + " " + entry));
				}
			}
			if (Has("requirements.txt"))
			{
				cmds.Add(new ProjectCommand("pip install", py + " -m pip install -r requirements.txt"));
			}
			cmds.Add(new ProjectCommand("pytest", py + " -m pytest"));
		}
		if (Has("CMakeLists.txt"))
		{
			types.Add("C/C++ (CMake)");
			cmds.AddRange(new _003C_003Ez__ReadOnlyArray<ProjectCommand>(new ProjectCommand[2]
			{
				new ProjectCommand("configure", "cmake -B build"),
				new ProjectCommand("build", "cmake --build build")
			}));
		}
		if (Has("Makefile"))
		{
			types.Add("Make");
			cmds.Add(new ProjectCommand("make", "make"));
		}
		if (Has("pubspec.yaml"))
		{
			types.Add("Flutter");
			cmds.AddRange(new _003C_003Ez__ReadOnlyArray<ProjectCommand>(new ProjectCommand[2]
			{
				new ProjectCommand("run", "flutter run"),
				new ProjectCommand("pub get", "flutter pub get")
			}));
		}
		if (Has("docker-compose.yml") || Has("docker-compose.yaml") || Has("compose.yaml") || Has("compose.yml"))
		{
			types.Add("Docker");
			cmds.AddRange(new _003C_003Ez__ReadOnlyArray<ProjectCommand>(new ProjectCommand[2]
			{
				new ProjectCommand("compose up", "docker compose up"),
				new ProjectCommand("compose down", "docker compose down")
			}));
		}
		if (types.Count == 0 && Has("index.html"))
		{
			types.Add("Static site");
			cmds.Add(new ProjectCommand("serve", "npx serve ."));
		}
		if (types.Count == 0)
		{
			types.Add("Папка");
		}
		return new
		{
			name = Path.GetFileName(Path.TrimEndingDirectorySeparator(path)),
			path = path,
			type = types[0],
			types = types,
			commands = cmds.DistinctBy((ProjectCommand c) => c.Name).ToList(),
			git = Directory.Exists(Path.Combine(path, ".git"))
		};
		bool Any(string pattern)
		{
			return Directory.EnumerateFiles(path, pattern).Any();
		}
		bool Has(string f)
		{
			return File.Exists(Path.Combine(path, f));
		}
	}

	public List<IdeInfo> Ides(bool refresh = false)
	{
		if (_ides != null && !refresh)
		{
			return _ides;
		}
		List<IdeInfo> list = new List<IdeInfo>();
		if (Os.IsLinux)
		{
			foreach (var (id, label, program) in Linux.LinuxDesktop.Editors)
			{
				var exe = Linux.LinuxDesktop.FindProgram(program);
				if (exe != null) Try(id, label, exe);
			}
			return _ides = list;
		}
		string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
		string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
		string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
		Try("vscode", "VS Code", new string[2]
		{
			Path.Combine(local, "Programs\\Microsoft VS Code\\Code.exe"),
			Path.Combine(pf, "Microsoft VS Code\\Code.exe")
		});
		Try("cursor", "Cursor", new string[1] { Path.Combine(local, "Programs\\cursor\\Cursor.exe") });
		Try("windsurf", "Windsurf", new string[1] { Path.Combine(local, "Programs\\Windsurf\\Windsurf.exe") });
		Try("zed", "Zed", new string[1] { Path.Combine(local, "Programs\\Zed\\zed.exe") });
		Try("sublime", "Sublime Text", new string[2]
		{
			Path.Combine(pf, "Sublime Text\\sublime_text.exe"),
			Path.Combine(pf, "Sublime Text 3\\sublime_text.exe")
		});
		Try("notepadpp", "Notepad++", new string[2]
		{
			Path.Combine(pf, "Notepad++\\notepad++.exe"),
			Path.Combine(pf86, "Notepad++\\notepad++.exe")
		});
		Try("androidstudio", "Android Studio", new string[1] { Path.Combine(pf, "Android\\Android Studio\\bin\\studio64.exe") });
		Dictionary<string, string> jbExe = new Dictionary<string, string>
		{
			["idea64.exe"] = "IntelliJ IDEA",
			["rustrover64.exe"] = "RustRover",
			["webstorm64.exe"] = "WebStorm",
			["pycharm64.exe"] = "PyCharm",
			["rider64.exe"] = "Rider",
			["clion64.exe"] = "CLion",
			["goland64.exe"] = "GoLand",
			["phpstorm64.exe"] = "PhpStorm",
			["datagrip64.exe"] = "DataGrip",
			["fleet.exe"] = "Fleet"
		};
		string[] array = new string[3]
		{
			Path.Combine(local, "Programs"),
			Path.Combine(pf, "JetBrains"),
			Path.Combine(local, "JetBrains\\Toolbox\\apps")
		};
		foreach (string root in array)
		{
			if (!Directory.Exists(root))
			{
				continue;
			}
			try
			{
				foreach (string dir in Directory.EnumerateDirectories(root))
				{
					string bin = Path.Combine(dir, "bin");
					if (!Directory.Exists(bin))
					{
						continue;
					}
					foreach (var (exe, name) in jbExe)
					{
						string p = Path.Combine(bin, exe);
						if (File.Exists(p) && list.All((IdeInfo ideInfo) => ideInfo.Exe != p))
						{
							list.Add(new IdeInfo(Path.GetFileNameWithoutExtension(exe), name + " (" + Path.GetFileName(dir) + ")", p));
						}
					}
				}
			}
			catch
			{
			}
		}
		string vswhere = Path.Combine(pf86, "Microsoft Visual Studio\\Installer\\vswhere.exe");
		if (File.Exists(vswhere))
		{
			try
			{
				string outp = Shell.Run(vswhere, "-latest -property productPath", 10000, Encoding.UTF8).Output;
				string exe2 = outp.Trim();
				if (File.Exists(exe2))
				{
					list.Add(new IdeInfo("vs", "Visual Studio", exe2));
				}
			}
			catch
			{
			}
		}
		_ides = list;
		return list;
		void Try(string id, string name2, params string[] candidates)
		{
			string exe3 = candidates.FirstOrDefault(File.Exists);
			if (exe3 != null && list.All((IdeInfo ideInfo) => ideInfo.Exe != exe3))
			{
				list.Add(new IdeInfo(id, name2, exe3));
			}
		}
	}

	public void OpenIn(string path, string target)
	{
		path = FileSystemService.CheckPath(path);
		if (Os.IsLinux)
		{
			if (target == "explorer") Linux.LinuxDesktop.Reveal(path);
			else if (target == "terminal") Linux.LinuxDesktop.OpenTerminal(path);
			else
			{
				var editor = Ides().FirstOrDefault(i => i.Id == target || i.Exe == target) ?? throw new ApiException("IDE не найдена");
				System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(editor.Exe) { ArgumentList = { path } })?.Dispose();
			}
			return;
		}
		string text = target;
		if (!(text == "explorer"))
		{
			if (text == "terminal")
			{
				try
				{
					Shell.Launch("wt.exe", "-d \"" + path + "\"");
					return;
				}
				catch
				{
					Shell.Launch("cmd.exe", null, path);
					return;
				}
			}
			IdeInfo ide = Ides().FirstOrDefault((IdeInfo i) => i.Id == target || i.Exe == target) ?? throw new ApiException("IDE не найдена");
			Shell.Launch(ide.Exe, "\"" + path + "\"");
		}
		else
		{
			Shell.Launch("explorer.exe", "\"" + path + "\"");
		}
	}

	public RunInfo Start(string projectId, string? commandName)
	{
		JsonObject proj = store.Get("projects", projectId) ?? throw new ApiException("Проект не найден", 404);
		JsonArray obj = proj["commands"] as JsonArray;
		List<ProjectCommand> cmds = ((obj != null) ? obj.Select((JsonNode c) => new ProjectCommand(c.Str("name") ?? "", c.Str("cmd") ?? "")).ToList() : null) ?? new List<ProjectCommand>();
		ProjectCommand cmd = (string.IsNullOrWhiteSpace(commandName) ? (cmds.FirstOrDefault((ProjectCommand c) => c.Name == (proj.Str("defaultCommand") ?? "")) ?? cmds.FirstOrDefault((ProjectCommand c) =>
		{
			switch (c.Name)
			{
			case "dev":
			case "start":
			case "run":
				return true;
			default:
				return false;
			}
		}) ?? cmds.FirstOrDefault()) : cmds.FirstOrDefault((ProjectCommand c) => c.Name == commandName));
		if (cmd == null)
		{
			throw new ApiException("У проекта нет такой команды");
		}
		return runner.Start(projectId, proj.Str("name") ?? "", cmd.Name, cmd.Cmd, proj.Str("path") ?? "");
	}

	public object Git(string path)
	{
		path = FileSystemService.CheckPath(path);
		if (!Directory.Exists(Path.Combine(path, ".git")))
		{
			return new
			{
				repo = false
			};
		}
		try
		{
			var (code, status) = Shell.Run("git", "-C \"" + path + "\" status --porcelain=v1 -b", 8000, Encoding.UTF8);
			if (code != 0)
			{
				return new
				{
					repo = true,
					error = status.Trim()
				};
			}
			string[] lines = status.Split('\n', StringSplitOptions.RemoveEmptyEntries);
			string? text = lines.FirstOrDefault((string l) => l.StartsWith("##"));
			object obj;
			if (text == null)
			{
				obj = null;
			}
			else
			{
				string text2 = text;
				obj = text2.Substring(3, text2.Length - 3).Trim();
			}
			if (obj == null)
			{
				obj = "";
			}
			string head = (string)obj;
			string log = Shell.Run("git", "-C \"" + path + "\" log -1 --format=%s%x1f%cr%x1f%an", 8000, Encoding.UTF8).Output;
			string[] parts = log.Trim().Split('\u001f');
			return new
			{
				repo = true,
				branch = head.Split("...")[0],
				tracking = head,
				changes = lines.Count((string l) => !l.StartsWith("##")),
				lastCommit = parts.ElementAtOrDefault(0),
				lastCommitWhen = parts.ElementAtOrDefault(1),
				lastCommitAuthor = parts.ElementAtOrDefault(2)
			};
		}
		catch (Exception ex)
		{
			return new
			{
				repo = true,
				error = ex.Message
			};
		}
	}
}
