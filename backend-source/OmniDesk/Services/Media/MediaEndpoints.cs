using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Generated;
using Microsoft.AspNetCore.Routing;
using OmniDesk.Core;
using OmniDesk.Linux;
using OmniDesk.Services.Maintenance;

namespace OmniDesk.Services.Media;

public static class MediaEndpoints
{
	public static void Map(RouteGroupBuilder api)
	{
		api.MapPost422("/crypt/encrypt", (Func<JsonNode, FileCrypt, HttpContext, Task<List<object>>>)(async (JsonNode b, FileCrypt c, HttpContext ctx) =>
		{
			JsonArray obj = b["paths"] as JsonArray;
			List<string> paths = ((obj != null) ? obj.Select((JsonNode x) => (string?)x).OfType<string>().ToList() : null) ?? new List<string>();
			string pw = ((string?)b["password"]) ?? "";
			List<object> results = new List<object>();
			foreach (string p in paths)
			{
				List<object> list = results;
				list.Add(await c.Encrypt(p, pw, b.Bool("deleteOriginal"), (string?)b["id"], ctx.RequestAborted));
			}
			return results;
		}));
		api.MapPost422("/crypt/decrypt", (Func<JsonNode, FileCrypt, HttpContext, Task<List<object>>>)(async (JsonNode b, FileCrypt c, HttpContext ctx) =>
		{
			JsonArray obj = b["paths"] as JsonArray;
			List<string> paths = ((obj != null) ? obj.Select((JsonNode x) => (string?)x).OfType<string>().ToList() : null) ?? new List<string>();
			List<object> results = new List<object>();
			foreach (string p in paths)
			{
				List<object> list = results;
				list.Add(await c.Decrypt(p, ((string?)b["password"]) ?? "", (string?)b["id"], ctx.RequestAborted));
			}
			return results;
		}));
		api.MapPost423("/iso/build", (Func<JsonNode, IsoBuilder, Task<object>>)((JsonNode b, IsoBuilder iso) => iso.Build(((string?)b["folder"]) ?? "", ((string?)b["output"]) ?? "", (string?)b["label"], (string?)b["id"])));
		api.MapGet424("/images", (Func<OsImages, object>)((OsImages o) => o.State()));
		api.MapPost425("/images/{id}/download", (Func<string, OsImages, object>)((string id, OsImages o) => o.Start(id)));
		api.MapPost425("/images/{id}/cancel", (Func<string, OsImages, object>)((string id, OsImages o) => o.Cancel(id)));
		api.MapGet426("/usb/disks", (Func<bool?, List<UsbWriter.UsbDisk>>)((bool? all) =>
		{
			List<UsbWriter.UsbDisk> result = (OperatingSystem.IsWindows() ? ((all != true) ? UsbWriter.Disks() : DiskList.All()) : LinuxUsb.WritableDisks().Select((LinuxUsb.Disk d) =>
			{
				int number = d.Number;
				string model = d.Model;
				string serial = d.Serial;
				long size = d.Size;
				int num = 1;
				List<string> list = new List<string>(num);
				CollectionsMarshal.SetCount(list, num);
				Span<string> span = CollectionsMarshal.AsSpan(list);
				int index = 0;
				span[index] = d.Path;
				return new UsbWriter.UsbDisk(number, model, serial, size, "USB", System: false, list);
			}).ToList());
			return result;
		}));
		api.MapPost404("/usb/inspect", (Func<JsonNode, object>)((JsonNode b) =>
		{
			string text = FileSystemService.CheckPath((string?)b["image"]);
			if (!File.Exists(text))
			{
				throw new ApiException("Файл не найден", 404);
			}
			long length = new FileInfo(text).Length;
			if (!OperatingSystem.IsWindows() || !text.EndsWith(".iso", StringComparison.OrdinalIgnoreCase))
			{
				return new
				{
					size = length,
					windows = false,
					wimSize = 0L
				};
			}
			string text2 = text.Replace("'", "''");
			string text3 = "$ErrorActionPreference='Stop'; [Console]::OutputEncoding=[Text.Encoding]::UTF8; $i=Mount-DiskImage -ImagePath '" + text2 + "' -PassThru; try { $l=($i | Get-Volume).DriveLetter; $w=Get-Item \"$($l):\\sources\\install.*\",\"$($l):\\sources\\boot.wim\" -ErrorAction SilentlyContinue | Measure-Object Length -Maximum; [pscustomobject]@{ windows=($w.Count -gt 0); wim=[long]$w.Maximum } | ConvertTo-Json -Compress } finally { Dismount-DiskImage -ImagePath '" + text2 + "' | Out-Null }";
			var (num, text4) = Shell.Run("powershell.exe", "-NoProfile -NonInteractive -Command \"" + text3.Replace("\"", "\\\"") + "\"", 60000, Encoding.UTF8);
			try
			{
				JsonNode node = JsonNode.Parse(text4.Trim().Split('\n').Last());
				return new
				{
					size = length,
					windows = node.Bool("windows"),
					wimSize = node.Long("wim").GetValueOrDefault()
				};
			}
			catch
			{
				return new
				{
					size = length,
					windows = false,
					wimSize = 0L
				};
			}
		}));
		api.MapPost415("/usb/write", (Func<JsonNode, SystemTools, object>)((JsonNode b, SystemTools t) =>
		{
			string image = FileSystemService.CheckPath((string?)b["image"]);
			if (!File.Exists(image))
			{
				throw new ApiException("Файл образа не найден", 404);
			}
			int disk = ((int?)b["disk"]) ?? (-1);
			if (!OperatingSystem.IsWindows())
			{
				LinuxUsb.Disk ld = LinuxUsb.WritableDisks().FirstOrDefault((LinuxUsb.Disk x) => x.Number == disk) ?? throw new ApiException("Флешка не найдена — обновите список");
				if (ld.Serial != (((string?)b["serial"]) ?? "").Trim() || ld.Size != (((long?)b["size"]) ?? (-1)))
				{
					throw new ApiException("Подключённые диски изменились — выберите флешку заново");
				}
				return new
				{
					job = t.StartJob("usb", "Загрузочная флешка: " + ld.Model, (Action<Elevated.Line> line) => LinuxUsb.WriteImage(ld, image, line))
				};
			}
			UsbWriter.UsbDisk usbDisk = UsbWriter.Disks().FirstOrDefault((UsbWriter.UsbDisk x) => x.Number == disk) ?? throw new ApiException("Флешка не найдена — обновите список");
			if (usbDisk.Serial != (((string?)b["serial"]) ?? "").Trim() || usbDisk.Size != (((long?)b["size"]) ?? (-1)))
			{
				throw new ApiException("Подключённые диски изменились — выберите флешку заново");
			}
			string mode = (((string?)b["mode"] == "windows") ? "windows" : "dd");
			var args = new
			{
				disk = disk,
				serial = usbDisk.Serial,
				size = usbDisk.Size,
				image = image,
				label = (string?)b["label"]
			};
			return new
			{
				job = t.StartJob("usb", "Загрузочная флешка: " + usbDisk.Model, (Action<Elevated.Line> line) => Elevated.Run((mode == "windows") ? "usb-windows" : "usb-write", args, line))
			};
		}));
	}
}
