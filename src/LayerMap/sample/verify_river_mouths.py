"""Measure river/mouth seams in the game's atlas and check them against actual BTL records."""
import argparse
from collections import Counter, defaultdict
from itertools import groupby
from math import hypot
from pathlib import Path
import struct
import xml.etree.ElementTree as ET

import numpy as np
from PIL import Image


# Sprite pixels from anchor to edge midpoint, clockwise from north. The same
# numbers also give one full centre-to-centre step in BTL offset units (2 px).
STEPS = ((0, -80), (69, -40), (69, 40), (0, 80), (-69, 40), (-69, -40))


def edge_samples(alpha, anchor, direction):
    ex, ey = STEPS[direction]
    cx, cy = anchor[0] + ex, anchor[1] + ey
    height, width = alpha.shape
    def opaque(x, y):
        return 0 <= x < width and 0 <= y < height and alpha[y, x] > 64

    open_edge = any(opaque(cx + x, cy + y) for x in range(-6, 7) for y in range(-6, 7))
    nx, ny = ex / hypot(ex, ey), ey / hypot(ex, ey)
    profile = {t for t in range(-38, 39) if any(
        opaque(round(cx - ny*t - nx*inset), round(cy + nx*t - ny*inset)) for inset in (0, 1, 2))}
    return open_edge, profile


def measure(assets):
    config = ET.parse(assets / "config/def_mapterrain.xml")
    atlas = ET.fromstring("<root>" + (assets / "rivers.xml").read_text(encoding="utf-8-sig") + "</root>")
    slices = {image.get("name"): image for image in atlas.iter("Image")}
    with Image.open(assets / "rivers.webp") as image:
        alpha = np.asarray(image.convert("RGBA"))[:, :, 3]
    masks, profiles = {}, {}
    for terrain in config.iter("terrain"):
        kind = int(terrain.get("terrain"))
        if kind not in (46, 47, 48, 49):
            continue
        for variant, tile in enumerate(terrain.findall("tile")):
            part = slices[tile.get("image")]
            x, y, w, h, rx, ry = (int(part.get(key)) for key in ("x", "y", "w", "h", "refx", "refy"))
            mask = 0
            for direction in range(6):
                opened, profile = edge_samples(alpha[y:y+h, x:x+w], (rx, ry), direction)
                mask |= int(opened) << direction
                profiles[kind, variant, direction] = profile
            masks[kind, variant] = mask
            if kind == 49:
                assert mask == 1 << variant
            else:
                assert mask.bit_count() == kind - 45
    pairings, widths = defaultdict(set), Counter()
    for facing in range(6):
        opposite = (facing + 3) % 6
        for (kind, variant), mask in masks.items():
            if kind == 49:
                continue
            shared = profiles[49, facing, facing] & {-t for t in profiles[kind, variant, opposite]}
            assert bool(shared) == bool(mask & (1 << opposite)), (kind, variant, facing)
            widths[len(shared)] += 1
            if shared:
                pairings[facing, kind].add(variant)
    print("Common edge samples (width: pair count)", dict(sorted(widths.items())))
    return masks, pairings


class Battle:
    def __init__(self, path):
        raw = path.read_bytes()

        def number(fmt, pos):
            return struct.unpack_from("<" + fmt, raw, pos)[0]

        def field(table, slot):
            vtable = table - number("i", table)
            entry = 4 + 2*slot
            offset = number("H", vtable + entry) if entry < number("H", vtable) else 0
            return table + offset if offset else None

        def pointer(pos):
            return pos + number("I", pos)

        terrain = pointer(field(pointer(0), 1))
        self.cols, self.rows = struct.unpack_from("<HH", raw, field(terrain, 0))
        vec = pointer(field(terrain, 2))
        flags = np.frombuffer(raw, "<u2", number("I", vec), vec+4)
        assert len(flags) == self.cols * self.rows
        self.water = (flags & 512) != 0
        present = np.column_stack([(flags & bit) != 0 for bit in (0x400, 0x800, 0x1000)])
        self.layers = np.full((len(flags), 3, 4), -1, dtype=np.int16)
        attr = field(terrain, 3)
        count = number("I", pointer(attr)) if attr else 0
        assert np.count_nonzero(present) == count
        if count:
            packed = np.frombuffer(raw, np.uint8, count*4, pointer(attr)+4).reshape(-1, 4)
            data = packed.astype(np.int16)
            data[:, 2:] = packed[:, 2:].view(np.int8)
            self.layers[present] = data

    def neighbor(self, cell, direction):
        col, row = cell % self.cols, cell // self.cols
        dx, dy = STEPS[direction]
        c = col + dx // 69
        r = row + (dy + 40*(col % 2 - c % 2)) // 80
        return r*self.cols + c if 0 <= c < self.cols and 0 <= r < self.rows else -1

    def mouths(self):
        for host, slot in zip(*np.where(self.layers[:, :, 0] == 49)):
            _, facing, dx, dy = map(int, self.layers[host, slot])
            choices = [(hypot(dx, dy), int(host))]
            for direction, (x, y) in enumerate(STEPS):
                neighbor = self.neighbor(int(host), direction)
                if neighbor >= 0:
                    choices.append((hypot(dx-x, dy-y), neighbor))
            distance, target = min(choices)
            yield int(host), int(slot), facing, target, distance, dx, dy


