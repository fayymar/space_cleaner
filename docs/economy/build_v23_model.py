#!/usr/bin/env python3
"""Builds docs/V23_ECONOMY_MODEL.xlsx and docs/economy/charts/v23_*.png from the V2.3 Economy Lab outputs.

Inputs (all generated from the game's Core by `dotnet run -c Release --project Tools/DotNet/EconomySim -- export` and `-- v22`):
  docs/economy/v22_catalog.csv, v22_start_stats.csv, v22_world.csv, v22_field.csv   the single balance source (V2CatalogData)
  docs/economy/v22_runs.csv, v22_summary.csv, v22_purchases.csv, v22_timeline.csv  the simulated runs
  docs/qa/v22/*/result.txt                                                           real Unity build runs (autoplayer, input only)
The "Model" sheet recomputes every price of the selected variant with Excel formulas from editable parameters (yellow cells) and
compares the result with the Core price, so the table, the game and the simulator are checked against each other.
Run with any Python 3 that has openpyxl + matplotlib (e.g. Blender's Python with PYTHONPATH to a folder holding both).
Model numbers are simulations of play, NOT player measurements (docs/V23_ECONOMY.md).
"""
import csv, glob, os, statistics as st, collections
import openpyxl
from openpyxl.styles import Font, PatternFill
from openpyxl.drawing.image import Image as XLImage
from openpyxl.utils import get_column_letter
import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt

HERE = os.path.dirname(os.path.abspath(__file__))
DOCS = os.path.dirname(HERE)
CH = os.path.join(HERE, "charts")
QA = os.path.join(DOCS, "qa", "v23")
OUT = os.path.join(DOCS, "V23_ECONOMY_MODEL.xlsx")
os.makedirs(CH, exist_ok=True)
HEAD = PatternFill("solid", fgColor="DDDDDD")
EDIT = PatternFill("solid", fgColor="FFF2CC")


def rows(name):
    p = os.path.join(HERE, name)
    if not os.path.exists(p):
        return []
    with open(p, encoding="utf-8") as f:
        return list(csv.DictReader(f))


def num(v):
    try:
        f = float(v)
        return int(f) if f.is_integer() and abs(f) < 1e15 else f
    except (TypeError, ValueError):
        return v


def fnum(v, d=None):
    try:
        return float(v)
    except (TypeError, ValueError):
        return d


wb = openpyxl.Workbook()
wb.remove(wb.active)


def sheet(title, data, note=None):
    ws = wb.create_sheet(title)
    r0 = 1
    if note:
        ws.cell(1, 1, note).font = Font(italic=True)
        r0 = 3
    if data:
        keys = list(data[0].keys())
        for c, k in enumerate(keys, 1):
            cell = ws.cell(r0, c, k)
            cell.font = Font(bold=True)
            cell.fill = HEAD
            ws.column_dimensions[get_column_letter(c)].width = max(10, min(40, len(k) + 2))
        for r, row in enumerate(data, r0 + 1):
            for c, k in enumerate(keys, 1):
                ws.cell(r, c, num(row[k]))
        ws.freeze_panes = ws.cell(r0 + 1, 1)
    return ws


catalog = rows("v22_catalog.csv")
version = catalog[0]["balance_version"] if catalog else "?"
readme = wb.create_sheet("README")
for i, line in enumerate([
    "SPACE CLEANER V2.2 — economy model (" + version + ")",
    "Generated from the game's Core (V2CatalogData / V2CatalogModel / V2EconomySim). Do not edit the data sheets by hand: re-run the export.",
    "Model sheet: yellow cells are parameters of the price formula; 'price_formula' recomputes the price in Excel, 'core_price' is the game's price, 'match' must be TRUE.",
    "Runs / Summary: simulated runs on the real Core (field of 100 000 objects, ledger, furnace, drones, buoys, containers) — a model of play, not a measurement.",
    "Real runs: the Unity build played by the autoplayer through input only (no teleport, no granted credits). x1 = realistic, other speeds are ACCELERATED.",
    "Variants: v23 (selected, V2.3, layered field), smooth (V2.2), jumps (expensive tool unlocks), fast_automation (cheaper drones). Strategies: Normal (balanced), Novice, Efficient, ToolFocused (magnet+net first), AutomationFocused, Suboptimal, BackpackFirst, YieldFirst, GravityFirst, NoRares.",
    "Sources of the method: docs/V23_ECONOMY.md (Pecorella / idle-math, geometric cost curves, ROI, Machinations-style flow).",
], 1):
    readme.cell(i, 1, line)
