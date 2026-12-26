# TBot (fork Outgrow1827) — Changelog

Log of changes in our fork. History below v3.5.0-beta4 is inherited from `ronnie32/TBot`'s `fix/ogame-v13-tbot-3.4.7` branch (the base this fork now builds on); the `[Unreleased]` section at the top lists fixes made in this fork that aren't in that upstream history yet.

## [Unreleased]

- **feat**: `Defender.UseCurrentCelestial` (off when absent) skips the routine celestial switching.
- **feat**: `AutoFarm.CargoDiagnostics.Active` and `BlockFleetDispatch` (both off when absent) write a cargo trace to the log and can hold dispatch while tracing.
- **fix**: a fleetsave postponed by `DelayFleetSaveIfImpactOccurLaterThanNextCheck` is no longer dropped as a duplicate attack; the Defender retries when no fleet left the planet.
- **fix**: Defender alerts, attacker messages and SpyBack run once per attack, not at each re-check.
- **fix**: Defender handles attacks soonest first and tolerates an empty attack list.
- **fix**: `Autofleet` flags are read as true/false (any case, `1`/`0`) instead of a plain bool cast, so a hand-edited string no longer crashes the check.
- **fix**: the AutoFarm dashboard shows `Attack sent` for a target that was blocked earlier and attacked later.
- **remove**: `AutoFarm.FastFarmMaxCacheAgeDays`. The FastFarm cache of scanned systems and the cached report estimates no longer expire by age; the attack phase still aborts on reports older than `MaxReportAgeMinutesForAttack`.

## v3.5.0-beta12 — 2026-11-01 (Outgrow1827 fork)

- **feat**: AutoFarm attacks continuously. The espionage reports are read at every `CheckIntervalMin/Max` interval and an attack round runs before each new scan, instead of waiting for the full sweep; `MaxSlots` limits how many attacks one round sends.
- **feat**: Defender alarm: `Alarm.SoundFile` (ships `alarm.mp3`), `Alarm.MaxSeconds`, mute with `/silence` or by clicking the attack icon of the game page served by `ogamed` (`/bot/silence-alarm`).
- **feat**: `General.LoginPause` stops repeated login attempts after consecutive failures (pauses of 15 to 120 minutes). `Brain.Transports.LeaveDeut`, `Brain.AutoCargo.MaxConstructionMinutes` and `Expeditions.ReadMessages` are new optional keys. See `REFERENCE.md`.
- **feat**: anonymized debug log copy (`General.AnonymizeLogs`); the WebUI masks passwords, API keys, tokens and `ChatId` in the settings editor and keeps the stored value when it is saved unchanged.
- **feat**: Telegram `/blacklist`, `/unblacklist`, `/farmstats`, `/loginpause` and `/silence`.
- **fix**: AutoFarm scanned the systems of any galaxy other than its origin's in numeric order (1 to 499) because the game's flight distance is the same for all of them; the scan now goes from the system nearest to the origin outwards (the short way round when the universe wraps).
- **fix**: a planet with a moon made its whole system fail in the AutoFarm scan (`NullReferenceException` in `CacheUpsertFromScan`: the moon from the galaxy view has no coordinate); the moon now takes its planet's position. Scan failures also log their stack trace at Debug level.
- **fix**: AutoFarm no longer holds every attack until the first full sweep of the whole `ScanRange` is done. With the scan stopping when the attack slots are covered, that wait could last days on a large range; targets are attacked as soon as their reports qualify.
- **fix**: the AutoFarm waited the whole `CheckIntervalMin/Max` after sending its first probes, so their reports were only read 10 to 20 minutes later. While the attack slots are not filled and probes are out, the next cycle now comes when those probes are back; the interval is the rest after the slots are filled (or when there is nothing out to wait for).
- **feat**: AutoFarm sends more probes on the retries of a target from the game rule (level difference d needs d x d + 3 probes) instead of multiplying `NumProbes` by 3 and by 9: 10 probes go to 28 and then 39, 52 go to 103 and then 124.
- **removed**: the "Game requests in the last 10 minutes" log line and its counter and timer.
- **fix**: after the `ScanRange` was moved to another galaxy, AutoFarm kept re-spying and retrying the old targets saved from the previous range (the attack queue already ignored them). Re-spy, probe retries, the 1-probe defense check and the "attack slots are covered" count now ignore targets outside the current range.
- **feat**: the AutoFarm scan stops once the targets that reach `MinimumResources`, plus the probes still out, fill the attack slots the next attack round can use; it resumes at the next check interval. Replaces the fixed `TargetsProbedBeforeAttack` count, which no longer exists.
- **fix**: lifeform research did nothing since 2026-10-15. `GetNextLFTechToBuild` returned `None` on its first loop pass (`None` is 0 and 0 <= 0) and techs you did not select were not skipped. It now skips `None` and picks only techs selected in the game, even at level 0.
- **fix**: the login pause never started when the game refused the login and there was no captcha to solve.
- **fix**: AutoFarm targets taken from a cached estimate (FastFarmMode) were turned back into "spy again" at the end of the cycle and never attacked; they are now attacked at the start of the next cycle.
- **fix**: after a restart AutoFarm forgot when probes were sent, so a target waiting for its report was never retried; the probe time, retry count and respy flag are now stored. The "probes already on the way" guard of the respy pass compared the wrong coordinate.
- **fix**: `ShortCache` kept as fresh a read that started before a fleet was sent or recalled.
- **fix**: Telegram commands were executed for any chat; only the configured `ChatId` is answered now. `ReconcilePendingRecalls` no longer fails when `AutoFleetSave.Recall` is missing, and a numeric `ChatId` is masked in the WebUI.
- **refactor**: the largest classes (`OgameService`, `CalculationService`, `AutoFarmWorker`, `TBotMain`, `SharedFarmState` and others) were split into partial files; no behavior change.

## v3.5.0-beta11 — 2026-10-22 (Outgrow1827 fork)

