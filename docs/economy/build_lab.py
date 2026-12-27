#!/usr/bin/env python3
"""Builds docs/economy/SpaceCleaner_V2_EconomyLab.xlsx and docs/economy/charts/*.png (V2.1).

Inputs (all produced by tools in this repository):
  docs/economy/results/v21_*.csv           Economy Lab (`dotnet run -c Release --project Tools/DotNet/EconomySim -- v21 | upgrade-impact | drone-bench | lab-eval`)
  docs/economy/results/run_s1_r500_greedy_timeline.csv   previous V2.0 model (furnace queue, 500 rares), kept for comparison
  docs/qa/v21/auto_*/autoplay_*.{csv,txt}  real Unity build runs of the autoplayer (NOT human playtests)

Run with any Python 3 that has openpyxl + matplotlib, e.g. Blender's bundled Python:
  set PYTHONPATH=<folder with openpyxl/matplotlib> & "<Blender>/python/bin/python.exe" docs/economy/build_lab.py
All model numbers are an expected-value model of play, NOT player measurements. See docs/V2_ECONOMY.md.
"""
import csv, glob, os, statistics as st, collections
import openpyxl
from openpyxl.styles import Font, PatternFill
from openpyxl.utils import get_column_letter
import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt

HERE = os.path.dirname(os.path.abspath(__file__))
RES = os.path.join(HERE, "results")
CH = os.path.join(HERE, "charts")
QA = os.path.join(HERE, "..", "qa", "v21")
os.makedirs(CH, exist_ok=True)


def rows(path):
    if not os.path.exists(path):
        return []
    with open(path, encoding="utf-8") as f:
        return list(csv.DictReader(f))


def res(name):
    return rows(os.path.join(RES, name))


def num(v):
    try:
        f = float(v)
        return int(f) if f.is_integer() and abs(f) < 1e15 else f
    except (TypeError, ValueError):
        return v


def fnum(v, default=None):
    try:
        return float(v)
    except (TypeError, ValueError):
        return default


wb = openpyxl.Workbook()
wb.remove(wb.active)
HEAD = PatternFill("solid", fgColor="DDDDDD")
EDIT = PatternFill("solid", fgColor="FFF2CC")


def sheet(title, data, note=None):
    ws = wb.create_sheet(title)
    r0 = 1
    if note:
        ws.cell(row=1, column=1, value=note).font = Font(italic=True)
        r0 = 2
    if not data:
        ws.cell(row=r0, column=1, value="(no data)")
        return ws
    cols = list(data[0].keys())
    for i, c in enumerate(cols, 1):
        cell = ws.cell(row=r0, column=i, value=c)
        cell.font = Font(bold=True)
        cell.fill = HEAD
    for j, r in enumerate(data, r0 + 1):
        for i, c in enumerate(cols, 1):
            ws.cell(row=j, column=i, value=num(r[c]))
    ws.freeze_panes = ws.cell(row=r0 + 1, column=1)
    for i, c in enumerate(cols, 1):
        ws.column_dimensions[get_column_letter(i)].width = max(10, min(42, len(c) + 4))
    return ws


# ---------------------------------------------------------------- runtime (Unity build) autoplay runs
auto = {}
for d in sorted(glob.glob(os.path.join(QA, "auto_*"))):
    name = os.path.basename(d)[5:]
    tl = rows(os.path.join(d, "autoplay_timeline.csv"))
    summ = {}
    p = os.path.join(d, "autoplay_summary.txt")
    if os.path.exists(p):
        with open(p, encoding="utf-8") as f:
            for line in f:
                if "=" in line:
                    k, v = line.rstrip("\n").split("=", 1)
                    summ[k] = v
    auto[name] = (tl, summ, rows(os.path.join(d, "autoplay_purchases.csv")))

# ---------------------------------------------------------------- Summary
summary = res("v21_models_summary.csv")
ws = wb.create_sheet("Summary", 0)
ws.append(["SPACE CLEANER V2.1 - Economy Lab (expected-value model + real Unity autoplay runs; NOT a human playtest)"])
ws["A1"].font = Font(bold=True, size=13)
ws.append(["Selected model: B (tiered equipment, Machinations 'tiered mining'), shipped as Core V2CatalogModel.Selected = row S. Targets: first purchase 3-5 min, first drone 45-60 min, finish 4-6 h, late automation 80-90 %, last useful purchase ~90-95 % cleared."])
ws.append([])
if summary:
    cols = list(summary[0].keys())
    ws.append(cols)
    for c in ws[ws.max_row]:
        c.font = Font(bold=True)
        c.fill = HEAD
    for r in summary:
        ws.append([num(r[c]) for c in cols])
