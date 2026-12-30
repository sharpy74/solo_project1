using UnityEngine;

namespace PlayerState
{
    public class ActionState : BehaviourState
    {
        private Player player;

        public override UnitState UnitState => UnitState.Action;

        public override void Init(BattleUnit owner)
        {
            base.Init(owner);

            player = owner as Player;
            Debug.Assert(player != null);
        }

        public override void OnStart()
        {
        }

        public override void OnUpdate(float deltaTime)
        {
            ownerBase.UpdateActionDatas(deltaTime);
            player.UpdateAttack(deltaTime);
            player.UpdateMoveAnimation(deltaTime);
        }

        public override void OnFixedUpdate(float fixedDeltaTime)
        {
            player.ApproachAttackTarget(fixedDeltaTime);
        }

        public override void OnEnd()
        {
            // 끝까지 실행했으면 이미 멈춰 있고, 애니메이터도 스스로 돌아간다.
            if (ownerBase.IsActing)
            {
                ownerBase.StopCurrentAction();
                player.RunLocomotionAnimation();
            }
        }
    }
}
