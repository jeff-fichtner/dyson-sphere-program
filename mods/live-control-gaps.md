# What a player can do that no live tool does yet

Source: the decompiled game code in the installed game, decompiled (file names below are in that folder), compared with
`src/Dsp.Live.Tools/*.cs` as of commit a9235d8. Read from code only: nothing here
was run in the game. The work was paused before a last check of the text against the source.

## Coverage

**Read (handlers and the functions they call)**
- Logistics: `UIStationWindow`, `UIStationStorage`, `UIControlPanelStationInspector`, `UIControlPanelStationStorage`, `UIDispenserWindow`, `UISlotPicker`, `UIBeltBuildTip`, route panels, `GalacticTransport`, `PlanetTransport`.
- Machines: assembler, lab, miner, vein collector, fractionator, inserter, splitter, belt, storage, tank, monitor, speaker, spray coater, ejector and silo windows; `BuildingParameters` copy and paste.
- Power windows: generator, exchanger, accumulator, node.
- Defence: turret, field generator and battle base windows, loot filter, `UIZS_*`, `PlayerAction_Combat`, `CombatModuleComponent`, communicator window, Dark Fog monitor alerts.
- Player: mecha window, replicator, inventory, delivery panel, trash, `PlayerAction_Inspect`, `_Plant`, `_Death`, `_Rts`, `PlayerMove_Sail` (warp part), `PlayerNavigation`.
- Research and metadata: tech tree, research queue, property window. Starmap, markers, astro notes. Sandbox menu, goals, escape menu, checklist, stat plans, blueprint inspector, warnings.

**Read only in part**
- Dyson: layer, swarm, info and blueprint handlers and the node brush were read. The frame, shell, remove and paint brushes were only searched, not read.
- Build tools: action lists and keys of all; bodies of Path (`CreatePrebuilds`), Upgrade, Dismantle, Reform (main parts), BlueprintCopy (generation). Inserter, Addon, Click and BlueprintPaste bodies not read.
- `UIControlPanel*`: station and dispenser inspectors compared by method list, with some bodies; the other entries by method list only.
- `Foreman.cs`, `Placer.cs`, `Flight.cs` of our tools: searched, not read through.

**Not reached**
- `UIStatisticsWindow` tabs other than production, `UIDashboard` in detail, `UIGalaxySelect` (new game screen beyond the Dark Fog settings), `UIBlueprintBrowser` file operations, `UIPopupMenu`, `UIGlobemap` beyond teleport, `VFInput` keys as a full list (only the keys the build tools use).
- A final check of the names marked **[unchecked]** below: written from earlier notes or memory, not quoted from the source.

## How to read it
- "covered by: none" means no dedicated tool. `get_value`, `set_value` and `call_function` can reach most of
  it by hand and are not counted.
- "UI only" = the window checks it and the called function does not. The tool has to do that check.
- `factory` is a `PlanetFactory`, `player` is `GameMain.mainPlayer`, `history` is `GameMain.history`.
- "Any planet" = any planet with a factory. The game's own control panel edits stations on remote planets with
  the same writes; it refuses only to *take carriers out* remotely (UI only, `isLocal`).
- Popups: `UIRealtimeTip.Popup(string…)` does nothing when `UIRoot.instance.uiGame.active` is false, and
  `UIItemup.Up` needs `UIRoot.instance.uiGame`. No window has to be open for either. With a game loaded they
  are visible noise, not failures. Real cursor or camera dependencies are named where they occur.
- Proliferator points: when moving part of a stack, take the matching share of `inc`. The windows each have a
  private `split_inc`.
- Pools of structs (assemblers, turrets, splitters, tanks, monitors, generators, exchangers): change the
  element in place, never a copy.

---

## 1. Machines and logistics settings

### Logistics stations
All are fields of `StationComponent s = factory.transport.stationPool[stationId]` (`UIStationWindow.cs`). Any planet.
The windows only write the field, so every limit here is UI only unless noted.

