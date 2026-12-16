using System;
using Dsp.Live.Protocol;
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

        private static Flight? _instance;

        private PlanetData _destination = null!;
        private double _topSpeed;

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

        public double MetresLeft
        {
            get
            {
                return (_destination.uPosition - GameMain.mainPlayer.uPosition).magnitude - _destination.realRadius;
            }
        }

        public static void Start(PlanetData destination, double topSpeed)
        {
            Stop();
            var holder = new GameObject("Dsp.Live flight");
            DontDestroyOnLoad(holder);
            _instance = holder.AddComponent<Flight>();
            _instance._destination = destination;
            _instance._topSpeed = topSpeed;
        }

        [LiveUnload]
        public static void Stop()
        {
            if (_instance != null)
            {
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
            switch (player.movementState)
            {
                case EMovementState.Sail:
                    Steer(player);
                    break;
                case EMovementState.Fly when player.planetId == _destination.id:
                    player.controller.actionFly.targetAltitude = 0;
                    Stop();
                    break;
                case EMovementState.Walk when player.planetId == _destination.id:
                    Stop();
                    break;
                case EMovementState.Walk:
                    player.controller.actionFly.ResetFlyState();
                    GoOver(player, EMovementState.Fly);
                    break;
                case EMovementState.Fly:
                    Climb(player);
                    break;
            }
        }

        /// <summary>Rises to the edge of the air and goes over to space flight there, as a held climb key does.</summary>
        private static void Climb(Player player)
        {
            var controller = player.controller;
            controller.actionFly.targetAltitude = SpaceAltitude + 10;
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
            if (player.mecha.coreEnergy < player.mecha.coreEnergyCap * 0.02)
            {
                return;
            }
            if (player.planetId == _destination.id && MetresLeft < SpaceAltitude)
            {
                GoOver(player, EMovementState.Fly);
                return;
            }
            var most = sail.max_acc / StepsPerSecond;
            var change = Leaving(player) ? AlongOrbit(player) * most : CourseChange(player, most);
            sail.UseSailEnergy(ref change, 1);
            player.uVelocity += change;
        }

        /// <summary>Whether the planet the mecha leaves still pulls harder than the thrusters can make up for with a margin.</summary>
        private bool Leaving(Player player)
        {
            return player.planetData != null
                && player.planetId != _destination.id
                && player.controller.universalGravity.magnitude > player.controller.actionSail.max_acc * 0.4;
        }

        /// <summary>
        /// The way to escape a planet whose pull is stronger than the thrusters: faster along the orbit the mecha is
        /// in, and a little outward, until that speed carries it off.
        /// </summary>
        private static VectorLF3 AlongOrbit(Player player)
        {
            var origin = player.planetData;
            var up = (player.uPosition - origin.uPosition).normalized;
            var speed = player.uVelocity - Speed(origin);
            var level = speed - up * VectorLF3.Dot(speed, up);
            return (level.normalized + up * 0.5).normalized;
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
