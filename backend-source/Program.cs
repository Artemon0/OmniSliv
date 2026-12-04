using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Http.Generated;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;
using OmniDesk;
using OmniDesk.Core;
using OmniDesk.Services;
using OmniDesk.Services.Ai;
using OmniDesk.Services.Audio;
using OmniDesk.Services.Bots;
using OmniDesk.Services.BrowserBackup;
using OmniDesk.Services.Maintenance;
using OmniDesk.Services.Media;
using OmniDesk.Services.Messenger;
using OmniDesk.Services.PhoneCam;
using OmniDesk.Services.PhoneLink;
using OmniDesk.Services.PhoneRemote;
using OmniDesk.Services.PhoneTablet;
using OmniDesk.Services.Recorder;
using OmniDesk.Services.Servers;

public class Program
{
	private static async Task Main(string[] args)
	{
		if (args != null && args.Length == 3 && args[0] == "--whisper-probe")
		{
			Environment.Exit(await LiveTranslate.Probe(args));
		}
		if (args != null && args.Length >= 1 && args[0] == "--elevated")
		{
			Environment.Exit(await ElevatedTasks.Main(args));
		}
		LocalApiSession? localSession = LocalApiSession.FromLauncher();
		if (localSession is null)
		{
			Console.Error.WriteLine("Запускайте бэкенд из desktop-приложения: отсутствует ключ локального сеанса.");
			Environment.ExitCode = 2;
			return;
		}
		int port = (int.TryParse(Environment.GetEnvironmentVariable("OMNI_PORT"), out var p) ? p : 0);
		Console.OutputEncoding = Encoding.UTF8;
		AppPaths paths = new AppPaths();
		Log.Init(paths);
		try
		{
			BackupService.ApplyPending(paths);
		}
		catch (Exception ex)
		{
			Log.Error("Восстановление из бекапа", ex);
		}
		WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions
		{
			Args = args,
			ContentRootPath = AppContext.BaseDirectory
		});
		builder.Logging.ClearProviders();
		builder.Logging.AddSimpleConsole((SimpleConsoleFormatterOptions o) =>
		{
			o.SingleLine = true;
		}).SetMinimumLevel(LogLevel.Warning);
		builder.WebHost.ConfigureKestrel((KestrelServerOptions o) =>
		{
			o.Listen(IPAddress.Loopback, port);
			o.Limits.MaxRequestBodySize = 209715200L;
		});
		builder.Services.ConfigureHttpJsonOptions((JsonOptions o) =>
		{
			o.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
			o.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
		});
		builder.Services.Configure((FormOptions o) =>
		{
			o.MultipartBodyLengthLimit = 209715200L;
		});
		builder.Services.AddCors((CorsOptions o) =>
		{
			o.AddDefaultPolicy((CorsPolicyBuilder pol) =>
			{
				pol.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod();
			});
		});
		IServiceCollection s = builder.Services;
		List<Type> gated = new List<Type>();
		HashSet<string> windowsOnly = new HashSet<string> { "HotkeyService", "DeskInput", "StreamerService", "KeyRemapService", "TabletService", "AudioEngine", "SoundpadService" };
		s.Configure((HostOptions o) =>
		{
			o.BackgroundServiceExceptionBehavior = BackgroundServiceExceptionBehavior.Ignore;
		});
		s.AddSingleton(gated);
		s.AddSingleton<LicenseService>();
		s.AddHostedService<ModuleHost>();
		s.AddSingleton(paths);
		s.AddSingleton<EventHub>();
		s.AddSingleton<DocStore>();
		s.AddSingleton<SettingsService>();
		s.AddSingleton<SecretStore>();
		s.AddSingleton<BackupService>();
		s.AddSingleton<SupportService>();
		s.AddSingleton<UsageService>();
		s.AddSingleton<CloudBackupService>();
		s.AddSingleton<FileSystemService>();
		s.AddSingleton<FileToolsService>();
		s.AddSingleton<CurrencyService>();
		s.AddSingleton<CalculatorService>();
		s.AddSingleton<TranslateService>();
		s.AddSingleton<ScreenOcrService>();
		s.AddSingleton<PcPartsService>();
		s.AddSingleton<VbCableInstaller>();
		s.AddSingleton<BoosterService>();
		s.AddSingleton<GameBoosterImport>();
		s.AddSingleton<IconService>();
		s.AddSingleton<KeepAwakeService>();
		s.AddSingleton<ActionRunner>();
		s.AddSingleton<ProcessRunner>();
		s.AddSingleton<ProjectsService>();
		s.AddSingleton<CloudService>();
		s.AddSingleton<AiKeyPool>();
		s.AddSingleton<GeminiService>();
		s.AddSingleton<LocalModels>();
		s.AddSingleton<AiTools>();
		s.AddSingleton<AiService>();
		s.AddSingleton<DuplicateScanner>();
		s.AddSingleton<JunkScanner>();
		s.AddSingleton<SpaceMapper>();
		s.AddSingleton<PasswordService>();
		s.AddSingleton<WorkspaceService>();
		s.AddSingleton<NetworkService>();
		s.AddSingleton<ShareService>();
		s.AddSingleton<BgRemoveService>();
		s.AddSingleton<AccountScanService>();
		s.AddSingleton<LinkService>();
		s.AddSingleton<ExternalTools>();
		s.AddSingleton<FfmpegTool>();
		s.AddSingleton<ScreenRecorderService>();
		s.AddSingleton<WeatherService>();
		s.AddSingleton<KaraokeService>();
		s.AddSingleton<MouseService>();
		s.AddSingleton<Uninstaller>();
		s.AddSingleton<AppSizes>();
		s.AddSingleton<RegistryTools>();
		s.AddSingleton<SystemTools>();
		s.AddSingleton<FileCrypt>();
		s.AddSingleton<GameReleaseService>();
		s.AddSingleton<ObsidianService>();
		s.AddSingleton<ObsidianApp>();
		s.AddSingleton<IsoBuilder>();
		s.AddSingleton<OsImages>();
		s.AddSingleton<ServerStore>();
		s.AddSingleton<SshService>();
		s.AddSingleton<AudiobookService>();
		AddHosted<MediaSessionService>(s);
		AddHosted<GiveawayService>(s);
		AddHosted<UsbService>(s);
		AddHosted<SystemInfoService>(s);
		AddHosted<RegionService>(s);
		s.AddSingleton<KeyboardProfile>();
		AddHosted<SchedulerService>(s);
		AddHosted<HotkeyService>(s);
		s.AddSingleton<TelemetryService>();
		AddHosted<DeskInput>(s);
		AddHosted<JanitorService>(s);
		AddHosted<MailService>(s);
		AddHosted<AutoClickerService>(s);
		AddHosted<ClipboardService>(s);
		AddHosted<PhoneClipService>(s);
		AddHosted<PhoneCamService>(s);
		AddHosted<RemoteService>(s);
		s.AddSingleton<VirtualDisplays>();
		AddHosted<TabletService>(s);
		AddHosted<PhoneLinkService>(s);
		AddHosted<StreamerService>(s);
		AddHosted<NotificationCenter>(s);
		AddHosted<ParentalService>(s);
		AddHosted<KeyStatsService>(s);
		AddHosted<ScreenTimeService>(s);
		AddHosted<DownloaderService>(s);
		AddHosted<BotService>(s);
		AddHosted<AudioEngine>(s);
		s.AddSingleton<TtsService>();
		s.AddSingleton<LiveTranslate>();
		s.AddSingleton<VoiceNotes>();
		if (Os.IsWindows)
		{
			s.AddHostedService((IServiceProvider sp) => sp.GetRequiredService<VoiceNotes>());
		}
		AddHosted<SoundpadService>(s);
		AddHosted<MixerService>(s);
		AddHosted<BrowserBackupService>(s);
		AddHosted<KeyRemapService>(s);
		WebApplication app = builder.Build();
		app.UseCors();
		app.UseWebSockets(new WebSocketOptions
		{
			KeepAliveInterval = TimeSpan.FromSeconds(20L)
		});
		app.Use(async (HttpContext ctx, Func<Task> next) =>
		{
			try
			{
				await next();
			}
			catch (OperationCanceledException) when (ctx.RequestAborted.IsCancellationRequested)
			{
			}
			catch (Exception ex3) when (!ctx.Response.HasStarted)
			{
				int num;
				if (!(ex3 is ApiException a))
				{
					if (!(ex3 is Microsoft.AspNetCore.Http.BadHttpRequestException))
					{
						if (!(ex3 is FileNotFoundException) && !(ex3 is DirectoryNotFoundException))
						{
							if (!(ex3 is UnauthorizedAccessException))
							{
								if (!(ex3 is DllNotFoundException) && !(ex3 is EntryPointNotFoundException) && !(ex3 is PlatformNotSupportedException))
								{
									if (ex3 is TypeInitializationException)
									{
										Exception innerException = ex3.InnerException;
										if ((innerException is DllNotFoundException || innerException is PlatformNotSupportedException) && !Os.IsWindows)
										{
											num = 501;
											goto IL_01bc;
										}
									}
								}
								else if (!Os.IsWindows)
								{
									num = 501;
									goto IL_01bc;
								}
								num = 500;
							}
							else
							{
								num = 403;
							}
						}
						else
						{
							num = 404;
						}
					}
					else
					{
						num = 400;
					}
				}
				else
				{
					num = a.Status;
				}
				goto IL_01bc;
				IL_01bc:
				int status = num;
				switch (status)
				{
				case 500:
					Log.Error($"{ctx.Request.Method} {ctx.Request.Path}", ex3);
					break;
				case 501:
					if (!(ex3 is ApiException))
					{
						Log.Error($"{ctx.Request.Method} {ctx.Request.Path}: WinAPI в Linux", ex3);
					}
					break;
				}
				string message = ((ex3 is Microsoft.AspNetCore.Http.BadHttpRequestException && ex3.InnerException is JsonException je) ? ("Неверный JSON: " + je.Message) : ((status == 501 && !(ex3 is ApiException)) ? "Эта функция пока работает только в Windows" : ex3.Message));
				ctx.Response.StatusCode = status;
				await ctx.Response.WriteAsJsonAsync(new
				{
					error = message
				});
			}
		});
		app.Use(localSession.Authenticate);
		app.Map337("/ws", (Func<HttpContext, EventHub, Task>)((HttpContext ctx, EventHub hub) => hub.HandleAsync(ctx)));
		Endpoints.Map(app);
		EventHub hubForSettings = app.Services.GetRequiredService<EventHub>();
		app.Services.GetRequiredService<SettingsService>().Changed += (JsonObject snapshot) =>
		{
			hubForSettings.Publish("settings.changed", snapshot);
		};
		await app.StartAsync();
		string address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>().Addresses.First();
		int actualPort = new Uri(address).Port;
		BackendSelf.Url = $"http://127.0.0.1:{actualPort}";
		BackendSelf.Token = localSession.Token;
		Console.WriteLine($"OMNI_READY {actualPort}");
		Log.Info($"Backend запущен на порту {actualPort} (процесс {Environment.ProcessId}), данные: {paths.Data}");
		if (int.TryParse(Environment.GetEnvironmentVariable("OMNI_PARENT_PID"), out var parentPid))
		{
			IHostApplicationLifetime lifetime = app.Services.GetRequiredService<IHostApplicationLifetime>();
			Task.Run(async () =>
			{
				while (true)
				{
					await Task.Delay(2000);
					try
					{
						using Process parent = Process.GetProcessById(parentPid);
						if (parent.HasExited)
						{
							break;
						}
					}
					catch (ArgumentException)
					{
						break;
					}
				}
				Log.Info("Родительский процесс завершён — останавливаемся");
				lifetime.StopApplication();
			});
		}
		await app.WaitForShutdownAsync();
		app.Services.GetRequiredService<KeepAwakeService>().Dispose();
		app.Services.GetRequiredService<ProcessRunner>().Dispose();
		await app.Services.GetRequiredService<ShareService>().DisposeAsync();
		app.Services.GetRequiredService<BgRemoveService>().Dispose();
		void AddHosted<T>(IServiceCollection services) where T : class, IHostedService
		{
			services.AddSingleton<T>();
			if (Os.IsWindows || !windowsOnly.Contains(typeof(T).Name))
			{
				gated.Add(typeof(T));
			}
		}
	}
}
