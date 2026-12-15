using System;
using System.Collections.Generic;
using System.Linq;

namespace Dsp.Live.Tools
{
    /// <summary>A building is an entity with parts, each in its own pool of the factory. This finds them and their paths.</summary>
    internal static class BuildingParts
    {
        public static IEnumerable<(string Path, object? Value)> Of(PlanetFactory factory, int id)
        {
            var entity = factory.entityPool[id];
            var cargo = factory.cargoTraffic;
            var system = factory.factorySystem;
            var power = factory.powerSystem;
            var defense = factory.defenseSystem;
            var root = $"GameMain.galaxy.PlanetById({factory.planetId}).factory";
            var parts = new (int Id, string Pool, Func<int, object?> Read)[]
            {
                (entity.beltId, "cargoTraffic.beltPool", i => cargo.beltPool[i]),
                (entity.splitterId, "cargoTraffic.splitterPool", i => cargo.splitterPool[i]),
                (entity.monitorId, "cargoTraffic.monitorPool", i => cargo.monitorPool[i]),
                (entity.spraycoaterId, "cargoTraffic.spraycoaterPool", i => cargo.spraycoaterPool[i]),
                (entity.pilerId, "cargoTraffic.pilerPool", i => cargo.pilerPool[i]),
                (entity.storageId, "factoryStorage.storagePool", i => Here.Contents(factory.factoryStorage.storagePool[i])),
                (entity.tankId, "factoryStorage.tankPool", i => factory.factoryStorage.tankPool[i]),
                (entity.minerId, "factorySystem.minerPool", i => system.minerPool[i]),
                (entity.inserterId, "factorySystem.inserterPool", i => system.inserterPool[i]),
                (entity.assemblerId, "factorySystem.assemblerPool", i => system.assemblerPool[i]),
                (entity.fractionatorId, "factorySystem.fractionatorPool", i => system.fractionatorPool[i]),
                (entity.ejectorId, "factorySystem.ejectorPool", i => system.ejectorPool[i]),
                (entity.siloId, "factorySystem.siloPool", i => system.siloPool[i]),
                (entity.labId, "factorySystem.labPool", i => system.labPool[i]),
                (entity.stationId, "transport.stationPool", i => factory.transport.stationPool[i]),
                (entity.dispenserId, "transport.dispenserPool", i => factory.transport.dispenserPool[i]),
                (entity.powerNodeId, "powerSystem.nodePool", i => power.nodePool[i]),
                (entity.powerGenId, "powerSystem.genPool", i => power.genPool[i]),
                (entity.powerConId, "powerSystem.consumerPool", i => power.consumerPool[i]),
                (entity.powerAccId, "powerSystem.accPool", i => power.accPool[i]),
                (entity.powerExcId, "powerSystem.excPool", i => power.excPool[i]),
                (entity.turretId, "defenseSystem.turrets.buffer", i => defense.turrets.buffer[i]),
                (entity.beaconId, "defenseSystem.beacons.buffer", i => defense.beacons.buffer[i]),
                (entity.fieldGenId, "defenseSystem.fieldGenerators.buffer", i => defense.fieldGenerators.buffer[i]),
                (entity.battleBaseId, "defenseSystem.battleBases.buffer", i => defense.battleBases.buffer[i]),
            };
            return parts
                .Where(p => p.Id > 0)
                .Select(p => ($"{root}.{p.Pool}[{p.Id}]", p.Read(p.Id)));
        }
    }
}
