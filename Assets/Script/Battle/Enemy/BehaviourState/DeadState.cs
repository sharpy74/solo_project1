using UnityEngine;

namespace EnemyState
{
    public class DeadState : BehaviourState
    {
        private Enemy enemy;

        public override UnitState UnitState => UnitState.Dead;

        public override void Init(BattleUnit owner)
        {
            base.Init(owner);

            enemy = owner as Enemy;
            Debug.Assert(enemy != null);
        }

        public override void OnStart()
        {
            enemy.RemoveStatusInfluences(RemoveStatusInfluenceType.OnDead);

            // TODO: 사망 연출이 생기면 끝난 뒤에 끈다. 풀로 돌려보내 다시 쓰는 것은 웨이브를 만들 때 한다.
            enemy.gameObject.SetActive(false);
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

