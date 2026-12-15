"""Exercise the packaged backend in an isolated home and session bus."""
import base64
import io
import json
import os
from pathlib import Path
import subprocess
import sys
import threading
import time
import urllib.error
import urllib.request

import dbus.service
from dbus.mainloop.glib import DBusGMainLoop
from gi.repository import GLib
from PIL import Image, ImageDraw, ImageFont


def api(path, body=None):
    headers = {"X-Omni-Token": os.environ["OMNI_TOKEN"], "Content-Type": "application/json"}
    data = None if body is None else json.dumps(body).encode()
    request = urllib.request.Request(f"http://127.0.0.1:{sys.argv[1]}/api/{path}", data, headers)
    with urllib.request.urlopen(request, timeout=20) as response:
        return json.load(response)


def eventually(check):
    for _ in range(75):
        if check():
            return
        time.sleep(.2)
    raise AssertionError(check)


home = Path.home()
speech = urllib.request.Request(
    f"http://127.0.0.1:{sys.argv[1]}/api/tts/local",
    json.dumps({"text": "Привет, Linux!", "lang": "ru", "rate": 1.2}).encode(),
    {"X-Omni-Token": os.environ["OMNI_TOKEN"], "Content-Type": "application/json"})
with urllib.request.urlopen(speech, timeout=20) as response:
    wav = response.read()
assert wav.startswith(b"RIFF") and wav[8:12] == b"WAVE" and len(wav) > 1000
assert int.from_bytes(wav[40:44], "little") == len(wav) - 44
print("Verified offline Russian speech and WAV length")

monitor_tool = home.parent / "bin" / "xrandr"
outputs = api("shell/monitors")
assert outputs[0]["x"] == -1920 and outputs[0]["primary"] and outputs[0]["width"] == 1920, outputs
monitor_tool.unlink()
print("Verified Linux monitor coordinates")

project = home / "Проект 'A' 100% #1"
project.mkdir()
for name in ("main.py", "pom.xml", "mvnw", "gradlew", "build.gradle", ".venv/bin/python"):
    path = project / name
    path.parent.mkdir(parents=True, exist_ok=True)
    path.touch()
commands = api("projects/detect", {"path": str(project)})["commands"]
for expected in (".venv/bin/python main.py", "./gradlew build", "./mvnw compile"):
    assert any(c["cmd"] == expected for c in commands), commands
assert any(ide["id"] == "vscode" for ide in api("projects/ides"))
api("projects/open", {"path": str(project), "target": "vscode"})
eventually(lambda: (home / "editor-path").exists())
assert (home / "editor-path").read_text() == str(project)
api("runs/adhoc", {"cmd": """printf '%s' "$PWD" > result""", "cwd": str(project)})
eventually(lambda: (project / "result").exists())
assert (project / "result").read_text() == str(project)
print("Verified Linux project detection, editor and shell")

item = project / "trash-me.txt"
item.write_text("restore me")
api("fs/delete", {"paths": [str(item)], "permanent": False})
assert not item.exists()
assert (home / ".local/share/Trash/files/trash-me.txt").read_text() == "restore me"
try:
    api("fs/copy", {"paths": [str(project)], "dest": str(project / "nested")})
except urllib.error.HTTPError as exc:
    assert "внутрь" in json.load(exc)["error"]
else:
    raise AssertionError("Recursive copy accepted")
print("Verified GIO trash and recursive copy rejection")

iso = home / "data file.iso"
result = api("iso/build", {"folder": str(project), "output": str(iso), "label": "PROJECT"})
assert result["size"] == iso.stat().st_size
assert iso.read_bytes()[32769:32774] == b"CD001"
print("Verified ISO creation")
books = home / "Books"
books.mkdir()
for number in (10, 2):
    subprocess.run(["ffmpeg", "-v", "error", "-f", "lavfi", "-i", "anullsrc", "-t", "1",
                    "-metadata", f"title=Part {number}", str(books / f"{number}.mp3")], check=True)
book = api("audiobooks/add", {"paths": [str(books)]})[0]
assert [Path(f["path"]).name for f in book["files"]] == ["2.mp3", "10.mp3"]
assert book["files"][0]["title"] == "Part 2" and book["duration"] >= 2, book
assert "en" in [lang["tag"] for lang in api("ocr/languages")["available"]]
image = io.BytesIO()
Image.new("RGB", (320, 128), "white").save(image, format="PNG")
assert api("ocr/image", {"image": base64.b64encode(image.getvalue()).decode(), "from": "en"})["empty"]
sample = Image.new("RGB", (800, 190), "white")
font = ImageFont.truetype("/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf", 68)
ImageDraw.Draw(sample).text((50, 40), "Hello Linux", font=font, fill="black")
image = io.BytesIO()
sample.save(image, format="PNG")
recognized = api("ocr/image", {"image": base64.b64encode(image.getvalue()).decode(), "from": "en", "to": "en"})
assert "Hello Linux" in recognized["text"], recognized
print("Verified audiobook ordering, ffprobe metadata and Tesseract text recognition")

DBusGMainLoop(set_as_default=True)
bus = dbus.SessionBus()
name = dbus.service.BusName("org.mpris.MediaPlayer2.TestPlayer", bus)
paused = threading.Event()


class Player(dbus.service.Object):
    @dbus.service.method("org.freedesktop.DBus.Properties", in_signature="s", out_signature="a{sv}")
    def GetAll(self, interface):
        return {"PlaybackStatus": "Playing", "CanPause": True, "Position": dbus.Int64(3000000),
                "Metadata": dbus.Dictionary({"xesam:title": "Test track",
                                             "xesam:artist": dbus.Array(["Test artist"], signature="s"),
                                             "mpris:length": dbus.Int64(60000000)}, signature="sv")}

    @dbus.service.method("org.mpris.MediaPlayer2.Player", in_signature="", out_signature="")
    def Pause(self):
        paused.set()


player = Player(name, "/org/mpris/MediaPlayer2")
loop = GLib.MainLoop()
threading.Thread(target=loop.run, daemon=True).start()
eventually(lambda: any(t["title"] == "Test track" and t["artist"] == "Test artist"
                       and t["duration"] == 60 for t in api("media/state")["sources"]))
assert api("media/cmd", {"id": str(name.get_name()), "cmd": "pause"})["ok"]
assert paused.wait(2)
loop.quit()
print("Verified MPRIS metadata and pause over D-Bus")
