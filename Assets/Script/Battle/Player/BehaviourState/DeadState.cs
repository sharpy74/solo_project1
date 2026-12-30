using UnityEngine;

namespace PlayerState
{
    public class DeadState : BehaviourState
    {
        private Player player;

        public override UnitState UnitState => UnitState.Dead;

        public override void Init(BattleUnit owner)
        {
            base.Init(owner);

            player = owner as Player;
            Debug.Assert(player != null);
        }

        public override void OnStart()
        {
            player.ResetAttack();
        }

        public override void OnUpdate(float deltaTime)
        {
        }

        public override void OnFixedUpdate(float fixedDeltaTime)
        {
        }

        public override void OnEnd()
        {
        }
    }
}

