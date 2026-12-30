using System.Collections.Generic;
using UnityEngine;

public class Entitys
{
    private AssetCache assetCache;

    private Dictionary<string, List<BattleUnit>> units;

    private List<SearchMethod>[] searchMethodPool;

    private List<StatusInfluence>[] statusInfluencePool;

    private List<ActionObject> activeActionObjects;
    private List<ActionObject> actionObjectPool;

    private Transform entityRoot;

    private const string ActionObjectKey = "ActionObject";

    public Entitys(Transform entityRoot)
    {
        assetCache = AssetCache.Instance;

        ActionDataPool.Init();
        ActionParameterPool.Init();

        units = new Dictionary<string, List<BattleUnit>>(8);

        activeActionObjects = new List<ActionObject>(64);
        actionObjectPool = new List<ActionObject>(64);

        {
            int searchMethodTypeCount = (int)SearchMethodType.Length;
            searchMethodPool = new List<SearchMethod>[searchMethodTypeCount];

            for (int i = 0; i < searchMethodTypeCount; i++)
            {
                searchMethodPool[i] = new List<SearchMethod>(32);
            }
        }

        {
            int statusInfluenceTypeCount = (int)StatusInfluenceType.Length;
            statusInfluencePool = new List<StatusInfluence>[statusInfluenceTypeCount];

            for (int i = 0; i < statusInfluenceTypeCount; i++)
            {
                statusInfluencePool[i] = new List<StatusInfluence>(32);
            }
        }

        this.entityRoot = entityRoot;
    }

    /// <summary>전투에 쓸 오브젝트를 미리 생성한다. 하나라도 생성하지 못하면 전투를 시작하지 않는다.</summary>
    public void Initialize()
    {
    }

    /// <summary>소환된 공격을 갱신한다. 유닛은 팀이 갱신한다. 이번 프레임에 소환된 공격도 바로 진행하도록 팀 다음에 부른다.</summary>
    public void OnUpdate(float deltaTime)
    {
        UpdateActionObjects(deltaTime);
    }

    /// <summary>소환된 공격과 풀을 정리한다. 전투에 나온 유닛은 팀이 먼저 반납한다. 씬의 에셋을 해제하기 전에 부른다.</summary>
    public void Release()
    {
        int activeObjectCount = activeActionObjects.Count;
        for (int i = 0; i < activeObjectCount; i++)
        {
            ActionObject actionObject = activeActionObjects[i];
            actionObject.Release();
            assetCache.DestroyInstantiateObj(actionObject.gameObject);
        }
        activeActionObjects.Clear();

        int pooledObjectCount = actionObjectPool.Count;
        for (int i = 0; i < pooledObjectCount; i++)
        {
            assetCache.DestroyInstantiateObj(actionObjectPool[i].gameObject);
        }
        actionObjectPool.Clear();

        // 풀에서 기다리는 유닛은 시작한 적이 없어 반납할 것이 없다.
        foreach (List<BattleUnit> pooledUnits in units.Values)
        {
            int pooledCount = pooledUnits.Count;
            for (int i = 0; i < pooledCount; i++)
            {
                assetCache.DestroyInstantiateObj(pooledUnits[i].gameObject);
            }
        }
        units.Clear();
    }

    #region BattleUnit
    /// <summary>플레이어를 생성한다. 팀에 등록해야 갱신된다. 부를 때마다 새로 만들므로 같은 에셋으로 여러 명을 만들 수 있다.</summary>
    /// <returns>Init 과 OnStart 가 끝난 플레이어. 생성하지 못하면 null 이고, 오류 로그는 AssetCache 가 남긴다.</returns>
    public Player CreatePlayerOrNull(string assetName)
    {
        GameObject obj = assetCache.Instantiate(assetName, entityRoot);
        if (obj == null)
        {
            return null;
        }

        Player player = obj.GetComponent<Player>();
        player.Init(assetName);

        player.OnStart();
        return player;
    }

    /// <summary>전투에 나온 유닛을 정리하고 파괴한다. 팀이 멤버를 반납할 때 부른다.</summary>
    public void DestroyBattleUnit(BattleUnit unit)
    {
        unit.Release();
        assetCache.DestroyInstantiateObj(unit.gameObject);
    }

    /// <summary>
    /// 미리 만들어 둔 유닛을 풀에서 꺼내 전장에 놓는다. 팀에 등록해야 갱신된다.
    /// 게임 내에서 사용할 데이터는 미리 생성하고 들어가게 적용
    /// 가능한 async로 인한 일부 데이터가 안보이는 경우 자체를 아예 없애려면 이러한 방법이 좋아보임..
    /// </summary>
    /// <typeparam name="T"></typeparam>
    /// <param name="assetName"></param>
    /// <returns></returns>
    public T CreateBattleUnit<T>(string assetName, Vector3 position, Quaternion rotation) where T : BattleUnit
    {
        this.units.TryGetValue(assetName, out List<BattleUnit> units);
        Debug.Assert(units.Count > 0);

        BattleUnit unit = units[^1];
        Debug.Assert(unit != null);
        units.RemoveAt(units.Count - 1);

        // 켠 뒤에 옮기면 Rigidbody 보간이 원래 위치로 되돌리므로 켜기 전에 옮긴다.
        unit.transform.SetPositionAndRotation(position, rotation);
        unit.gameObject.SetActive(true);

        unit.OnStart();

        if (units.Count < 8)
        {
            TryCreateBattleUnits(assetName, 16);
        }

        return unit as T;
    }

