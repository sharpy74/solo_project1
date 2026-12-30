using UnityEngine;

public class EnemySpawner
{
    private Player player;
    private Entitys entitys;
    private BattleTeam<Enemy> enemyTeam;
    private float term;

    public void Init()
    {
        Battle battle = GameManager.Instance.SceneInstance<Battle>();
        entitys = battle.Entity;
        enemyTeam = battle.EnemyTeam;
        term = 2.0f;
    }

    public void RegisterPlayer(Player player)
    {
        this.player = player;
    }

    public void OnUpdate(float deltaTime)
    {
        term -= deltaTime;

        if (term < 0)
        {
            Vector3 playerPos = player.transform.position;

            for (int i = 0; i < 3; i++)
            {
                Vector2 randomDir = Random.insideUnitCircle;

                Vector3 position = playerPos + new Vector3(playerPos.x + randomDir.x * 5f, playerPos.y, playerPos.z + randomDir.y * 5f);
                enemyTeam.AddMember(entitys.CreateBattleUnit<Enemy>("Golem_1", position, Quaternion.identity));
            }

            term = 100000000000.0f;
        }
    }
}
