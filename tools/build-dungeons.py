"""Makes guides/dungeons.json and guides/maps/ for the companion's dungeon view, out of what is installed on this PC:
the dungeon data of the OneForAll addon and the room pictures in the game's own files. Reads both, changes neither.
The result is for this PC only: parts of the map data may not be passed on. Needs LuaJIT and Pillow.

python tools/build-dungeons.py "<World of Warcraft folder>"
"""
import io
import json
import math
import subprocess
import sys
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path

from PIL import Image, ImageChops

from casc import Casc

ROOT = Path(__file__).parent.parent
OUT = ROOT / "guides"
LONGEST = 1100  # pixels
MARGIN = 0.03
SQUARE = 1600 / 3  # yards of one outdoor picture
casc = assets = None


def prepare(game: str):
    global casc, assets
    casc = Casc(Path(game), "wowf")
    assets = Path(game) / "_forever_/Interface/AddOns/OneForAll/Assets/Maps"


def picture(source, found) -> Image.Image | None:
    try:
        if isinstance(source, str):
            path = next(p for p in (assets / f"{source}.blp", assets / f"{source}.tga", assets / source) if p.is_file())
            return Image.open(path).convert("RGBA")
        return Image.open(io.BytesIO(casc.read_content(found[source]))).convert("RGBA")
    except (KeyError, ValueError, StopIteration, OSError):
        return None  # encrypted until its release, or not installed


def rows(value):
    """An empty Lua table and one with numbers for names look alike as JSON."""
    return value if isinstance(value, list) else []


def draw(key: str, place: dict, data: dict):
    left, top, right, bottom = place["bounds"]
    pad = max(right - left, bottom - top) * MARGIN
    left, top, right, bottom = left - pad, top - pad, right + pad, bottom + pad
    scale = LONGEST / max(right - left, bottom - top)
    size = round((right - left) * scale), round((bottom - top) * scale)
    part = place.get("part")
    tiles = [t for t in rows(data.get("tiles")) if not part or part[0] <= t[1] <= part[2] and part[1] <= t[2] <= part[3]]
    terrain = data.get("terrain") or {}
    if isinstance(terrain, list):
        terrain = {}
    art = rows(data.get("art"))
    found = casc.find({t[0] for t in tiles if not isinstance(t[0], str)} | set(terrain.values()))
    canvas = Image.new("RGBA", size)

    def paste(onto, image, u, v, width, height, angle=0.0):
        image = image.resize((max(1, round(width * scale)), max(1, round(height * scale))), Image.Resampling.LANCZOS)
        if angle:
            image = image.rotate(math.degrees(angle), Image.Resampling.BICUBIC, expand=True)
        layer = Image.new("RGBA", size)
        layer.paste(image, (round((u - left) * scale - image.width / 2), round((v - top) * scale - image.height / 2)))
        onto.alpha_composite(layer)

    def through(image, mask, box):
        """Keeps only what the mask covers."""
        layer = Image.new("RGBA", size)
        paste(layer, mask, (box[0] + box[2]) / 2, (box[1] + box[3]) / 2, box[2] - box[0], box[3] - box[1])
        image.putalpha(ImageChops.multiply(image.getchannel("A"), layer.getchannel("A")))
        return image

    mask = picture(f"{place['map']}_mask", {}) if data.get("mask") else None
    if mask:
        ground = Image.new("RGBA", size)
        for cell, file_id in terrain.items():
            row, column = divmod(int(cell), 64)
            if image := picture(file_id, found):
                paste(ground, image, (column + 0.5) * SQUARE, (row + 0.5) * SQUARE, SQUARE, SQUARE)
        if tiles and not data.get("ground"):
            alpha = ground.getchannel("A")
            ground = ground.point(lambda x: int(x * 0.6))
            ground.putalpha(alpha)
        for name, u1, v1, u2, v2 in art:
            if image := picture(name, found):
                paste(ground, image, (u1 + u2) / 2, (v1 + v2) / 2, u2 - u1, v2 - v1)
        canvas.alpha_composite(through(ground, mask, data["mask"]))

    rooms, missing = Image.new("RGBA", size), 0
    for t in sorted(tiles, key=lambda t: t[6] if len(t) > 6 else 0):
        if image := picture(t[0], found):
            paste(rooms, image, *t[1:6])
        else:
            missing += 1
    extra = place.get("roomMask")
    if extra and not data.get("mask") and (mask := picture(extra[0], {})):
        rooms = through(rooms, mask, extra[1:])
    canvas.alpha_composite(rooms)

    def at(point):
        return {"x": round((point[0] - left) / (right - left), 4), "y": round((point[1] - top) / (bottom - top), 4)}

    drawn = not tiles or missing * 2 <= len(tiles)
    if drawn:
        canvas.save(OUT / "maps" / f"{key}.webp", quality=82, method=4)
    return key, {
        "pins": {b[0]: at(b[1:]) for b in rows(place.get("bosses"))},
        "entrance": at(place["entrance"]) if place.get("entrance") else None,
        "map": {"width": size[0], "height": size[1]} if drawn else None,
    }, f"{missing} of {len(tiles)} rooms can't be read" if missing else ""


def main():
    game = sys.argv[1]
    addon = Path(game) / "_forever_/Interface/AddOns/OneForAll"
    dump = subprocess.run(["luajit", str(ROOT / "tools/dungeons.lua"), addon.as_posix()], capture_output=True, encoding="utf-8", check=True)
    print(dump.stderr, end="")
    data = json.loads(dump.stdout)
    dungeons, maps = data["dungeons"], data["maps"]
    (OUT / "maps").mkdir(parents=True, exist_ok=True)
    with ProcessPoolExecutor(6, initializer=prepare, initargs=(game,)) as pool:
        jobs = [pool.submit(draw, key, d["map"], maps.get(str(d["map"]["map"])) or {}) for key, d in dungeons.items() if d.get("map")]
        drawn = {}
        for job in jobs:
            key, result, problem = job.result()
            drawn[key] = result
            if problem:
                print(f"{key}: {problem}{'' if result['map'] else ', so it has no map'}")
    book = {}
    for key, d in sorted(dungeons.items()):
        map_ = drawn.get(key, {"pins": {}, "entrance": None, "map": None})
        bosses = [{**b, "encounters": rows(b["encounters"]), **map_["pins"].get(b["name"], {})} for b in d["bosses"]]
        for name in map_["pins"].keys() - {b["name"] for b in bosses}:
            print(f"{key}: the map's {name} isn't in the boss list")
        book[key] = {"name": d["name"], "instance": d["instance"], "maps": rows(d["maps"]), "quests": rows(d["quests"]),
                     "bosses": bosses, "map": map_["map"], "entrance": map_["entrance"]}
    (OUT / "dungeons.json").write_text(json.dumps(book, ensure_ascii=False, indent=1), encoding="utf-8")
    print(f"{len(book)} dungeons, {sum(1 for d in book.values() if d['map'])} with a map")


if __name__ == "__main__":
    main()
