"""Rebuild nanoCAD icons and the ribbon preview from the repository root with Pillow."""
from pathlib import Path
from xml.etree import ElementTree
from PIL import Image, ImageDraw, ImageFont

folder = Path("installer_nano")
panel = Image.new("RGB", (360, 146), "#f4f6fa")
draw = ImageDraw.Draw(panel)
font = ImageFont.truetype("FreeSans.ttf", 17)
draw.rectangle((0, 0, 359, 33), "#243750")
draw.text((18, 8), "HTTP Server", font=font, fill="white")
buttons = ElementTree.parse(folder / "RibbonRoot.cui").findall(".//RibbonCommandButton")
for i, button in enumerate(buttons):
    command = button.get("MenuMacroID")
    icon = Image.new("RGBA", (128, 128))
    pen = ImageDraw.Draw(icon)
    if command == "HTTPSTART":
        pen.polygon([(22, 8), (116, 64), (22, 120)], "#098366")
    elif command == "HTTPSTOP":
        pen.rounded_rectangle((14, 14, 114, 114), 14, "#cd4146")
    elif command == "HTTPSTATUS":
        pen.ellipse((6, 6, 122, 122), "#2763ae")
        pen.ellipse((56, 26, 72, 42), "white")
        pen.rectangle((57, 55, 71, 99), "white")
    else:
        raise ValueError(command)
    icon.save(folder / "icons" / (command + ".ico"), sizes=[(16, 16), (32, 32)])
    tile = icon.resize((40, 40), Image.Resampling.LANCZOS)
    x = 60 + i * 120
    panel.paste(tile, (x - 20, 51), tile)
    draw.text((x, 110), button.get("Text"), font=font, anchor="mm", fill="#21344c")
panel.save("docs/screenshots/nanocad-panel.png")
