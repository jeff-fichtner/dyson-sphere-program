using System.Collections;
using UnityEngine;

namespace Dsp.Live.Tools
{
    /// <summary>
    /// Gets the player past what is in the way. The game's own orders go in a straight line and push
    /// against a rock, a tree or a machine until they are given up, so a walk that gains no ground steps
    /// aside, further each time, and then goes on.
    /// </summary>
    internal sealed class Walk
    {
        private const int StuckTicks = 45;
        private const float StuckMetres = 1;
        private const double ThereMetres = 1;

        private readonly Player _player;
        private Vector3 _lastPlace;
        private long _lastProgress;
        private int _stepsAside;

        public Walk(Player player)
        {
            _player = player;
            Progressed();
        }

        /// <summary>Walks to a place until the player is there, or until the time is up.</summary>
        public static IEnumerator To(Player player, Vector3 target, float end)
        {
            var walk = new Walk(player);
            player.Order(OrderNode.MoveTo(target), false);
            while (player.currentOrder != null && Here.Distance(player.position, target) > ThereMetres && Time.realtimeSinceStartup < end)
            {
                yield return null;
                if (walk.IsStuck())
                {
                    yield return walk.StepAside(target);
                    player.Order(OrderNode.MoveTo(target), false);
                }
            }
            player.ClearOrders();
        }

        /// <summary>Whether the player has an order, but has neither moved nor mined for a while.</summary>
        public bool IsStuck()
        {
            var moved = (_player.position - _lastPlace).magnitude;
            if (_player.currentOrder == null || _player.controller.actionMine.miningTick > 0 || moved > StuckMetres)
            {
                if (moved > 4 * StuckMetres)
                {
                    _stepsAside = 0;
                }
                Progressed();
                return false;
            }
            return GameMain.gameTick - _lastProgress > StuckTicks;
        }

        /// <summary>Walks a few metres to one side of the way to the target, the other side each time, and a little back.</summary>
        public IEnumerator StepAside(Vector3 target)
        {
            var place = _player.position;
            var up = place.normalized;
            var ahead = Vector3.ProjectOnPlane(target - place, up).normalized;
            var left = Vector3.Cross(up, ahead) * (_stepsAside % 2 == 0 ? 1 : -1);
            var metres = 4 * (1 + _stepsAside);
            _stepsAside++;
            var spot = (place + (left * metres) - (ahead * metres / 4f)).normalized * place.magnitude;
            _player.Order(OrderNode.MoveTo(spot), false);
            var until = GameMain.gameTick + 30 + (metres * 12);
            while (_player.currentOrder != null && GameMain.gameTick < until)
            {
                yield return null;
            }
            Progressed();
        }

        private void Progressed()
        {
            _lastPlace = _player.position;
            _lastProgress = GameMain.gameTick;
        }
    }
}
