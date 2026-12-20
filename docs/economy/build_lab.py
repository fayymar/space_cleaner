#!/usr/bin/env python3
"""Builds docs/economy/SpaceCleaner_V2_EconomyLab.xlsx and charts from docs/economy/results/*.csv.

Run (after `dotnet run -c Release --project Tools/DotNet/EconomySim -- <mode>`):
    python3 docs/economy/build_lab.py
All numbers come from the EV (fluid) model, NOT from players. See docs/V2_ECONOMY.md.
"""
import csv, os, statistics as st, collections
import openpyxl
from openpyxl.styles import Font, PatternFill
import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt

HERE = os.path.dirname(os.path.abspath(__file__))
RES = os.path.join(HERE, "results")
CH = os.path.join(HERE, "charts")
os.makedirs(CH, exist_ok=True)


def rows(name):
    with open(os.path.join(RES, name), encoding="utf-8") as f:
        return list(csv.DictReader(f))


def num(v):
    try:
        return float(v)
    except (TypeError, ValueError):
        return v


wb = openpyxl.Workbook()
wb.remove(wb.active)
HEAD = PatternFill("solid", fgColor="DDDDDD")


def sheet(title, data):
    ws = wb.create_sheet(title)
    if not data:
        return ws
    cols = list(data[0].keys())
    ws.append(cols)
    for c in ws[1]:
        c.font = Font(bold=True)
        c.fill = HEAD
    for r in data:
        ws.append([num(r[c]) for c in cols])
    ws.freeze_panes = "A2"
    for i, c in enumerate(cols, 1):
        ws.column_dimensions[openpyxl.utils.get_column_letter(i)].width = max(10, min(40, len(c) + 4))
    return ws


# ---- Catalog (editable prices; Summary sheet recomputes totals with formulas) ----
cat = rows("catalog.csv")
ws = sheet("Catalog", cat)
ws["J1"] = "Total price (formula)"
ws["J2"] = "=SUM(F2:F%d)" % (len(cat) + 1)
ws["J1"].font = Font(bold=True)

sheet("RareSweep", rows("rare_sweep.csv"))
sheet("Strategies", rows("strategies.csv"))
sheet("MonteCarlo", rows("monte_carlo_greedy.csv"))
sheet("FieldSweep", rows("field_sweep.csv"))
gp = rows("run_s1_r500_greedy_timeline.csv")
sheet("GoldenPath_timeline", gp)
sheet("GoldenPath_purchases", rows("run_s1_r500_greedy_purchases.csv"))

# ---- Summary ----
rs = collections.defaultdict(list)
for r in rows("rare_sweep.csv"):
    rs[int(r["rare_count"])].append(r)
ws = wb.create_sheet("Summary", 0)
ws.append(["SPACE CLEANER V2 - Economy Lab (EV model, not a playtest)"])
ws["A1"].font = Font(bold=True, size=13)
ws.append([])
ws.append(["rare_count", "finish_min (mean)", "finish_h", "first_collector_min", "rare found by min 60", "rare bonus % of earnings"])
for c in ws[3]:
    c.font = Font(bold=True)
    c.fill = HEAD
for k in sorted(rs):
    f = lambda col: st.mean(float(x[col]) for x in rs[k])
    ws.append([k, round(f("finish_min"), 1), round(f("finish_min") / 60, 2), round(f("first_collector_min"), 1), round(f("rare_first60"), 1), round(f("rare_bonus_share_pct"), 1)])
wb.save(os.path.join(HERE, "SpaceCleaner_V2_EconomyLab.xlsx"))

# ---- Charts ----
def xs(col):
    return [float(r[col]) for r in gp]

plt.figure(figsize=(8, 4.2))
plt.plot(xs("minute"), xs("progress_pct"))
plt.xlabel("minutes"); plt.ylabel("% of 100 000 IDs cleared"); plt.title("Golden path (greedy, seed 1, 500 rare)")
plt.grid(alpha=.3); plt.tight_layout(); plt.savefig(os.path.join(CH, "progress.png"), dpi=110); plt.close()

plt.figure(figsize=(8, 4.2))
plt.plot(xs("minute"), xs("credits_per_min"), label="credits/min")
plt.plot(xs("minute"), xs("ids_per_min"), label="IDs/min")
plt.yscale("log"); plt.xlabel("minutes"); plt.legend(); plt.title("Income and clear rate (log)")
plt.grid(alpha=.3); plt.tight_layout(); plt.savefig(os.path.join(CH, "income.png"), dpi=110); plt.close()

plt.figure(figsize=(8, 4.2))
plt.plot(xs("minute"), xs("fuel_pct"), label="fuel tank %")
plt.plot(xs("minute"), xs("progress_pct"), label="cleared %")
plt.xlabel("minutes"); plt.ylabel("%"); plt.legend(); plt.title("Fuel tank vs progress")
plt.grid(alpha=.3); plt.tight_layout(); plt.savefig(os.path.join(CH, "fuel.png"), dpi=110); plt.close()

plt.figure(figsize=(6.5, 4))
ks = sorted(rs)
plt.plot(ks, [st.mean(float(x["finish_min"]) for x in rs[k]) / 60 for k in ks], marker="o")
plt.xlabel("rare IDs"); plt.ylabel("finish, hours"); plt.title("Rare-count sweep (mean of 5 seeds)")
plt.grid(alpha=.3); plt.tight_layout(); plt.savefig(os.path.join(CH, "rare_sweep.png"), dpi=110); plt.close()

mc = [float(r["finish_min"]) / 60 for r in rows("monte_carlo_greedy.csv")]
plt.figure(figsize=(6.5, 4))
plt.hist(mc, bins=25)
plt.axvline(4, color="r"); plt.axvline(6, color="r")
plt.xlabel("finish, hours"); plt.title("Monte-Carlo finish time (%d runs)" % len(mc))
plt.tight_layout(); plt.savefig(os.path.join(CH, "monte_carlo.png"), dpi=110); plt.close()
print("ok")