def ranges(variants):
    parts = []
    for _, g in groupby(enumerate(sorted(variants)), key=lambda item: item[1] - item[0]):
        seq = [v for _, v in g]
        parts.append(str(seq[0]) if len(seq) == 1 else f"{seq[0]}-{seq[-1]}")
    return ", ".join(parts) or "-"


def survey_original(assets, masks, pairings):
    counts, centered, matched = Counter(), Counter(), Counter()
    observed = defaultdict(set)
    for path in sorted((assets / "stage").glob("*.btl")):
        battle = Battle(path)
        counts["maps"] += 1
        mouths = list(battle.mouths())
        counts["maps with mouths"] += bool(mouths)
        targets = Counter()
        for host, slot, facing, target, _, dx, dy in mouths:
            assert slot == 0 and 0 <= facing < 6
            counts["mouths"] += 1
            counts["stored on water"] += bool(battle.water[host])
            if not battle.water[target]:
                counts["anchor nearest land"] += 1
                continue
            targets[target] += 1
            river = battle.neighbor(target, facing)
            if river < 0 or battle.water[river]:
                counts["water without facing land river"] += 1
                continue
            inlet = (facing + 3) % 6
            hits = [(k, v, x, y) for k, v, x, y in battle.layers[river]
                    if 46 <= k <= 48 and masks[k, v] & (1 << inlet)]
            if not hits:
                counts["water without facing land river"] += 1
                continue
            matched[facing] += 1
            counts["matched via neighboring host"] += host != target
            if dx == dy == 0:
                for k, v, x, y in hits:
                    if x == y == 0:
                        observed[facing, k].add(int(v))
                centered[facing] += any(x == y == 0 for _, _, x, y in hits)
        counts["water tiles carrying two mouths after offsets"] += sum(n == 2 for n in targets.values())
    if not counts["maps"]:
        raise ValueError("No original stage/*.btl files found")
    print("Original BTLs", dict(counts))
    print("Matched by variant", sorted(matched.items()), "both sprites centred", sorted(centered.items()))
    print("Distinct compatible pairs", sum(map(len, pairings.values())),
          "distinct centred original pairs", sum(map(len, observed.values())))
    for facing in range(6):
        for group in (pairings, observed):
            print("atlas" if group is pairings else "BTL  ", facing,
                  *(ranges(group[facing, k]) for k in (46, 47, 48)), sep=" | ")


def verify_generated(path, masks):
    battle = Battle(path)
    expected, actual = Counter(), Counter()
    half_edges = 0
    for cell, slot in zip(*np.where((battle.layers[:, :, 0] >= 46) & (battle.layers[:, :, 0] <= 48))):
        k, v, x, y = battle.layers[cell, slot]
        assert slot == 1 and not battle.water[cell] and x == y == 0, (cell, slot)
        for d in range(6):
            j = battle.neighbor(int(cell), d)
            if not masks[k, v] & (1 << d) or j < 0:
                continue
            back = (d + 3) % 6
            if battle.water[j]:
                expected[j, back] += 1
            else:
                kind, variant = battle.layers[j, 1, :2]
                if 46 <= kind <= 48:
                    assert masks[kind, variant] & (1 << back), (cell, j)
                    half_edges += 1
    for host, slot, facing, target, residual, dx, dy in battle.mouths():
        assert slot == 0 and residual == 0 and 0 <= facing < 6, (host, slot, dx, dy)
        actual[target, facing] += 1
    assert actual == expected, ("missing", expected-actual, "unexpected", actual-expected)
    multiplicity = Counter(Counter(target for target, _ in actual.elements()).values())
    print(path.name, sum(actual.values()), "matched mouths;", dict(sorted(multiplicity.items())),
          "water tiles by number of inlets;", half_edges//2, "reciprocal river seams.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("assets", type=Path, help="game resources/assets directory")
    parser.add_argument("--original", action="store_true", help="also survey the original stage/*.btl files")
    parser.add_argument("--generated", type=Path, nargs="+", help="verify independently generated BTL maps")
    args = parser.parse_args()
    measured_masks, compatible = measure(args.assets)
    if args.original:
        survey_original(args.assets, measured_masks, compatible)
    for generated in args.generated or ():
        verify_generated(generated, measured_masks)