- **Put drones, vessels and warpers in, or take idle ones out** — covered by: partly (`put_in_building` can add warpers through `InsertInto`; drones and vessels: none). Game code: field writes `s.idleDroneCount` (item 5001), `s.idleShipCount` (5002), `s.warperCount` (1210). Limits: drones, idle + `workDroneCount` ≤ prefab `stationMaxDroneCount`, not for `isCollector` or `isVeinCollector`; vessels, idle + `workShipCount` ≤ `workShipDatas.Length`, only `isStellar`; warpers ≤ `warperMaxCount`, only `isStellar` and `history.logisticShipWarpDrive`. Only idle carriers can be taken. Trap: `InsertInto` checks `warperCount < warperMaxCount` once and then adds the whole portion, so `put_in_building`'s portions can overfill.
- **Fill up all carriers in one go** — covered by: none. `UIControlPanelStationEntry.OnFillNecessaryButtonClick` does it on any planet from the player's items, through `UIControlPanelObjectEntry.ReplenishItems(5001, shortage, ref s.idleDroneCount, ref tips)`.
- **Auto-replenish drones / vessels** — covered by: none. `s.droneAutoReplenish`, `s.shipAutoReplenish` (stellar only), then `public void StationAutoReplenishIfNeeded(int entityId, Vector2 tipUiPos, bool isDrone, bool tipOnMouse = false)` (PlanetFactory.cs). Takes from the player's inventory, returns at once while `gameData.guideRunning`, ends in a popup.
- **Charging power** — covered by: none. `factory.powerSystem.consumerPool[s.pcId].workEnergyPerTick = (long)(50000.0 * v + 0.5)`. UI only: v from prefab `workEnergyPerTick / 2 / 50000` to prefab `workEnergyPerTick * 5 / 50000`. Watts = `workEnergyPerTick` × 60.
- **Drone range** — covered by: none. `s.tripRangeDrones = Math.Cos(degrees / 180 * Math.PI)`. It is a cosine: 180° = -1.
- **Vessel range** — covered by: none. `s.tripRangeShips = 2400000.0 * lightYears`; "unlimited" is 10000 ly. Slider: 1–20 ly, then steps of 2 to 60.
- **Take from orbital collectors** — covered by: none. `s.includeOrbitCollector` (bool).
- **Distance from which vessels warp** — covered by: none. `s.warpEnableDist = 40000.0 * au`; UI offers 0.5 to 60 AU.
- **Warpers required** — covered by: none. `s.warperNecessary` (bool).
- **Minimum load of drones / vessels** — covered by: none. `s.deliveryDrones`, `s.deliveryShips` = percent: 1, 10, 20 … 100.
- **Output stack size** — covered by: none. `s.pilerCount`: 0 = follow the technology, else 1 to 1 + what technologies 3801, 3802, 3803 unlocked. The upper limit is UI only.
- **Route priority** — covered by: none. `s.routePriority` (`ERemoteRoutePriority`: Ignore = 1, Prioritize, Only, Designated), then `public void RefreshTraffic(int keyStationGId = 0)` on `GameMain.data.galacticTransport`. Stellar only. The windows always refresh after it.
- **Vessel groups** — covered by: none. `s.remoteGroupMask ^= 1L << n`, then `RefreshTraffic()`. Stellar only.
- **Station-to-station routes** — covered by: none. GalacticTransport.cs: `public void AddStation2StationRoute(int gid0, int gid1)`, `public void RemoveStation2StationRoute(int gid0, int gid1)`, `public bool IsStation2StationRouteExist(int gid0, int gid1)`. Ids are `s.gid`, not the planet's station id. UI only: the station must be named (or have routes already).
- **Planet or star routes for an item** — covered by: none. `public void AddAstro2AstroRoute(int astroId0, int astroId1, int itemId)`, `public void RemoveAstro2AstroRoute(int astroId0, int astroId1, int itemId)`, `public bool IsAstro2AstroRouteExist(int astroId0, int astroId1, int itemId)`; item 0 = every item. UI only: no duplicates, at most 16 items per pair. Each call refreshes all traffic, so many in a row are slow. `AddAstro2AstroBan`, `SetAstro2AstroRouteEnable` and `SetAstro2AstroRouteComment` exist, but no window uses them: not player actions.
- **Which item a belt leaving the station carries** — covered by: none. `s.slots[slot].storageIdx`: 0 = nothing, 1..n = storage slot + 1, n + 1 = warpers (offered only when `isStellar` and `history.logisticShipWarpDrive`). Always 1 for advanced miners. For slots with `dir == IODir.Output`. Set in `UIBeltBuildTip.SetFilterToEntity()` and `UISlotPicker`. **At 0 no item is chosen, so a new output belt needs this.** `SetStationStorage` resets it to 0 when the slot's item is cleared.
- **Put items into, or take them from, a slot by hand** — covered by: partly (`put_in_building` adds; `take_from_building` can't, `EntityFastTakeOut` has no station case). Field writes `s.storage[i].count` and `.inc`. UI only: at most prefab `stationMaxItemCount` + `history.localStationExtraStorage` or `history.remoteStationExtraStorage`.
- **`set_station_item`: what is missing** — covered by: partly. The window refuses an item that another slot already has; `SetStationStorage` does not check it. Clearing a slot sends its contents to the player and throws what doesn't fit as trash.
- **Name the station** — covered by: none. `public void WriteExtraInfoOnEntity(int entityId, string info)` (PlanetFactory.cs). Empty removes it. Read with `ReadExtraInfoOnEntity(int)`. The window trims it.
- **Advanced miner speed** — covered by: none. `factory.factorySystem.minerPool[s.minerId].speed = 10000 + n * 1000`, shown as speed / 100 percent. The slider's top value is not in code (prefab).
- **Lock a slot's amount (sandbox only)** — covered by: none. `s.storage[i].keepMode` 0–3, `keepIncRatio` = inc / count for 1 and 2, 0 for 3. Button shown only when `GameMain.sandboxToolsEnabled`. What each mode keeps was not traced.

### Logistics distributors (bots)
`d = factory.transport.dispenserPool[dispenserId]` (`UIDispenserWindow.cs`). Any planet.

- **Item, and delivery modes** — covered by: none. PlanetTransport.cs: `public void SetDispenserFilter(int dispenserId, int filter)`, `public void SetDispenserPlayerDeliveryMode(int dispenserId, EPlayerDeliveryMode playerDeliveryMode)` (None, Recycle, Both, Supply), `public void SetDispenserStorageDeliveryMode(int dispenserId, EStorageDeliveryMode storageDeliveryMode)` (None, Supply, Demand). UI only: "recycle everything" is a negative filter (minus the item, or -1) with storage mode None; leaving it makes the filter positive again. Item 1099 is ignored.
- **Guess the item from the box** — covered by: none. `DispenserComponent.GuessFilter(PlanetFactory factory)`, only when `filter == 0`.
- **Bots in and out, auto-replenish** — covered by: none. `d.idleCourierCount` (item 5003); idle + `workCourierCount` ≤ `workCourierDatas.Length`; `d.courierAutoReplenish`, then `public void EntityAutoReplenishIfNeeded(int entityId, Vector2 tipUiPos, bool tipOnMouse = false)` (PlanetFactory.cs).
- **Charging power** — covered by: none. `consumerPool[d.pcId].workEnergyPerTick = (long)(5000.0 * v + 0.5)`. Slider range not found.
- **Take held-up items** — covered by: none. Read `d.holdupPackage[i]` (itemId, count, inc), give them to the player, then `RemoveHoldupItem(int holdupItemIndex)`.

### Copying settings
- **Copy one building's settings to others** — covered by: none. PlanetFactory.cs: `public void CopyBuildingSetting(int objectId)`, `public void PasteBuildingSetting(int objectId)`; negative id = still to be built. Without popups: `BuildingParameters.clipboard`, `public bool CopyFromFactoryObject(int objectId, PlanetFactory factory, bool copyInserters = true, bool copyAllSettings = false)`, `public bool PasteToFactoryObject(int objectId, PlanetFactory factory)`; test with `public bool CanPasteToFactoryObject(int objectId, PlanetFactory factory)`. Paste checks recipe type and `RecipeUnlocked` itself; stations and boxes must be the same item. UI only: distance to the building. Works on: any planet, by the code. `PasteBuildingSetting` also replenishes from the inventory. **The cheapest way to cover many settings at once**: miners, splitters, monitors, boxes, tanks, assemblers, sorters, belts, ejectors, labs, markers, stations, distributors, turrets, receivers, artificial stars, exchangers, silos, battle bases.

### Machines
- **Extra products or more speed** — covered by: none. Assembler: `factorySystem.assemblerPool[id].forceAccMode` (true = speed), only where `recipeExecuteData.productive`. Lab: `labPool[id].forceAccMode`, only in `matrixMode`, then `public void SyncLabForceAccMode(Player player, int labId)` (FactorySystem.cs) for the stacked labs. Any planet.
- **Clear a recipe** — covered by: none. `public void TakeBackItems_Assembler(Player player, int asmId)`, `public void TakeBackItems_Lab(Player player, int labId)` (FactorySystem.cs) give the contents back and reset.
- **`set_recipe`: what is missing** — covered by: partly. The tool checks neither the recipe type (`prefabDesc.assemblerRecipeType`) nor `history.RecipeUnlocked(recipeId)`; the game's picker filters by type (UI only).
- **Take only the products out** — covered by: partly (`take_from_building` takes everything). Assembler `produced[0]`, `produced[1]`; miner `productCount` and `productId` = 0; fractionator `productOutputCount`, `fluidOutputCount` + `fluidOutputInc`. Field writes plus `public int TryAddItemToPackage(int itemId, int count, int inc, bool throwTrash, int objId = 0, bool trashLife = false)` (Player.cs).
- **Alarm per building** — covered by: none. `public void EnableEntityWarning(int entityId)`, `public void DisableEntityWarning(int entityId)` (PlanetFactory.cs); on when `entityPool[id].warningId > 0`. For assemblers, labs, miners, generators, silos, turrets, shields, advanced miners.
- **Alarm for veins running out** — covered by: none. `GameMain.preferences.mineralExhaustionAlertMode`: one setting for the whole game, in the miner's window.
- Turning a machine on or off: no such action. None of the windows read has a switch, so the checklist's item has nothing to call.

### Sorters, splitters, belts, boxes and tanks
- **Sorter filter** — covered by: none. Two writes: `factorySystem.inserterPool[id].filter = itemId`, and `factory.entitySignPool[entityId]`: `iconId0 = (uint)itemId`, `iconType = itemId > 0 ? 1u : 0u`. Trap: with the first alone the player sees the old icon. Any planet.
- **Take what a sorter holds** — covered by: partly (`take_from_building`, local). `public void TakeBackItems_Inserter(Player player, int inserterId)`.
- **Splitter priority and filter** — covered by: none. `public void SetPriority(int slot, bool isPriority, int filter)` (SplitterComponent.cs) on `cargoTraffic.splitterPool[id]`. UI only: the slot has a belt, and the filter goes only on the priority output. Without a belt the call stores a preset (`prioritySlotPresets`, `outFilterPreset`).
- **Storage box limit** — covered by: none. `public void SetBans(int _bans)` (StorageComponent.cs): number of closed slots.
- **Storage box filters** — covered by: none. `storage.type = EStorageType.Filtered`, then `public void SetFilter(int gridIndex, int filterId)`; back with `EStorageType.Default` and filters 0. The window only filters slots that are empty or hold that item.
- **Sort a box** — covered by: none. `public void Sort(bool raiseNotify = true)`.
- **Tank switches** — covered by: none. `SetInputSwitchOpen()`, `SetInputSwitchClose()`, `SetOutputSwitchOpen()`, `SetOutputSwitchClose()` on `factoryStorage.tankPool[id]`. Any planet.
- **Belt icon and number** — covered by: none. `public void SetBeltSignalIcon(int entityId, int signalId)`, `public void SetBeltSignalNumber(int entityId, float number)` (CargoTraffic.cs).
- **Reverse a belt** — covered by: none. Only in `UIBeltWindow.OnReverseButtonClick(int obj)`, about 320 lines inside the window class, using its own `beltId` and `factory`. Copy the logic, or open the window on that belt and call it.
- **Put items in every kind of building** — covered by: partly (`put_in_building` uses `InsertInto`, in which I found no case for turrets, exchangers, tanks or distributors). The game's quick fill: `public void EntityFastFillIn(int entityId, bool fromPackage, out ItemBundle itemBundle)` also covers those, spray coaters, belts and stations' carriers. Quick take: `public void EntityFastTakeOut(int entityId, bool toPackage, out ItemBundle itemBundle, out bool full)`. UI only: distance. How many it puts in is its own choice.
- Pilers and spray coaters have no setting.

### Monitors and speakers
`cargoTraffic.monitorPool[id]` (MonitorComponent.cs, `UIMonitorWindow.cs`).

- **Traffic monitor: target flow, period, item, condition** — covered by: none. `public void SetPeriodTickCount(int _periodTickCount)` (clamped 0–3600), `public void SetTargetCargoBytes(int _targetCargoBytes)` (cargo in the period × 10, clamped 0–72000; UI only: ≤ period × 1200), `public void SetCargoFilter(int _filter)`, `public void SetPassOperator(byte _operator)` (0–5).
- **Traffic monitor: alarm, colours, signal** — covered by: none. `public void SetMonitorMode(byte _mode)` (0–6, when the speaker sounds), `public void SetSystemWarningMode(int _mode)` (no clamp), `public void SetSystemWarningSignalId(int _signalId)`, `public void SetPassColorId(byte _colorId)`, `public void SetFailColorId(byte _colorId)`, `public void SetDigitalSignalId(int _digitalSignalId)`.
- **Traffic monitor: make or destroy items (sandbox only)** — covered by: none. `public void SetSpawnOperator(byte _operator)`: 0 off, 1 make, 2 destroy. Hidden outside sandbox (UI only).
- **Speaker** — covered by: none. `digitalSystem.speakerPool[id]` (SpeakerComponent.cs): `SetTone(int _tone)`, `SetPitch(int _pitch)` (1–109), `SetVolume(int _volume)` (0–100), `SetLength(float _length)`, `SetRepeat(bool _repeat)`, `SetFalloffRadius(float _start, float _end)`. Set the tone first: it changes length and repeat, may move the pitch and, the first time, sets the volume. The window also calls `planet.audio.ChangeAudioDataFalloff(…)`, which needs the loaded planet.

### Fuel, exchangers, launchers
- **Generator fuel: choose, swap, take out** — covered by: partly (`foreman` and `put_in_building` add; no swap or removal alone). `public void SetNewFuel(int _itemId, short _count, short _inc)`, `public void ClearFuel()` on `powerSystem.genPool[id]`. UI only: item in `ItemProto.fuelNeeds[fuelMask]`, at most 100.
- **Graviton lens in a ray receiver** — covered by: none. `public void SetNewCatalyst(int _itemId, short _count, short _inc)`, `public void ClearCatalyst()`. UI only: item in `ItemProto.catalystNeeds[catalystMask]`, at most 100, `history.useIonLayer`.
- **Take critical photons without changing mode** — covered by: partly (`take_from_building`). `productCount` on the generator.
- **Energy exchanger mode** — covered by: none. `powerSystem.excPool[id].targetState` (float): 1 = charge, 0 = idle, -1 = discharge. `state` moves there gradually.
- **Accumulators into or out of an exchanger** — covered by: none. `public void SetEmptyCount(int count, int inc)`, `public void SetFullCount(int count, int inc)`; at most 20 each (UI only). Items are the component's `emptyId` and `fullId`.
- **Boost of launchers, silos, artificial stars (sandbox only)** — covered by: none. `ejectorPool[id].boost`, `siloPool[id].boost`, `genPool[id].boost` (only `fuelMask == 4`).
- Silos have no target to choose in their window.

---

## 2. Player and mecha

- **Warp to another star** — covered by: none (a search of `Flight.cs` found no use of the warp drive). The warp key's logic is in `PlayerMove_Sail` (from line 261): `mecha.thrusterLevel >= 3`, no local planet, `mecha.coreEnergy > mecha.warpStartPowerPerSpeed * maxWarpSpeed`, then `mecha.UseWarper()`, then `player.warpCommand = true`; false stops it. Setting `warpCommand` alone skips the warper and the energy check. The game also ends a warp itself in some cases (lines 303–365).
- **Unused autopilot** (not a player action, a possible shortcut) — `public void Navigate(int astroId, VectorLF3 ofs)` and `public void Abort()` (PlayerNavigation.cs) exist, but nothing in the game calls `Navigate`. Untested.
- **Respawn after the mecha is destroyed** — covered by: none, so **a run stops there**. `public void Respawn(int _respawnMode)` on `player.controller.actionDeath` (PlayerAction_Death.cs): 1 = at once, 2 = reassembled on the spot, 3 = redeployed on the home planet (drops everything carried, opens and closes the loading screen). Set `selectedRespawnOption` first (an index in `public int[][] GetCurrentOptions()`). Costs metadata; `SettleRespawnCost()` subtracts without checking. UI only: enough by `DSPGame.propertySystem.GetItemAvaliablePropertyForRespawn(long seedKey, int itemId)`. Option below 0, or sandbox: free.
- **Cancel hand crafting** — covered by: none. `public void CancelTask(int index)` then `public void CalculateExtra()`, or `public void CancelAllTasks()` (MechaForge.cs). Ingredients come back.
- **Logistics slots of the mecha** — covered by: none (`inventory` reads them). `public void SetDeliveryItem(int deliveryIndex, int itemId)` (Player.cs), then `player.deliveryPackage.grids[i].requireCount` and `.recycleCount` (`int.MaxValue` = never recycle), and `player.deliveryPackage.enable`. UI only: `deliveryPackage.unlocked`, item not in another slot, slot empty before it is cleared.
- **Move items into or out of logistics slots** — covered by: none. `public int AddItem(int gridIndex, int itemId, int count, int inc, out int remainInc)`, `public void TakeItemFromGrid(int gridIndex, ref int itemId, ref int count, out int inc)` (DeliveryPackage.cs).
- **Sort the inventory; lock slots to an item** — covered by: none. `player.package.Sort()`; `player.package.SetFilter(int gridIndex, int filterId)`.
- **Drop items** — covered by: none. `public void ThrowTrash(int itemId, int count, int inc, int objId, int life = 0)` (Player.cs). It only throws; the tool must take the items first.
- **Pick up litter; remove all litter** — covered by: none. Pick up: `trashSystem.container.trashObjPool[i].expire = 35` within 50 m. All: `public void ClearAllTrash()` (TrashSystem.cs), without a question.
- **What is picked up and dropped (loot filter)** — covered by: none. Pick-up: `player.controller.actionPick.pickFilters` (0 = leave, 1 = also collect by itself nearby, missing = pick up), `actionPick.canPick`. Drops: `trashSystem.globalEnemyDropBans` and `customEnemyDropSettings` (key `((long)planetId << 32) | (uint)itemId`, 1 = drop, 0 = not). The rule for changing a global ban is private in `UILootFilter.SetGlobalEnemyDropBan(int itemId, bool needBan)`: it first writes the old value for every planet with its own list. Read with `public bool IsEnemyDropBanned(int planetId, int itemId)`.
- **Auto-refill switches of the mecha** — covered by: none. `mecha.autoReplenishFuel`, `autoReplenishAmmo`, `autoReplenishHangar`, `autoReplenishWarper`.
- **Take things back out of the mecha's slots** — covered by: none (`put_in_mecha` only fills). `mecha.reactorStorage`, `warpStorage`, `ammoStorage`, `bombStorage`, `fighterStorage`: take from the storage, add to the package.
- **Throw away the fuel that is burning** — covered by: none. `mecha.reactorItemId`, `reactorEnergy`, `reactorItemInc` = 0. UI only: other fuel waits in the chamber and the hand is empty. A burning 2207 gives back a 2206.
- **Construction drones: on or off, build or repair first, rebuild destroyed** — covered by: none. On `mecha.constructionModule` (ConstructionModuleComponent.cs): `public void ToggleConstructionDrones(PlanetFactory factory, Player player)`, `droneConstructEnabled`, `droneRepairEnabled`, `public void ChangeDronesPriority(PlanetFactory factory, int newPriority)` (0 balanced, 1 build, 2 repair), `public bool ToggleAutoReconstruct(GameHistoryData history, PlanetFactory factory, Player player)` (needs `history.autoReconstructSpeed > 0`).
- **Build one waiting building by hand (hold the mouse)** — covered by: partly (`construction finishNow` builds all, free). Costs `mecha.instantBuildEnergy` and `prebuild.itemRequired` items, then `public void BuildFinally(Player player, int prebuildId, bool autoRefresh = true, bool flattenTerrain = true)` (PlanetFactory.cs). UI only (PlayerAction_Inspect.cs): range, support, enough items, no enemy building near.
- **Mecha lab: use the backpack's matrices** — covered by: none. `history.autoManageLabItems`; `mecha.lab.ManageTakeback()`.
- **Collect decorations from space objects** — covered by: none. `public bool TryCollectDecoration(DoodadData doodad, bool ignoreDistance = false)` (`GameMain.gameScenario.doodadManager`). Checks its own range (500 m + radius) and cooldown.
- **Plant collected plants; remove plants** — covered by: none. `player.controller.actionPlant` (PlayerAction_Plant.cs): `SetPlantMode()`, `PlantVegeFinally`, uses up `player.vegetableCollection`; it follows the mouse cursor. To remove directly: `public void RemoveVegeWithComponents(int id)` (PlanetFactory.cs), giving the plant to the player with `vegetableCollection.AddVegeToPlayer(…)`. Local planet.

---

## 3. Defence and combat

### Turrets
`t = factory.defenseSystem.turrets.buffer[id]` (`UITurretWindow.cs`, TurretComponent.cs).

- **Ammunition: change or take out** — covered by: partly (`foreman` loads). `public bool SetNewItem(int _itemId, short _count, short _inc)`, `public void ClearItem()`. UI only: item in `ItemProto.turretNeeds[(uint)ammoType]`, at most 100.
- **Group** — covered by: none. `public void SetGroup(int newGroup)`; 0 = none.
- **What it shoots first** — covered by: none. `t.vsSettings` (`VSLayerMask`): two bits each for ground (×1), air (×4), orbit (×16), space (×64), value 0 off to 3 high; `t.vsCaps` says what it can hit. Jammers: only 0 or 3. Then `public void Search(PlanetFactory factory, PrefabDesc pdesc, long gameTick)`.
- **Jammer phase** — covered by: none. `t.phasePos`, 0–60 in steps of 6, type Disturb only.
- **Supernova (overload)** — covered by: none. One: `public void SetSupernova()`, `public void CancelSupernova()`. DefenseSystem.cs: `public void SetGroupTurretsSupernova(int group)`, `public void CancelGroupTurretSupernova(int group)`, `public void SetGlobalTurretsSupernova()`, `public void CancelGlobalTurretSupernova()`, `public int CalculateGroupTurretsCanStartSupernovaCount(int group)`, `public int CalculateGlobalTurretsCanStartSupernovaCount()`. **UI only for the single turret: `powerSystem.networkServes[networkId] >= 0.3f`, and not already in it (unless charging or bursting).**

### Shield and battle base
- Planetary shield generator: only its alarm (section 1) and whether its shape is drawn (`factoryModel.drawATFieldShape`). I saw no power setting in its window.
- **Battlefield Analysis Base: power** — covered by: none. `consumerPool[pcId].workEnergyPerTick = (long)(5000.0 * v + 0.5)`; range not found.
- **Battlefield Analysis Base: drones** — covered by: none. `b = defenseSystem.battleBases.buffer[id]`. `b.constructionModule.droneEnabled`, then `public void SearchBuildTargets(PlanetFactory factory, Player player, bool forced = false)` and `public void SearchRepairTargets(PlanetFactory factory, Player player, bool forced = false)`; `ChangeDronesPriority` as above; `autoReconstruct`, then `public void SearchAutoReconstructTargets(PlanetFactory factory, Player player, bool forced = false)` with forced true, if its grid has power.
- **Battlefield Analysis Base: collecting, fleet, refill** — covered by: none. `b.autoPickEnabled`, `b.combatModule.moduleEnabled`, `b.combatModule.autoReplenishFleet`.
- **Battlefield Analysis Base: fleet type and fighters** — covered by: none. `public void ChangeFleetConfig(int fleetIndex, int newConfigId, StorageComponent storage, Player player)` (CombatModuleComponent.cs) with `ItemProto.kFighterGroundIds[n]`; single ports on `moduleFleets[0]`: `public bool AddFighterToPort(int fighterIndex, int itemId)`, `public void TakeFighterFromPort(int fighterIndex, ref int itemId, ref int count)`, `public void SetItemId(int portIndex, int itemId)`. UI only: ports unlocked, nothing taken while the fleet is out (`fleetId > 0`).
- **Battlefield Analysis Base: storage** — covered by: none. Limits, filters and sort as a box, on `b.storage`.

### The mecha fights
- **Combat mode, and which weapons fire** — covered by: none. `player.combatState`; `mecha.ammoSelectSlot` (0 = none, from 1), `ammoSelectSlotState`, `laserActive`, `laserActiveState` (0 both, 1 automatic only, 2 manual only), `bombActive`. The window lets only one weapon be manual at a time (UI only). In automatic mode the game fires by itself (within 150 m altitude), so setting these is the simplest way to fight.
- **Shoot a chosen target** — covered by: none. `public bool ShootTarget(EAmmoType ammoType, SkillTarget target)` (PlayerAction_Combat.cs). Energy and ammunition are handled in the private procedure around it, so a direct call probably shoots without paying. Parts of this file read `UIRoot.instance.uiGame.zScreen.cursorTrans` (lines 1036, 1098, 1407): they aim where the player's cursor is.
- **Throw a bomb** — covered by: none. `public void Bombing(ref VectorLF3 initialVel, ref VectorLF3 castPos, long time)`; needs `mecha.bombCDReadied`. The starting speed is private (`CalculateBombInitialVelocity()`).
- **Shield burst** — covered by: none. `mecha.ChargeShieldBurst()` until ready, then `public void ShieldBurst()`. Needs `energyShieldBurstUnlocked`, `energyShieldBurstReady`, combat mode.
- **Shield recharge: on or off, speed** — covered by: none. `mecha.energyShieldRechargeEnabled`, `energyShieldRechargeSpeed` 1–3. Needs `energyShieldUnlocked`.

### Mecha fleets
`mecha.groundCombatModule`, `mecha.spaceCombatModule` (CombatModuleComponent.cs).

- **Launch a fleet** — covered by: none. `public void LaunchFleet(int fleetIndex, PlanetFactory factory, Player player)` (factory null in space), and `moduleFleets[i].inCommand = true`. If already out: `dispatch = true` on its `FleetComponent`. **UI only: `moduleEnabled`, `fleetEnabled`, `FleetHasFighter(int fleetIndex)`, `mecha.CheckLaunchFleetCondition(bool isSpace)`, `!mecha.EnergyNearEmpty()`.**
- **Send, stop, call back** — covered by: none. `public void CommandFleetsToPos(VectorLF3 upos, Player player)` (space), `public void CancelFleetOrder(int fleetIndex)`, `public void CancelAllFleetsOrder()`, `public void RecycleFleet(int fleetIndex)`, `public void RecycleAllFleets()`. Trap: `CommandFleets()` reads the UI cursor.
- **Switch modules and fleets on or off** — covered by: none. `moduleEnabled` (off: `RemoveAllFleetsDirectly()`), `moduleFleets[i].fleetEnabled` (off: `RemoveFleetDirectly(int fleetIndex)`), `attackBuilding`, `attackRelay` (space), `autoReplenishFleet`.
- **Fleet type and fighters** — covered by: partly (`put_in_mecha` puts fighters in the hangar, not in ports). `ChangeFleetConfig` as above with `mecha.fighterStorage`; space types are `FleetProto.kMechaFleetSpaceIds[n]`.

### Dark Fog
- **Truce** — covered by: none. `public void AddTruceTime(long _truce_time)` (GameHistoryData.cs, ticks); end it with `dfTruceTimer = 0`. The window pays: `DSPGame.propertySystem.AddItemConsumption(long seedKey, int itemId, int count)` and `history.AddPropertyItemConsumption(int itemId, int count, bool banAchievement)` with false. Time = count / 6 × {1, 2, 5, 15, 30, 60} by matrix × 3600 ÷ difficulty (Torpid 0.5, Normal 1, Sharp 1.5, Rampage 2). **UI only: the payment itself, enough metadata, combat mode, aggressiveness above Passive.** The function alone gives time for nothing.
- **Raise or lower its aggressiveness** — covered by: none. `public void IncreaseDFAggressiveness(int propertyCostId, int propertyCostCount)`, `public void DecreaseDFAggressiveness(int propertyCostId, int propertyCostCount)`, item 6006. Cost by current level, Dummy to Rampage: raise 15, 15, 30, 60, 60, –; lower –, 60, 120, 180, 180, 180. It pays itself, but does not check there is enough (UI only). Free in sandbox (pass 0).
- For both, the player opens the window within 500 m of the communicator (`doodadManager.dfCommunicator`), at the home star, guide finished, combat mode (`UICommunicatorIndicator.IndicatorActive`): UI only.
- **Fill in a destroyed base's pit** — covered by: none. `public bool RemoveBasePit(int removeBasePitRuinId)` on `player.controller.actionBuild.reformTool` (BuildTool_Reform.cs). Costs 100,000 soil plus terrain, and foundations (1131); it checks both itself. Loaded planet.
- **Mute an attack alert** — covered by: none. `disableAssaultingAlert` 0, 1, 2 on `DFGBaseComponent` and `EnemyDFHiveSystem`.

---

## 4. Power
The settings are in section 1. There is no player action on a grid itself. What remains is reading, in section 10.

---

## 5. Research and metadata

- **Take research out of the queue** — covered by: none. `public void RemoveTechInQueue(int index)` (GameHistoryData.cs); it calls `VerifyTechQueue()` afterwards.
- **Change the order** — covered by: none. `public void SortTechQueue(int[] sortOrder)`. The array must be as long as `history.techQueue` and hold old indices. UI only: nothing before what it needs (`UIResearchQueue.UpdateDragging`). A wrong first entry leaves `currentTech = 0`: research stops without a word.
- **Pause and go on** — covered by: none. `public void PauseTechQueue()`, `public void ResumeTechQueue()`.
- **Buy research with metadata** — covered by: none. `public bool BuyoutTech(int techId)`. It checks metadata and prerequisites itself. UI only: hidden or obsolete research. **It bans achievements for this save; the game asks the first time.**
- **Turn metadata into items** — covered by: none. PropertySystem.cs: `public void RealizePropertyToInventory(long seedKey, int itemId, int count)`, `public void Realize6006AsVariousMatrixToInventory(long seedKey, int count)`, `public void Realize6006AsOtherItemToInventory(long seedKey, int itemId, int count, int rate)` (rate: 5201 → 20, 5206 → 60, 5202–5205 → 10). `seedKey` = `GameMain.data.GetClusterSeedKey()`. Check `public long GetItemAvaliableProperty(long seedKey, int itemId)` first; whether the functions check it was not confirmed.
- **Unlock everything (sandbox)** — covered by: partly (`unlock_research` by name). The tree's button calls `public void UnlockTechUnlimited(int techId, bool unlockedDirect)` for each.
- Trap for all metadata: `DSPGame.propertySystem` belongs to the player's account, not to the save, and has its own file. **Spending it in a test game can spend the player's real metadata** unless the test game has its own folder.

---

## 6. Starmap, names, notes and markers

- **Rename a planet or star** — covered by: none. `overrideName`, then `public void NotifyAstroNameChange(int astroId)` on `GameMain.galaxy`; for planets also `gameScenario.NotifyOnPlanetNameChange()`. Empty = own name.
- **Pin something on the map** — covered by: none. GameHistoryData.cs: `public void TogglePlanetPin(int planetId)`, `public void ToggleStarPin(int starId)`, `public void ToggleHivePin(int hiveId)` (hive astro id - 1000000), `public void ToggleDoodadObjPin(DoodadData doodad)`, or `SetPlanetPin(int planetId, EPin pin)` and its siblings (Auto, Show, Hide).
- **Show the way to something** — covered by: none. `player.navigation.indicatorAstroId` (star = id × 100; planet id; hive astro id), `indicatorDoodadObjId`, `indicatorEnemyId`. Good for guiding the player.
- **Highlight an ore on a planet** — covered by: none. `GameMain.preferences.SetVeinHighlightEnabled(planetId, EVeinType, bool)` **[unchecked]**.
- **Notes on a planet or star** — covered by: none. `public TodoModule AddTodoModule(ETodoModuleOwnerType ownerType, int ownerId)` on `gameData.galacticDigital` (owner Astro), then `content`, `hasReminder`, `contentColorIndex`; `public void RemoveTodoModule(int id)`.
- **Markers: name, text, tags, note** — covered by: none. A marker is a building. PlanetFactory.cs: `public void WriteMarkerName(int id, string name)`, `public void WriteMarkerWord(int id, string word)`, `public void WriteMarkerTags(int id, string tags)` (`;` between, no spaces or doubles: UI only), `public void WriteMarkerComment(int id, string comment)`. `id` is the marker's id in `factory.digitalSystem.markers`, not the entity's.
- **Markers: look, reach, tracking** — covered by: none. `icon`, `color`, `visibility` (None, InSight, LocalPlanet, LocalStar, EntireCluster) with `offline`, `detailLevel`; `public void SetHeight(EntityData[] _entityPool, float _height)` (clamped 5–37.5), `public void SetRadius(float _radius)` (clamped 0–5), `public void SetDigitalSignalId(int _digitalSignalId)`. Tracking: `public ref WarningData NewWarningData(int factoryId, int objectId, int signalId)` with 2401, `public void RemoveWarningData(int id)` (WarningSystem.cs).
- **Markers: Dark Fog attraction** — covered by: none. `public void SetDFAttractionFlags(bool _attractsDFRelay, bool _attractsDFTinder)` (MarkerComponent.cs). By its name it draws relays and seeds to the marker, so it is gameplay; the effect was not traced.

---

## 7. Session and sandbox

- **New game with chosen Dark Fog settings** — covered by: partly (`new_game`: defaults or none). On `GameDesc.combatSettings`: `aggressiveness` (-1, 0, 0.5, 1, 2, 3), `initialLevel` (0–10), `initialGrowth` (0–2), `initialColonize` (0.01–2), `maxDensity` (1–3), `growthSpeedFactor` (0.25–3), `powerThreatFactor`, `battleThreatFactor`, `battleExpFactor` (0.01–10).
- **Back to the main menu; quit** — covered by: none. `UIRoot.instance.backToMainMenu = true; DSPGame.EndGame();` and `DSPGame.ExitProgram()`. Whether they save or warn first was not confirmed: save before.
- **Goals: level, ignore one** — covered by: none. `gameDesc.goalLevel` (None, Off, Key, Full), then `goalLogic.NotifyOnGoalLevelChanged()`; one goal: `stage = EGoalStage.Ignored`, `isManualIgnore = true`.
- **Infinite energy, infinite soil, spheres that build themselves (sandbox)** — covered by: none. `public void RegFeatureKey(int featureId)`, `public void UnregFeatureKey(int featureId)` (GameHistoryData.cs): 1100000, 1100001, 1100002. The buttons show only when `GameMain.sandboxToolsEnabled` (UI only).
- **Set soil (sandbox)** — covered by: none. `public void SetSandCount(long newSandCount, ESandSource sandSource)` (Player.cs).
- **Fast travel (sandbox)** — covered by: none. `player.controller.actionSail.StartFastTravelToPlanet(PlanetData)`, `StartFastTravelToUPosition(VectorLF3)`. UI only: sandbox, not warping.
- **Place, resize, remove veins (sandbox)** — covered by: none. `PlayerAction_Plant.PlantVeinFinally()` follows the cursor. Directly: `AssignGroupIndexForNewVein(ref …)`, `public int AddVeinData(VeinData vein)`, model and collider, `RecalculateVeinGroup`; removal `public void RemoveVeinWithComponents(int id)`, then `RecalculateAllVeinGroups()` (PlanetFactory.cs).
- **Clear the inventory; get a set of useful items (sandbox)** — covered by: partly (`give_items`, `remove_items`, one item at a time). `UIReplicatorWindow.OnSandboxClearPlayerPackage`, `OnSandboxGetUsefulItems`.
- **Sandbox switches** — covered by: none. `GameMain.preferences.sandboxIsDirectlyObtain`, `instantDismantle`, `fastBuildBatchSize` (0, 1, 5, 10, 50, 100, 1000).
- Game speed: I found no player control for it, but did not search for one specifically.

---

## 8. The rest

- **Save an area as a blueprint** — covered by: none. `public static void GenerateBlueprintData(BlueprintData _blueprintData, PlanetData _planet, PlanetAuxData _auxData, int[] _objIds, int _objCount, float _divideLongitude, uint[] _reformIds, bool hasReform)` (BlueprintUtils.cs), on `BlueprintData.CreateNew()`, then `CheckBuildingData()`. `BuildTool_BlueprintCopy` marks an error first for sorters that fail `public bool CheckInserterDataLegal(int _objId)`. Save with `public bool SaveBlueprintData(string _fileName, out Exception exception)`. Local planet: `_auxData` is `actionBuild.planetAux`.
- **Edit blueprints in the library** — covered by: none in the mod (offline tools exist). `public static BlueprintData CreateFromFile(string _fileName)`, `shortDesc`, `desc`, icons, `layout`, `RemoveBuildings(int _itemId)`, `RemoveReforms(int _type)`; move and delete are file operations.
- **Dismantle or upgrade an area or a whole chain** — covered by: partly (`dismantle`, `upgrade`: lists of ids). Same functions per object. The game asks before removing a box, tank, station or battle base whose contents don't fit; `DoDismantleObject` itself doesn't ask. `factoryStorage.TryTakeBackItems_Storage(player.package, storageId)` is what the game tries first.
- **Item checklist** — covered by: none. `player.itemChecklist.pages`, `CreatePageFromItems` **[unchecked]**.
- **Statistics dashboard: add or remove charts** — covered by: none. `CustomCharts`, `AddChartWithAutoPosition` **[unchecked]**.
- **Hide or focus an alert** — covered by: none. `BroadcastData.hidden`, `.focused` in `warningSystem.broadcasts`.
- **Queued walking and mining orders** — covered by: partly (`walk_to`, `mine_by_hand`). `public void Order(OrderNode order, bool multiple)` (Player.cs) with `public static OrderNode MoveTo(Vector3 target)` or `public static OrderNode MineTarget(Vector3 target, EObjectType objType, int objId, Vector3 _objPos)`; true queues. The types Attack, Build and Remove exist, but `PlayerAction_Rts` never gives them.

---

## 9. Being built now: the distinct player actions, for checking

### Belts and sorters
- Belt from point to point, or from and into a building; pick the path shape; raise and lower; tilt left and right; level at zero; snap to ground or not; replace an existing belt. `BuildTool_Path`: `public bool ConfirmOperation(bool condition)`, `public void CreatePrebuilds()`.
- Sorters: `BuildTool_Inserter.CreatePrebuilds()`. Add-ons on belts: `BuildTool_Addon.CreatePrebuilds()`, with rotate and model style.
- Other buildings: rotate, switch model style, grid snap, drag a row or rectangle, spacing. `BuildTool_Click.CreatePrebuilds()`.
- Upgrade and dismantle with a filter (belts, sorters, buildings), over an area, along a chain.
- After building: which item a station's output belt carries, belt signs, reversing, sorter filter, splitter priority (section 1).
- `BuildTool_Path.CreatePrebuilds()` takes items from the hand first, then the inventory; I saw no check of `condition` in it, so check before calling.

### Terrain and foundations
- Flatten with a brush of 1–10, with a foundation type and colour, a decal type, or the "remove" type. Cost: foundations (1131) and soil; soil can also be gained.
- Restore the ground: `public int RestoreTerrainReform(Vector3 center, float radius, int reformSize, bool veinBuried, float fade0 = 3f)`. Returns foundations; the tool adds them with `AddHandItemCount_Unsafe`, so it assumes foundations are in the hand.
- Bury veins or raise them again: `reformTool.buryVeins`. Keep plants: `reformTool.keepVeges`.
- Type and colour of what is laid: `platformSystem.SetReformType(int index, int type)`, `SetReformColor(int index, int color)`, after `EnsureReformData()`. Custom colours: `UIReformSelect.OnColorSelectCustomClicked`.
- Draw in a line (`VFInput._reformLineDrawing`).
- Whole planet: `public void PlanetReformAll(int type, int color, bool bury, bool keepVeges)`, `public void PlanetReformRevert()`. The button handlers pay nothing; whether the buttons are sandbox-only was not confirmed.
- Fill in a base's pit (section 3). Foundations inside a pasted blueprint.
- After laying: `public void RefreshPlantersAfterReform()`. UI only: within `mecha.buildArea`.

### Dyson spheres
- Layers: add `public bool QueryLayerRadius(ref float orbitRadius, out float orbitAngularSpeed)`, then `public DysonSphereLayer AddLayer(float orbitRadius, Quaternion orbitRotation, float orbitAngularSpeed)` (at most 10, else null); remove `public void RemoveLayer(int id)` (the game asks, then clears it with `RemoveAllStructure()`); clear only; turn: `layer.targetOrbitRotation = q; layer.InitOrbitRotation(layer.orbitRotation, q)`.
- Nodes `public int NewDysonNode(int protoId, Vector3 pos)`, frames `public int NewDysonFrame(int protoId, int nodeAId, int nodeBId, bool euler)`, shells `public int NewDysonShell(int protoId, List<int> nodeIds)`, removal `RemoveDysonNode(int nodeId)`, `RemoveDysonFrame(int frameId)`, `RemoveDysonShell(int shellId)`. **UI only for nodes: latitude ≤ `history.dysonNodeLatitude`, squared distance of directions to other nodes ≥ 0.00511, clear of frames and shells.** The frame brush has its own checks (latitude, crossings), not read in full.
- Change the design of nodes, frames, shells (`protoId`; frames add `DysonSphereSegmentRenderer.nodeProtoCount`), then `modelRenderer.RebuildModels()`; shells `SetProtoId` + `SetMaterialStaticVars()`.
- Paint nodes, frames, shells and the grid; brush size, eraser, brightness; `SetPaintingGrid(int gridMode)`, `SetPaintingData(Color32[] colors)`.
- Swarm orbits: add (at most 20; `NewOrbit` returns -1, which `sail_orbit` doesn't check), change `public void EditOrbit(int orbitId, float radius, Quaternion rotation)`, switch `public void SetOrbitEnable(int orbitId, bool enabled)` (ignores orbit 1), remove `public void RemoveOrbit(int orbitId)` (UI only: an orbit with sails is switched off instead), colour `public void SetOrbitColor(int orbitId, Vector4 hsva)`. The window calls `public void QuerySwarmRadius(ref float orbitRadius)` first; `sail_orbit` doesn't.
- Sails: `public void RemoveSailsByOrbit(int orbitId)` (-1 all, 0 strays, 30 is a special case of its own button). Never expire: `public void SetAllSailsEternal()`.
- Blueprints of a sphere, its layers, one layer or the swarm: `public DysonBlueprintDataIOError FromBase64String(string str64Data, EDysonBlueprintType requestType, DysonSphere sphere, DysonSphereLayer layer = null)`; make one with `public bool GenerateBlueprintCode(EDysonBlueprintType _type, DysonSphere _dysonSphere, DysonSphereLayer singleLayer = null)`. UI only: the target has no nodes. **Probably the fastest way to a whole sphere.**

### Events
The `events` tool covers attack (ground bases), built, destroyed, enemy, landed, left, mecha, power, removed, research,
saved, started, vein. The game also tells the player about these, and the tool doesn't:
- Attacks from space: hives sending units, relays on the way (`DFRelayComponent.stage`, `targetAstroId`), and threat near its limit (`evolve.threat`, `evolve.maxThreat`).
- The announcements themselves: `warningSystem.broadcasts` (`BroadcastData.vocal`, `astroId`, `count`), and `criticalWarnings`.
- Building alarms (`warningPool`), goals reached, hand crafting finished.

---

## 10. Seen by the player, read by no tool

- **Mecha**: health `mecha.hp`, `hpMax`; shield `energyShieldEnergy`, `energyShieldCapacity`; burst `energyShieldBurstProgress`; burning fuel `reactorItemId`, `reactorEnergy`; `warpStorage`, `ammoStorage`, `bombStorage`, `fighterStorage`; `laserEnergy`; drones `constructionModule`.
- **Mecha fleets**: `moduleFleets[i]` (`fleetId`, `inCommand`, `fleetEnabled`, `fighters[].itemId`, `.count`) and `FleetComponent` (`target`, `dispatch`).
- **Carriers on the way**: `s.workDroneDatas` (DroneData: `itemId`, `itemCount`, `endId`, `t`, `maxt`, `direction`), `s.workShipDatas` (ShipData: `planetA`, `planetB`, `otherGId`, `itemId`, `itemCount`, `stage`, `direction`, `warperCnt`), `d.workCourierDatas`.
- **Bases on a planet**: `factory.enemySystem.bases.buffer[id]`: `evolve.level`, `.threat`, `.maxThreat`, `.waves`; `hiveAstroId`, `relayId`, `hasAssaultingUnit`, `totalUnitCount`.
- **Hives and relays**: `EnemyDFHiveSystem`: `starData`, `displayName`, `isAlive`, `evolve`, `relayCount`, `tinderCount`, `totalUnitCount`, `matterProduction`, `matterConsumption`; the next one is `nextSibling`. `relays` → `DFRelayComponent` (`targetAstroId`, `baseState`, `stage`).
- **Dark Fog rules in force**: `history.combatSettings`, `dfTruceTimer`, `minimalDifficulty`, `currentPropertyMultiplier`.
- **Alarms in all**: `warningSystem.warningCounts`, `warningSignals`, `warningPool[i]` (`signalId`, `detailId1`, `factoryId`, `objectId`, `localPos`). `buildings` shows them per planet.
- **Defence of a planet**: `defenseSystem.engagingTurretTotalCount`; turrets `itemCount`, `bulletCount`, `totalKillCount`, `supernovaTick`; shield `PlanetATField.energy`, `energyMax`, `globeFillRatio`.
- **Statistics**: `KillStatistics` (`starKillStatPool`, `factoryKillStatPool`, `mechaKillStat`); the power, Dyson and research tabs (only production is read).
- **Metadata**: `GetItemTotalProperty(int itemId)`, `GetItemAvaliableProperty(long seedKey, int itemId)`.
- **Power**: accumulators `curEnergy`, `maxEnergy`; exchangers `state`, `emptyCount`, `fullCount`; per grid `energyExchanged`, `energyCharge`, `energyDischarge`; reach of poles (fields not looked up).
- **Belts**: items on them (`CargoPath.buffer`); a monitor's `cargoFlow`.
- **Dyson detail**: progress of each node, frame and shell, rockets on the way, sails' remaining life (`dyson` only counts).
- **Litter and loot**: `trashSystem.container.trashObjPool`, `trashDataPool`.
- **Markers, notes, pins, names of buildings; goals** (`GoalData.currentValue`, `targetValue`); collected plants (`player.vegetableCollection`).

---

## Left out, and why
Not gameplay: language, graphics, sound and key settings, performance panels, achievements, Milky Way uploads, tutorials
and the guide, the mecha appearance editor, camera, view filters and layer visibility, item tips, credits, test classes
(`Test*`). Window handling is left out unless a rule lives in it. Values that exist only in Unity prefabs (some slider ends)
can't be read from this source and are marked where they matter.
