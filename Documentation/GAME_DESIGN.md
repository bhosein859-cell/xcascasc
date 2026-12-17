# GAME DESIGN — WAREHOUSE TYCOON

Version 0.1 · Unity 6 · Single player · Balanced complexity

## 1. Pillars

1. **Visual quality first** — real isometric 3D, PBR materials, dynamic shadows, living warehouse.
2. **Real gameplay** — every mission is interacted with in the 3D world, not only in menus.
3. **University-grade education** — every decision yields bilingual scientific feedback.
4. **Runs everywhere** — scalable quality tiers for weak Android devices and strong PCs.

## 2. The Distribution Center

| # | Zone | World location | Purpose |
|---|------|----------------|---------|
| 1 | Receiving Dock | West wall, 3 doors | truck arrival, unloading slots |
| 2 | Quality Control | West-center, 3 tables | incoming inspection |
| 3 | Storage (floor) | Center-west, 9 slots | bulk floor stacks |
| 4 | High Rack Storage | Center, 5 rows × 6 bays × 3 levels (90 slots) | ABC placement |
| 5 | Cold Storage | North-east glass room (12 bays) | perishables, FEFO |
| 6 | Picking Area | South-east shelves (12 bins) | order picking |
| 7 | Packing Station | North-center, 3 tables + 4 pack-out slots | packing |
| 8 | Shipping Dock | East wall, 3 doors + staging | loading/dispatch |
| 9 | Inventory Office | North-west glass room | admin / dashboards |
| 10 | Equipment Maintenance | South-west | forklift service, props |

Navigation uses a **corridor lane graph** (BFS shortest path) — the forklift never clips
through racking because every storage access point binds to a real open lane.

## 3. Missions

### M01 — Receiving & Inspection
- Truck reverses into dock (animated). Player **clicks each of 3 pallets** → they fly to receiving slots.
- **QC**: 6 items on tables, 2 defective. Player classifies سالم/مغایرت. Wrong → inventory accuracy penalty.
- **Register (GRN)**: lots enter InventoryManager (SKU, qty, batch, date).
- Teaches: *GRN, Incoming Quality Inspection, Discrepancy, AQL*.

### M02 — Warehouse Layout & ABC
- Player moves ≥3 pallets floor → high rack via **drag & drop or click-click** (forklift executes the route).
- 3-question ABC quiz (Pareto 80/20, C-class placement, A-class identification).
- **Layout evaluation**: average travel distance vs. baseline 26 m → improvement %.
- Teaches: *ABC Analysis, Pareto, Golden Zone, Travel Distance*.

### M03 — Inventory Management
- Demand spike drops rice below ROP. Quiz computes **ROP = d̄ × L + SS** with live numbers.
- Player places a purchase order — only valid **below ROP** (else carrying-cost penalty).
- Fast-forward until PO arrives **without stockout** (stockout = lost-sales penalty + CSAT hit).
- Teaches: *Reorder Point, Safety Stock, EOQ, Lead Time, Stockout, Carrying Cost*.

### M04 — Picking (FEFO / FIFO)
- Mission order: **milk ×5 (FEFO)** + **rice ×6 (FIFO)**, with deliberately seeded batches
  (different expiry dates, different receipt dates).
- Player must click the **correct batch location**; wrong pick → penalty + explanation.
- Forklift delivers each correct pick to a packing slot.
- Teaches: *FEFO, FIFO, Batch, Picking Accuracy, Picking Efficiency*.

### M05 — Packing & Dispatch
- Final QC checklist (qty / batch / damage), right-size box quiz, then **Load Truck**:
  forklift transfers pack-out → staging, truck departs, order ships → revenue.
- Ends with the **Final Analytical Report**: 10 KPIs, grade A–D, glossary of learned terms.
- Teaches: *Right-sizing, Fill Rate, Order Fulfillment, Customer Satisfaction*.

## 4. Economy & formulas

```
ROP            = d̄ × L + z × σ × √L            (z = 1.65 for 95% service)
Safety Stock   = z × σ × √L
EOQ            = √(2 · D · S / H)
Utilization    = occupied slots / total slots
Accuracy       = correct records / total records
Fill rate      = complete shipments / shipments due
Picking eff.   = units picked / labor-hours
Productivity   = revenue / operational cost
```

Daily costs: storage (per occupied slot) + labor + equipment + transport per shipment;
overstock surcharge above 80 % utilization; penalties for wrong picks, late orders,
stockouts, inspection errors and expiry write-offs (FEFO violations).

## 5. Scoring

- Mission score = `100 − 12 × wrongAnswers` (clamped 10…100), shown in a report card.
- Final grade combines fill rate (25 %), accuracy (25 %), CSAT (20 %), productivity (15 %),
  healthy utilization (15 %): **A ≥ 88 · B ≥ 75 · C ≥ 60 · D otherwise**.

## 6. Educational feedback contract

After every meaningful decision the player receives a card with:

1. **English term** (e.g. `FEFO`) 2. **Persian equivalent** (`برداشت اول-انقضا`)
3. **Scientific reason** (why the decision was right/wrong)
4. **Management tip** (one actionable sentence)

All terms accumulate into the end-game glossary.

## 7. Session flow

Boot → Intro modal → M01…M05 (each unlocks the next) → Final Report → **Free Play**
(sandbox with all systems live) · autosave every 90 s + end of every 5th day.