ws.append([])
ws.append(["Runtime autoplay (real Windows build, scripted player, x10 time where noted)"])
ws[ws.max_row][0].font = Font(bold=True)
ws.append(["run", "strategy", "minutes", "first_purchase_min", "first_drone_min", "ids_burned", "earned", "manual_ids", "auto_ids", "tank_full", "finished_min", "result_screen"])
for name, (tl, s, _) in auto.items():
    ws.append([name, s.get("strategy"), num(s.get("minutes")), s.get("first_purchase_min"), s.get("first_drone_min"), num(s.get("ids_burned")), num(s.get("earned")),
               num(s.get("manual_ids")), num(s.get("auto_ids")), s.get("tank_full_min"), s.get("finished_min"), s.get("result_screen")])
for i in range(1, 30):
    ws.column_dimensions[get_column_letter(i)].width = 16

# ---------------------------------------------------------------- Parameters + editable catalog with formulas
ps = wb.create_sheet("Parameters", 1)
ps.append(["Tiered price model (Core V2CatalogModel). Edit the yellow cells: the Catalog sheet recalculates every price."])
ps["A1"].font = Font(bold=True)
params = [("T1 base (hands, magnet, yield)", 600), ("T2 base (cutter, container, buoys)", 1900), ("T3 base (gravity, collectors, dismantlers)", 6100),
          ("T4 base (transporters)", 19500), ("Growth per level", 1.6), ("Automation factor", 18.6), ("First collector price", 3270), ("Collector line boost", 1.6)]
for i, (k, v) in enumerate(params, 2):
    ps.cell(row=i, column=1, value=k)
    c = ps.cell(row=i, column=2, value=v)
    c.fill = EDIT
ps.column_dimensions["A"].width = 44
ps.append([])
ps.append(["After editing: File > Save As CSV of the Catalog sheet, then run"])
ps.append(["dotnet run -c Release --project Tools/DotNet/EconomySim -- lab-eval --catalog <file.csv>   (nine strategies, medians)"])

cat = res("v21_catalog_S.csv")
cws = wb.create_sheet("Catalog", 2)
hdr = ["id", "category", "name_en", "name_ru", "tier", "level", "price_formula", "price_shipped", "requires", "effects"]
cws.append(hdr)
for c in cws[1]:
    c.font = Font(bold=True)
    c.fill = HEAD


def tier(i):
    if i.startswith("transporter"):
        return 4
    if i.startswith(("gravity", "collector", "dismantler")):
        return 3
    if i.startswith(("cutter", "container", "buoy")) or i == "compressor":
        return 2
    return 1


for r in cat:
    t = tier(r["id"])
    lvl = int(r["level"])
    row = cws.max_row + 1
    base = "Parameters!$B$%d" % (1 + t)
    boost = "*Parameters!$B$9" if r["id"] == "collector_count" else ""
    autof = "*Parameters!$B$7" if r["category"] == "Automation" and not (r["id"] == "collector_count" and lvl == 1) else ""
    formula = "=ROUND(%s%s*Parameters!$B$6^(%d-1)%s,0)" % (base, boost, lvl, autof)
    if r["id"] == "collector_count" and lvl == 1:
        formula = "=Parameters!$B$8"
    cws.append([r["id"], r["category"], r["name_en"], r["name_ru"], t, lvl, formula, num(r["price_credits"]), r["requires"], r["effects"]])
for i, w in enumerate([20, 12, 28, 34, 6, 6, 14, 14, 22, 60], 1):
    cws.column_dimensions[get_column_letter(i)].width = w
cws["L1"] = "Total (formula)"
cws["L2"] = "=SUM(G2:G%d)" % cws.max_row
cws["L1"].font = Font(bold=True)

sheet("Models_runs", res("v21_runs.csv"), "945+ simulated runs: models A/B/C/S x 9 strategies x 35 seeds")
sheet("Catalog_A_handtuned", res("v21_catalog_A.csv"))
sheet("Catalog_B_tiered", res("v21_catalog_B.csv"))
sheet("Catalog_C_payback", res("v21_catalog_C.csv"))
sheet("Upgrade_levels", res("v21_upgrade_levels.csv"), "Per level: price, effect, credits/min before/after, save-up time and payback (normal player, 7 seeds)")
sheet("Upgrade_lines", res("v21_upgrade_lines.csv"), "Leave-one-line-out: finish time without the line vs with it (negative change = the line does not pay off in the model)")
sheet("Strategy_eval", res("v21_lab_eval.csv"), "Shipped catalog, nine strategies, 15 seeds each (medians)")
sheet("Drone_bench", res("v21_drone_bench_fresh.csv") + res("v21_drone_bench_precleared4k.csv"),
      "REAL Core drone code on the 100 000-ID field; '|model=' is the economy model's estimate for the same fleet")
