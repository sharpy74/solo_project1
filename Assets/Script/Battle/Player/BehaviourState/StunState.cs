using UnityEngine;

namespace PlayerState
{
    public class StunState : BehaviourState
    {
        private Player player;

        public override UnitState UnitState => UnitState.Stun;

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
            ownerBase.MoveByKnockback(fixedDeltaTime);
        }

        public override void OnEnd()
        {
        }
    }
}

