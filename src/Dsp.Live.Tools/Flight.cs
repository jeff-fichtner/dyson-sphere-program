using System;
using System.Reflection;
using Dsp.Live.Protocol;
using HarmonyLib;
using UnityEngine;

namespace Dsp.Live.Tools
{
    /// <summary>
    /// Flies the mecha from planet to planet: steers its speed toward the destination each physics step, no
    /// harder than its thrusters allow, and pays for every change of speed through the game's own energy use.
    /// </summary>
    public sealed class Flight : MonoBehaviour
    {
        /// <summary>Height above the ground where flying becomes space flight, in metres; a planet's air ends there.</summary>
        private const float SpaceAltitude = 49;

        private const double StepsPerSecond = 60;

        /// <summary>How much of the thrusters' pull braking counts on; the rest corrects the course.</summary>
        private const double BrakingShare = 0.5;

        /// <summary>Counts down from the last steering key; with none held the game keeps the mecha in its orbit, against any thrust.</summary>
        private static readonly FieldInfo SinceInput = typeof(PlayerMove_Sail)
            .GetField("input_cd", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new MissingFieldException(nameof(PlayerMove_Sail), "input_cd");

        /// <summary>Below this share of its energy the mecha lands where it is: without energy it falls, and a fall destroys it.</summary>
        private const double EnergyToLand = 0.15;

        private static readonly Harmony Patches = new Harmony("dsp.live.flight");

        private static Flight? _instance;

        private PlanetData _destination = null!;
        private double _topSpeed;
        private bool _landing;

        public static Flight? Current
        {
            get
            {
                return _instance;
            }
        }

        public PlanetData Destination
        {
            get
            {
                return _destination;
            }
        }

        /// <summary>Whether the mecha is on its way down, at the destination or after giving up.</summary>
        public bool Landing
        {
            get
            {
                return _landing;
            }
        }

        public double MetresLeft
        {
            get
            {
                return HeightAbove(_destination, GameMain.mainPlayer);
            }
        }

        public static void Depart(PlanetData destination, double topSpeed)
        {
            Stop();
            var holder = new GameObject("Dsp.Live flight");
            DontDestroyOnLoad(holder);
            _instance = holder.AddComponent<Flight>();
            _instance._destination = destination;
            _instance._topSpeed = topSpeed;
            Patches.PatchAll(typeof(Controls));
        }

        /// <summary>Gives up and lands gently on the planet the mecha is over.</summary>
        public static void Land()
        {
            if (_instance == null)
            {
                Depart(GameMain.localPlanet, 0);
            }
            _instance!._landing = true;
        }

        [LiveUnload]
        public static void Stop()
        {
            if (_instance != null)
            {
                Patches.UnpatchSelf();
                Destroy(_instance.gameObject);
                _instance = null;
            }
        }

        private void FixedUpdate()
        {
            if (!GameMain.isRunning || GameMain.isPaused)
            {
                return;
            }
            var player = GameMain.mainPlayer;
            if (player.planetData != null && (player.planetId == _destination.id || player.mecha.coreEnergy < player.mecha.coreEnergyCap * EnergyToLand))
            {
                _landing |= !OnGround(player) && HeightAbove(player.planetData, player) < SpaceAltitude * 2.5;
            }
            switch (player.movementState)
            {
                case EMovementState.Sail when _landing && player.planetData is { } ground && HeightAbove(ground, player) < SpaceAltitude * 2.5:
                    GoOver(player, EMovementState.Fly);
                    break;
                case EMovementState.Sail:
                    Steer(player);
                    break;
                case EMovementState.Fly when _landing:
                    var fly = player.controller.actionFly;
                    fly.targetAltitude = Math.Max(fly.currentAltitude - 4, 0);
                    break;
                case EMovementState.Fly:
                    Climb(player);
                    break;
                case EMovementState.Walk when _landing:
                case EMovementState.Drift when _landing:
                    Stop();
                    break;
                case EMovementState.Walk:
                case EMovementState.Drift:
                    player.controller.actionFly.ResetFlyState();
                    GoOver(player, EMovementState.Fly);
                    break;
            }
        }

        private static bool OnGround(Player player)
        {
            return player.movementState is EMovementState.Walk or EMovementState.Drift;
        }

        private static double HeightAbove(PlanetData planet, Player player)
        {
            return (player.uPosition - planet.uPosition).magnitude - planet.realRadius;
        }

        /// <summary>Rises to the edge of the air and goes over to space flight there, as a held climb key does.</summary>
        private static void Climb(Player player)
        {
            var controller = player.controller;
            controller.actionFly.targetAltitude = Math.Min(controller.actionFly.currentAltitude + 5, SpaceAltitude + 5);
            if (controller.actionFly.currentAltitude > SpaceAltitude)
            {
                GoOver(player, EMovementState.Sail);
                controller.actionSail.ResetSailState();
                GameCamera.instance.SyncForSailMode();
                GameMain.gameScenario.NotifyOnSailModeEnter();
            }
        }

        /// <summary>Changes how the mecha moves, outside the controller's own step, which starts from the player's state.</summary>
        private static void GoOver(Player player, EMovementState state)
        {
            player.movementState = state;
            player.controller.movementStateInFrame = state;
        }

        private void Steer(Player player)
        {
            var sail = player.controller.actionSail;
            if (Leaving(player))
            {
                return;
            }
            SinceInput.SetValue(sail, 1.0);
            var change = CourseChange(player, sail.max_acc / StepsPerSecond);
            sail.UseSailEnergy(ref change, 1);
            player.uVelocity += change;
        }

        /// <summary>Holds the key for full thrust, looking away from the planet, while the mecha leaves it.</summary>
        private static class Controls
        {
            [HarmonyPrefix]
            [HarmonyPatch(typeof(PlayerMove_Sail), nameof(PlayerMove_Sail.GameTick))]
            private static void Thrust(PlayerMove_Sail __instance)
            {
                var player = __instance.player;
                if (_instance == null || _instance._landing || player.movementState != EMovementState.Sail || !_instance.Leaving(player))
                {
                    return;
                }
                var up = (player.uPosition - player.planetData!.uPosition).normalized;
                player.controller.input0 = new Vector4(0, 1, 0, 0);
                player.controller.fwdRayUDir = up;
            }
        }

        /// <summary>
        /// Whether the planet the mecha leaves still pulls hard. There the air brakes the mecha, and only the
        /// game's own thrust is strong enough.
        /// </summary>
        private bool Leaving(Player player)
        {
            return player.planetData != null
                && player.planetId != _destination.id
                && player.controller.universalGravity.magnitude > player.controller.actionSail.max_acc * 0.4;
        }

        private static VectorLF3 Speed(PlanetData planet)
        {
            return (planet.uPositionNext - planet.uPosition) * StepsPerSecond;
        }

        private VectorLF3 CourseChange(Player player, double most)
        {
            var altitude = MetresLeft;
            var direction = AwayFromGround(player, (_destination.uPosition - player.uPosition).normalized);
            var braking = Math.Sqrt(2 * most * StepsPerSecond * BrakingShare * Math.Max(altitude - SpaceAltitude / 2, 0));
            var change = Speed(_destination) + direction * Math.Min(_topSpeed, braking + 10) - player.uVelocity;
            return change.magnitude > most ? change.normalized * most : change;
        }

        /// <summary>Bends the course outward while it would lead through the planet the mecha is leaving.</summary>
        private VectorLF3 AwayFromGround(Player player, VectorLF3 direction)
        {
            var origin = player.planetData;
            if (origin == null || origin == _destination)
            {
                return direction;
            }
            var outward = player.uPosition - origin.uPosition;
            var up = outward.normalized;
            var nearest = (outward - direction * VectorLF3.Dot(outward, direction)).magnitude;
            var clear = VectorLF3.Dot(outward, direction) > 0 || nearest > origin.realRadius * 1.6;
            return clear ? direction : (direction + up * 1.5).normalized;
        }
    }
}
