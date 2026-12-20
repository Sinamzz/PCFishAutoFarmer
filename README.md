<div align="center">
  <img src="docs/banner.svg" alt="PCFish Auto Farmer banner" width="100%">
</div>

<div align="center">

[![Latest release](https://img.shields.io/github/v/release/Sinamzz/PCFishAutoFarmer?style=flat-square&color=0d7ea8&label=release)](https://github.com/Sinamzz/PCFishAutoFarmer/releases)
[![Build](https://img.shields.io/github/actions/workflow/status/Sinamzz/PCFishAutoFarmer/build.yml?style=flat-square&label=build)](https://github.com/Sinamzz/PCFishAutoFarmer/actions)
![Platform](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-0d7ea8?style=flat-square)
![Runtime](https://img.shields.io/badge/.NET-7.0-512bd4?style=flat-square)
[![License](https://img.shields.io/github/license/Sinamzz/PCFishAutoFarmer?style=flat-square&color=2ea44f)](LICENSE)
![Steam App](https://img.shields.io/badge/Steam-4842670-1b2838?style=flat-square&logo=steam&logoColor=white)

**A Windows desktop companion for *PC FISH: Taskbar Aquarium* that runs a clean, rule-based farming loop every 10–15 minutes — breeding, merging, protecting the fish you never want touched, and keeping USD Steam Community Market prices one click away.**

</div>

---

## Overview

PCFish Auto Farmer sits on top of your running game and takes care of the repetitive parts of the aquarium. On every cycle it connects to the game, reads the live inventory, breeds eligible fish, merges eligible groups, logs everything in plain English and then goes back to sleep for a random 10–15 minutes.

Nothing is a black box: every rule is explicit, every decision is written to a text log and a JSONL history, and a **Dry-Run** mode lets you watch the full plan without sending a single command to the game.

### At a glance

| | |
|---|---|
| **Smart scheduler** | Random 10–15 minute cycles, a **Skip Wait & Run** button that jumps the current wait for one cycle and restarts a fresh interval afterwards, and 3 connection retries per cycle. |
| **Fresh inventory every cycle** | When a cycle is due, the live game state is re-read before planning, so manual changes made between intervals are picked up immediately. |
| **Breed phase first** | Pairs only fish with the **same rarity tier and the same star rating**. Highest tier and highest stars go first. Runs until hearts run out or no legal pair remains. |
| **Merge phase second** | Merges only complete groups of **10 fish** that share tier and stars and where **every fish has `BreedCount = 0`**. |
| **Protection rules** | Legendary, Mythic, 5★, seasonal fish, seasonal recipe fish and price-locked fish are never touched while their factor is enabled (defaults: all on except legacy S1/S2 recipe seasons). |
| **Configurable restriction factors** | Pick exactly what goes to Restricted Inventory from **Settings → Restriction Factors**. Every toggle is instant except price protection for **$1+** fish, which asks for confirmation before it can be turned off. |
| **Steam market sync** | Fetches the full 240-item PC FISH market in one session in **USD**, saves it locally and locks every item above the price threshold (default **$1.00**). |
| **Live English logs** | Human-readable activity log, structured event feed and per-action history, visible live inside the app. |
| **Seven-tab GUI** | Dashboard, Inventory, Restricted Inventory, Seasonal Watchlist, Steam Market Prices, Logs and Settings. |
| **Safe by default** | Configurable thresholds, retries, state-diff verification after every action and full settings persistence. |
| **Dry-Run plan review** | In Dry-Run mode, every cycle opens a **Dry-Run Plan Review** window listing what the farmer would do; approve or reject the plan and the scheduler continues to the next cycle. Nothing is ever sent to the game. |
| **24-hour history viewer** | In the **Logs** tab, **Last 24h History** opens a window with every breed and merge from the last 24 hours, drawn with fish icons. Breeds are green, merges are purple with the ten merged fish, **Details** expands parents/offspring or every merged fish on the same page, new entries are bold and already-seen entries are dimmed gray. |
| **Fresh start on launch / Start** | Closing and reopening the app (or pressing **Start Auto** again while it is waiting) resets the interval to zero: the first cycle runs immediately and a fresh 10–15 minute interval starts after it. |

---

## Screenshots

<div align="center">
  <img src="docs/screenshots/dashboard.png" alt="Dashboard tab" width="49%">
  <img src="docs/screenshots/inventory.png" alt="Inventory tab" width="49%">
</div>
<div align="center">
  <img src="docs/screenshots/market.png" alt="Steam Market Prices tab" width="49%">
  <img src="docs/screenshots/restricted.png" alt="Restricted Inventory tab" width="49%">
</div>

<p align="center">
  <img src="docs/screenshots/dry-run-plan.png" alt="Dry-Run Plan Review window" width="72%">
</p>

<p align="center">
  <img src="docs/screenshots/history-last-24h.png" alt="Last 24 hours breed and merge history window" width="72%">
</p>
<p align="center"><sub><b>Logs → Last 24h History:</b> new entries are bold with a NEW badge, already-seen entries are dimmed gray, breeds are green and merges are purple with the ten icons shown.</sub></p>

<p align="center">
  <img src="docs/screenshots/history-details.png" alt="Expanded merge details showing all ten merged fish and the result fish with icons" width="72%">
</p>
<p align="center"><sub>Details expands in place: for a merge it lists every merged fish and the result fish with icons; for a breed it shows both parents and the offspring.</sub></p>

<p align="center"><sub>Captured in Dry-Run mode with sample history data. Inventory IDs and prices are shown for demonstration.</sub></p>

---

## Contents

- [How it works](#how-it-works)
- [The breeding phase](#the-breeding-phase)
- [The merging phase](#the-merging-phase)
- [Protection rules](#protection-rules)
- [Steam market prices &amp; price locks](#steam-market-prices--price-locks)
- [Dashboard tabs](#dashboard-tabs)
- [Getting started](#getting-started)
- [Settings reference](#settings-reference)
- [Logs &amp; data files](#logs--data-files)
- [Command-line self-tests](#command-line-self-tests)
- [Build from source](#build-from-source)
- [FAQ](#faq)
- [Disclaimer](#disclaimer)
- [License](#license)

---

## How it works

<p align="center">
  <img src="docs/architecture.svg" alt="PCFish Auto Farmer architecture: scheduler, automation engine, breed/merge phases, dry-run review, protection, price fetcher and external game/helper/market connections" width="100%">
</p>

### Cycle lifecycle

1. **Connect** — if `PCFish.exe` is not running, it is launched through Steam. The app waits for the process, respects the 60-second helper attach grace period, starts the local helper (`PCFishFrida.exe wait --port 27778 --owner <pid>`) and connects over `127.0.0.1:27778`.
2. **Read fresh state** — requests the live inventory (`fish`, `charge` = hearts, `tankLevel`, `tankExp`) at the moment the cycle starts, so any breeding, merging or purchases you did manually between intervals are reflected before planning. It then waits until the game reports a stable network session.
3. **Breed** — selects one legal same-tier / same-star pair at a time, sends `BREED`, refreshes state and verifies the outcome.
4. **Merge** — selects one legal 10-fish group at a time, sends `MERGE`, refreshes state and verifies the outcome.
5. **Dry-Run review** *(Dry-Run mode only)* — builds the full plan and opens the **Dry-Run Plan Review** window. Approve or reject the plan; either way the scheduler moves on to the next cycle and nothing is sent to the game.
6. **Finish** — writes the cycle summary, optionally closes the game, and schedules the next cycle after a fresh random 10–15 minute delay.

If the connection cannot be established after the configured number of retries, the cycle is aborted with a clear log entry and the app simply waits for the next scheduled cycle.

---

## The breeding phase

Breeding is the first phase of every cycle and follows a strict priority order:

1. A fish is **breed-eligible** only when it is:
   - not **Basic** (tier 0) and has a grade between **1★ and 5★**,
   - **not Restricted** by any enabled restriction factor — with default settings that means Common, Uncommon or Rare fish at 1★–4★ only,
   - `BreedCount > 0`,
   - not placed / market-locked by the game (`pl`, `lk`),
   - off cooldown (`nx` is empty or in the past).
2. Eligible fish are grouped by **tier + star rating**. Two fish may only be paired when both the tier and the star count match.
3. Groups are processed from the **highest tier down** (Mythic → Legendary → Rare → Uncommon → Common), and inside a tier from the **highest star rating down** (5★ → 1★). With the default restriction factors the highest reachable group is Rare 4★; if you disable a factor such as 5★ or Legendary, those fish become reachable too and are processed first by the same ordering.
4. Within the chosen group, the two fish with the strongest remaining breed count are paired first.
5. After every `BREED` command the app refreshes the inventory and verifies the result by comparing state:
   - parents' `BreedCount` decreases or a new child appears,
   - hearts before → after are logged,
   - the child's species, tier, stars and `bc/bm` are logged,
   - a child that falls under a protection rule is immediately flagged and listed in **Restricted Inventory**.
6. The phase ends when hearts reach `0`, no legal pair remains, or the per-cycle limits are reached.

Example log output:

```text
BREED OK: req=6f2c... | A: Moonhorn Tang [FS00007] Common 2★ id=... bc=1/3 + B: Sunshine Tang [FS00001] Common 2★ id=... bc=2/2 | hearts=2->1
BREED OFFSPRING: CHILD id=... | Cherry Barb [FS00006] | Common (tier 1) | 2★ | bc=3/3
```

---

## The merging phase

Merging runs **after** breeding and only accepts complete, homogeneous groups:

- **Same rarity tier** — any reachable tier (with default factors: Common, Uncommon or Rare).
- **Same star rating** — any reachable grade (with default factors: 1★–4★).
- **Every fish has `BreedCount = 0`** — a fish that can still breed is never used as merge material.
- **10 fish per group** — no partial groups, no mixing.
- Fish flagged as `pl` or `lk`, and every Restricted fish, are excluded.

Groups are processed from highest tier and highest stars downward. For every merge the app logs the ten consumed fish, waits for the server response, refreshes state and logs the resulting fish:

```text
MERGE OK: consumed 10/10 fish | resultOk=True msg=Success
MERGE RESULT FISH: id=... | Prism Rainbowfish [FS00019] | Rare (tier 3) | 2★ | bc=2/4
```

The phase ends when no eligible group of ten remains or the cycle limits are reached.

---

## Protection rules

Protected fish are excluded from **all** automatic actions and are listed separately in **Restricted Inventory**. Which categories count as Restricted is configurable in **Settings → Restriction Factors**.

| Factor | Default | What it restricts | Control |
|---|---|---|---|
| **Legendary** | ON | Tier 4 fish | Toggle freely |
| **Mythic** | ON | Tier 5 fish | Toggle freely |
| **5★ fish** | ON | Any fish with grade 5 | Toggle freely |
| **Seasonal fish** | ON | Any species with `Season > 0` | Toggle freely |
| **Seasonal recipe fish** | S1 OFF, S2 OFF, S3 ON | Targets and ingredients of each season's recipes | Per-season toggles, freely |
| **Price-locked fish** | ON, threshold **$1.00** | Lowest Steam market price above the threshold | Turning OFF asks for confirmation; raising the threshold above $1.00 asks too |
| **Basic fish** | Always ignored | Tier 0 (Goldfish) is never selected | Fixed |
| **Game-level flags** | Always respected | `lk` (locked), `pl` (placed), cooldowns | Fixed |

<p align="center">
  <img src="docs/screenshots/restriction-factors.png" alt="Settings tab: Restriction Factors checkboxes for Legendary, Mythic, 5-star, seasonal fish, S1/S2/S3 recipe fish and price-locked fish" width="88%">
</p>
<p align="center"><sub>Settings → Restriction Factors: every factor has its own checkbox; the price-lock factor is guarded by a confirmation dialog.</sub></p>

> **Price protection guard:** fish priced above **$1.00** stay restricted by default.
> - Turning **price-locked fish** OFF opens a warning dialog showing how many market items above the threshold would stop being restricted; **No** is the default button.
> - Raising the **price-lock threshold** above `$1.00` also asks for confirmation. Lowering it (stricter) or re-enabling protection needs no confirmation.
> - Every other factor toggles instantly with its checkbox — no dialogs.
>
> **What "OFF" means:** a disabled factor simply stops marking its fish as Restricted. Those fish then follow the normal Breed / Merge rules (same tier + same star for breeding; groups of 10 same tier + same star with `BreedCount = 0` for merging). Basic fish are never automated. Price protection, while ON, keeps any fish above the threshold restricted even if every other factor is off.

When a cache or fresh price fetch is applied and price protection is ON, every item over the threshold is written to the log as locked:

```text
PRICE LOCK: evaluated 240 market quotes at threshold $1.00; 13 items are above threshold and locked (restricted).
PRICE LOCKED: Frostblue Ocean Sunfish [FS00033] 5★ lowest=$21.12 > $1.00 -> RESTRICTED (do not breed/merge)
```

With price protection turned off (after confirmation) the log says so instead:

```text
PRICE LOCK: evaluated 240 market quotes at threshold $1.00; 13 items are above threshold, but price-lock restriction is DISABLED in Settings -> not restricted by price.
```

---

## Steam market prices & price locks

The **Steam Market Prices** tab (and the **Fetch Steam Prices** button in the header) loads the whole PC FISH market in USD (`appid=4842670`, `currency=1`):

1. **Seed pass** — reads the public market search HTML page and extracts the first 100 embedded listings (hash name, sell orders, lowest subtotal). It also reads the reported `total_count`.
2. **Per-item pass** — queries `market/priceoverview` for every remaining species × star combination in the catalog, with rotating user agents, throttling and automatic retry for `429`/`403`/`5xx`.
3. **Second pass** — any item that failed or was rate-limited in the first pass is retried one by one at a slower pace.
4. **Lock pass** — the saved cache is evaluated against the configured threshold; each locked item is marked as restricted and announced in the log.

| Detail | Value |
|---|---|
| Currency | **USD** |
| Coverage | **240 items** — 48 non-basic, non-current-season species × 5 star grades |
| Lock basis | **Lowest listed price** (`lowest_price`) from the market |
| Default threshold | **$1.00** (configurable) |
| Cache file | `PCFishAutoFarmer.prices.json` next to the executable |
| Startup behaviour | Reuses a cache younger than 6 hours; otherwise fetches in the background on startup |
| Typical fetch time | About 2 minutes (the per-item endpoint is intentionally throttled) |

Fresh fetches override the cache and are always available manually. A failed fetch keeps the previous cache intact.

---

## Dashboard tabs

| Tab | What it shows |
|---|---|
| **Dashboard** | Scheduler status, current phase, connection details, cycle counter, next run time, hearts, inventory summary, price-lock summary, last cycle results, safety mode and the full rule summary. |
| **Inventory** | Full inventory grid with search and filters (all fish, breed-eligible, merge-eligible, restricted, `BreedCount > 0`, `BreedCount = 0`, cooldown), market price, protection reasons, cooldown time and a detail strip for the selected fish. |
| **Restricted Inventory** | Read-only list of every fish the automation will never touch, with the reasons spelled out. |
| **Seasonal Watchlist** | All seasonal fish and recipe data for Seasons 1–3: target, tier, season, role and purpose, plus a recipe reference panel (11 recipes, 46 watch types). |
| **Steam Market Prices** | The full saved quote table (type, species, stars, USD price, lock flag, Steam price text, market hash name), fetch status and the manual fetch button. |
| **Logs (English)** | Live log view with buttons to open the last 24 hours of breed/merge history, open the log folder, open the text log, or clear the view. |
| **Settings** | Every path, port, threshold, delay, retry count, restriction-factor toggle, price-lock confirmation and the Dry-Run switch. |

---

## Last 24 hours history

The **Logs (English)** tab has a **Last 24h History** button. It opens the **Breed & Merge History — Last 24 Hours** window on the same page:

- **Only actions from the last 24 hours** are listed, newest first (every `breed` and `merge` record from `PCFishAutoFarmer.history.jsonl`; Dry-Run plans and older records are excluded).
- **Breeds and merges are visually separated:** every breed card has a green accent and `BREED` badge, every merge card has a purple accent and `MERGE` badge.
- **Fish icons everywhere:** each fish is drawn with a species-colored fish icon (tier-colored ring) next to its name, tier, stars and `bc/bm`.
- **Details** (or clicking the card) expands it in place:
  - **BREED** → Parent A, Parent B and the Offspring with icons, tier, stars, `bc/bm`, type and id, plus request id, hearts before → after, `resultOk`, `verified` and the game message.
  - **MERGE** → the summary row already shows the ten merged fish icons, the merged-fish names with counts, and the result fish; expanding lists all ten merged fish with icons and ids, the result fish, consumed count, `resultOk`, `verified` and the game message.
- **Seen / unseen marking:**
  - Entries added since your previous visit are **bold** with a **NEW** badge and vivid icons.
  - Opening the window counts every shown entry as **seen**: the state is saved to `PCFishAutoFarmer.history_seen.json` (`LastViewedUtc`), and on the next visit those entries are dimmed gray with grayscale icons.
  - Anything created after that timestamp stays bold on the next visit. The header shows `NEW` vs `Seen` counts and the previous view time.

---

## Getting started

### Prerequisites

- **Windows 10 or 11**
- **PC FISH: Taskbar Aquarium** installed and owned on Steam (app ID `4842670`)
- **PCFishFrida.exe** helper executable on the machine. It is a separate runtime component that is **not bundled** with the repository or the release; point the app to it in **Settings → PCFishFrida.exe path**.
- If you run the framework-dependent build: **.NET 7 Desktop Runtime**. The pre-built release asset is self-contained and needs no runtime installation.

### Run a release build

1. Download the latest `PCFishAutoFarmer-v*-win-x64.zip` from the [Releases](https://github.com/Sinamzz/PCFishAutoFarmer/releases) page and extract it anywhere writable. (A small framework-dependent `*-framework-dependent.zip` is also attached for PCs that already have the .NET 7 Desktop Runtime.)
2. Start `PCFishAutoFarmer.exe`.
3. Open **Settings** and confirm or browse the **PCFishFrida.exe path** (and optionally the `PCFish.exe` path, which is auto-detected from your Steam library folders).
4. Leave **Dry-Run** checked for the first run: each cycle then opens the **Dry-Run Plan Review** window so you can inspect the plan and approve or reject it without any commands being sent.
5. Click **Save Settings**, then use **Start Auto**, **Skip Wait & Run**, or simply let the startup cycle run.

On first launch the app writes its settings, price cache, seasonal watchlist and logs next to `PCFishAutoFarmer.exe`.

### A safe first run

- Run one cycle in **Dry-Run**: a **Dry-Run Plan Review** window opens with every breed pair and merge group it plans, simulated hearts, and the inventory summary. Click **Approve & Continue** or **Reject & Skip**; either choice is logged and the next scheduled cycle follows. In Dry-Run nothing is ever sent to the game.
- Click **Fetch Steam Prices** and review the locked list in the market tab.
- When the plan looks right, uncheck **Dry-Run**, save, and restart auto for live cycles.

### Approving or rejecting a Dry-Run plan

- **Approve & Continue** (or `Enter`) — accepts the plan for review and logs it as approved; the cycle ends and the next cycle is scheduled.
- **Reject & Skip** (or `Esc`, or closing the window) — discards the plan and logs it as rejected; the cycle ends and the next cycle is scheduled.
- **No actions planned** — the window still opens and says so (for example when hearts are `0` and no group of ten is ready).
- Every decision is recorded in the text log, `PCFishAutoFarmer.events.jsonl` and `PCFishAutoFarmer.history.jsonl`.
- In Dry-Run mode no `BREED` or `MERGE` command is sent regardless of the choice. To execute real actions, turn Dry-Run off in Settings.

---

## Settings reference

All settings live in `PCFishAutoFarmer.settings.json` next to the executable and are editable from the **Settings** tab.

| Setting | Default | Description |
|---|---|---|
| `AutoRun` | `true` | Start the scheduler automatically when the app opens |
| `MinDelayMinutes` / `MaxDelayMinutes` | `10` / `15` | Random delay range between cycles |
| `WorkerPort` | `27778` | Localhost TCP port used by the Frida helper |
| `WorkerPath` | auto-detected | Path to `PCFishFrida.exe` |
| `GameExePath` | auto-detected | Path to `PCFish.exe` (Steam registry and library folders are scanned first) |
| `SteamAppId` | `4842670` | Steam app ID used for launching the game |
| `LaunchGameViaSteam` | `true` | Launch the game through `steam://rungameid/...` when it is not running |
| `CloseGameAfterCycle` | `false` | Close the game after each cycle |
| `PriceLockUsd` | `1.00` | Price threshold used by price protection; raising it above `$1.00` asks for confirmation |
| `PriceFetchOnStartup` | `true` | Fetch market prices on startup when the cache is older than 6 hours |
| `ProtectLegendary` / `ProtectMythic` | `true` / `true` | Restrict Tier 4 / Tier 5 fish |
| `ProtectFiveStar` | `true` | Restrict every 5★ fish |
| `ProtectSeasonalFish` | `true` | Restrict seasonal fish (`Season > 0`) |
| `ProtectPriceLocked` | `true` | Restrict fish priced above `PriceLockUsd`; turning it off asks for confirmation |
| `ProtectSeason1Recipes` / `ProtectSeason2Recipes` | `false` / `false` | Restrict Season 1 / Season 2 recipe fish |
| `ProtectSeason3Recipes` | `true` | Restrict the current season's recipe fish |
| `RetryConnectAttempts` / `RetryConnectDelaySeconds` | `3` / `10` | Connection retry count and delay |
| `RetryActionAttempts` / `RetryActionDelaySeconds` | `2` / `5` | Action retry count and delay |
| `ActionIntervalSeconds` | `60` | Minimum spacing between game actions (the helper's `minInterval` is also enforced) |
| `MaxBreedsPerCycle` | `25` | Cap on successful breeds per cycle |
| `MaxMergesPerCycle` | `30` | Cap on successful merges per cycle |
| `MaxActionsPerCycle` | `60` | Overall action cap per cycle |
| `DryRun` | `false` | Build a plan only and open the Dry-Run Plan Review window each cycle; never send `BREED` or `MERGE` |

### Skip Wait & Run, Start Auto and app relaunch

- **Skip Wait & Run** ignores the current interval wait **once**: the waiting cycle starts immediately and a fresh random 10–15 minute interval is chosen after it. It does not disable intervals or chain cycles.
- **Start Auto** starts the scheduler when stopped with the interval at zero (first cycle runs immediately). If the scheduler is already running and **waiting** for the next interval, pressing **Start Auto** again resets the interval to zero and starts a cycle right away; a fresh random interval begins when that cycle ends. If a cycle is already in progress, Start only logs that the reset is ignored for now.
- **Closing and reopening the app** never restores an old countdown: every launch starts with the interval at zero, so the first cycle runs immediately and the random interval starts after it. When startup price refresh is enabled and the cached prices are older than 6 hours, the refresh runs in the background while that first cycle starts immediately using the cached locks (if no price cache exists at all, prices are fetched once before the first cycle so price protection is active).
- The helper's 60-second minimum spacing between game actions and the per-cycle action caps still apply.

---

## Logs & data files

Everything is stored beside the executable:

| File | Purpose |
|---|---|
| `PCFishAutoFarmer.settings.json` | Saved settings |
| `PCFishAutoFarmer.prices.json` | Last full USD market price cache |
| `PCFishAutoFarmer.seasonal_protected.json` | Seasonal fish and recipe watchlist data |
| `PCFishAutoFarmer.log` | Human-readable English text log (shown in the Logs tab) |
| `PCFishAutoFarmer.events.jsonl` | Structured lifecycle events |
| `PCFishAutoFarmer.history.jsonl` | Per-action history for every breed and merge (parents, child, hearts, verification) |
| `PCFishAutoFarmer.history_seen.json` | Last time the 24-hour history window was opened (`LastViewedUtc`) — drives bold/new vs dimmed/seen |
| `PCFishAutoFarmer.selftest.log` | Output of command-line self-tests |

Log lines cover connection attempts, state summaries, breed parents and offspring, merge materials and results, heart changes, verification, price fetch progress, price locks, seasonal protection and schedule decisions.

---

## Command-line self-tests

```powershell
# Full price-fetch test: fetches the whole USD market, saves the cache and writes the selftest log
PCFishAutoFarmer.exe --selftest-prices

# Also refreshes the seasonal watchlist file and prints resolved paths
PCFishAutoFarmer.exe --selftest
```

Both modes write their results to `PCFishAutoFarmer.selftest.log` next to the executable.

---

## Build from source

Requirements: [.NET 7 SDK](https://dotnet.microsoft.com/download/dotnet/7.0) on Windows.

```powershell
git clone https://github.com/Sinamzz/PCFishAutoFarmer.git
cd PCFishAutoFarmer

# Framework-dependent build
dotnet build PCFishAutoFarmer.csproj -c Release

# Self-contained single-file release (no .NET installation required on the target PC)
dotnet publish PCFishAutoFarmer.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
```

The build output appears in `bin\Release\net7.0-windows\` and the publish output in `publish\`.

### Project layout

| File | Responsibility |
|---|---|
| `Program.cs` | Entry point, CLI self-test dispatch, global exception logging |
| `Models.cs` | DTOs, settings, price cache and seasonal watchlist models |
| `Catalog.cs` | 54 fish species, seasonal recipes for Seasons 1–3 and watchlist builder |
| `Infrastructure.cs` | App paths, Steam location detection, settings store, logger |
| `Protection.cs` | Protection evaluation, price-cache lookup, lock announcements |
| `PriceFetcher.cs` | Steam market HTML seed + price overview fetcher |
| `WorkerClient.cs` | Frida helper process management and localhost JSON protocol |
| `GameLauncher.cs` | Process detection, Steam launch, attach grace, optional close |
| `AutomationEngine.cs` | Scheduler, retries, breed/merge phases, dry-run plan collection, verification, logging |
| `MainForm.cs` | Seven-tab WinForms interface |
| `PlanReviewDialog.cs` | Dry-Run plan review window (Approve / Reject) |
| `HistoryModels.cs` | 24-hour breed/merge history parser and seen-state persistence |
| `HistoryViewerForm.cs` | Last-24h history window (action cards, in-place Details, seen/unseen styling) |
| `FishIconFactory.cs` | Procedural fish icons and tier rings used by the history window |
| `SelfTest.cs` | Command-line self-test modes |

---

## FAQ

**Why does the first cycle after launching the game pause for about a minute?**
The helper refuses to attach to a game process younger than 60 seconds. If the app launched `PCFish.exe` itself, it waits out that grace period before connecting.

**Why does fetching prices take around two minutes?**
Steam's per-item `priceoverview` endpoint is rate-limited. The fetcher throttles requests and uses a slower second pass for items that get rate-limited, so a full 240-item session finishes reliably instead of failing fast.

**Is my inventory or account data uploaded anywhere?**
No. The app only talks to the Steam Community Market for public prices and to the local helper on `127.0.0.1`. Settings, caches and logs stay on your PC.

**Which fish are used first for breeding?**
Groups are processed by highest tier first (Mythic → Legendary → Rare → Uncommon → Common) and highest stars first (5★ → 1★); within a group the fish with the highest remaining breed count are paired first. A fish is never paired with a different tier or a different star rating. With default settings the Legendary, Mythic and 5★ factors are on, so effectively Rare 4★ goes first and only 1★–4★ Common/Uncommon/Rare fish are used.

**How do I change what ends up in Restricted Inventory?**
Open **Settings → Restriction Factors**. Each category (Legendary, Mythic, 5★, Seasonal fish, S1/S2/S3 recipe fish, Price-locked fish) has its own checkbox, and saving immediately re-evaluates the inventory grids. Turning off price-locked fish or raising the threshold above `$1.00` opens a confirmation warning first; the other factors toggle freely.

**What happens to a fish when I turn its restriction factor OFF?**
It leaves Restricted Inventory and becomes eligible under the normal Breed / Merge rules. For example, turning off **5★ fish** lets 5★ Common/Uncommon/Rare fish be bred while they are not protected by any other enabled factor (seasonal, recipe, price lock). Basic fish are never eligible regardless of settings.

**Can the app craft or synthesize seasonal fish?**
No. It only tracks seasonal recipes in the watchlist and keeps protected ingredients out of automated actions. Crafting is left to you in-game.

**How does Skip Wait & Run work? Does it disable intervals?**
No. It skips the current wait for one cycle only: the cycle starts right away, and as soon as it ends a fresh random 10–15 minute interval is scheduled. The next cycle arrives at that scheduled time or when you press Skip Wait & Run again.

**Does restarting the app or pressing Start Auto remember the old countdown?**
No. The remaining wait is never saved across restarts. Reopening the app (with `AutoRun` on) resets the interval to zero and starts the first cycle immediately; pressing **Start Auto** while the scheduler is already running and waiting does the same. After that cycle, a fresh random 10–15 minute interval is chosen. If the price cache is stale, it is refreshed in the background without delaying that first cycle.

**How does the Last 24h History window decide what is bold or dimmed?**
It compares each breed/merge timestamp against `LastViewedUtc` in `PCFishAutoFarmer.history_seen.json`. When the window opens, entries newer than the previous view are shown bold with a `NEW` badge; then `LastViewedUtc` is set to the current time so those entries appear dimmed gray on the next visit, while anything created later stays bold until you open the window again.

**Where do the fish icons in the history window come from?**
They are generated procedurally by `FishIconFactory.cs` from each fish's species code and star rating (species-colored fish shape with a tier-colored ring), so no external image files or game assets are needed.

**Does the app see changes I made manually while it was waiting?**
Yes. Every cycle starts by sending a fresh `STATE` request to the game before planning, and the dashboard and inventory grids update immediately with the new data. The log shows `STATE REFRESH: ...` and `STATE REFRESHED at cycle start: ...` for each cycle.

**What if I close the Dry-Run Plan Review window without pressing a button?**
Closing the window is treated as **Reject** and logged that way; the cycle ends and the scheduler moves on to the next scheduled cycle. `Enter` approves and `Esc` rejects.

---

## Disclaimer

This is an unofficial, community-made companion tool. It is not affiliated with, endorsed by, or associated with Steam, Valve Corporation, or the developers and publishers of *PC FISH: Taskbar Aquarium*. All game names, item names and trademarks belong to their respective owners. Automation of any game may conflict with its terms of service — use this software at your own risk and check the current rules before running it in live mode.

---

## License

Released under the [MIT License](LICENSE).
