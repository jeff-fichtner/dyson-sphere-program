using Dsp.Extract;
using UnityEngine;

namespace Dsp.GameCode;

/// <summary>Stands the player somewhere else, as the game's own fast travel leaves them.</summary>
internal static class PlayerMove
{
    /// <summary>How far above a gas giant the game sets a traveller down.</summary>
    private const float AboveGas = 20;

    public static void Make(GameData game, PlanetData planet, MovePlayer move, List<SaveChange> changes)
    {
        if (move.Latitude is null != move.Longitude is null)
        {
            throw new ArgumentException("A place needs both its latitude and its longitude");
        }
        var player = game.mainPlayer;
        if (!player.isAlive)
        {
            throw new InvalidOperationException("The mecha is destroyed in this save; it has to be rebuilt in the game before it can be moved");
        }
        if (player.warping)
        {
            throw new InvalidOperationException("The player is warping in this save; there is no moving them out of it");
        }
        var old = Describe(game);
        Ground.Make(planet);
        var gas = planet.type == EPlanetType.Gas;
        var direction = move.Latitude is null ? Ground.BirthPoint(planet).normalized : Places.Direction(move.Latitude.Value, move.Longitude!.Value);
        var place = direction * (gas ? planet.realRadius + AboveGas : Places.Surface(planet, direction));
        RefuseInside(game, planet, place);
        var turn = Maths.SphericalRotation(place, 0f);

        Hidden.Set(typeof(GameData), game, nameof(GameData.localStar), planet.star);
        Hidden.Set(typeof(GameData), game, nameof(GameData.localPlanet), planet);
        player.planetId = planet.id;
        player.transform.localPosition = place;
        player.transform.localRotation = turn;
        player.uPosition = planet.uPosition + (VectorLF3)(planet.runtimeRotation * place);
        player.uRotation = planet.runtimeRotation * turn;
        player.uVelocity = VectorLF3.zero;
        player.movementState = gas ? EMovementState.Fly : EMovementState.Walk;
        player.ClearOrders();
        var now = Describe(game);
        if (now != old)
        {
            changes.Add(new SaveChange("player", "stands", old, now));
        }
    }

    /// <summary>The game pushes a player out of a building in ways of its own, so none is put into one.</summary>
    private static void RefuseInside(GameData game, PlanetData planet, Vector3 place)
    {
        const float Body = 1;
        if (planet.factory is null)
        {
            return;
        }
        using var ground = new PlanetUnderfoot(game, planet, toBuild: false);
        foreach (var shape in UnityPhysics.Standing(place + (place.normalized * Body), Body))
        {
            if (shape.objType == EObjectType.None && planet.factory.entityPool[shape.objId] is { beltId: 0, inserterId: 0 } building)
            {
                throw new InvalidOperationException($"{LDB.items.Select(building.protoId).name} {building.id} stands at {Places.Name(place)}; name a place beside it");
            }
        }
    }

    private static string Describe(GameData game)
    {
        var player = game.mainPlayer;
        return player.planetId == 0
            ? $"in space{(game.localStar is null ? "" : $" near {game.localStar.displayName}")}"
            : $"{game.galaxy.PlanetById(player.planetId).displayName} ({player.planetId}) at {Places.Name(player.position)}";
    }
}