readme.column_dimensions["A"].width = 160

# ---- the price model with formulas
cats = ["Tools", "Gear", "Furnace", "Automation", "Equipment"]
# the parameters come from the Core export (V2CatalogModel), never typed here
_pm = [r for r in rows("v22_price_model.csv") if r["variant"] == "v23"]
params = {"v23": {
    "TierBase": [float(r["value"]) for r in sorted([r for r in _pm if r["parameter"] == "tier_base"], key=lambda r: int(r["index"]))],
    "Growth": [float(next(r["value"] for r in _pm if r["parameter"] == "growth" and r["index"] == c)) for c in cats],
    "Unlock": float(next(r["value"] for r in _pm if r["parameter"] == "unlock_factor")),
    "Auto": float(next(r["value"] for r in _pm if r["parameter"] == "automation_factor")),
    "FirstCollector": float(next(r["value"] for r in _pm if r["parameter"] == "first_collector")),
    "FirstContainer": float(next(r["value"] for r in _pm if r["parameter"] == "first_container")),
}}
m = wb.create_sheet("Model")
m["A1"] = "Parameters (v23 variant, edit the yellow cells to explore; the game uses V2CatalogModel.V23 = Selected)"
m["A1"].font = Font(bold=True)
m["A3"] = "tier"
for t in range(5):
    m.cell(3, 2 + t, t)
    c = m.cell(4, 2 + t, params["v23"]["TierBase"][t])
    c.fill = EDIT
m["A4"] = "tier base"
m["A6"] = "category"
for i, cname in enumerate(cats):
    m.cell(6, 2 + i, cname)
    c = m.cell(7, 2 + i, params["v23"]["Growth"][i])
    c.fill = EDIT
m["A7"] = "growth per level"
m["A9"], m["B9"] = "unlock factor", params["v23"]["Unlock"]
m["A10"], m["B10"] = "automation factor", params["v23"]["Auto"]
m["A11"], m["B11"] = "first collector", params["v23"]["FirstCollector"]
m["A12"], m["B12"] = "first container (buoy = x2)", params["v23"]["FirstContainer"]
for r in range(9, 13):
    m.cell(r, 2).fill = EDIT
hdr = ["item", "name_ru", "category", "tier", "level", "unlock_line", "raw", "price_formula", "core_price", "match", "effects"]
for c, h in enumerate(hdr, 1):
    cell = m.cell(14, c, h)
    cell.font = Font(bold=True)
    cell.fill = HEAD
r = 15
prev_item = None
for row in [x for x in catalog if x["variant"] == "v23"]:
    item, lvl, cat, tier = row["item"], int(row["level"]), row["category"], int(row["tier"])
    unlock = item in ("magnet", "net", "gravity", "grabber")
    m.cell(r, 1, item)
    m.cell(r, 2, row["name_ru"])
    m.cell(r, 3, cat)
    m.cell(r, 4, tier)
    m.cell(r, 5, lvl)
    m.cell(r, 6, unlock)
    ci = cats.index(cat) + 2
    tb = get_column_letter(2 + tier) + "$4"
    gr = get_column_letter(ci) + "$7"
    auto = "1" if cat not in ("Automation", "Equipment") else "$B$10"
    unl = "IF(AND(E{r}=1,F{r}),$B$9,1)".format(r=r)
    m.cell(r, 7, "=ROUND({tb}*{gr}^(E{r}-1)*{auto}*{unl}/10,0)*10".format(tb=tb, gr=gr, auto=auto, unl=unl, r=r))
    if item == "collector_count" and lvl == 1:
        f = "=$B$11"
    elif item == "container_count" and lvl == 1:
        f = "=$B$12"
    elif item == "buoy_count" and lvl == 1:
        f = "=$B$12*2"
    elif prev_item == item:
        f = "=MAX(G{r},H{p}+10)".format(r=r, p=r - 1)
    else:
        f = "=G{r}".format(r=r)
    m.cell(r, 8, f)
    m.cell(r, 9, int(row["price"]))
    m.cell(r, 10, "=H{r}=I{r}".format(r=r))
    m.cell(r, 11, row["effects"])
    prev_item = item
    r += 1
