using System;
using System.Linq;
using System.Reflection;
using Dsp.Live.Protocol;
using HarmonyLib;
using UnityEngine;

namespace Dsp.Live.Tools
{
    /// <summary>
    /// Flies the mecha to a planet or to the Dark Fog's communicator: steers its speed toward the destination each physics step, no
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

        /// <summary>After this many steps at one height something holds the mecha: a machine's arm above it, or a roof below.</summary>
        private const int WedgedSteps = 120;

        private const float StepAsideMetres = 6;

        /// <summary>The mecha comes down no nearer than this to a base of the Dark Fog, whose units would shoot it.</summary>
        private const float BaseMetres = 180;

        /// <summary>How high it flies while it gets away from one.</summary>
        private const float PassingAltitude = 40;

        /// <summary>Warping isn't worth a warper below this distance, in metres: ten minutes of flight at 250 metres a second.</summary>
        public const double LeastWarpMetres = 150000;

        /// <summary>The warp ends this far above the destination at the latest, in metres.</summary>
        private const double WarpEndMetres = 4000;

        /// <summary>How far off its course the mecha may look when it starts to warp, as a cosine: about one degree.</summary>
        private const double Aimed = 0.9998;

        /// <summary>The course keeps this many radii of a star away from its centre.</summary>
        private const double StarRadii = 4;

        /// <summary>How near the mecha stays to the communicator. The game deals with the player within 500 metres.</summary>
        private const double BesideMetres = 250;

        private static readonly Harmony Patches = new Harmony("dsp.live.flight");

        private static Flight? _instance;

        private GameData _game = null!;
        private PlanetData? _planet;
        private DoodadData? _communicator;
        private VectorLF3 _seenAt;
        private long _seenTick;
        private VectorLF3 _speedSeen;
        private double _topSpeed;
        private bool _landing;
        private bool _warp;
        private string? _noWarp;
        private float _height;
        private int _stepsAtHeight;
        private int _stepsAside;

        public static Flight? Current
        {
            get
            {
                return _instance;
            }
        }

        public string Destination
        {
            get
            {
                return _planet?.displayName ?? "the Dark Fog's communicator";
            }
        }

