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
            player.ExitFieldIfReserved();
        }

        public override void OnUpdate(float deltaTime)
        {
        }

        public override void OnFixedUpdate(float fixedDeltaTime)
        {
        }

        public override void OnEnd()
        {
            Debug.Assert(false, "쓰러진 뒤에는 다른 상태로 바뀔 수 없습니다.");
        }
    }
}