m.column_dimensions["A"].width = 22
m.column_dimensions["B"].width = 34
m.column_dimensions["K"].width = 60

sheet("Catalog_all_variants", catalog, "Every line, level, price and effect of the three variants (generated by the Core export)")
sheet("Price_model_params", rows("v22_price_model.csv"), "Parameters of V2CatalogModel for each variant (the Model sheet starts from the v23 ones)")
sheet("Start_stats", rows("v22_start_stats.csv"), "Level-0 values (Robo Hand and the backpack; capacities in pieces)")
world = []
with open(os.path.join(HERE, "v22_world.csv"), encoding="utf-8") as f:
    for line in f:
        world.append({"line": line.strip()})
sheet("World", world, "Categories, size classes, metal share, rares 480/195/67/8, tank 123 000, overflow 10 cr/unit")
sheet("Field", rows("v22_field.csv"), "The field around the ship (clear zone, max distance)")

runs = rows("v23_runs.csv")
summary = rows("v23_summary.csv")
sheet("Summary", summary, "Medians and percentiles per variant and strategy (simulation)")
sheet("Runs", runs, str(len(runs)) + " simulated runs (variant x strategy x seed)")

# purchases: aggregated per item for the selected variant (payback)
pur = rows("v23_purchases.csv")
agg = collections.defaultdict(list)
for p in pur:
    if p["variant"] == "v23" and p["strategy"] == "Normal":
        agg[(p["item"], int(p["level"]))].append(p)
pa = []
for (item, lvl), ps in sorted(agg.items(), key=lambda kv: st.median([fnum(x["minute"], 0) for x in kv[1]])):
    pb = [fnum(x["payback_min"]) for x in ps if fnum(x["payback_min"]) is not None]
    pa.append({"item": item, "level": lvl, "price": ps[0]["price"], "bought_in_runs": len(ps),
               "median_minute": round(st.median([fnum(x["minute"], 0) for x in ps]), 1),
               "median_cleared_pct": round(st.median([fnum(x["cleared_pct"], 0) for x in ps]), 2),
               "median_payback_min": round(st.median(pb), 1) if pb else ""})
sheet("Purchases_Normal", pa, "Normal player, v23 variant: when each level is bought (median) and its payback (price / income gain, 10-min windows)")

# real runs
real = []
for res in sorted(glob.glob(os.path.join(QA, "*", "result.txt"))):
    d = {"run": os.path.basename(os.path.dirname(res))}
    with open(res, encoding="utf-8") as f:
        for line in f:
            if "=" in line:
                k, v = line.strip().split("=", 1)
                d[k] = v
    real.append(d)
if real:
    keys = sorted({k for d in real for k in d})
    sheet("Real_runs", [{k: d.get(k, "") for k in keys} for d in real], "Unity build, autoplayer through input only (x1 realistic; other speeds ACCELERATED)")