- **fix** (2026-10-17): `SettingsSemaphoreManager.GetSemaphore` read its `Dictionary` (ContainsKey + indexer) outside the lock while another thread could add to it; now a `ConcurrentDictionary` with `GetOrAdd`. `InstanceManager` staggered instance logins with `Thread.Sleep(30-60 s)` inside an async method, blocking a thread; now `await Task.Delay`, skipped after the last instance. Reported by Whatsupp.
- **fix** (2026-10-17): `ogame` submodule updated - ogamed TLS flags (could never be enabled, env vars swapped, `~` not expanded).
- **fix** (2026-10-17): `serilog-selflog.txt` was always written next to `TBot.exe` (1.5 MB in 4 days, almost all Telegram sink "Trying to send message" / "Message sent" lines). Serilog's self-log removed entirely, as upstream (ronnie32) never had it. `TBot*.log` lines also got their date back: our custom file template had dropped it (`19:00:43.479 -03:00 [INF]`), now it's the upstream/Serilog default again (`2026-10-18 19:00:43.479 -03:00 [INF]`); date-only still applies when timestamp privacy is on.
- **fix** (2026-10-18): Ctrl+C could make TBot start itself again (reported on Linux by Rosaroter Panther). The handler didn't set `e.Cancel`, so the runtime tore the process down mid-shutdown and any exception there triggered the crash self-relaunch; a second Ctrl+C also threw from `tcs.SetResult`. Now Ctrl+C / SIGTERM mark the shutdown as intentional (no relaunch) and repeated Ctrl+C is ignored. README: how to stop TBot on Linux + example systemd unit.
- **fix** (2026-10-18): Brain transports never left an origin holding more deuterium than its cargo could carry (real case: 616 LargeCargo, billions of each resource, every cycle "Not enough resources transportable ... within the 2 slot(s)"). The planner got the origin pre-shaped by `CalcMaxTransportableResources`, which fills the hold deuterium-first, so it looked like it offered only deuterium. Now the planner gets the real stock and the fleet capacity separately and picks the mix itself. Regression test `MultipleOriginTransportTests`.
- **fix** (2026-10-21): Brain slots - `Brain.Transports.MaxSlots` was split evenly across the active Brain features while the "used" count was every transport in flight, so 2 transports could block AutoMine with 3 of 5 slots free. MaxSlots is now one shared pool.
- **fix** (2026-10-21): `StockpileForRoundTrip` / `WidenStockpileWindow` shipped far too much (real case: MetalMine 24 lacking 89k crystal, 19.0M metal + 8.2M crystal sent). It projected up to 10 levels of the *same* building, while AutoMine/AutoResearch/Lifeform workers alternate buildings, and the 1.5x-per-level cost let far levels dominate. Each worker now simulates its own real next choices on a copy of the celestial/researches, over a time-only window: 2x the one-way flight, cut at the next `SleepMode.GoToSleep`. `Brain.Transports.WidenStockpileWindow` removed (an old JSON key is simply ignored). The stockpile no longer adds the round-trip fuel to the shipment: that deuterium was delivered to the colony while the fuel is paid from the origin, so colonies piled up idle deuterium.
- **revert** (2026-10-22): SolarSatellite construction back to the original TBot behaviour (ronnie32/upstream): needed count = energy deficit / output of one satellite, built only when the whole batch is affordable, otherwise a transport is requested. Removed our additions (existing+50 cap, partial affordable batch, top-up transport, ResourcesProduction-based deficit), which together produced orders like 2,238 satellites on 2:201:9.
- **refactor** (2026-10-22): removed code with no caller (AutoFarmWorker.GetCelestialProbes; FarmTargetCache GetAllInRange, GetBestKnownResourcesInSystem, GetAveragePlayerLoot, GetPlayerAttackCount, RemoveFromBlacklist, RemoveFromPlayerBlacklist; TBotDataCache Save/LoadDiscoveryCursor, GetHarvestLifetimeTotal, GetFrequentPositions) and simplified a few loops; no behaviour change, 129 lines less.
- **feat** (2026-10-21): AutoMine builds the Interstellar Anomaly Scanner up to `Brain.AutoMine.MaxInterstellarAnomalyScanner` (default 0 = never), only after Robotics, Shipyard, Research Lab, Nanite, Space Dock and Missile Silo reached their max (Terraformer and Alliance Depot ignored). Cost 90/45/15 x 1.5^(level-1), checked against the game. `ogame` submodule updated (scanner facility in ogamed). Tests `InterstellarAnomalyScannerTests`.
- **fix** (2026-10-10): `AutoFarmSystemPolicy.IsEmptySystem` treated any system with no *eligible* farm target as "empty" - including a system whose only known planet was a real active player (just not currently farmable). That wrongly applied the long 30-day empty-system skip cooldown to systems that were actually visited and populated, instead of the normal 7-day rescan interval. Found via `TBot.Tests` (`AutoFarmDistinguishesARealEmptySystemFromAVisitedSystemWithoutTargets`) failing in CI. Now "empty" only when nothing was seen, or every known planet is specifically vacation-mode inactive.
- **fix** (2026-10-10): `JumpGateTargetResolver.Resolve`'s `usedLegacyArray` output was hardcoded to `false` after the method was rewritten to delegate to `ResolveAll` - never actually reported the legacy single-item-array shape was used. No production worker calls `Resolve` any more (they use `ResolveAll` directly), so this had no runtime effect, but it was failing its own test in CI.
- **fix** (2026-10-12): `Brain.Transports` (used by AutoMine/AutoResearch/Lifeform transports) only ever counted the single configured `CargoType` ship when figuring out how much an origin could carry - an origin with plenty of resources but holding a different cargo-capable ship type looked like it had almost no capacity, forcing `MultipleOrigins` to split across far more origins than necessary. Now combines every cargo-capable type present at the origin (LargeCargo/SmallCargo/Pathfinder), matching what AutoFarm's origin-selection already did (2026-08-30 fix). Added `CalculationService.CalcCargoShipsForPayload` and applied it to `CalcMultipleOrigin`'s capacity estimate, the "destination moon already has enough" shortcut, and the actual fleet dispatch in all 4 Brain transport workers.
- **fix** (2026-10-12): real player-reported bug - `Brain.Transports`' multi-origin planner built its shipment plan with no shipment-count cap at all, then only checked the worker's actual slot budget *after* planning. When the plan needed more origins than the budget allowed (e.g. 8 needed, 2 available - slot budget is shared across up to 4 Brain sub-workers via `BrainTransportCoordinator`), the entire plan was discarded and the worker just logged "Delaying..." - every single cycle, forever, since nothing about the resource distribution changes on its own. The transport could never go out even with plenty of total resources available. `CalcMultipleOrigin` now caps planning to the real slot budget from the start, and falls back to a quantity-first (biggest contributors) ordering when the user's default proximity-first preference can't fit the budget. Also fixed a misleading "Sending resources from..." log line that printed during planning, before the slot check, making it look like transports had gone out when they hadn't ("Planned shipment..." now, logged only for shipments that actually made it into a feasible plan).
- **fix** (2026-10-13): account-in-vacation-mode instances aborted immediately without ever attempting the one purchase the game still allows during vacation mode - the daily offer. `TBotMain.Init()` now tries `BuyOfferOfTheDay` once (if the feature is enabled) right before the existing logout-and-abort, logging the result either way.
- **fix** (2026-10-13): the `CheckMoonOrPlanetFirst` single-origin shortcut (checked before falling back to `MultipleOrigins`) in all 4 Brain transport workers still only checked the single configured `CargoType`'s capacity, unlike `CalcMultipleOrigin` which the 2026-10-12 fix above already updated to combine all cargo-capable types. A moon holding plenty of SmallCargo but not enough of a configured LargeCargo failed this shortcut and fell through to `MultipleOrigins`, splitting the transport across many planets even though the moon alone had enough combined capacity - matching a real report where switching `CargoType` to whatever ship type the moon actually had "fixed" the splitting. Now uses the same `CalcCargoShipsForPayload` combined-capacity check as the multi-origin path.
- **fix** (2026-10-13): `AutoRepatriate`/`Collect` ran completely outside `BrainTransportCoordinator.ResourceDecisionLock`, the lock the 4 Brain transport workers already use to serialize their own resource-spend decisions against each other. That left a real gap: `AutoRepatriate` could sweep a celestial's resources mid-cycle while a Brain worker was still deciding how much of that same stock to spend on a build it had already committed to. `CollectImpl` now takes the same lock for its whole resource-reading/spending pass.
- **fix** (2026-10-13): `AutoDefence`'s production-based calculation (`UseProductionBasedCalculation`) threw a `NullReferenceException` every cycle in production (`CalcNeededDefenceFromProduction` reads `celestial.Buildings.FusionReactor` directly) - `AutoDefenceWorker` never fetched `UpdateTypes.Buildings` on the celestial before calling it. Added the missing update.
- **fix** (2026-10-13): `LifeformAutoMine`'s round-trip stockpiling (`StockpileForRoundTrip`) threw a `NullReferenceException` every cycle in production (`CalcResourcesForRoundTrip` → `CalcProductionTime` reads `celestial.Facilities.RoboticsFactory`/`NaniteFactory`) - `LifeformsAutoMineCelestialWorker` never fetched `UpdateTypes.Facilities` on the celestial before that call. Added the missing update.
- **fix** (2026-10-15): real report - a construction's reserved resources got consumed by a different one that finished deciding first. `BrainTransportCoordinator.ResourceDecisionLock`, meant to serialize AutoMine/AutoResearch/LifeformAutoMine/LifeformAutoResearch's resource decisions against each other, only ever wrapped the parent worker's cheap scheduling loop - `CelestialWorkerBase.StartWorker` schedules its `AsyncTimer` and returns immediately (fire-and-forget), so the lock was released long before the actual per-celestial read-resources/decide/`SendFleet` sequence ran. Two Brain item types could read the same origin's surplus and both commit a transport against it. The lock is now also held around that real decision-and-send sequence in the 3 `*CelestialWorker` files (AutoMine, LifeformAutoMine, LifeformAutoResearch). `AutoResearchWorker` runs its decision inline, already inside the outer lock, so it must not take it again (see the 2026-10-16 self-deadlock fix).
- **fix** (2026-10-15): `CalcMultipleOrigin` and the single-origin `StockpileForRoundTrip` check in all 4 Brain transport workers gave up and sent nothing whenever the inflated stockpile target (up to 50 levels ahead) exceeded what was actually available/affordable - even when the account had enough for the one level about to be queued. Both now fall back to sending whatever is available (multi-origin: if it still clears `MinimumResourcesToSend`; single-origin: if it still covers the next level's cost) instead of sending nothing.
- **fix** (2026-10-15): `GetNextLFTechToBuild`/`GetLessExpensiveLFTechToBuild` required a lifeform tech to already be at level > 0 (started manually in-game) before the bot would ever pick it, so a tech allowed by `MaxTechsXX` but never touched in-game was permanently skipped. Removed the restriction - selection is now controlled purely by `MaxTechsXX` (set one to 0 to keep the bot off it).
- **feat** (2026-10-15): added `Brain.Transports.WidenStockpileWindow` (default `false`) - widens `StockpileForRoundTrip`'s round-trip window from 2x to 3x the one-way flight time, giving a slower account's construction queue more chance to catch up to the stockpile target before the fleet lands.
- **fix** (2026-10-15): real incident - AutoMine ordered 2,303,257 SolarSatellite in one shot (log: "Building 2303257 x SolarSatellite"), the game capping the actual build at 99999 and still wiping the account's resources. `CalcNeededSolarSatellites` turned the energy deficit (scraped from the page's `span#resources_energy`) straight into a build order with no upper bound at all. The exact source of the 2.3M figure is still unconfirmed; the missing bound is what let it drain the account. Added a cap (existing `SolarSatellite` count + a fixed margin) so one bad/extreme reading can't inflate an order without limit; a real large deficit still gets covered over several cycles instead of one order burning everything at once. Also fixed `GetNextLevel`'s SolarSatellite branch defaulting to a hardcoded, baseless 100 satellites whenever the energy reading came back as exactly 0 (no deficit) - now correctly returns 0.
- **fix** (2026-10-16): `CalcNeededSolarSatellites` follow-up - an extreme planet temperature can make `GetSolarSatelliteOutput` return 0, and the division then produced Infinity, whose cast to `int` is undefined and could slip past the cap. Guarded before dividing; added `SolarSatelliteOverbuildTests` reproducing the real incident.
- **fix** (2026-10-16): `AutoResearchWorker` self-deadlock introduced by the 2026-10-15 lock fix - the worker took `ResourceDecisionLock` again inside its own already-locked `Execute()`, and since the semaphore is not reentrant, every cycle that needed a transport waited out the full 10-minute timeout and never sent it.
- **fix** (2026-10-16): static state shared across every account running in the same process, now scoped per instance: `BrainTransportCoordinator`'s resource lock (one account's stalled Brain cycle no longer blocks the others), AutoFarm's defense-probe tracking (its key used `Coordinate.ToString()`, which with `HideSensitiveDataInLogs` on is `[P:hidden]` for every coordinate, collapsing all targets onto one entry), Defender's handled-attack IDs (only unique per universe) and the Harvest/Colonize galaxy-scan caches (universe added to the key, now `ConcurrentDictionary`). `LogPrivacy` now hides data if any instance asks for it, instead of whichever instance started last deciding for all.
- **fix** (2026-10-16): AutoColonize merged every range's candidates into one pool and only checked each range's `MaxPlanets` before scanning it, so a range could receive more colony ships in one cycle than its own limit. The per-range quota is now enforced at dispatch too.
- **fix** (2026-10-16): player blacklists matched by name only, so a renamed player escaped them (and a new player reusing the name inherited the entry). `FarmTargetCache`'s `player_blacklist` and `AutoFarmBlacklist` now store and match the player ID when known, with the name as fallback.
- **fix** (2026-10-16): unguarded divisions - `CalcShipNumberForPayload` (ship capacity 0 for non-cargo ships), `CalcROI` (cost 0), `Defender.WeakAttackRatio` set to 0, and `CalcNeededDefenceFromProduction` when the server's `DebrisFactorDef` is 100%.
- **fix** (2026-10-16): NullReferenceExceptions - `AutoResearch` with no matching target planet, and the AutoMine/AutoMineCelestial abandon check when the fresh planet fetch returned nothing.
- **fix** (2026-10-16): `SettingsFileWatcher.onChanged` and `InstanceManager.OnSettingsChanged` released their semaphore only on success, so one exception during a settings reload stopped every later reload for good (and a failed first load never started watching the file). Both now release in `finally`. The remaining unguarded `async void` handlers (`RestartWorker` x2, `InitializeFeatures`, `TelegramSetCurrentCelestial`, `HandleSleepMode`, `GoToSleep`, `WakeUp`, `WakeUpNow`, `TBotInstance_OnError`) now catch and log instead of letting an exception escape.
- **fix** (2026-10-16): the 4 Brain workers wrote `allCelestials[i]` straight into the shared `UserData.celestials` list, so another worker enumerating it at the same moment (e.g. AutoFarm picking origins) failed with "Collection was modified"; they now work on a copy and publish it back. `UserData.fleets.Add` in `SendFleet` is now copy-on-write.
- **fix** (2026-10-16): AutoResearch's delay path read its interval from `InstanceSettings.AutoResearch` (the key lives under `Brain.AutoResearch`), so it threw instead of rescheduling. Expeditions now fall back to defaults when `CheckIntervalMin/Max` or a `ManualShips.Ships` entry is missing from an older settings file.
- **fix** (2026-10-16): `/help` described `/ghost` as taking a mission (`/ghost 4h3m Harvest`), but the command only accepts a duration; following the help returned an error.
- **fix** (2026-10-16): `instance_settings.json` template - `AutoFarm.Exclude` used `"Planet"` instead of `"Position"` (silently excluding the whole 1:1 system), several Origin/Target/Exclude/scan-range values were coordinates from a real account (now 1:1:1 placeholders), `AutoColonize` shipped enabled with `Abandon` on and real target positions (now off by default), and `Expeditions.CheckIntervalMin/Max` plus 10 `ManualShips.Ships` entries were missing.
- **chore** (2026-10-16): `SixLabors.ImageSharp` 3.1.11 -> 4.1.3 (4.1.2 cannot read assembly-scoped keys). ImageSharp 4 checks a license at build time; the free community key (https://sixlabors.com/pricing/, community license form) is scoped to the `TBot` assembly and committed as `TBot/sixlabors.lic`, so CI and local builds need no secret or environment variable.
- **ci** (2026-10-16): `actions/upload-artifact` v2 -> v4 in `snapshot.yml` (GitHub disabled v1/v2).
- **fix** (2026-10-16): Web UI live log stopped updating while its tab sat in the background - browsers throttle timers there, the keep-alive ping arrived after the 30 s SignalR client timeout, the server dropped the connection and every entry pushed meanwhile was lost (the .txt log was fine). Timeout raised to 3 min on both sides, reconnect retries forever, the tab reconnects as soon as it becomes visible, and after any reconnect the grid is reloaded from the log file to fill the gap.
- **chore** (2026-10-16): `ogame` submodule updated to the ogamed fixes (regex capture guards, fleet builder errors, proxy handler 502, cache lock).

- **fix**: deposit-building priority (`CalculationService.GetNextDepositToBuild`) picked Deuterium first every time due to a fixed check order, so Metal Storage never got built even when it was the most urgent one. Now computes each eligible resource's relative deficit (`needed`/`capacity`) and picks whichever is furthest behind its own `DepositHours` target.
- **fix**: AutoFarm's `MinimumPlayerRank` filter (`IsTargetInMinimumRank`) silently defaulted to rank 1 (always passes the filter) when the target was a moon whose sibling planet wasn't in the current scan. Now falls back to the persistent `FarmTargetCache`'s last known player name, then resolves a fresh rank via a new `HighscorePlayerRankCache` (fetches/caches `api/highscore.xml`, category=1/type=0) before giving up.
- **chore**: `autofarm_*.db` (`FarmTargetCache`) and `players_db_*.json` (`PlayersDatabase`) moved into a `data/` subfolder next to `instance_settings.json`, instead of sitting loose in the deploy folder's root.
- **chore**: reordered `General.SlotPriorityLevel` keys in the template (`Brain, Expeditions, AutoFarm, AutoHarvest, AutoColonize, AutoDiscovery`) — no functional effect, just consistency.
- **fix**: `ColonizeWorker`'s static `_galaxyScanCache` (galaxy-occupancy lookup cache added in 3.4.7) only ever overwrote stale entries, never removed them, so a wide `AutoColonize.Targets` range left it growing for the whole process lifetime. `GetGalaxyInfoCached` now actively evicts a stale entry on read instead of leaving it in place, and a 1000-entry hard cap drops the oldest entries if hit, bounding worst-case memory regardless of how wide the configured scan range is.
- **fix**: `AutoMineCelestialWorker`'s SolarSatellite/Crawler build request only asked for a transport when it couldn't build *anything at all*; a partial batch (capped to whatever Crystal/Deuterium happened to be on hand) drained the celestial's reserves to zero and then just sat there waiting for slow natural production to refill the rest, instead of requesting a transport for the remaining shortfall. `RequestTransportTopUp()` (extracted as a local function so both cases share it) now also fires after a successful partial batch.
- **feat**: AutoFarm's origin-selection top-up (added 2026-08-30 for LargeCargo+SmallCargo) now combines *all* enabled cargo-capable ship types at one origin — not just the first two — so an origin needing e.g. LargeCargo+SmallCargo+Pathfinder together to cover a target's loot isn't skipped. `GetAllowedFarmCargoShips()` gained Pathfinder as a third cargo-capable type.
- **fix**: `FleetScheduler.SendFleet`'s speed-reduction retry only checked deuterium stock at the origin, not the sending ship's own fuel *tank capacity* — a probe or colony ship crossing several galaxies in a non-circular universe could have plenty of deuterium at home but still fail outright because no available speed fit in its tank. Both constraints are now solved together, dropping speed until one is found that satisfies both (or reporting whichever one still fails at the lowest speed).
- **refactor**: AutoFarm's FastFarm/inactivity detection moved from live `/api/players.xml` lookups (`PlayerStatusCache`, kept only for backward compatibility, no longer consulted) to a new `UniverseViewInactivityChecker`, sourced from galaxy scans and persisted as "eternal" once locked (`FarmTargetCacheEntry.InactiveStatusLocked`), plus per-player activity tracking (`FarmTargetCache.player_activity`) that immediately marks every coordinate of a player inactive elsewhere. Motivated by real fleet losses from `/api/players.xml` staying stale (`status="I"`) long after a player had already reactivated. (The live pre-attack re-check gap this introduced is fixed below, 2026-09-17.)
- **feat**: `FarmTargetCache` rewritten from an in-memory dictionary + single JSON file onto SQLite (one physical file per instance, shared with AutoHarvest/AutoDiscovery via prefixed tables), adding persistent `player_activity`, `attack_history` (real loot per coordinate/player, feeding poor-farm blacklisting by actual results instead of estimates), and `system_scan_cache` tables. A crash mid-cycle no longer loses everything written so far, and the coordinate/player blacklist now survives a bot restart.
- **fix**: `AutoMineCelestialWorker`'s SolarSatellite/Crawler build request only asked for a transport when it couldn't build *anything at all*; a partial batch (capped to whatever Crystal/Deuterium happened to be on hand) drained the celestial's reserves to zero and then just sat there waiting for slow natural production to refill the rest, instead of requesting a transport for the remaining shortfall. `RequestTransportTopUp()` (extracted as a local function so both cases share it) now also fires after a successful partial batch. Separately, `GetNextLevel`'s SolarSatellite branch now reads `ResourcesProduction.Energy.Available` (the actual production deficit) instead of stored `Resources.Energy`, avoiding over-building satellites when storage happens to be full but production is still negative.
- **fix**: Telegram `/help` command split into 3 messages to avoid 4096-character limit truncation.
- **fix**: `/build` command — case-insensitive enum parsing, try-catch error handling, fixed missing defence build results display.
- **fix**: AutoFarm NullReferenceException — `LFBonuses?.GetShipCargoBonus() ?? 0` guard at 3 locations in `AutoFarmWorker.cs`.
- **fix**: AutoFarm crashes from missing `lfBonuses` null checks in `CalculationService` — added defensive initialization (`lfBonuses = new() { Ships = new() }`) to `CalcSlowestSpeed`, `CalcFleetSpeed`, `CalcShipConsumption` (overload), and `CalcFuelConsumption`, matching the existing pattern in `CalcShipSpeed`.
- **fix** (2026-09-17): the live pre-attack re-check gap above is closed — new `UniverseViewInactivityChecker.IsStillInactiveLive()` never trusts the "eternal" DB lock or the 30-minute scan cache; it always issues a fresh `GetGalaxyInfo` for the exact target coordinate immediately before `SendFleet`, and both "active" and "inconclusive" results abort the attack (a lost fleet can't be undone, so an uncertain recheck isn't good enough to fire on). Used only at the actual dispatch gate in `AutoFarmWorker.cs`; the cheaper eternal-lock check is still used for FastFarm candidate selection, where the cost of a live scan per candidate isn't worth it.
- **fix** (2026-09-17): both `RefreshSystemScan` and the new `IsStillInactiveLive` derived inactivity from the raw `Activity`/showMinutes number, which `ogamed` documents as a bucketed code (`no activity: 0, active: 15, inactive: [16, 59]`), not real elapsed minutes — `Activity==0` was being treated as "likely abandoned, mark inactive" when it usually means the opposite (very recent activity). Caused 138 false positives in ~1h of production log (currently-active players getting locked "eternally inactive" the moment their planet was first scanned). Both methods now use `Planet.Inactive` (the game's own `isInactive` classification) as the sole active/inactive signal; `Activity` only refines "how many days" once the game has already confirmed inactivity, and never promotes an active planet to inactive on its own. Self-healing: an already-wrongly-locked coordinate un-locks itself the next time its system is rescanned and the game shows the player active.
- **fix** (2026-09-17): `AutoFarmWorker`'s attack-target sort computed a weighted score (`UseWeightedScore`) or legacy `PreferedResource` order, then applied a "secondary" distance sort via a second `.OrderBy(...)` — which in LINQ doesn't compose with a prior `OrderByDescending`, it replaces it outright. Attacks were going out purely by proximity regardless of configured value weights. Fixed to `.ThenBy(distance)`, keeping the value-based order primary and distance as a true tie-break only.
- **fix** (2026-09-17): the ±10% score tie-break randomization (added to avoid deterministic bot-like attack patterns) had two bugs: `target.Score` was only populated in the `UseWeightedScore` branch, so with it off every target defaulted to `Score=0` and the *entire* attack list got shuffled every cycle; and even with scoring on, a 10% band could catch a large share of the targets, diluting the value-based ordering the fix above just restored. `Score` is now populated in the legacy `PreferedResource` branch too, and the band narrowed to ±3%.
- **fix** (2026-09-17): `ColonizeWorker`'s per-cycle colonization loop checked `origin.Ships.ColonyShip >= neededColonizers` once before iterating multiple targets, then kept trying to send a colony ship to each one without ever re-checking or decrementing that count - after the one ship in stock was spent on the first target, every subsequent attempt failed with the game's own error 140035 ("You must send a colony ship...", shown in the account's language). Now tracks a local `colonyShipsRemaining` counter, decremented on each successful send, and stops the loop once it hits zero instead of retrying into the same error.
- **fix** (2026-09-18): WebUI ResourceStats dashboard showed stale/wrong data for abandoned or renamed planets: rows for celestials that no longer existed were never pruned from `resource_stats_snapshot`, and a renamed planet kept showing its old name because `AutoMineWorker`'s snapshot capture only copied `.Resources` from the fresh `UpdatePlanet` result, not `.Name`. Added `ResourceStatsStore.PruneRemovedCelestials()` (called once per `AutoMineWorker` cycle with the current live celestial ID set) and now also copy `.Name` from the fresh fetch. Snapshot-capture failures were also logged at `Debug` (effectively invisible); raised to `Warning`.
- **feat** (2026-09-18): added a capped, scrollable view (~20 rows, sticky header) to 4 WebUI tables that could otherwise grow unbounded and push the rest of the dashboard down: AutoFarm's "Targets and decisions" and "Cached systems", and the shared Expeditions/AutoDiscovery "Results" table (`.table-wrap-scroll` in `autofarm-dark.css`).
- **fix** (2026-09-18): AutoFarm was losing real fleets by attacking defended targets with pure unarmed cargo. `AutoFarmWorker`'s battle simulation (`TryGetAcceptableCombatFleet`) correctly determined the combat ships needed to clear a target's defenses and merged them into `attackingShips` once — but the cargo-type/size retry loop just below it (which tries alternate cargo types or shrinks the fleet when the preferred cargo ship isn't available in enough quantity) rebuilt `attackingShips` from scratch several times (`new Ships().Add(cargoShip, numCargo)`), silently dropping those combat ships every time. The simulation passed, but the real `SendFleet` went out unarmed. Fixed by keeping the required combat ships in a separate `combatShipsNeeded` and re-merging them via a new `MergeCombatShips()` local helper at all 3 places `attackingShips` gets reset (initial retry, fleet-size-adjusted retry, and the "best partial capacity" fallback dispatch).
- **fix** (2026-09-18): the defense check itself was reading a `target.Report` that could be up to `KeepReportFor` (default 1440min/24h) old at the moment of actual dispatch — a target correctly reported defenseless up to 24h earlier could have built defenses in the meantime with nothing forcing a fresher check (the galaxy scan used for the live inactivity recheck doesn't expose defense/fleet counts at all, only espionage does). Added a much tighter, separate cap (`AutoFarm.MaxReportAgeMinutesForAttack`, default 120min) enforced right before the defense check: if the report backing the target is older than that, the attack is aborted and the target is requeued for a fresh probe instead of firing on outdated defense data.
- **fix** (2026-09-18): AutoFarm dashboard's "Gained (total)" panel was summing `storage.Reports` — the CURRENT snapshot of the `targets` table (whatever espionage reports happen to be cached right now, for targets in any state), not actual attack results. Since `targets` rows get replaced/evicted every cycle, the panel looked like it was constantly losing history even though nothing was lost — it was never a total of gains to begin with. `attacks` (unlike `targets`) is insert-only, never pruned, so `AutoFarmDashboardReader` now computes a real `SUM(metal)/SUM(crystal)/SUM(deuterium)` over the whole `attacks` table for a genuinely eternal total.
- **fix** (2026-09-18): WebUI ResourceStats "By celestial" table always showed Metal/Crystal/Deuterium/Energy as 0 — root cause: `AutoMineWorker`'s snapshot capture sourced `Resources` from `UpdateTypes.Fast` (ogamed's `GetPlanet`/`GetCelestial`), backed by the ogame library's `Planet` struct, which has **no `Resources` field at all** — that path could never return real resource data. Added a `UpdateTypes.Resources` fetch (the actual `/resources` endpoint) on the celestial before recording the snapshot. Metal/Crystal/Deuterium raw stockpile columns removed from the "By celestial" table per request (redundant with the totals cards above); Metal/h, Crystal/h, Deuterium/h, and Energy kept, Energy now populated correctly by the same fix.
- **feat** (2026-09-18): the `HttpClient` used for every `ogamed` call had its 60-second timeout hardcoded with no way to configure it at all — a repeated real-world source of confusion, since `General.ManualModeTimeout` sits right next to where such a setting would belong but governs something unrelated (how long manual mode stays idle-locked). Added a real `General.HttpClientTimeoutSeconds` setting (default 60, template + Isonoe production) wired through `OgameService.Initialize`. Also: neither `ManualModeTimeout` nor the new setting were ever logged at startup, so there was no way to confirm from the log whether a json edit actually took effect on the running process — both are now logged once per instance init (`General.ManualModeTimeout: Xs. General.HttpClientTimeoutSeconds: Ys.`).
- **fix** (2026-09-18): `HarvestPlanner.Build` ordered debris-field targets by own-debris flag, then field size, then coordinate — distance to origin was only used afterward, to pick which origin serves an already-selected target, never to decide *which target to process first*. With a limited slot budget, a farther field of similar or bigger size could get dispatched before a much closer one, wasting travel time and giving other players' recyclers more time to grab the closer debris first. Added a per-target minimum distance (across all viable origins) as a sort key right after the own-debris preference, so nearby fields are now processed before far ones. Same bug class as AutoFarm's distance-ordering fix from 2026-09-17.
- **chore** (2026-09-18): added the missing `AutoFarm.MaxReportAgeMinutesForAttack` key (120) to `instance_settings.json` (template + Isonoe production) - it existed in code (see the defense-staleness fix above) but was never added to either json. (A `instance_settings.json` key-order reorganization was also attempted this session per user request, but reverted mid-discussion before the internal per-section order was actually agreed on - see memory for the in-progress discussion, not reflected here since nothing landed.)
- **fix** (2026-10-02): `DeutToLeaveOnMoons` only validated the Deuterium *payload* being shipped against the reserve (`origin.Resources.IsEnoughFor(missingResources, resToLeave)`), never the sending ships' own fuel cost — a transport could burn into the reserve through fuel alone even while the payload check passed. `FleetScheduler`'s miner-transport path now also runs `CalcFleetPrediction(...).Fuel` for the candidate fleet and blocks the send if payload+fuel together would breach `resToLeave.Deuterium`. The same gap still exists, unfixed, in `SleepMode.AutoFleetSave.DeutToLeave` and `Brain.AutoRepatriate.LeaveDeut.DeutToLeave` (both payload-only) - left for a future pass.
- **fix** (2026-10-02): AutoFarm's cargo-retry loop could double-book Pathfinders when the same ship type was enabled as both a combat ship and a cargo ship (`GetAllowedFarmCombatShips()`/`GetAllowedFarmCargoShips()` both read the same `AutoFarm.Ships["Pathfinder"]` flag) — the loop's cargo-availability check didn't subtract what the battle simulation (`combatShipsNeeded`) had already reserved for combat, so it could request more Pathfinders than actually existed at the origin. Fixed by subtracting `combatShipsNeeded`'s reserved amount before computing how many are available as cargo.
- **fix** (2026-10-08): Telegram `/clearcache` and `/ghostto` had working `switch` cases but were missing from `HandleUpdateAsync`'s per-instance `commands` allowlist, so neither command ever actually ran — the message was silently dropped before reaching the switch. `/clearcache` was still documented in `/help`; `/ghostto` was missing from `/help` too, now added right after `/ghost`.

## v3.5.0-beta4

> **Beta warning:** This release contains a substantial AutoHarvest rework and an Expeditions cache fix. It is still experimental and edge-case bugs may remain. If you need the known functional version, use **v3.4.9**.

### Fixed

#### AutoHarvest

- Reworked target discovery and fleet planning into a deterministic planning phase followed by a separate dispatch phase.
- Fixed `Collection was modified; enumeration operation may not execute` during harvest slot budgeting.
- Prevented the worker from mutating its target collection while deciding which harvest fleets to send.
- Enforced the harvest slot budget before planning and dispatching fleets.
- Prevented duplicate harvest targets and destinations already covered by an active harvest fleet.
- Reused the best available Recycler or Pathfinder origin instead of forcing each target to use the origin that discovered it.
- Reserved ships during planning so one cycle cannot schedule more ships than an origin actually has.
- Used the sending origin’s lifeform cargo bonus when calculating the required fleet size.
- Supported partial harvesting when no origin has enough ships to collect a complete debris field.
- Continued planning other targets when one target has no usable origin or fleet capacity.
- Improved next-cycle scheduling so the worker can continue using available slots instead of waiting unnecessarily for every harvest fleet to return.

#### Expeditions

- Fixed configured Origins being discarded when their cached `Ships` snapshot was empty.
- Refreshed an Origin live immediately before attempting to send from it, allowing fleets that returned while the worker was asleep to be used again.
- Kept the live refresh limited to the Origin being considered, avoiding a full ship refresh on every Origin during every cycle.
- Kept the round-robin and `MaxExpeditionsPerOrigin` planning logic intact while allowing genuinely empty Origins to be skipped for the rest of the cycle.

## v3.5.0-beta3

> **Beta warning:** This release contains further AutoFarm state-management and diagnostic changes. It is still experimental and edge-case bugs may remain. If you need the known functional version, use **v3.4.9**.

### Fixed

#### AutoFarm report handling

- Prevented the same non-actionable espionage report from being processed repeatedly when report deletion fails or OGame keeps the report visible.
- Added null-safe handling when a stored target has no previous report.
- Kept previously processed reports permanently excluded through their report ID.
- Improved handling of interrupted AutoFarm cycles so the worker does not restart from an invalid scan position.
- Persisted the scan cursor when AutoFarm stops because of slot exhaustion, unavailable probes, production constraints or another worker taking the last slot.
- Restored the persisted scan cursor when AutoFarm starts again.

### Added

#### AutoFarm diagnostic dashboard

- Added a read-only AutoFarm diagnostic page focused on explaining worker decisions.
- Added worker status, last activity, next execution and database availability.
- Added AutoFarm slot usage, available slots, probes observed and attacks observed.
- Added scan progress, current cursor, cached systems and last observed system.
- Added target decisions with detailed reasons, including:
  - `Cached empty`
  - `Cached no targets`
  - `Blacklisted until...`
  - `Report already processed`
  - `Attack pending`
  - `Attack sent`
  - `Blocked: ... required`
  - `No suitable origin`
  - `Attack dispatch failed`
- Added cached-system status, last scan date and next refresh date.
- Added recent AutoFarm errors and warnings.
- Added a collapsible recent-log view.
- Added `Copy logs` and `Copy errors` buttons for easier bug reports.
- Added automatic dashboard updates every five seconds without a full page refresh.
- Added the `/AutoFarm/Snapshot` JSON endpoint used by the live dashboard.

#### AutoFarm attack history

- Added the real origin coordinate to newly recorded attack history.
- Added the mission type to newly recorded attack history.
- Kept the history limited to fleets successfully dispatched and recorded by AutoFarm.

### To be determined

- Scan resumption after an abrupt TBot shutdown remains to be monitored in wider use.
- Every slot and probe interruption path remains to be monitored in wider use.
- Dashboard behavior with multiple active instances and continuous log rotation remains to be monitored.
- Historical attack records created before this version cannot recover their original origin; they will display `Unknown origin`.
- Further user testing is required before considering the AutoFarm rework stable.

## v3.5.0-beta2

> **Beta warning:** This release contains a substantial rework of the mine, research, Lifeforms and resource-planning workers. It has been tested with automated tests and live OGame sessions, but regressions or edge-case bugs may still remain.
>
> If you need the known functional stable version, use **v3.4.9**. It remains functional and is the recommended fallback while this beta is being validated.

### Brain planning rework

- Added a centralized account planner for AutoMine, AutoResearch, LifeformsAutoMine and LifeformsAutoResearch.
- Prioritized urgent infrastructure and energy work before ordinary mines, then ranked equivalent candidates by their calculated return or cost.
- Chained each celestial worker's first execution in the planned order, preventing concurrent workers from racing on shared resources while keeping randomized gaps.
- Reused the freshly returned celestial snapshot after every update, including lifeform buildings, lifeform research, facilities, buildings, resources, production and bonuses.
- Reset per-planet lifeform limits and applied the real lifeform cost reductions when comparing construction candidates.
- Added defensive planning guards for incomplete Fast snapshots so a missing optional payload cannot crash AutoMine.
- Fixed the AutoResearch plasma prerequisite check using a logical operator.
- Reworked multiple-origin resource planning to reserve resources and cargo capacity before sending fleets, merge demands for the same destination and reject incomplete batches instead of sending unusable partial transports.
- Fixed multi-origin cargo calculation to use the bonuses of the actual sending origin and stopped the planner from mutating destination snapshots.
- Added regression tests for deterministic construction ordering, resource reservation, multi-origin splitting, incomplete transport batches and sub-threshold allocation rollback.

#### Before vs What to expect now

| Situation | Before | What to expect now |
| --- | --- | --- |
| P1 has a Terraformer candidate while P2 has a profitable Crystal Mine | Each celestial worker could start independently, so the effective order depended on timing and semaphore acquisition. | P1 is selected first because the Terraformer has account-level priority; P2 follows after P1's first action. |
| A priority building competes with a profitable mine | The mine return could determine the order even when infrastructure or energy was the real bottleneck. | Terraformer, energy, storage/crawler and infrastructure needs are considered before ordinary mine ROI. |
| Mine, research and Lifeforms workers run in the same cycle | Workers could read stale data from the previous update or race while using shared resource state. | Each update is based on the latest returned snapshot, and celestial workers are chained so one first action completes before the next begins. |
| Lifeform limits are evaluated across planets | Limits calculated for one planet could leak into the next planet's decision. | Every planet gets a fresh set of lifeform limits and its own bonuses/cost reductions. |
| A Fast planet response lacks optional planning data | AutoMine could throw a null-reference exception while deciding whether to build crawlers or the next building. | The planet is skipped for that planning branch until the required data exists; the worker continues safely. |
| One destination needs 300k resources and two origins can provide 150k each | The same resources could be considered more than once, or a partial fleet could be sent even though the construction still could not start. | The planner reserves 150k from each origin and creates two complete planned shipments. |
| A target needs 100k metal plus 100k crystal, but an origin has only 100k metal | A partial allocation could be sent even though the construction still could not start. | The incomplete allocation is rejected; no known-incomplete batch is sent. |
| A source contributes less than the configured minimum shipment size | A sub-threshold partial allocation could consume simulated capacity and make the rest of the plan incorrect. | The partial allocation is rolled back and the planner tries another valid source or sends nothing. |
| Origin A has a +20% lifeform cargo bonus while Origin B has +0% | Cargo requirements could be calculated with the destination or current celestial's bonus instead of the real sender's bonus. | Each fleet uses the cargo bonus of its actual origin, so A and B are evaluated independently. |

### Artifact inventory

- Added the ogamed v13 artifact inventory endpoint and exposed collected artifacts and capacity to TBot.
- Validated the endpoint against a live Xanthippe account (`272 / 3600` returned successfully).

### AutoFarm report integrity and activity view

- Prevented AutoFarm from processing an espionage report after its report ID has already been used for an attack.
- Kept targets in `AttackSent` while an attack fleet is still in progress, including attacks sent from another configured origin.
- Persisted consumed report IDs and an idempotent attack history in the existing AutoFarm SQLite database.
- Added a read-only English AutoFarm page showing current reports, pending attacks, recent dispatches and the cached system count.

#### Before vs What to expect now

| Situation | Before | What to expect now |
| --- | --- | --- |
| OGame keeps an old espionage report after a delete request fails | The report could be read again in a later cycle and become attackable again. | The report ID is persisted as consumed and is skipped permanently for AutoFarm processing. |
| An attack is still travelling or returning when the next AutoFarm cycle starts | The target could be reset too early and compete with the old report again. | The target stays in `AttackSent` until no matching attack fleet remains. |
| TBot is restarted after an attack | The in-memory target state was not enough to prove that a report had already been used. | The consumed report ledger and attack history are reloaded from SQLite. |
| You need to understand what AutoFarm has done | The information was spread across logs and raw SQLite rows. | The WebUI has a simple read-only AutoFarm page with reports, statuses, coordinates and attack history. |

## v3.4.9

### AutoDiscovery

- Fixed the v13 availability check to use the supported planet-scoped ogamed endpoint.
- Removed the obsolete account-level endpoint so future callers cannot reintroduce the same failure.
- Confirmed with a live Xanthippe account test that AutoDiscovery queries the system view and sends a discovery fleet successfully.

## v3.4.8

### AutoFarm

- Replaced the six-hour JSON empty-system cache with a persistent SQLite state store.
- Added configurable `DaysToKeepOldSystemData` (default: 7) and `EmptySystemCooldownDays` (default: 30).
- Only systems with no planets or only vacation-mode planets receive the long empty-system cooldown.
- Systems with incomplete or failed responses are never cached as empty.
- Persisted viewed systems and farm targets across restarts, while reusing fresh cached system data.
- Counted espionage and attack fleets together against AutoFarm's `MaxSlots` budget.
- Stopped failed fleet submissions from invalidating targets and allowed the worker to continue using remaining slots.
- Continued scanning and scheduling eligible targets instead of sleeping until the longest attack returns.
- Preserved manual and mixed fleets from AutoFarm ownership and fixed circular range progression.

### AutoDiscovery

- Used the system-view discovery availability instead of probing every planet position blindly.
- Persisted a cursor per origin and advanced it after blacklisted, rejected, or failed positions, including the last position of a system.
- Kept account-wide discovery-slot accounting and stopped when no eligible discovery slot remains.

### Release

- Published as a patch release because v3.4.7 is already public.
- Release packages contain clean default settings and the OGame v13-compatible `ogamed` binary.

## v3.4.7

### OGame v13

- Updated the bundled `ogamed` submodule to `ronnie32/ogame.mod` v13-fix.4.
- Fixed expedition fleet composition and origin handling for OGame v13.
- Fixed AutoDiscovery cursor advancement after blacklisted or rejected positions.
- Fixed AutoDiscovery fleet and discovery-slot accounting.

### AutoFarm

- Added persistent cooldowns for systems confirmed to have no eligible targets.
- Avoided refreshing every origin's ship data on every scan cycle.
- Deduplicated configured farm origins and reused the cached fleet state.
- Kept incomplete galaxy responses out of the empty-system cache.
- Continued scanning when an individual system request fails.
- Preserved targets even when another attack to the same target is already in progress.

### Validation

- TBot solution builds successfully with .NET 9.
- TBot unit tests pass.
- ogame bridge tests pass.
- AutoFarm was exercised against a real OGame v13 account: the first empty-system scan created a persistent cache, and the next cycle skipped that system without rescanning or sending a fleet.

## v3.4.7 (Outgrow1827 fork details)

More detailed record of what this fork itself changed for the v3.4.7 release, ahead of and independent from `ronnie32`'s own v3.4.7 entry above.

### Fixed
- **Log-privacy leaks** — `TelegramMessenger.AddTbotInstance`/`RemoveTBotInstance` had their own unguarded player/server name interpolation bypassing `LogPrivacy`, same as `ExpeditionsWorker`'s `[EXP DEBUG]` lines (now routed through `Coordinate.ToString()`, which already masks). `GetCelestials()`'s `AddRange` calls null-guarded — was throwing on every cycle while logged out instead of logging one meaningful warning.
- **`AutoDiscovery` cursor stuck at position 15 when blacklisted** — `resumeNextPos` was only advanced on the successful-send path; the blacklisted-position `continue` left it unchanged, so a blacklisted position 15 made the cursor retry the same position forever instead of moving on.
- **Forced HTTPS redirect breaking the HTTP-only local WebUI** — `UseHttpsRedirection()`/`UseHsts()` were 307-redirecting every visit of a WebUI that's only ever served over plain HTTP, to a scheme nothing listens on.
- **`AutoDefence` production-based calculation restored** (lost in the 3.4.6 rebase) — port of Vesselin Bontchev's Optimal Defense calculator, gated by `Brain.AutoDefence.UseProductionBasedCalculation`. Also restores the `Facilities` fetch `CalcProductionTime` needs (missing = crash) and one-build-order-per-cycle behavior.
- **Self-contained single-file publish config restored**; AutoFarm poll spam fixed; `SlotPriorityLevel.Colonize` renamed back to `AutoColonize`.
- **Log/CSV files writing to exe root instead of `log/` folder** — root cause: `LoggerService<T>` is an open-generic singleton, so static/instance fields declared inside it (`_logPath`, `syncObject`, `_telegramLevelSwitch`, `_telegramAdded`) weren't shared the way they looked like they should be; `Program.cs`'s `logPath` now uses `AppContext.BaseDirectory` instead of the fragile `Directory.GetCurrentDirectory()`, matching the pattern already used for `settingsPath`.

### Added
- **`DefenderWorker` counter-espionage** — `NotifySpyWatch` sends a Telegram alert when someone spies us; `SpyBackAtOrigin` counter-spies the attacker's origin plus every other coordinate recorded for that player (`PlayersDatabase`), each cooldown-limited. Needed `InstanceSettingsPath` made public on `ITBotMain`/`TBotMain` to load the per-instance players DB, and `Coordinate.ToRawString()`/`TryParse()` for privacy-safe persistence.
- **AutoFarm combat-simulation target vetting and defense-probing rework** — new `TryGetAcceptableCombatFleet`/`EstimateDebrisField`/`GetAcceptableFleetLossPercentage` reject farm targets whose predicted loss ratio or loot/risk ratio is unacceptable (`AcceptableFleetLossPercentage`/`MinLootToRiskRatio`). Also reworks the defense-probing flow (send 1 probe as an attack to detect otherwise-undetectable defenses) into a tracked, cached `DefenseProbing` state.
- **Crash self-relaunch** (`TryRelaunchSelfAfterCrash`), replacing the removed `TBot.Watchdog.exe` process — `AppDomain.UnhandledException`/`TaskScheduler.UnobservedTaskException` handlers log the crash, kill the orphaned `ogamed.exe` child, and relaunch a fresh instance of the same `TBot.exe` with the same args, capped at 5 restarts per 10 minutes to avoid a crash loop. New `--no-crash-restart` flag disables it. Runs entirely in-process, no separate executable involved.
- **`AutoColonize` empty-system targeting, exclude filters, and galaxy-scan cache** — new per-target `TargetEmptySystems`/`EmptySystemsBuffer`/`ExcludeSystems` fields, a top-level `AutoColonize.Exclude` global filter, retry+backoff on `GetGalaxyInfo`, and an in-memory 1h galaxy-scan cache so the same systems aren't re-scanned every cycle.
- **`BrainTransportCoordinator` lock-wait bound** — `ResourceDecisionLock` previously had no timeout, so a stuck network call inside one Brain worker's locked section could block the other 3 indefinitely (matches an observed console freeze). Also: new `BrainTransportCoordinator` shares `Brain.Transports.MaxSlots` across the 4 active Brain items instead of each reading it as its own full budget, and serializes their `Execute()` via a semaphore to stop concurrent double-spend of the same origin celestial's resources; new opt-in `Brain.Transports.StockpileForRoundTrip` sizes a transport to cover every construction that would sequentially run during the fleet's round trip; `AutoFleetJumpGate` pairing fix.
- **New settings**: `ManualModeTimeout`, `Watchdog`, config keys for AutoDefence/AutoFarm/AutoColonize/Defender (`SpyWatch` section, `SpyAttacker.CooldownMinutes`/`MaxKnownCoordinates`, etc. — the repo template was missing several keys the code already read).

### Infrastructure
- **Ported from `net9.0` to `net10.0`** — `TargetFramework` updated across all 4 projects (TBot, TBot.Common, TBot.Ogame.Infrastructure, TBot.WebUI). Removed our own `Extensions.Shuffle<T>` (`OrderBy(rnd.Next())`) — .NET 10 added a native `Enumerable.Shuffle` to LINQ with the same purpose, which made every call site ambiguous (`CS0121`); all callers now use the native, unbiased Fisher-Yates implementation.
- **Build documentation** for Windows and Linux — proper step-by-step for both OSes: installing the .NET 10 SDK (`winget` on Windows, `apt` on Linux), and building/placing `ogamed.exe` first (this fork's daemon must be built from the `ogame` repo's own source, not downloaded from upstream's release page — was previously undocumented, and the old text incorrectly said to grab it from an official release). Both build commands verified end-to-end, including the Linux-specific path.
