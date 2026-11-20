"""Render the original vector mark into Windows, Android and documentation assets.

Install requirements-icons.txt in a virtual environment, then run from any folder.
The SVG files are the editable sources; no network or image generation is involved.
"""
from io import BytesIO
from pathlib import Path
import xml.etree.ElementTree as ET

import cairosvg
from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parents[1]
ART = ROOT / "assets/app"
RES = ROOT / "android/app/src/main/res"
ANDROID = "http://schemas.android.com/apk/res/android"
SVG = "{http://www.w3.org/2000/svg}"
ET.register_namespace("android", ANDROID)


def raster(size, small=False):
    source = ART / ("audio-sink-small.svg" if small else "audio-sink.svg")
    return Image.open(BytesIO(cairosvg.svg2png(url=str(source), output_width=size, output_height=size))).convert("RGBA")


def ico(name, sizes):
    frames = [raster(size, small=size <= 24) for size in sizes]
    frames[-1].save(ART / name, format="ICO", sizes=[(s, s) for s in sizes], append_images=frames[:-1])


def vector(name, foreground=False, monochrome=False):
    notification=name=="ic_audio_notification.xml"
    dimension="24dp" if notification else "108dp" if foreground else "48dp"
    viewport="384" if notification else "512"
    vector = ET.Element("vector", {f"{{{ANDROID}}}width": dimension,f"{{{ANDROID}}}height": dimension,
                                   f"{{{ANDROID}}}viewportWidth": viewport,f"{{{ANDROID}}}viewportHeight": viewport})
    parent=ET.SubElement(vector,"group",{f"{{{ANDROID}}}translateX":"-64",f"{{{ANDROID}}}translateY":"-64"}) if notification else vector
    # Match the SVG geometry exactly. Android's adaptive mask supplies the background.
    paths = [] if foreground else [("#151d19", "M120,8H392A112,112 0,0 1,504 120V392A112,112 0,0 1,392 504H120A112,112 0,0 1,8 392V120A112,112 0,0 1,120 8Z")]
    for x, y, height, color in [(150,182,64,"#a3c982"),(196,158,112,"#a3c982"),(242,126,176,"#a3c982"),(288,158,112,"#d3af62"),(334,182,64,"#d3af62")]:
        paths.append(("#ffffff" if monochrome else color,
                      f"M{x+14},{y}A14,14 0,0 1,{x+28} {y+14}V{y+height-14}A14,14 0,0 1,{x} {y+height-14}V{y+14}A14,14 0,0 1,{x+14} {y}Z"))
    for color, data in paths:
        ET.SubElement(parent,"path",{f"{{{ANDROID}}}fillColor":color,f"{{{ANDROID}}}pathData":data})
    ET.SubElement(parent,"path",{f"{{{ANDROID}}}fillColor":"@android:color/transparent",
                               f"{{{ANDROID}}}strokeColor":"#ffffff" if monochrome else "#a3c982",
                               f"{{{ANDROID}}}strokeWidth":"28",f"{{{ANDROID}}}strokeLineCap":"round",
                               f"{{{ANDROID}}}pathData":"M128,300v38c0,26.51 21.49,48 48,48h160c26.51,0 48,-21.49 48,-48v-38"})
    ET.indent(vector, space="    ")
    (RES / "drawable" / name).write_bytes(ET.tostring(vector, encoding="utf-8", xml_declaration=True) + b"\n")


def adaptive(folder, monochrome=False):
    directory = RES / folder
    directory.mkdir(parents=True, exist_ok=True)
    root = ET.Element("adaptive-icon")
    ET.SubElement(root,"background",{f"{{{ANDROID}}}drawable":"@color/icon_background"})
    ET.SubElement(root,"foreground",{f"{{{ANDROID}}}drawable":"@drawable/ic_audio_foreground"})
    if monochrome:
        ET.SubElement(root,"monochrome",{f"{{{ANDROID}}}drawable":"@drawable/ic_audio_monochrome"})
    ET.indent(root, space="    ")
    data = ET.tostring(root, encoding="utf-8", xml_declaration=True) + b"\n"
    for name in ("ic_launcher.xml", "ic_launcher_round.xml"):
        (directory / name).write_bytes(data)


if __name__ == "__main__":
    (ROOT / "_local").mkdir(exist_ok=True)
    raster(512).save(ART / "audio-sink.png")
    ico("audio-sink.ico", [16,20,24,32,48,64,128,256])
    ico("audio-sink-tray.ico", [16,20,24,32,48])
    vector("ic_audio.xml")
    vector("ic_audio_foreground.xml", foreground=True)
    vector("ic_audio_monochrome.xml", foreground=True, monochrome=True)
    vector("ic_audio_notification.xml", foreground=True, monochrome=True)
    adaptive("mipmap-anydpi-v26")
    adaptive("mipmap-anydpi-v33", monochrome=True)
    preview = Image.new("RGB", (1040,420), "#f3f4ee")
    preview.paste(raster(360), (24,30), raster(360))
    draw = ImageDraw.Draw(preview)
    draw.rounded_rectangle((420,30,1010,200),16,fill="#151d19")
    for size, x in [(16,460),(20,510),(24,570),(32,640),(48,730),(64,840)]:
        tile = raster(size, small=size<=24)
        preview.paste(tile,(x,100-size//2),tile)
        preview.paste(tile,(x,290-size//2),tile)
        draw.text((x,155),str(size),fill="#d6dfc8")
        draw.text((x,345),str(size),fill="#344333")
    preview.save(ROOT / "_local/icon-preview.png")
    print("Generated Windows ICOs, Android vectors/adaptive icons and 512px PNG.")