# ---- charts
def chart_finish():
    plt.figure(figsize=(9, 4.5))
    for v in ("v23", "smooth", "jumps", "fast_automation"):
        xs = sorted(fnum(r["finish_min"]) / 60 for r in runs if r["variant"] == v and r["finished"] == "1")
        if xs:
            plt.hist(xs, bins=30, alpha=0.45, label=v)
    plt.axvspan(4, 6, color="green", alpha=0.08, label="target 4–6 h")
    plt.xlabel("hours to finish")
    plt.ylabel("runs")
    plt.title("V2.2 finish time, all strategies (simulation)")
    plt.legend()
    p = os.path.join(CH, "v23_finish_hours.png")
    plt.tight_layout()
    plt.savefig(p, dpi=110)
    plt.close()
    return p


def chart_timeline():
    tl = rows("v23_timeline.csv")
    plt.figure(figsize=(9, 4.5))
    for s in ("Normal", "Novice", "Efficient", "ToolFocused", "AutomationFocused", "Suboptimal"):
        by = collections.defaultdict(list)
        for r in tl:
            if r["variant"] == "v23" and r["strategy"] == s:
                by[fnum(r["minute"])].append(fnum(r["cleared_pct"]))
        xs = sorted(by)
        if xs:
            plt.plot([x / 60 for x in xs], [st.median(by[x]) for x in xs], label=s)
    plt.xlabel("hours")
    plt.ylabel("cleared %")
    plt.title("Cleared share over time (v23, median per strategy)")
    plt.legend()
    p = os.path.join(CH, "v23_cleared_over_time.png")
    plt.tight_layout()
    plt.savefig(p, dpi=110)
    plt.close()
    return p


def chart_automation():
    plt.figure(figsize=(9, 4.5))
    target = [0.0, 0.10, 0.35, 0.60, 0.75, 0.85]
    plt.plot(range(1, 7), target, "k--", label="target curve (hypothesis)")
    for s in ("Normal", "Novice", "Efficient", "AutomationFocused"):
        vals = []
        for h in range(1, 7):
            xs = [fnum(r["auto_h%d" % h]) for r in runs if r["variant"] == "v23" and r["strategy"] == s and fnum(r["auto_h%d" % h], -1) >= 0]
            vals.append(st.median(xs) if xs else None)
        plt.plot([h for h, v in zip(range(1, 7), vals) if v is not None], [v for v in vals if v is not None], marker="o", label=s)
    plt.ylim(0, 1)
    plt.xlabel("hour of play")
    plt.ylabel("automation share")
    plt.title("Automation share by hour (sequential attribution, v23)")
    plt.legend()
    p = os.path.join(CH, "v23_automation_by_hour.png")
    plt.tight_layout()
    plt.savefig(p, dpi=110)
    plt.close()
    return p


def chart_income():
    tl = rows("v23_timeline.csv")
    plt.figure(figsize=(9, 4.5))
    for key, lab in (("credits_earned", "earned / 10 min"), ("credits_spent", "spent / 10 min")):
        by = collections.defaultdict(list)
        for r in tl:
            if r["variant"] == "v23" and r["strategy"] == "Normal":
                by[fnum(r["minute"])].append(fnum(r[key], 0))
        xs = sorted(by)
        plt.plot([x / 60 for x in xs], [st.median(by[x]) for x in xs], label=lab)
    plt.yscale("log")
    plt.xlabel("hours")
    plt.ylabel("credits (log)")
    plt.title("Income and spending, Normal player, v23 (median)")
    plt.legend()
    p = os.path.join(CH, "v23_income.png")
    plt.tight_layout()
    plt.savefig(p, dpi=110)
    plt.close()
    return p


charts = wb.create_sheet("Charts")
y = 1
for fn in (chart_finish, chart_timeline, chart_automation, chart_income):
    try:
        p = fn()
        img = XLImage(p)
        charts.add_image(img, "A%d" % y)
        y += 26
    except Exception as e:  # a missing input leaves the chart out, never the workbook
        charts.cell(y, 1, "chart failed: %s" % e)
        y += 2

wb.move_sheet("README", offset=-wb.index(wb["README"]))
wb.save(OUT)
print("saved", OUT)
