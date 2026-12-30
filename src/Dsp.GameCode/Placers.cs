using Dsp.Live.Tools;
using UnityEngine;

namespace Dsp.GameCode;

/// <summary>One of the game's tools to build with, holding what is to be built.</summary>
internal interface IPlacer : IDisposable
{
    /// <summary>What it would build where it was last put, each with the game's answer.</summary>
    IReadOnlyList<BuildPreview> Placed { get; }

    void PutAt(Vector3 place);

    bool Check();

    void CreatePrebuilds();
}

/// <summary>The game's blueprint tool. The game takes no blueprint on a gas giant.</summary>
internal sealed class BlueprintPlacer(BlueprintData blueprint, int quarterTurns) : IPlacer
{
    private readonly BlueprintPaster _paster = new();

    public IReadOnlyList<BuildPreview> Placed => _paster.Placed;

    public void PutAt(Vector3 place)
    {
        _paster.PutAt(blueprint, place, quarterTurns);
        foreach (var building in Placed)
        {
            // Only what has a model is shown before it is built, and only what is shown is in the way of the rest.
            building.needModel = UnityResources.HasModel(building.desc.prefab);
        }
    }

    public bool Check()
    {
        return _paster.Check();
    }

    public void CreatePrebuilds()
    {
        _paster.CreatePrebuilds();
    }

    public void Dispose()
    {
        _paster.Dispose();
    }
}

/// <summary>The game's tool for a single building, as it works over a gas giant, where only what is made for one can be built.</summary>
internal sealed class GasPlacer : BuildTool_Click, IPlacer
{
    /// <summary>How far above a gas giant its buildings hang, as a part of its radius.</summary>
    private const float Height = 0.025f;

    private readonly ItemProto _item;
    private readonly float _yaw;
    private readonly bool _paid;

    /// <param name="paid">The building comes out of what the player carries; otherwise it costs nothing.</param>
    public GasPlacer(ItemProto item, float yaw, bool paid)
    {
        if (!item.BuildInGas)
        {
            throw new InvalidOperationException($"The game doesn't build {item.name} on a gas giant");
        }
        _item = item;
        _yaw = yaw;
        _paid = paid;
        _Init(GameMain.data);
        SetFactoryReferences();
    }

    public IReadOnlyList<BuildPreview> Placed => buildPreviews;

    public void PutAt(Vector3 place)
    {
        cursorTarget = planet.aux.Snap(place, true);
        cursorValid = true;
        var above = cursorTarget + (cursorTarget.normalized * planet.realRadius * Height);
        var turn = Maths.SphericalRotation(above, _yaw);
        // This tool builds only within the player's reach; the player is put back with the planet.
        player.transform.localPosition = above;
        buildPreviews.Clear();
        buildPreviews.Add(new BuildPreview
        {
            item = _item,
            desc = _item.prefabDesc,
            lpos = above,
            lpos2 = above,
            lrot = turn,
            lrot2 = turn,
            condition = EBuildCondition.Ok,
        });
    }

    public bool Check()
    {
        // The tool counts down what it may use from a copy of the inventory.
        tmpPackage = new StorageComponent(1);
        if (!_paid || player.package.GetItemCount(_item.ID) > 0)
        {
            tmpPackage.AddItemStacked(_item.ID, 1, 0, out _);
        }
        return CheckBuildConditions();
    }

    public void Dispose()
    {
        _Free();
    }
}
