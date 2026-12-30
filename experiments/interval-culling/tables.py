"""Prints the results of run.py as the Markdown tables of the report.

    python tables.py <results.jsonl>
"""
import json
import sys

rows = [json.loads(line) for line in open(sys.argv[1])]


def ms(x):
    return f"{x:,.0f}" if x >= 100 else f"{x:.1f}" if x >= 10 else f"{x:.2f}"


def times(x):
    return f"{x:,.0f}" if x >= 10 else f"{x:.1f}"


def table(title, header, lines):
    print(f"\n### {title}\n")
    print("| " + " | ".join(header) + " |")
    print("|" + "|".join("---" if i < 2 else "---:" for i in range(len(header))) + "|")
    for line in lines:
        print("| " + " | ".join(str(cell) for cell in line) + " |")


def group(name):
    return [r for r in rows if r["group"] == name]


def plain(r, key, shown=ms):
    return shown(r[key]) if key in r else "not run"


table("Tiles of the picture", ["Solids", "Layout", "Whole scene, ms", "Cull, ms", "March, ms", "Culled, ms", "Times faster",
                               "Solids for a tile", "Longest list", "Empty tiles", "Calls for a pixel, whole", "Culled", "Cull by level, ms"],
      [[f"{r['solids']:,}", r["layout"], plain(r, "plain_ms"), ms(r["cull_ms"]), ms(r["march_ms"]), ms(r["culled_ms"]),
        plain(r, "speedup", times), r["mean_list"][-1], r["longest_list"], f"{r['empty_tiles']:.0%}",
        plain(r, "plain_calls", lambda x: f"{x:,.0f}"), f"{r['culled_calls']:.1f}", ", ".join(ms(x) for x in r["cull_parts_ms"])]
       for r in group("tiles") + group("large")])

table("Tiles: how the pictures compare", ["Solids", "Layout", "Culled by mistake", "Pixels that differ", "Hit in one, miss in the other",
                                          "Differ with shorter steps alone"],
      [[f"{r['solids']:,}", r["layout"], r["culled_by_mistake"], f"{r['differing_pixels']:,}", r["hit_or_miss_pixels"],
        f"{r['floor_differing_pixels']:,}" if "floor_differing_pixels" in r else "not run"] for r in group("tiles")])

table("Tiles: which levels", ["Solids", "Tile sides", "Cull, ms", "March, ms", "Culled, ms", "Solids for a tile at each level"],
      [[f"{r['solids']:,}", ", ".join(map(str, r["tiles"])), ms(r["cull_ms"]), ms(r["march_ms"]), ms(r["culled_ms"]),
        ", ".join(map(str, r["mean_list"]))] for r in group("levels")])

table("Tiles: the solid's own interval function against a ball around it", ["Solids", "Shape", "Question asked of", "Cull, ms", "March, ms",
                                                                            "Culled, ms", "Solids for a tile", "Calls for a pixel"],
      [[f"{r['solids']:,}", r["shape"], "the ball" if r["bound"] == "ball" else "the solid", ms(r["cull_ms"]), ms(r["march_ms"]),
        ms(r["culled_ms"]), r["mean_list"][-1], f"{r['culled_calls']:.1f}"] for r in group("bounds")])

table("Cells of a grid in space", ["Solids", "Layout", "Shadows", "Whole scene, ms", "Whole scene in its box, ms", "Grid, ms", "March, ms",
                                   "Times faster, march alone", "With the grid built each frame", "Over the box, grid built each frame",
                                   "Solids for a cell", "Unequal to the box's picture", "Differ from whole scene", "Whole scene timed"],
      [[f"{r['solids']:,}", r["layout"], "yes" if r["shadows"] else "no", ms(r["plain_ms"]), ms(r["boxed_ms"]), ms(r["cull_ms"]),
        ms(r["march_ms"]), times(r["speedup_march_only"]), times(r["speedup"]), times(r["speedup_over_boxed"]), r["mean_list"][0],
        r["unequal_colors"] + r["unequal_reaches"], f"{r['differing_pixels']:,}", f"{r['plain_repeats']} times"] for r in group("grid")])

table("Median over least, culled frame", ["Group", "Smallest", "Largest"],
      [[name, f"{min(r['culled_median_ms'] / r['culled_ms'] for r in group(name)):.2f}",
        f"{max(r['culled_median_ms'] / r['culled_ms'] for r in group(name)):.2f}"] for name in sorted({r["group"] for r in rows})])

table("Grid: how fine", ["Solids", "Cells", "Grid, ms", "March, ms", "Solids for a cell", "Longest list", "Calls for a pixel"],
      [[f"{r['solids']:,}", " by ".join(map(str, r["grid"])), ms(r["cull_ms"]), ms(r["march_ms"]), r["mean_list"][0], r["longest_list"],
        f"{r['culled_calls']:.1f}"] for r in group("cells")])

table("One thread of the processor", ["Solids", "Layout", "Whole scene, ms", "Cull, ms", "March, ms", "Culled, ms", "Times faster"],
      [[f"{r['solids']:,}", r["layout"], plain(r, "plain_ms"), ms(r["cull_ms"]), ms(r["march_ms"]), ms(r["culled_ms"]),
        plain(r, "speedup", times)] for r in group("cpu")])