for m in ("A", "B", "C", "S"):
    sheet("Golden_%s" % m, res("v21_golden_%s_timeline.csv" % m))
sheet("Golden_S_purchases", res("v21_golden_S_purchases.csv"))
sheet("Previous_V20_model", res("run_s1_r500_greedy_timeline.csv"), "V2.0 model (furnace queue + 4 branches, 500 rares) for comparison")
for name, (tl, s, pur) in auto.items():
    sheet(("Unity_" + name)[:31], tl, "Real Windows build, autoplayer, strategy %s (not a human playtest)" % s.get("strategy"))

# Sink / source (Tallyforge-style): what the field pays vs what the shop can absorb
src = wb.create_sheet("Sink_Source")
src.append(["Source / sink", "Credits", "Note"])
for c in src[1]:
    c.font = Font(bold=True)
    c.fill = HEAD
src.append(["Field base value (100 000 IDs)", 4373000, "approx., x1 yield"])
src.append(["Rare bonuses (750 IDs) x1", 491000, "480x250 + 195x600 + 67x2000 + 8x15000"])
src.append(["Overflow fuel conversion", "=ROUND((137600-123000)*10,0)", "approx. 14 600 surplus units x 10 cr (no yield)"])
src.append(["Whole shop (formula, Catalog!L2)", "=Catalog!L2", "every level of every line"])
src.append(["Sink / source at yield x1", "=B5/(B2+B3+B4)", "> 1 means the shop can absorb more than the field pays at x1; the yield line (up to x6) closes the gap"])
src.column_dimensions["A"].width = 36
src.column_dimensions["B"].width = 16
src.column_dimensions["C"].width = 70

ms = wb.create_sheet("Math_sources")
ms.append(["See docs/economy/V2_1_MATH_SOURCES.md (Pecorella, Machinations diagrams, Tallyforge CC BY 4.0, idle-balance MIT, Lost Garden, Kirk McDonald calc)."])
wb.save(os.path.join(HERE, "SpaceCleaner_V2_EconomyLab.xlsx"))


# ---------------------------------------------------------------- charts
def col(data, c):
    return [fnum(r[c], 0.0) for r in data]


golden = {m: res("v21_golden_%s_timeline.csv" % m) for m in ("A", "B", "C", "S")}
prev = res("run_s1_r500_greedy_timeline.csv")


def save(name):
    plt.grid(alpha=.3)
    plt.tight_layout()
    plt.savefig(os.path.join(CH, name), dpi=110)
    plt.close()


plt.figure(figsize=(9, 4.6))
if prev:
    plt.plot(col(prev, "minute"), col(prev, "progress_pct"), "k--", label="V2.0 model (furnace queue)")
for m, d in golden.items():
    if d:
        plt.plot(col(d, "minute"), col(d, "progress_pct"), label="V2.1 model " + m + (" (shipped)" if m == "S" else ""))
for name, (tl, s, _) in auto.items():
    if tl:
        plt.plot(col(tl, "minute"), [fnum(r["ids_burned"], 0) / 1000.0 for r in tl], ":", linewidth=2, label="Unity build: " + name)
plt.axvspan(240, 360, color="g", alpha=.06)
plt.xlabel("minutes")
plt.ylabel("% of 100 000 IDs cleared")
plt.title("Cleanup over time: previous model vs V2.1 models vs real build runs")
plt.legend(fontsize=7)
save("v21_progress.png")

plt.figure(figsize=(9, 4.6))
if prev:
    plt.plot(col(prev, "minute"), col(prev, "credits_per_min"), "k--", label="V2.0 model")
for m in ("B", "S"):
    d = golden[m]
    if d:
        plt.plot(col(d, "minute"), col(d, "credits_per_min"), label="V2.1 model " + m)
for name, (tl, s, _) in auto.items():
    if tl:
        plt.plot(col(tl, "minute"), col(tl, "credits_per_min"), ":", linewidth=2, label="Unity build: " + name)
plt.yscale("log")
plt.xlabel("minutes")
plt.ylabel("credits per minute")
plt.title("Income rate")
plt.legend(fontsize=7)
save("v21_income.png")

