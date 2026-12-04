using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Generated;
using Microsoft.AspNetCore.Routing;
using OmniDesk.Core;
using OmniDesk.Services.Audio;

namespace OmniDesk;

public static class AudioEndpoints
{
	public static void Map(RouteGroupBuilder api)
	{
		RouteGroupBuilder a = api.MapGroup("/audio");
		a.MapGet0("/mixer", (Func<MixerService, object>)((MixerService m) => m.Snapshot()));
		a.MapPost1("/meters", (Func<AudioOnBody, MixerService, object>)((AudioOnBody b, MixerService m) =>
		{
			m.Meters(b.On);
			return new
			{
				ok = true
			};
		}));
		a.MapPost2("/device", (Func<AudioDeviceBody, MixerService, object>)((AudioDeviceBody b, MixerService m) => m.SetDevice(b.Id, b.Volume, b.Muted)));
		a.MapPost3("/device/boost", (Func<AudioBoostBody, MixerService, object>)((AudioBoostBody b, MixerService m) => m.SetBoost(b.Id, b.Db)));
		a.MapPost4("/device/listen", (Func<AudioListenBody, MixerService, object>)((AudioListenBody b, MixerService m) => m.SetListen(b.Id, b.On, b.Target, b.Volume)));
		a.MapPost5("/app", (Func<AudioAppBody, MixerService, object>)((AudioAppBody b, MixerService m) => m.SetApp(b.Key, b.Volume, b.Muted)));
		a.MapPost6("/app/route", (Func<AudioRouteBody, MixerService, object>)((AudioRouteBody b, MixerService m) => m.Route(b.Key, b.Flow, b.DeviceId)));
		a.MapGet7("/profiles", (Func<MixerService, List<JsonObject>>)((MixerService m) => m.Profiles()));
		a.MapPost8("/profiles", (Func<AudioProfileBody, MixerService, JsonObject>)((AudioProfileBody b, MixerService m) => m.SaveProfile(b.Name, b.Id)));
		a.MapPost9("/profiles/{id}/apply", (Func<string, MixerService, object>)((string id, MixerService m) => m.ApplyProfile(id)));
		a.MapDelete10("/profiles/{id}", (Func<string, DocStore, object>)((string id, DocStore s) => new
		{
			deleted = s.Delete("audio-profiles", id)
		}));
		a.MapGet11("/voice", (Func<AudioEngine, object>)((AudioEngine e) => e.State()));
		a.MapGet12("/vbcable", (Func<VbCableInstaller, object>)((VbCableInstaller v) => v.State()));
		a.MapPost13("/vbcable/download", (Func<VbCableInstaller, object>)((VbCableInstaller v) => v.Download()));
		a.MapPost13("/vbcable/install", (Func<VbCableInstaller, object>)((VbCableInstaller v) => v.Install()));
		a.MapGet11("/devices", (Func<AudioEngine, object>)((AudioEngine e) => e.Devices()));
		a.MapPost14("/voice/devices", (Func<AudioVoiceDeviceBody, AudioEngine, object>)((AudioVoiceDeviceBody b, AudioEngine e) =>
		{
			JsonObject jsonObject = new JsonObject();
			if (b.InputId != null)
			{
				jsonObject["inputId"] = b.InputId;
			}
			if (b.OutputId != null)
			{
				jsonObject["outputId"] = b.OutputId;
			}
			if (b.MonitorId != null)
			{
				jsonObject["monitorId"] = b.MonitorId;
			}
			e.SaveVoice(jsonObject);
			return e.State();
		}));
		a.MapPost15("/voice/start", (Func<AudioEngine, object>)((AudioEngine e) =>
		{
			e.Start();
			return e.State();
		}));
		a.MapPost15("/voice/stop", (Func<AudioEngine, object>)((AudioEngine e) =>
		{
			e.Stop();
			return e.State();
		}));
		a.MapGet16("/effects", (Func<EffectDef[]>)(() => Effects.Defs));
		a.MapGet17("/presets", (Func<AudioEngine, List<VoicePreset>>)((AudioEngine e) => e.Presets()));
		a.MapPost18("/presets", (Func<VoicePreset, AudioEngine, DocStore, VoicePreset>)((VoicePreset p, AudioEngine e, DocStore s) =>
		{
			if (VoicePresets.All.Any((VoicePreset b) => b.Id == p.Id))
			{
				s.Put("audio-presets", new JsonObject
				{
					["id"] = p.Id,
					["hotkey"] = p.Hotkey,
					["favorite"] = p.Favorite
				}, p.Id);
				return e.Preset(p.Id);
			}
			if (string.IsNullOrWhiteSpace(p.Name))
			{
				throw new ApiException("Нужно название пресета");
			}
			if (string.IsNullOrWhiteSpace(p.Id))
			{
				p.Id = "my-" + DocStore.NewId();
			}
			p.Builtin = false;
			s.PutAs("audio-presets", p.Id, p);
			return e.Preset(p.Id);
		}));
		a.MapDelete10("/presets/{id}", (Func<string, DocStore, object>)((string id, DocStore s) => new
		{
			deleted = s.Delete("audio-presets", id)
		}));
		a.MapPost19("/voice/preset", (Func<AudioPresetSelectBody, AudioEngine, object>)((AudioPresetSelectBody b, AudioEngine e) =>
		{
			e.SelectPreset(b.Id);
			return e.State();
		}));
		a.MapPost20("/voice/chain", (Func<AudioChainBody, AudioEngine, object>)((AudioChainBody b, AudioEngine e) =>
		{
			e.SetLiveChain(b.Chain);
			return new
			{
				ok = true
			};
		}));
		a.MapPost21("/voice/test", (Func<AudioTestBody, AudioEngine, object>)((AudioTestBody b, AudioEngine e) =>
		{
			e.StartTest(b.Seconds);
			return new
			{
				ok = true
			};
		}));
		a.MapPost22("/voice/test/play", (Func<AudioTestPlayBody, AudioEngine, object>)((AudioTestPlayBody b, AudioEngine e) => e.PlayTest(b.Which)));
		a.MapGet23("/voice/test/wav", (Func<string, AudioEngine, IResult>)((string? which, AudioEngine e) => Results.File(e.TestWav(which ?? "wet"), "audio/wav", "omnidesk-" + (which ?? "wet") + ".wav")));
		a.MapPost15("/voice/test/stop", (Func<AudioEngine, object>)((AudioEngine e) =>
		{
			e.Stop("__test");
			return new
			{
				ok = true
			};
		}));
		a.MapGet24("/sounds", (Func<SoundpadService, object>)((SoundpadService p) => p.State()));
		a.MapPost25("/sounds/import", (Func<AudioImportBody, SoundpadService, List<PadSound>>)((AudioImportBody b, SoundpadService p) => p.Import(b.Paths, b.Category)));
		a.MapPatch26("/sounds/{id}", (Func<string, JsonObject, SoundpadService, PadSound>)((string id, JsonObject patch, SoundpadService p) => p.Patch(id, patch)));
		a.MapDelete27("/sounds/{id}", (Func<string, SoundpadService, object>)((string id, SoundpadService p) => new
		{
			deleted = p.Delete(id)
		}));
		a.MapPost28("/sounds/{id}/play", (Func<string, AudioPlayBody, SoundpadService, object>)((string id, AudioPlayBody b, SoundpadService p) => p.Play(id, b.MeOnly)));
		a.MapPost29("/sounds/stop", (Func<AudioStopBody, AudioEngine, object>)((AudioStopBody b, AudioEngine e) =>
		{
			e.Stop(b.Id);
			return new
			{
				ok = true
			};
		}));
		a.MapGet30("/sounds/{id}/peaks", (Func<string, int?, SoundpadService, object>)((string id, int? n, SoundpadService p) => p.Peaks(id, n ?? 600)));
	}
}