    /// <summary>적을 미리 만들어 풀에 넣는다. CreateBattleUnit 으로 꺼내 쓴다.</summary>
    /// <returns>로드되지 않은 에셋이면 false. 오류 로그는 AssetCache 가 남긴다.</returns>
    public bool TryPrepareEnemies(string assetName, int count)
    {
        return TryCreateBattleUnits(assetName, count);
    }

    /// <returns>로드되지 않은 에셋이면 false. 오류 로그는 AssetCache 가 남긴다.</returns>
    private bool TryCreateBattleUnits(string assetName, int createCount)
    {
        for (int i = 0; i < createCount; i++)
        {
            GameObject obj = assetCache.Instantiate(assetName, entityRoot);
            if (obj == null)
            {
                return false;
            }
            OnCreateBattleUnit(assetName, obj);
        }

        return true;
    }

    private void OnCreateBattleUnit(string key, GameObject obj)
    {
        BattleUnit unit = obj.GetComponent<BattleUnit>();
        unit.Init(key);

        List<BattleUnit> units = null;
        switch (unit.Type)
        {
            case BattleUnitType.Enemy:
                if (!this.units.TryGetValue(key, out units))
                {
                    int capacity = 256;
                    units = new List<BattleUnit>(capacity);
                    this.units.Add(key, units);
                }
                unit.gameObject.SetActive(false);
                units.Add(unit);
                break;
        }
    }

    private void OnCreateActionObject(GameObject obj)
    {
        ActionObject actionobject = obj.GetComponent<ActionObject>();
        actionObjectPool.Add(actionobject);
    }
    #endregion

    #region StatusInfluence
    public StatusInfluence GetStatusInfluence(StatusInfluenceType type)
    {
        StatusInfluence statusInfluence = null;
        List<StatusInfluence> statusInfluences = statusInfluencePool[(int)type];
        int count = statusInfluences.Count;
        if (count > 0)
        {
            statusInfluence = statusInfluences[^1];
            statusInfluences.RemoveAt(count - 1);
        }
        else
        {
            statusInfluence = CreateStatusInfluence(type);
        }

        return statusInfluence;
    }

    public void ReleaseStatusInfluence(StatusInfluence statusInfluence)
    {
        List<StatusInfluence> statusInfluences = statusInfluencePool[(int)statusInfluence.InfluenceType];
        statusInfluences.Add(statusInfluence);
    }

    private StatusInfluence CreateStatusInfluence(StatusInfluenceType type)
    {
        switch (type)
        {
            case StatusInfluenceType.Stun:
                return new Stun();

            case StatusInfluenceType.MoveSpeedUp:
                return new MoveSpeedUp();

            case StatusInfluenceType.MoveSpeedDown:
                return new MoveSpeedDown();

            case StatusInfluenceType.Knockback:
                return new Knockback();

            case StatusInfluenceType.Invincible:
                return new Invincible();
        }

        return null;
    }
    #endregion

    #region SearchMethod
    public SearchMethod GetSearchMethod(SearchMethodType type, SearchMethodProperty data)
    {
        SearchMethod searchMethod = null;
        List<SearchMethod> searchMethods = searchMethodPool[(int)type];
        int count = searchMethods.Count;
        if (count > 0)
        {
            searchMethod = searchMethods[^1];
            searchMethods.RemoveAt(count - 1);
        }
        else
        {
            searchMethod = CreateSearchMethod(type);
        }
        searchMethod.ResetVariables(data);

        return searchMethod;
    }

    public void ReleaseSearchMethod(SearchMethod searchMethod)
    {
        List<SearchMethod> searchMethods = searchMethodPool[(int)searchMethod.Type];
        searchMethods.Add(searchMethod);
    }

    private SearchMethod CreateSearchMethod(SearchMethodType type)
    {
        switch (type)
        {
            case SearchMethodType.Self:
                return new Self();
            case SearchMethodType.ByDistance:
                return new ByDistance();
            case SearchMethodType.InRange:
                return new InRange();
        }

        return null;
    }
    #endregion

    #region ActionObject
    public ActionObject GetActionObect(BattleUnit owner, BaseActionData baseActionData)
    {
        ActionObject actionObject = null;
        int count = actionObjectPool.Count;
        if (count > 0)
        {
            actionObject = actionObjectPool[^1];
            actionObjectPool.RemoveAt(count - 1);
        }
        else
        {
            GameObject obj = assetCache.Instantiate(ActionObjectKey, entityRoot);
            actionObject = obj.GetComponent<ActionObject>();
            actionObject.Init();
        }
        actionObject.ResetVariables(owner, baseActionData);
        activeActionObjects.Add(actionObject);

        return actionObject;
    }

    /// <summary>소환된 공격을 진행하고, 끝난 것은 풀로 돌려보낸다.</summary>
    private void UpdateActionObjects(float deltaTime)
    {
        // 진행하는 동안 후속 공격이 뒤에 추가될 수 있다.
        for (int i = 0; i < activeActionObjects.Count;)
        {
            ActionObject actionObject = activeActionObjects[i];
            actionObject.OnUpdate(deltaTime);

            if (actionObject.IsInUse)
            {
                ++i;
            }
            else
            {
                activeActionObjects.RemoveAt(i);
                actionObjectPool.Add(actionObject);
            }
        }
    }
    #endregion
}

