# Config reference (`instance_settings.json`)

Every entry of the template with a short description. Values shown in the template are examples, not recommendations.
Order inside a block generally follows: `Active`, `Origin`/`Target`, content groups, then `CheckIntervalMin/Max`
(minutes between two runs of a worker, unless noted otherwise).

Coordinates everywhere are objects `{ "Galaxy", "System", "Position", "Type": "Planet"|"Moon" }`.

Conventions of the template:
- Workers vary in their default `Active` state in the template; check each one before enabling your instance.
- All building/research caps (`Max…`) should be set to your own targets before enabling a worker; `0` generally
  means "do not build/research this".
- `CheckIntervalMin`/`CheckIntervalMax` are in **minutes** for every worker. The waits between two fleets of the same round (`MinWaitNextFleet`, `MaxWaitNextFleet`, `MinWaitNextRound`, `MaxWaitNextRound`) are in seconds.
- Passwords/tokens live directly in `Credentials`/`General` - this file documents the template shape, not where to
  keep real secrets; never paste real tokens into chats or screenshots.

Contents: [Credentials](#credentials) · [General](#general) · [Watchdog](#watchdog) · [SleepMode](#sleepmode) ·
[Defender](#defender) · [Brain](#brain) · [AutoFarm](#autofarm) · [AutoHarvest](#autoharvest) ·
[Expeditions](#expeditions) · [AutoColonize](#autocolonize) · [AutoDiscovery](#autodiscovery)

---

## Credentials

| Field | Meaning |
|---|---|
| `Universe` | Universe name exactly as it appears in `serverData.xml`/the lobby (e.g. `Singularity`). |
| `Email`, `Password` | Gameforge login. |
| `Language` | Server language code (e.g. `en`, `us`, `br`) - must match the server's actual domain suffix. |
| `LobbyPioneers` | `true` if the account is in the Pioneers lobby. |
| `BasicAuth.Username/Password` | Only for servers/proxies that require HTTP basic auth. Usually empty. |
| `DeviceConf.*` | Browser fingerprint sent at login (device name, system, browser, user agent, memory, CPU threads, colour depth, screen size, timezone, language). Keep it consistent; don't change it often. |

## General

| Field | Meaning |
|---|---|
| `Host`, `Port` | Address of the local `ogamed` connector the bot talks to. |
| `ManualModeTimeout` | Seconds the "ManualMode" screen stays locked/idle before the bot resumes (see the hidden hover button on the WebUI). Also the wait before logging out when the account is in vacation mode. |
| `HttpClientTimeoutSeconds` | Timeout for every `ogamed` HTTP call. Separate from `ManualModeTimeout`. |
| `Proxy.Enabled` | Route traffic through a proxy. |
| `Proxy.Address`, `Type`, `Username`, `Password` | Proxy address, type (e.g. `socks5`) and login. |
| `Proxy.LoginOnly` | `true` = proxy is used only for the login, not for game requests. |
| `CaptchaAPIKey` | API key of the captcha-solving service (optional; the bot also has a built-in solver for known OGame captcha images). |
| `SlotsToLeaveFree` | Fleet slots no worker may use, kept free for you. The single value for every worker, AutoFarm and AutoDiscovery included. |
| `SlotPriorityLevel.*` | Who gets free slots first when workers compete for them. Lower number = served first. Keys: `Brain`, `Expeditions`, `AutoFarm`, `AutoColonize`, `AutoDiscovery`, `AutoHarvest`. |
| `LoginPause.Active` | After repeated login failures, pause further login attempts so the account is not hammered (the pause starts at 15 minutes and grows up to 120 minutes). On when the key is absent. See the `/loginpause` and `/state` Telegram commands. |
| `AnonymizeLogs` | On when the key is absent. Besides the normal log, Warning and Error lines are also written to a `debug` folder next to the `log` folder with account data such as the player name masked, so that copy is safe to post when asking for help. The normal log is never changed. `false` turns the masked copy off. |

## Watchdog

Detects a worker stuck indefinitely on the same task and restarts the instance.

| Field | Meaning |
|---|---|
| `Active` | Switch. |
| `MaxStuckMinutes` | How long a worker may stay on the exact same status line before it's considered stuck. |
| `CheckIntervalMin/Max` | Minutes between checks. |

## SleepMode

Fixed daily sleep window: most workers stop while asleep (unless they opt out, e.g. `Expeditions.IgnoreSleep`).

| Field | Meaning |
|---|---|
| `Active` | Switch. |
| `GoToSleep`, `WakeUp` | Server-time clock times, e.g. `"23:15"`, `"07:05"`. |
| `PreventIfThereAreFleets` | Delay going to sleep while a fleet would return mid-sleep. |
| `LogoutOnSleep` | Log out of `ogamed` entirely while asleep instead of just idling. |
| `TelegramMessenger.Active` | Message on sleep/wake-up. |
| `AutoFleetSave.Active` | Fleetsave all ships when going to sleep. |
| `AutoFleetSave.OnlyMoons` | Only save fleets stationed on moons. |
| `AutoFleetSave.DeutToLeave` | Deuterium left behind when saving (the rest is available as fuel/cargo). Used only when `Brain.Transports.LeaveDeut` is absent. |
| `AutoFleetSave.Recall` | Recall the saving fleet so it's back by wake-up. |
| `AutoFleetSave.DefaultMission` | Mission used for the save (tries `Harvest` → `Deploy` → `Colonize` → `Spy` → `Transport` as fallbacks if the preferred one finds no destination). |

## Defender

Detects incoming attacks and reacts.

| Field | Meaning |
|---|---|
| `Active` | Switch. |
| `CheckIntervalMin/Max` | Minutes between checks. |
| `IgnoreProbes` | Don't react to spy probes. |
| `DefendFromMissiles` | React to missile attacks too. |
| `IgnoreWeakAttack`, `WeakAttackRatio` | Ignore attackers whose fleet points are below your own divided by this ratio. |
| `IgnoreAttackIfIHave.Active/MinResourcesToSave/MinFleetToSave` | Skip reacting if the target celestial doesn't hold at least this much resources/fleet value (nothing worth saving). |
| `RandomActivity` | Simulate activity on random pages to look less bot-like. |
| `Home` | Your home celestial, used as a fallback reference coordinate. |
| `Autofleet.Active` | Fleetsave the attacked celestial automatically. |
| `Autofleet.DelayFleetSaveIfImpactOccurLaterThanNextCheck` | Don't fleetsave immediately if the next scheduled check would already catch the impact in time. |
| `Autofleet.MaxDelayMinutes` | Upper bound on that delay. |
| `Autofleet.TelegramMessenger.Active` | Message when an auto-fleetsave happens. |
| `UseCurrentCelestial` | Off when absent. `true` skips the routine celestial switching (fake activity, fleet refresh and celestial checks), so the Defender keeps working on the planet it is on. |
| `AutoFleetJumpGate.Active` | Jump the fleet through a jumpgate to a safer moon instead of (or in addition to) fleetsaving. |
| `AutoFleetJumpGate.Target` | Destination moon of the jump. |
| `AutoFleetJumpGate.MinimumAmountOfShipsToBeLeftOnMoon.*` | Ships per type that must stay behind on the origin moon. |
| `AutoFleetJumpGate.MinimumAmountOfShipPointsToTeleport` | Only jump if at least this many fleet points would go through. |
| `WhiteList` | Player IDs that are never treated as attackers. |
| `SpyAttacker.Active/Probes` | Spy the attacker back with this many probes. |
| `SpyAttacker.SpyAllKnownCoordinates/CooldownMinutes/MaxKnownCoordinates` | Also spy the attacker's other known planets; cooldown between re-spies; cap on how many coordinates to track. |
| `SpyWatch.Active/CooldownMinutes` | Periodically re-spy players who have spied you, independent of an actual attack. |
| `MessageAttacker.Active/Messages` | Send one of these messages to the attacker. |
| `TelegramMessenger.Active` | Attack alert via Telegram. |
| `Alarm.Active` | Play an alarm sound while an attack is coming. The sound repeats for up to `Alarm.MaxSeconds` at a time. If the attack is still there and not muted at the next Defender check, it starts again. Mute it for the current attack with the `/silence` Telegram command or by clicking the attack icon in the game page that `ogamed` serves (the icon only reacts while an attack is shown). A mute holds until that fleet lands or returns, so a new attack fleet sounds again even if the others were muted. |
| `Alarm.MaxSeconds` | Seconds the alarm sound keeps repeating each time it starts (300 when absent; a value below 1 also uses 300). The unit is seconds, unlike `CheckIntervalMin/Max`. |
| `Alarm.SoundFile` | Sound file to play, relative to the folder of `TBot.exe` or a full path. The template uses `alarm.mp3`, which ships next to `TBot.exe`. Empty = the built-in beep. If the file is not found, the beep is used and a warning is logged. Windows plays it with PowerShell (any format Windows Media Player reads, such as mp3 or wav), macOS with `afplay`, Linux with `mpg123` or `ffplay`. |

## Brain

Automation of building, research and resource transport. `Brain.Active` is the master switch; each sub-worker below
has its own `Active` too.

### Brain.LithiumConversion

Orion Lithium conversion, read from Brain.LithiumConversion in instance_settings.json. The worker calls POST /bot/orion/lithium/start per planet through ogamed; Active starts/stops conversion, Planet[*] lists one entry per coordinate with Resource and Workload, and CheckIntervalMin/Max sets the minutes between checks.

| Field | Meaning |
|---|---|
| Active | Switch. Starts/stops Lithium conversion on the configured planets through the Orion panel, one call per planet. |
| Planet[*].Galaxy, Planet[*].System, Planet[*].Position | Planet coordinates where Lithium conversion runs. |
| Planet[*].Resource | Resource the planet's Lithium is converted into: metal, crystal, deuterium or ood. |
| Planet[*].Workload | Percentage of the planet's Lithium production to convert (0-100). |
| CheckIntervalMin/Max | Minutes between conversion checks (30 and 60 when missing). |


### Brain.Transports

Shared settings for the multi-origin transport planner used by AutoMine, AutoResearch, LifeformAutoMine and
LifeformAutoResearch when they need resources shipped in to build/research something.

| Field | Meaning |
|---|---|
| `Active` | Allow these 4 Brain workers to request transports at all. |
| `CargoType` | Preferred cargo ship type. The actual capacity check combines whatever cargo-capable ships (LargeCargo/SmallCargo/Pathfinder) are physically present at the origin, so a configured type that's locally scarce doesn't force an unnecessary multi-origin split. |
| `LeaveDeut.OnPlanets`, `LeaveDeut.OnMoons` | Deuterium left behind on a planet / on a moon. When this block exists it applies to AutoMine, AutoResearch, LifeformAutoMine, LifeformAutoResearch, AutoCargo and AutoDefence, to the fleetsave and to AutoRepatriate, and it replaces the older lines `DeutToLeaveOnMoons`, `SleepMode.AutoFleetSave.DeutToLeave` and `Brain.AutoRepatriate.LeaveDeut`. The `/leavedeut` Telegram command shows the values in use. |
| `DeutToLeaveOnMoons` | Older line: deuterium reserve kept on a moon origin. Used only when `LeaveDeut` is absent. The fleet's own fuel cost is checked against this reserve too (not just the shipped payload). |
| `RoundResources`, `RoundTo` | Round the shipped amount to this increment, so fleets aren't sent for tiny leftover differences. |
| `SendToTheMoonIfPossible` | Deliver to the moon instead of the planet when a moon exists at the destination position. |
| `Origin` | Default origin celestial used by the single-origin shortcut below. |
| `MaxSlots` | Slot budget for transports, shared evenly across however many of AutoMine/AutoResearch/LifeformAutoMine/LifeformAutoResearch are currently active. |
| `CheckMoonOrPlanetFirst` | Before falling back to `MultipleOrigins`, try sending everything from a single nearby origin (moon-or-planet pair) first. |
| `DoMultipleTransportIsNotEnoughShipButSamePosition` | If the single origin doesn't have enough ships for the full amount, send a partial transport from it anyway instead of giving up. |
| `StockpileForRoundTrip` | Size the requested transport to cover several upcoming levels' worth of cost (as many as fit within the fleet's round-trip time), not just the next one. |
| `MultipleOrigins.Active` | Collect the missing resources from several celestials at once when a single origin can't cover it. |
| `MultipleOrigins.OnlyFromMoons` | Restrict multi-origin collection to moons only. |
| `MultipleOrigins.MinimumResourcesToSend` | Skip an origin that would only contribute less than this amount. |
| `MultipleOrigins.PriorityToProximityOverQuantity` | Pick origins by distance first (vs. by how much they can contribute first). The planner caps the plan to the real slot budget and falls back to a quantity-first ordering if proximity-first can't fit. |
| `MultipleOrigins.Exclude` | Celestials never used as a multi-origin source. |

### Brain.AutoMine

Builds mines, storage, energy buildings and facilities, uniformly across all owned planets (one shared set of caps,
unlike a per-planet override system).

| Field | Meaning |
|---|---|
| `Active` | Switch. |
| `Transports.Active` | Allow this worker to request a transport for missing resources. |
| `Max…` | Caps applied to every planet: `MaxMetalMine`, `MaxCrystalMine`, `MaxDeuteriumSynthetizer`, `MaxSolarPlant`, `MaxFusionReactor`, `MaxMetalStorage`, `MaxCrystalStorage`, `MaxDeuteriumTank`, `MaxRoboticsFactory`, `MaxShipyard`, `MaxResearchLab`, `MaxMissileSilo`, `MaxNaniteFactory`, `MaxTerraformer`, `MaxSpaceDock`, `MaxLunarBase`, `MaxLunarShipyard`, `MaxLunarRoboticsFactory`, `MaxSensorPhalanx`, `MaxJumpGate`. `0` = don't build. |
| `RandomOrder` | Process planets in random order. |
| `OptimizeForStart` | Use the early-game build order (robotics/shipyard first). |
| `PrioritizeRobotsAndNanites` | Build robotics and nanite factories ahead of other queued items. |
| `BuildDepositIfFull` | Build storage upgrades when a resource type is full. |
| `BuildSolarSatellites` | Build solar satellites when energy production is short. |
| `BuildCrawlers` | Build crawlers (Collector class, when eligible). |
| `DepositHours` | Target: storage should hold this many hours of current production. |
| `MaxDaysOfInvestmentReturn` | Skip a build whose calculated payback time exceeds this many days. |
| `DeutToLeaveOnMoons` | Same reserve as `Brain.Transports.DeutToLeaveOnMoons`, applied when this worker is the one requesting the transport. |
| `Exclude` | Celestials never touched by this worker. |
| `CheckIntervalMin/Max` | Minutes between runs. |

### Brain.LifeformAutoMine

Builds lifeform buildings, gated by crystal mine level and a per-building-slot cap (not a template-driven target
table).

| Field | Meaning |
|---|---|
| `Active`, `Transports.Active` | Switch; allow transports. |
| `StartFromCrystalMineLvl` | Don't start lifeform construction on a planet until its crystal mine reaches this level. |
| `MaxBasePopulationBuilding`, `MaxBaseFoodBuilding`, `MaxBaseTechBuilding` | Caps for the first three lifeform building slots. |
| `MaxT2Building`, `MaxT3Building`, `MaxBuilding6`…`MaxBuilding12` | Caps for the remaining lifeform building slots. |
| `PreventIfMoreExpensiveThanNextMine` | Skip a lifeform building if it currently costs more than the next regular mine upgrade would. |
| `Exclude` | Celestials never touched. |
| `CheckIntervalMin/Max` | Minutes between runs. |

### Brain.LifeformAutoResearch

| Field | Meaning |
|---|---|
| `Active`, `Transports.Active` | Switch; allow transports. |
| `MaxResearchLevel` | Default cap applied to every lifeform tech not individually listed below. |
| `MaxTechs11` … `MaxTechs36` | Per-tech level caps (first digit = race slot group, second = tech position within it). TBot researches only the techs you selected in the game, even at level 0; techs you did not select are never touched, so no level has to be raised by hand first. |
| `Exclude` | Celestials never touched. |
| `CheckIntervalMin/Max` | Minutes between runs. |

### Brain.AutoResearch

| Field | Meaning |
|---|---|
| `Active`, `Transports.Active` | Switch; allow transports for missing resources. |
| `Max…` | Research caps: `MaxEnergyTechnology`, `MaxLaserTechnology`, `MaxIonTechnology`, `MaxHyperspaceTechnology`, `MaxPlasmaTechnology`, `MaxCombustionDrive`, `MaxImpulseDrive`, `MaxHyperspaceDrive`, `MaxEspionageTechnology`, `MaxComputerTechnology`, `MaxAstrophysics`, `MaxIntergalacticResearchNetwork`, `MaxWeaponsTechnology`, `MaxShieldingTechnology`, `MaxArmourTechnology`. `0` = don't research. |
| `Target` | Planet the research is queued on (normally the one with the best lab). |
| `OptimizeForStart` | Early-game research order. |
| `EnsureExpoSlots` | Prioritize whatever tech (Astrophysics/Computer Technology) unlocks the next expedition slot. |
| `PrioritizeAstrophysics`, `PrioritizePlasmaTechnology`, `PrioritizeEnergyTechnology`, `PrioritizeIntergalacticResearchNetwork` | Research each of these ahead of the rest of the queue when eligible. |
| `ForceResearchWhateverTheLabLevel` | Research even when the lab level would normally make it a wasteful pick. |
| `CheckIntervalMin/Max` | Minutes between runs. |

### Brain.AutoCargo

Builds cargo ships to keep a target fleet size (or cover current resources on hand).

| Field | Meaning |
|---|---|
| `Active` | Switch. |
| `CargoType` | Ship type to build. |
| `MaxCargosToBuild` | Cap on how many to queue in one go. |
| `MaxCargosToKeep` | Target total count to maintain (built + away on missions). |
| `MaxConstructionMinutes` | Cap one build order so it does not take longer than this many minutes (120 when absent; `0` = no cap). |
| `LimitToCapacity` | Only build enough ships to carry whatever resources are currently on hand, instead of always aiming for `MaxCargosToKeep`. |
| `ExcludeMoons` | Skip moons. |
| `RandomOrder` | Process celestials in random order. |
| `SkipIfIncomingTransport` | Skip a celestial that already has an incoming transport. |
| `Exclude` | Celestials never touched. |
| `CheckIntervalMin/Max` | Minutes between runs. |

### Brain.AutoDefence

| Field | Meaning |
|---|---|
| `Active` | Switch. |
| `ExcludeMoons` | Skip moons. |
| `RandomOrder` | Process celestials in random order. |
| `UseProductionBasedCalculation` | Instead of building straight to `DefenceToReach`, compute a dynamic target from current production/stock/fleet value at risk (Bontchev-style formula) for RocketLauncher/LightLaser/HeavyLaser/GaussCannon/PlasmaTurret; `DefenceToReach` still masks/caps those types and fully governs IonCannon, the shield domes and the missile types either way. |
| `ProductionCoverageHours` | Hours of production the dynamic calculation should be able to absorb. |
| `MaxConstructionMinutes` | Cap the build order size so a single defence queue doesn't take longer than this. |
| `DefenceToReach.*` | Target count per defence type (`RocketLauncher`, `LightLaser`, `HeavyLaser`, `GaussCannon`, `IonCannon`, `PlasmaTurret`); shield domes are `true`/`false`; `AntiBallisticMissiles`/`InterplanetaryMissiles` are manual-only counts. `0` on a type = don't build it, even with the dynamic calculation active. |
| `Exclude` | Celestials never touched. |
| `CheckIntervalMin/Max` | Minutes between runs. |

### Brain.AutoRepatriate

Sends resources from your other celestials to one or more targets.

| Field | Meaning |
|---|---|
| `Active` | Switch. |
| `ExcludeMoons` | Skip moons as a source. |
| `MinimumResources` | Only send if at least this much can be sent from a given celestial. |
| `LeaveDeut.OnlyOnMoons` | Apply the deuterium reserve below only to moon sources. Used only when `Brain.Transports.LeaveDeut` is absent. |
| `LeaveDeut.DeutToLeave` | Deuterium reserve kept behind; the fleet's own fuel cost is checked against this reserve too, not just the shipped amount. Used only when `Brain.Transports.LeaveDeut` is absent. |
| `Target` | Destination celestial(s) for the resources. |
| `TargetAssociateMoon` | Deliver to the moon at the same position as the source instead of the configured `Target`. |
| `CargoType` | Ship type used. |
| `RandomOrder` | Process celestials in random order. |
| `SkipIfIncomingTransport` | Skip a celestial that already has an incoming transport. |
| `Exclude` | Celestials never used as a source. |
| `CheckIntervalMin/Max` | Minutes between runs. |

### Brain.BuyOfferOfTheDay

| Field | Meaning |
|---|---|
| `Active` | Buy the daily merchant offer automatically. Also attempted once before an instance aborts due to the account being in vacation mode, since this is one of the few actions the game still allows then. |
| `CheckIntervalMin/Max` | Minutes between checks. |

## AutoFarm

Spies inactive players and attacks the profitable ones.

| Field | Meaning |
|---|---|
| `Active` | Switch. |
| `CargoDiagnostics.Active` | Off when absent. Writes one `CargoDiagnostic` line to the log at each cargo step (origin choice, final cargo count, dispatch). Nothing is written when off. |
| `CargoDiagnostics.BlockFleetDispatch` | Off when absent. While `CargoDiagnostics.Active` is on, this stops AutoFarm fleets from being sent, so the trace can be read without sending ships. Ship and probe purchases are not affected. Turn it off to attack again. |
| `ExcludeMoons` | Skip moons as targets. |
| `AcceptableFleetLossPercentage` | Maximum simulated combat-fleet loss accepted to still attack a defended target (`0` = only attack undefended targets). |
| `MinLootToRiskRatio` | Minimum ratio of expected loot to simulated losses to still consider a defended target worth attacking. |
| `ScanOnly` | Spy and catalogue targets without ever attacking: no attack fleet and no defense probe is sent (useful to build up data first). Takes precedence over `FastFarmMode`. |
| `StopAfterFullScan` | Stop the worker after one complete pass over `ScanRange`. The last cycle still waits for its probes and attacks before stopping. |
| `FastFarmMode` | Use the persisted system-scan cache instead of a live galaxy scan. The cache never expires by age (the removed `FastFarmMaxCacheAgeDays` no longer has any effect). |
| `ProbeAttackForDefenseCheck` | Only after three espionage attempts (the configured `NumProbes`, then two larger counts) still show no fleet or defenses, send a single probe as an attack. If it comes back, nothing armed was there and the attack goes out; if it is destroyed, the target is blacklisted. Targets are never attacked on a cached estimate unless a report confirmed they have no defenses. |
| `Ships.*` | Which ship types are allowed to be used as part of the attacking fleet (combat ships for the escort/overrun, when defended). |
| `ScanRange` | Galaxy/system ranges scanned for targets. |
| `MinimumResources` (with `MaxSlots`) | The scan stops by itself once the targets that reach `MinimumResources`, plus the probes still out for their reports, fill the attack slots the next attack round can use (`MaxSlots` minus the attacks already out). The attack round then runs and the scan goes on at the next `CheckIntervalMin/Max`. |
| `Exclude` | Coordinates never touched. |
| `KeepReportFor` | Minutes an espionage report is still considered usable for farming decisions. |
| `NumProbes` | Probes sent on the first spy mission of a target. If the report comes back without fleet or defenses, the next tries send more, chosen from the game rule that a level difference d between your espionage technology and the target's needs d x d + 3 probes: the second try covers three more levels and the third one more again. With 10 probes that is 28 and then 39; with 52 it is 103 and then 124. A target that still fails is dropped as not suitable. |
| `Origin` | Celestials fleets are launched from. |
| `CargoType` | Preferred cargo ship type; the actual dispatch combines whatever cargo-capable ships (LargeCargo/SmallCargo/Pathfinder) are present at the origin. |
| `FleetSpeed` | Speed in percent (10-100) used for attack fleets. |
| `MinCargosToKeep` | Cargo ships always left behind, never sent. |
| `MinCargosToSend` | Minimum cargo ships required before an attack is sent at all. |
| `CargoSurplusPercentage` | Extra cargo capacity added on top of the calculated loot estimate, as a safety margin. |
| `BuildCargos`, `BuildProbes` | Build missing cargo ships / probes automatically when short. |
| `MinimumResources` | Minimum loot estimate a target must offer to be attacked. It is checked per target (there is no wait for a total) and is shared by AutoFarm and FastFarm. |
| `MinimumPlayerRank` | Despite its name, this is a ceiling on the rank NUMBER: a player whose rank number is greater than this value (a worse position in the highscore) is skipped, and only players ranked this value or better are farmed. `0` or absent = no filter. A moon uses the rank of its planet; when the scan has no player data, the cached name and the highscore are used. |
| `MaxFlightTime`, `MaxWaitTime` | Maximum one-way flight time accepted; maximum time willing to wait for a slot/probe before giving up on a target. |
| `MinLootFuelRatio` | Minimum ratio of expected loot to the attack's fuel cost. |
| `PreferedResource` | `Metal`, `Crystal`, `Deuterium` or empty; used as a legacy sort order when `UseWeightedScore` is off. |
| `UseWeightedScore`, `MetalWeight`, `CrystalWeight`, `DeuteriumWeight` | Score and rank targets by a weighted sum of their loot composition instead of raw total or `PreferedResource`. |
| `ProbeRetry.MaxRetries/RetryDelaySeconds` | How many times and how often to retry probing a target that didn't return a report. |
| `ProbeRetry.BlacklistAfterFailures/BlacklistHours` | Temporarily blacklist a target after this many consecutive probe failures. |
| `MaxSlots` | Fleet slots AutoFarm may use. Also limits how many attacks one attack round may send. The slots kept free are `General.SlotsToLeaveFree`. |
| `CheckIntervalMin/Max` | Minutes between AutoFarm cycles. Each cycle first reads the espionage reports of probes sent earlier and attacks the targets that qualify (up to `MaxSlots` slots), then continues the scan and sends new probes without waiting for them to return. This is the rest after the attack slots are filled: while they are not filled and probes are out, the next cycle comes as soon as those probes are back, so their reports are read and attacked without waiting for the interval. |
| `DaysToKeepOldSystemData` | How long cached system-scan data is kept before being pruned. |
| `EmptySystemCooldownDays` | How long a system found to be truly empty is skipped before rescanning (distinct from the normal rescan interval for a visited-but-targetless system). |
| `FastFarmReportRetentionDays` | How long cached espionage reports backing FastFarm decisions are kept. |
| `Blacklist.Active` | Switch for the temporary target/player blacklist. |
| `Blacklist.ResetAfterHours` | How long a blacklist entry lasts before it's cleared. |
| `Blacklist.MinimumResourcesToNotBlacklist` | A target isn't blacklisted for low resources if it still has at least this much. |
| `Blacklist.ProcessAllReports` | Also classify/blacklist from espionage reports AutoFarm didn't itself request (e.g. manual spying), not just its own scan results. |
| `MaxReportAgeMinutesForAttack` | A target's backing report older than this is considered stale right before dispatch; the attack is aborted and the target is requeued for a fresh probe instead of firing on outdated defense data. |

## AutoHarvest

Collects debris fields with recyclers.

| Field | Meaning |
|---|---|
| `Active` | Switch. |
| `HarvestOwnDF` | Harvest debris fields created by your own battles. |
| `HarvestDeepSpace` | Harvest debris fields sitting in deep space (no planet at that position). |
| `HarvestOthers` | Harvest debris fields anywhere else found while scanning. |
| `MinimumResourcesOwnDF`, `MinimumResourcesDeepSpace`, `MinimumResourcesOthers` | Minimum content worth a trip, per category above. |
| `ScanIntervalHours` | Hours between full rescans of `ScanRange`. |
| `ScanDelayMinMs`, `ScanDelayMaxMs` | Random delay between individual scan requests, to look less bot-like. |
| `ScanRange` | Galaxy/system ranges scanned for debris fields. |
| `Exclude` | Coordinates never touched. |
| `MaxSlots` | Slots used. |
| `CheckIntervalMin/Max` | Minutes between runs. |

## Expeditions

| Field | Meaning |
|---|---|
| `Active` | Switch. |
| `ReadMessages` | Read the expedition result messages each cycle, to log and store the results. Off when absent (it is one extra request every cycle). |
| `IgnoreSleep` | Keep sending expeditions during `SleepMode`, at the normal configured speed (always 100% - expeditions never vary speed in this fork, by design: a slower fleet spends longer exposed in deep space to moon loss / Phalanx detection). |
| `MinWaitNextFleet`, `MaxWaitNextFleet` | Seconds between two fleets of the same round. |
| `PrimaryShip`, `MinPrimaryToSend`, `PrimaryToKeep` | Main ship type per expedition; minimum sent per expedition; minimum kept at home. |
| `SecondaryShip`, `MinSecondaryToSend`, `SecondaryToPrimaryRatio` | Secondary ship type and how many relative to the primary. |
| `ManualShips.Active/Ships` | Use a fixed fleet composition per expedition instead of the automatic sizing above. |
| `WaitForAllExpeditions`, `WaitForMajorityOfExpeditions` | Start a new round only after all (or more than half) of the current round's expeditions are back. |
| `MinWaitNextRound`, `MaxWaitNextRound` | Seconds added after the trigger condition above before launching the next round. |
| `SplitExpeditionsBetweenSystems.Active/Range` | Spread expeditions' destination systems across a range around the origin instead of all targeting the same one. |
| `RandomizeOrder` | Randomize origin order each round. |
| `FuelToCarry` | Extra deuterium carried along beyond the minimum required for the trip. |
| `MaxExpeditionsPerOrigin` | Cap on simultaneous expeditions launched from the same origin. |
| `Origin` | Celestials expeditions are launched from. |

## AutoAnomaly

Works with the anomaly (Orion) panel through `ogamed`. The worker collects finished rewards, scans for new anomalies when `Scan` allows it, activates scanned anomalies that pass the `Missions` filter. It sends large cargo ships, empty, to the delivery missions it finds active (see `Origin`). It never converts Lithium; that is handled by the separate LithiumConversion worker. For combat anomalies (PvE and PvP, gated by `Missions.Combat`) it sends the cheapest warfleet that beats the next wave within the accepted loss. It spends Lithium on scans as soon as it runs, so `Active` and the `Missions` switches are the only controls. Rewards are also collected while the bot sleeps; scans, activations and fleets wait for the wake-up. Cargo for a delivery covers the cargo capacity of the biggest incoming wave the panel shows (base capacity, times a 1.5x margin; a real six-wave delivery was fully covered by a single fleet of 2.7x the last wave), large cargo ships first and then small ones; an origin whose cargo ships cannot cover it is skipped. Without a wave in the panel the reward amount is used instead. Without warships at home only delivery anomalies are activated. With two or more anomaly slots one stays free for delivery (combat cannot take them all) and, while there are warships and `Combat` is on, one stays free for combat (delivery cannot take them all). Flight times and fuel for anomaly missions use the universe war speed, as the game does. After a combat anomaly whose wave no planet could beat (a fleet that could win but cannot arrive before the wave does not count), anomalies of the same type (PvP or PvE) with an equal or higher level are not activated until the warfleet at home grows; this is kept in memory only, so it resets when the bot restarts. Not tested in the game yet. A fleet that finds no free fleet slot (cargo or combat) makes the next check come within a minute instead of waiting for the normal interval, and activations stop when every anomaly slot is in use.

| Field | Meaning |
|---|---|
| `Active` | Switch. |
| `Missions.PvE`, `PvP`, `Delivery`, `Combat` | Which scanned anomalies are scanned for and activated; `PvE`, `PvP` and `Delivery` default to false. `Combat` is optional and defaults to true: it gates every anomaly with combat waves (PvE and PvP), so with `Combat` false only deliveries are scanned for, activated and served, and with it true the `PvE` or `PvP` switch of the anomaly decides. Scanned anomalies are activated PvP combat, PvP delivery, PvE combat, PvE delivery (the type stamp first, then the nature); inside a kind the highest level goes first. With no warships at home only Delivery anomalies are activated, so no Lithium is spent on combat. A delivery anomaly follows `Delivery` only (even if the game also flags it PvP), a PvP one follows `PvP`, any other follows `PvE`. With all three false the worker neither scans nor activates. |
| `Rewards.Metal`, `Crystal`, `Deuterium`, `RandomShips`, `LifeformExperience`, `Artefacts` | Reward types a scanned anomaly may offer; same true/false style as `Missions`. A scanned anomaly is activated only when at least one reward it lists is true; one that lists none is not filtered. With every type false the filter is off and all are accepted. Optional: a missing section or key means true. |
| `AcceptableFleetLossPercentage` | Highest predicted loss, as a percentage of the value of the fleet sent, that a planned fleet may have (default 10 when missing; 0 accepts only fights the simulator predicts with no loss). The simulator ignores fractional damage, so its predicted loss tends to be optimistic. |
| `MinDurationHours` | Shortest time, in hours, a scanned anomaly must have before its first wave arrives (the "Duration" column of the scanner) to be activated; shorter ones are left alone, and they do not stop a new scan. Default 0 (no limit). |
| `Origin` | Planets the cargo fleet of a delivery mission leaves from (same format as the other `Origin` lists). The first one that has large cargo ships is used; the fleet carries nothing and holds for the longest time the target allows. Without it, or when it matches none of your planets, no fleet is sent. A mission that already has one of your fleets on the way (mission 14) is skipped. |
| `CheckIntervalMin/Max` | Minutes between runs. |
| `Scan.Planet` | Planet the scan is centered on (same format as the `Origin` lists; the first one that is yours is used). The game scans around the planet the session has selected, so without this key the scan may run around whatever planet was last opened (for example another galaxy). When it is set but matches none of your planets, the worker does not scan. |
| `Scan.Range` | Range in systems sent to the scanner when a scan runs (the scanner offers 10, 50 and 150). Without it the worker never scans. The anomaly level is not a setting: the worker always scans at the maximum level the scanner shows (field `anomalyQuantity` of the panel request). It does not scan while the scanner has no free anomaly slot. |
| `Scan.MinLithiumToStart` | Lithium that must be in stock before a cycle may scan (default 0 when missing). It is a threshold to start, not a reserve: the Lithium left pays for the scan, the activation and the claims, and the game refuses an action it cannot pay for. |

## AutoColonize

| Field | Meaning |
|---|---|
| `Active` | Switch. |
| `Origin` | Where colony ships are launched from. |
| `PlanetSlotsToLeaveFree` | Planet slots (not fleet slots) kept empty: a new planet is colonized only while the current number of planets plus this value is below the maximum. The old name `SlotsToLeaveFree` is still read when this key is absent. |
| `Exclude` | Coordinates never targeted. |
| `Abandon.Active` | Abandon a newly-colonized planet that turns out too small or has the wrong temperature. Never applies to the account's original (lowest-ID) planet. |
| `Abandon.MinFields` | Minimum total field count required to keep a colony. |
| `Abandon.MinTemperatureAcceptable`, `MaxTemperatureAcceptable` | Acceptable temperature range to keep a colony. |
| `IntensiveResearch.Active` | Colonize in a burst (several in a row) instead of one at a time. |
| `IntensiveResearch.MaxSlots`, `MinWaitNextFleet`, `MaxWaitNextFleet` | Slot cap and pacing for that burst mode. |
| `Targets` | List of ranges to colonize into: `Galaxy`, `StartSystem`/`EndSystem`, `StartPosition`/`EndPosition`, `MaxPlanets` (stop once this many colonies exist in that range), `TargetEmptySystems`, `EmptySystemsBuffer`, `IgnoreInactivePlayers`, `ExcludeSystems`. |
| `RandomPosition` | Pick a random valid position inside each target range instead of sequential order. |
| `CheckIntervalMin/Max` | **Minutes** (not seconds) between runs, as for every worker: `30` and `60` check every 30 to 60 minutes. `900` and `1200` would mean 15 to 20 hours. The galaxy cache also lives this long (`CheckIntervalMax`). |

## ControlCentreAutoResearch

Improves the anomaly technologies of the game's Control Centre tab (ids 4001 to 4007) on every planet, one building per planet and run, up to the target levels. Only a building the game marks as improvable now is queued, so the planet must be able to pay. When several are below target the order is Lithium, Ships, Metal, Crystal, Species Points, Deuterium, Catalytic Converter.

| Field | Meaning |
|---|---|
| `Active` | Turns the worker on. Defaults to false. |
| `CheckIntervalMin/Max` | Minutes between runs (30 and 60 when missing). |
| `Exclude` | Planets that are skipped (same coordinate format as the other `Exclude` lists). |
| `TargetLevels.Ships` | Level wanted for technology 4001 (ships). 0 = leave it alone. |
| `TargetLevels.Lithium` | Same for 4002 (Lithium). |
| `TargetLevels.Metal` | Same for 4003 (metal). |
| `TargetLevels.Crystal` | Same for 4004 (crystal). |
| `TargetLevels.SpeciesPoints` | Same for 4005 (species points); the game unlocks it at anomaly level 250. |
| `TargetLevels.Deuterium` | Same for 4006 (deuterium); unlocked at anomaly level 300. |
| `TargetLevels.CatalyticConverter` | Same for 4007 (catalytic converter); unlocked at anomaly level 350. |

---

## AutoDiscovery

Sends discovery missions to recover artifacts/items, with a hysteresis-based pause when artifact storage fills up.

| Field | Meaning |
|---|---|
| `Active` | Switch. |
| `Origin` | Celestials discovery missions start from. Empty list: any planet is used, the one with the most metal + crystal + deuterium first; moons are never used. |
| `MaxSlots` | Slots used. |
| `RandomizeDestination` | Randomize the discovery destination instead of the default selection. |
| `PauseWhenArtifactsAbove` | Enable the artifact-storage pause below. |
| `ArtifactsStorageStopAtPercent` | Pause discovery once held artifacts reach this percentage of real storage capacity. |
| `ArtifactsStorageResumeBelowPercent` | Resume only once held artifacts drop back below this percentage (lower than the stop threshold, so the pause doesn't flap on/off every cycle near the limit). |
| `CheckIntervalMin/Max` | Minutes between runs. |