s = golden["S"]
pur = res("v21_golden_S_purchases.csv")
if s:
    plt.figure(figsize=(9, 4.6))
    plt.plot(col(s, "minute"), col(s, "earned"), label="earned (cumulative)")
    spent, acc, xs = [], 0.0, []
    for p in pur:
        acc += fnum(p["price_credits"], 0)
        xs.append(fnum(p["minute"], 0))
        spent.append(acc)
    plt.step(xs, spent, where="post", label="spent (cumulative)")
    plt.yscale("log")
    plt.xlabel("minutes")
    plt.ylabel("credits")
    plt.title("Cumulative income and spending (shipped catalog, normal player, seed 1)")
    plt.legend()
    save("v21_income_spend.png")

    plt.figure(figsize=(9, 4.6))
    ids = col(s, "ids_per_min")
    dr = col(s, "drone_ids_per_min")
    share = [100.0 * (b / a) if a > 0 else 0 for a, b in zip(ids, dr)]
    plt.plot(col(s, "minute"), share, label="automation share of cleared IDs, %")
    plt.plot(col(s, "minute"), col(s, "fuel_pct"), label="fuel tank, %")
    plt.plot(col(s, "minute"), col(s, "progress_pct"), label="cleared, %")
    plt.axhspan(80, 90, color="g", alpha=.08)
    plt.xlabel("minutes")
    plt.title("Automation share, tank fill and cleanup (shipped catalog)")
    plt.legend()
    save("v21_automation_tank.png")

    plt.figure(figsize=(9, 4.6))
    buckets = collections.Counter(int(fnum(p["minute"], 0) // 15) for p in pur)
    xs = sorted(buckets)
    plt.bar([x * 15 for x in xs], [buckets[x] for x in xs], width=13)
    total_levels = sum(1 for _ in cat)
    remaining, bought = [], 0
    ms_ = []
    for p in pur:
        bought += 1
        remaining.append(total_levels - bought)
        ms_.append(fnum(p["minute"], 0))
    ax2 = plt.gca().twinx()
    ax2.plot(ms_, remaining, "r-", label="levels still to buy")
    ax2.set_ylabel("levels not yet bought")
    plt.xlabel("minutes")
    plt.title("Purchases per 15 minutes and remaining useful upgrades")
    save("v21_purchases.png")

runs = res("v21_runs.csv")
if runs:
    by = collections.defaultdict(list)
    for r in runs:
        if r["strategy"] == "normal" and fnum(r["first_collector_min"]) is not None:
            by[r["model"]].append(fnum(r["first_collector_min"]))
    plt.figure(figsize=(8, 4.2))
    for m, v in sorted(by.items()):
        plt.hist(v, bins=20, alpha=.5, label=m)
    plt.axvspan(45, 60, color="g", alpha=.08)
    plt.xlabel("first drone, minutes (normal player)")
    plt.legend()
    plt.title("First drone by model (35 seeds each)")
    save("v21_first_drone.png")

    fin = collections.defaultdict(list)
    for r in runs:
        if r["finished"] == "True" and r["strategy"] not in ("novice", "wasteful"):
            fin[r["model"]].append(fnum(r["finish_min"]) / 60.0)
    plt.figure(figsize=(8, 4.2))
    plt.boxplot([fin[m] for m in sorted(fin)], tick_labels=sorted(fin))
    plt.axhspan(4, 6, color="g", alpha=.08)
    plt.ylabel("finish, hours")
    plt.title("Playthrough length by model (7 sensible strategies x 35 seeds)")
    save("v21_finish_by_model.png")

    rare = collections.defaultdict(list)
    over = collections.defaultdict(list)
    for r in runs:
        if r["strategy"] == "normal":
            rare[r["model"]].append(fnum(r["rare_credits"], 0))
            over[r["model"]].append(fnum(r["overflow_credits"], 0))
    ms2 = sorted(rare)
    plt.figure(figsize=(8, 4.2))
    x = range(len(ms2))
    plt.bar([i - 0.2 for i in x], [st.median(rare[m]) for m in ms2], width=.4, label="rare bonuses (with yield)")
    plt.bar([i + 0.2 for i in x], [st.median(over[m]) for m in ms2], width=.4, label="surplus fuel -> credits")
    plt.xticks(list(x), ms2)
    plt.ylabel("credits per run (median)")
    plt.legend()
    plt.title("Rare bonus and fuel-conversion income")
    save("v21_rare_overflow.png")
print("ok")