        /// <summary>Whether the mecha is at the communicator, whose speed the flight then keeps it at.</summary>
        public bool Beside
        {
            get
            {
                return _communicator != null && !GameMain.mainPlayer.warping && MetresLeft < 0;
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

        /// <summary>Why the mecha doesn't warp although it should; null when nothing is in the way.</summary>
        public string? NoWarp
        {
            get
            {
                return _noWarp;
            }
        }

        public double MetresLeft
        {
            get
            {
                var player = GameMain.mainPlayer;
                return _planet != null ? HeightAbove(_planet, player) : (player.uPosition - Goal).magnitude - BesideMetres;
            }
        }

        private VectorLF3 Goal
        {
            get
            {
                return _planet?.uPosition ?? _communicator!.uPosition;
            }
        }

        private StarData GoalStar
        {
            get
            {
                return _planet?.star ?? _communicator!.nearStar;
            }
        }

        public static void Depart(PlanetData destination, double topSpeed, bool warp = false)
        {
            Start(topSpeed, warp)._planet = destination;
        }

        /// <summary>Flies to the communicator and keeps the mecha beside it, in space.</summary>
        public static void Depart(DoodadData communicator, double topSpeed, bool warp)
        {
            var flight = Start(topSpeed, warp);
            flight._communicator = communicator;
            flight._seenAt = communicator.uPosition;
            flight._seenTick = GameMain.gameTick;
        }

        private static Flight Start(double topSpeed, bool warp)
        {
            Stop();
            var holder = new GameObject("Dsp.Live flight");
            DontDestroyOnLoad(holder);
            _instance = holder.AddComponent<Flight>();
            _instance._game = GameMain.data;
            _instance._topSpeed = topSpeed;
            _instance._warp = warp;
            Patches.PatchAll(typeof(Controls));
            return _instance;
        }

        /// <summary>Gives up and lands gently on the planet the mecha is over; in space, where there is none, it only gives up.</summary>
        public static void Land()
        {
            if (GameMain.localPlanet != null)
            {
                if (_instance == null)
                {
                    Depart(GameMain.localPlanet, 0);
                }
                _instance!._landing = true;
            }
            else if (_instance != null)
            {
                Stop();
            }
            else
            {
                throw new ToolException("There is no planet below to land on; name one to fly to");
            }
        }

        [LiveUnload]
        public static void Stop()
        {
            if (_instance != null)
            {
                if (GameMain.mainPlayer is { } player)
                {
                    player.warpCommand = false;
                }
                Patches.UnpatchSelf();
                Destroy(_instance.gameObject);
                _instance = null;
            }
        }

        private void FixedUpdate()
        {
            if (GameMain.data != _game)
            {
                // Another game was opened; its mecha isn't under way.
                Stop();
                return;
            }
            if (!GameMain.isRunning || GameMain.isPaused)
            {
                return;
            }
            var player = GameMain.mainPlayer;
            if (player.planetData != null && (player.planetId == _planet?.id || player.mecha.coreEnergy < player.mecha.coreEnergyCap * EnergyToLand))
            {
                _landing |= !OnGround(player) && HeightAbove(player.planetData, player) < SpaceAltitude * 2.5;
            }
            switch (player.movementState)
            {
                case EMovementState.Sail when _landing && player.planetData is { } ground && HeightAbove(ground, player) < SpaceAltitude * 2.5:
                    GoOver(player, EMovementState.Fly);
                    break;
                case EMovementState.Sail when Beside:
                    StayBeside(player);
                    break;
                case EMovementState.Sail:
                    Steer(player);
                    break;
                case EMovementState.Fly when _landing && HoversOverGas(player):
                    Stop();
                    break;
                case EMovementState.Fly when _landing && NearestBase(player) is { } enemy:
                    player.controller.actionFly.targetAltitude = PassingAltitude;
                    var up = player.position.normalized;
                    var away = Vector3.ProjectOnPlane(player.position - enemy, up).normalized;
                    player.Order(OrderNode.MoveTo(player.position + (away * BaseMetres / 4)), false);
                    break;
                case EMovementState.Fly when _landing:
                    var fly = player.controller.actionFly;
                    fly.targetAltitude = Math.Max(fly.currentAltitude - 4, 0);
                    ComeFree(player);
                    break;
                case EMovementState.Fly:
                    Climb(player);
                    ComeFree(player);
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

        /// <summary>Where the nearest base of the Dark Fog stands, when it is too near to land.</summary>
        private static Vector3? NearestBase(Player player)
        {
            var factory = player.planetData?.factory;
            if (factory == null)
            {
                return null;
            }
            var bases = factory.enemySystem.bases;
            var near = Enumerable
                .Range(1, Math.Max(bases.cursor - 1, 0))
                .Where(i => bases.buffer[i] != null && bases.buffer[i].id == i)
                .Select(i => (Vector3)factory.enemyPool[bases.buffer[i].enemyId].pos)
                .Where(b => Vector3.Distance(b, player.position) < BaseMetres)
                .OrderBy(b => Vector3.Distance(b, player.position))
                .ToList();
            return near.Count == 0 ? (Vector3?)null : near[0];
        }

        /// <summary>Moves the mecha sideways, each time in another direction, when it neither rises nor sinks any more.</summary>
        private void ComeFree(Player player)
        {
            var height = player.controller.actionFly.currentAltitude;
            if (Math.Abs(height - _height) > 0.5f)
            {
                _height = height;
                _stepsAtHeight = 0;
                return;
            }
            _stepsAtHeight++;
            if (_stepsAtHeight < WedgedSteps)
            {
                return;
            }
            _stepsAtHeight = 0;
            var up = player.position.normalized;
            var ahead = Vector3.ProjectOnPlane(player.transform.forward, up).normalized;
            var aside = Quaternion.AngleAxis(100 * _stepsAside, up) * ahead;
            _stepsAside++;
            player.Order(OrderNode.MoveTo(player.position + (aside * StepAsideMetres)), false);
        }

        private static bool OnGround(Player player)
        {
            return player.movementState is EMovementState.Walk or EMovementState.Drift;
        }

        /// <summary>A gas giant has no ground: the mecha stays in the air, no lower than 20 metres.</summary>
        private static bool HoversOverGas(Player player)
        {
            const double Hover = 22;
            return player.planetData.type == EPlanetType.Gas && HeightAbove(player.planetData, player) < Hover;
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

        /// <summary>
        /// Keeps the mecha at the communicator's speed. The star pulls the mecha harder than the communicator's orbit
        /// allows for, so left alone it drifts away within minutes. The player's own steering ends it.
        /// </summary>
        private void StayBeside(Player player)
        {
            if (player.controller.input0 != Vector4.zero || player.controller.input1 != Vector4.zero)
            {
                Stop();
                return;
            }
            var sail = player.controller.actionSail;
            SinceInput.SetValue(sail, 1.0);
            var change = GoalSpeed() - player.uVelocity;
            var most = sail.max_acc / StepsPerSecond;
            change = change.magnitude > most ? change.normalized * most : change;
            sail.UseSailEnergy(ref change, 1);
            player.uVelocity += change;
        }

        private void Steer(Player player)
        {
            var sail = player.controller.actionSail;
            if (Leaving(player))
            {
                return;
            }
            SinceInput.SetValue(sail, 1.0);
            if (_warp)
            {
                Warp(player);
            }
            var change = CourseChange(player, sail.max_acc / StepsPerSecond);
            sail.UseSailEnergy(ref change, 1);
            player.uVelocity += change;
        }

        /// <summary>
        /// Goes into warp once the mecha is out of every planet's reach and looks along its course, with the game's
        /// own conditions and costs, and ends it in time. The game ends it by itself too, close to a planet ahead.
        /// </summary>
        private void Warp(Player player)
        {
            var sail = player.controller.actionSail;
            var mecha = player.mecha;
            if (player.warping)
            {
                if (player.warpCommand && (_landing || MetresLeft < WarpEndMetres + (sail.currentWarpSpeed / 10)))
                {
                    player.warpCommand = false;
                }
                return;
            }
            if (_landing || player.planetData != null || GameMain.localPlanet != null || MetresLeft < LeastWarpMetres)
            {
                return;
            }
            var ahead = (VectorLF3)(player.uRotation * Vector3.forward);
            if (VectorLF3.Dot(ahead, Course(player)) < Aimed)
            {
                return;
            }
            _noWarp = mecha.coreEnergy <= mecha.warpStartPowerPerSpeed * (double)mecha.maxWarpSpeed ? "The mecha has too little energy to warp"
                : !mecha.HasWarper() && !(mecha.autoReplenishWarper && mecha.AutoReplenishWarper()) ? "The mecha has no Space Warper"
                : null;
            if (_noWarp == null && mecha.UseWarper())
            {
                player.warpCommand = true;
                VFAudio.Create("warp-begin", player.transform, Vector3.zero, true);
            }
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
                && player.planetId != _planet?.id
                && player.controller.universalGravity.magnitude > player.controller.actionSail.max_acc * 0.4;
        }

        /// <summary>How the destination itself moves. The game tells it of planets; the communicator's is seen from one step to the next.</summary>
        private VectorLF3 GoalSpeed()
        {
            if (_planet != null)
            {
                return (_planet.uPositionNext - _planet.uPosition) * StepsPerSecond;
            }
            var tick = GameMain.gameTick;
            if (tick > _seenTick)
            {
                _speedSeen = (Goal - _seenAt) * (StepsPerSecond / (tick - _seenTick));
                (_seenAt, _seenTick) = (Goal, tick);
            }
            return _speedSeen;
        }

        private VectorLF3 CourseChange(Player player, double most)
        {
            var altitude = MetresLeft;
            var direction = Course(player);
            var braking = Math.Sqrt(2 * most * StepsPerSecond * BrakingShare * Math.Max(altitude - SpaceAltitude / 2, 0));

            // A warp goes where the mecha looks, which follows its speed: the planet's own must not turn it away.
            var along = player.warping || (_warp && altitude > LeastWarpMetres) ? VectorLF3.zero : GoalSpeed();
            var change = along + direction * Math.Min(_topSpeed, braking + 10) - player.uVelocity;
            return change.magnitude > most ? change.normalized * most : change;
        }

        private VectorLF3 Course(Player player)
        {
            var direction = AwayFromGround(player, (Goal - player.uPosition).normalized);
            direction = AroundStar(player, GameMain.localStar, direction);
            return GoalStar == GameMain.localStar ? direction : AroundStar(player, GoalStar, direction);
        }

        /// <summary>Bends the course around a star that lies before the destination.</summary>
        private VectorLF3 AroundStar(Player player, StarData? star, VectorLF3 direction)
        {
            if (star == null)
            {
                return direction;
            }
            var toStar = star.uPosition - player.uPosition;
            var ahead = VectorLF3.Dot(toStar, direction);
            var clear = Math.Min(star.physicsRadius * StarRadii, (Goal - star.uPosition).magnitude * 0.8);
            var aside = (direction * ahead) - toStar;
            if (ahead <= 0 || ahead > (Goal - player.uPosition).magnitude || aside.magnitude >= clear)
            {
                return direction;
            }
            var outward = aside.magnitude > 1 ? aside.normalized : VectorLF3.Cross(direction, new VectorLF3(0, 1, 0)).normalized;
            return (toStar + (outward * clear * 1.1)).normalized;
        }

        /// <summary>Bends the course outward while it would lead through the planet the mecha is leaving.</summary>
        private VectorLF3 AwayFromGround(Player player, VectorLF3 direction)
        {
            var origin = player.planetData;
            if (origin == null || origin == _planet)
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
