"""Exercise the terrain controls through the published CLI using small, known PNG rasters."""
import json
import math
from pathlib import Path
import struct
import subprocess
import sys
import tempfile

import numpy as np
from PIL import Image
from verify_river_mouths import Battle, STEPS


def btl_cells(path):
    raw = path.read_bytes()

    def number(fmt, offset):
        return struct.unpack_from("<" + fmt, raw, offset)[0]

    def field(table, slot):
        vt = table - number("i", table)
        entry = 4 + 2 * slot
        if entry >= number("H", vt):
            return None
        relative = number("H", vt + entry)
        return table + relative if relative else None

    def pointer(offset):
        return offset + number("I", offset)

    terrain = pointer(field(pointer(0), 1))
    vec = pointer(field(terrain, 2))
    flags = np.frombuffer(raw, "<u2", number("I", vec), vec + 4)
    features = np.zeros(len(flags), dtype=int)
    attr = field(terrain, 3)
    offset = pointer(attr) + 4 if attr else 0
    for cell, value in enumerate(flags):
        for bit in (0x400, 0x800, 0x1000):
            if value & bit:
                if bit == 0x800:
                    features[cell] = raw[offset]
                offset += 4
    return flags, features


def verify(exe, folder):
    cols, rows = 9, 6
    world_w, world_h = 69 * (cols - 1) + 92, 80 * rows + 40
    width, height = math.ceil(world_w * 8 / 69), math.ceil(world_h * 8 / 69)
    yy, xx = np.indices((height, width))
    blank = np.zeros((height, width), dtype="uint8")
    target, neighbour = 3 * cols + 4, 3 * cols + 5

    def pixels(cell):
        col, row = cell % cols, cell // cols
        dx = abs((xx + .5) * world_w / width - (col * 69 + 46))
        dy = abs((yy + .5) * world_h / height - (row * 80 + 40 + col % 2 * 40))
        return np.flatnonzero((dy <= 40) & (dx <= 46 - 23 * dy / 40))

    def png(name, values):
        path = folder / (name + ".png")
        Image.fromarray(values).save(path)
        return path.name

    project = folder / "settings.json"
    output = folder / "result.btl"

    def generate(settings, **layers):
        project.write_text(json.dumps(dict(Columns=cols, Rows=rows, PngMinMetres=0, PngMaxMetres=255,
                                           Terrain=settings, **layers)), encoding="utf-8")
        run = subprocess.run([str(exe), "--generate", str(project), str(output)], capture_output=True)
        if run.returncode:
            raise RuntimeError(run.stderr.decode())
        flags, features = btl_cells(output)
        return flags, features, json.loads(run.stdout)["Counts"]

    a, b = pixels(target), pixels(neighbour)
    # Half the valid hydro pixels are water; the rest of the cell is transparent.
    hydro = np.zeros((height, width, 4), dtype="uint8")
    hydro[:, :, 3] = 255
    rgba = hydro.reshape(-1, 4)
    rgba[a, 3] = 0
    rgba[a[:20], 3] = 255
    rgba[a[:5], :3] = 1
    rgba[a[5:10], :3] = 2
    rgba[b, :3] = 2
    mix = png("coast", hydro)
    for percent, becomes_water in ((0, True), (49.9, True), (50, False), (100, False)):
        flags, _, _ = generate({"WaterPercent": percent}, Water=mix)
        assert bool(flags[target] & 512) == becomes_water and flags[neighbour] & 512 and not flags[0] & 512

    feature = np.zeros_like(hydro)
    feature.reshape(-1, 4)[a[:4]] = [46, 46, 46, 255]
    thin = png("short-channel", feature)
    for percent, detected in ((0, True), (1.67, True), (50, False), (100, False)):
        _, types, stats = generate({"RiverPercent": percent, "RiverWaterStrength": 0}, Features=thin)
        assert (46 <= types[target] <= 48) == detected and stats["river"] == int(detected)
        assert stats["riverMouth"] == 0

    # One isolated inlet on each edge, and three separate rivers sharing one
    # water cell. Exercise both column parities and both lake and ocean inputs.
    geometry = Battle(output)
    for water in (target, neighbour):
        for facings in [(d,) for d in range(6)] + [(0, 2, 4)]:
            source = blank.copy()
            source.flat[pixels(water)] = 1 if water == target else 2
            for facing in facings:
                source.flat[pixels(geometry.neighbor(water, facing))] = 3
            flags, _, stats = generate({"RiverWaterStrength": 0}, Water=png("inlets", source))
            mouths = list(Battle(output).mouths())
            assert stats["riverMouth"] == len(facings) and stats["riverMouthUnplaced"] == 0
            assert {(j, v) for _, _, v, j, _, _, _ in mouths} == {(water, d) for d in facings}
            assert len(mouths) == len(facings) and all(slot == 0 and err == 0 for _, slot, _, _, err, _, _ in mouths)
            for host, _, facing, _, _, dx, dy in mouths:
                if host == water:
                    assert facing == facings[0] and dx == dy == 0
                else:
                    assert flags[host] & 0x800 and host == geometry.neighbor(water, facing)
                    assert (dx, dy) == tuple(-n for n in STEPS[facing])

    # A narrow river feeds a promoted water cell, even without sea or lake input.
    source = blank.copy()
    source.flat[a] = 3
    source.flat[b[:5]] = 3
    _, _, stats = generate({"RiverWaterStrength": 50}, Water=png("wide-channel", source))
    assert stats["riverWater"] == stats["riverMouth"] == 1
    mouth, = Battle(output).mouths()
    assert mouth[3] == target and geometry.neighbor(target, mouth[2]) == neighbour
    _, _, stats = generate({"RiverWaterStrength": 100}, Water=png("all-wide", source))
    assert stats["riverWater"] == 2 and stats["riverMouth"] == 0

    flat = png("flat", blank + 50)
    assert generate({"SeaLevelMetres": 51}, Elevation=flat)[2]["water"] == cols * rows
    assert generate({"SeaLevelMetres": 50}, Elevation=flat)[2]["water"] == 0
    assert generate({"SeaLevelMetres": 51}, Elevation=flat, Water=png("land", blank))[2]["water"] == 0
    assert generate({"SeaLevelMetres": 51}, Elevation=flat, Cover=png("grass", blank + 30))[2]["water"] == 0

    dem = png("rough", np.where(xx % 4 < 2, 40, 200).astype("uint8"))
    bands = ["ElevationHill", "ElevationLowMountain", "ElevationHighMountain"]
    unreachable = {"Elevation": 5000, "Relief": 5000}
    for tier, key in enumerate(bands):
        for elev, diff, passes in ((10, 10, True), (500, 10, False), (10, 500, False)):
            settings = {k: unreachable for k in bands}
            settings.update(UseLocalRelief=False)
            settings[key] = {"Elevation": elev, "Relief": diff}
            _, types, _ = generate(settings, Elevation=dem)
            assert types[target] == (31 + tier if passes else 0)

    cover = blank + 30
    cover.flat[a[:20]] = 10
    cover.flat[a[20:30]] = 95
    mix_cover = png("forest-margin", cover)
    mapping = {"Trees": {"Ground": 1, "Feature": "TropicalForest"}}
    assert generate({"Mapping": mapping}, Cover=mix_cover)[1][target] == 0
    for percent, expected in ((0, 22), (35, 22), (65, 0)):
        _, types, _ = generate({"Mapping": mapping, "ForestPercent": percent}, Cover=mix_cover)
        assert types[target] == expected and types[0] == 0
    cover = blank + 30
    cover.flat[a] = 60
    cover.flat[b] = 90
    settings = {"Mapping": {"Bare": {"Ground": 0, "Feature": "Cactus"},
                            "Wetland": {"Ground": 1, "Feature": "River"}}, "RiverWaterStrength": 0}
    mixed = png("bare-and-wet", cover)
    flags, types, _ = generate(settings, Cover=mixed)
    assert flags[target] & 7 == 0 and types[target] == 25 and 46 <= types[neighbour] <= 48
    flags, types, _ = generate(dict(settings, RiverWaterStrength=100), Cover=mixed)
    assert flags[neighbour] & 512 and types[neighbour] == 0

    ground = np.zeros_like(hydro)
    ground.reshape(-1, 4)[b] = [2, 2, 2, 255]
    cover = blank + 30
    cover.flat[a] = 70
    ice = png("ice", cover)
    painted = png("painted-ground", ground)
    flags, _, _ = generate({"SnowLineMetres": 51}, Elevation=flat, Ground=painted, Cover=ice)
    assert flags[target] & 7 == 3 and flags[neighbour] & 7 == 2 and flags[0] & 7 == 1
    flags, _, _ = generate({"SnowLineMetres": 50}, Elevation=flat, Ground=painted, Cover=ice)
    assert flags[0] & 7 == 3 and flags[neighbour] & 7 == 2

    forest = png("trees", blank + 10)
    hill = dict(UseLocalRelief=False, ElevationHill={"Elevation": 0, "Relief": 10},
                ElevationLowMountain=unreachable, ElevationHighMountain=unreachable)
    woods_on_hills = {"First":"River", "Second":"Painted", "Third":"Mountains", "Fourth":"LandCover", "Fifth":"Hills"}
    assert generate(hill, Elevation=dem, Cover=forest)[1][target] == 34
    assert generate(dict(hill, Priority=woods_on_hills), Elevation=dem, Cover=forest)[1][target] == 21
    hill["ElevationLowMountain"] = {"Elevation": 0, "Relief": 10}
    assert generate(dict(hill, Priority=woods_on_hills), Elevation=dem, Cover=forest)[1][target] == 35
    hand_first = dict(woods_on_hills, First="Painted", Second="River")
    water = png("river", blank + 3)
    feature.reshape(-1, 4)[a] = [0, 0, 0, 255]
    manual = png("leave-empty", feature)
    _, types, _ = generate({"Priority":hand_first, "RiverWaterStrength":0}, Water=water, Features=manual)
    assert types[target] == 0 and 46 <= types[neighbour] <= 48
    assert generate({"Priority":hand_first, "RiverWaterStrength":100}, Water=water, Features=manual)[0][target] & 512

    sand = png("sand", blank + 2)
    rates = {"DunePercent":40, "CactusPercent":30, "DesertSeed":-17}
    _, types, counts = generate(rates, Ground=sand, Features=manual)
    assert types[target] == 0 and 0 < counts["dune"] < cols * rows and 0 < counts["cactus"] < cols * rows
    first_bytes = output.read_bytes()
    generate(rates, Ground=sand, Features=manual)
    assert first_bytes == output.read_bytes()
    assert not np.array_equal(types, generate(dict(rates, DesertSeed=18), Ground=sand, Features=manual)[1])
    for key, game_id in (("DunePercent", 52), ("CactusPercent", 25)):
        assert np.all(generate({key:100}, Ground=sand)[1] == game_id)
    assert not generate(rates, Cover=forest)[2]["cactus"]
    last = output.read_bytes()
    try:
        generate({"DunePercent":60,"CactusPercent":60}, Ground=sand)
    except RuntimeError:
        assert output.read_bytes() == last
    else:
        raise AssertionError("Overlapping desert probabilities were accepted")


if __name__ == "__main__":
    with tempfile.TemporaryDirectory(prefix="layer-map-parameters-") as temp:
        verify(Path(sys.argv[1]).resolve(), Path(temp))
    print("Water, rivers, six mouth facings, shared inlets, wide channels, terrain bands, mapping, forest, snow, priorities and desert generation passed.")
