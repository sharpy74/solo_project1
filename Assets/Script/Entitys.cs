using System.Collections.Generic;
using UnityEngine;

public class Entitys
{
    private AssetCache assetCache;
    private List<BattleUnit> activeBattleUnits;

    private Dictionary<string, List<BattleUnit>> units;

    private List<SearchMethod>[] searchMethodPool;

    private List<StatusInfluence>[] statusInfluencePool;

    private List<ActionObject> actionObjects;

    private Transform entityRoot;

    private const string ActionObjectKey = "ActionObject";

    public Entitys(Transform entityRoot)
    {
        assetCache = AssetCache.Instance;

        ActionDataPool.Init();
        ActionParameterPool.Init();

        activeBattleUnits = new List<BattleUnit>(512);
        units = new Dictionary<string, List<BattleUnit>>(8);

        actionObjects = new List<ActionObject>(64);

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

    public void OnUpdate(float deltaTime)
    {
        int loopCount = activeBattleUnits.Count;
        for (int i = 0; i < loopCount; i++)
        {
            BattleUnit battleUnit = activeBattleUnits[i];
            if (battleUnit.IsAlive())
            {
                battleUnit.OnUpdate(deltaTime);
            }
        }
    }

    public void OnFixedUpdate(float fixedDeltaTime)
    {
        int loopCount = activeBattleUnits.Count;
        for (int i = 0; i < loopCount; i++)
        {
            BattleUnit battleUnit = activeBattleUnits[i];
            if (battleUnit.IsAlive())
            {
                battleUnit.OnFixedUpdate(fixedDeltaTime);
            }
        }
    }

    /// <summary>만든 유닛을 모두 정리하고 파괴한다. 유닛이 액션을 반납하므로 씬의 에셋을 해제하기 전에 부른다.</summary>
    public void Release()
    {
        int activeCount = activeBattleUnits.Count;
        for (int i = 0; i < activeCount; i++)
        {
            BattleUnit battleUnit = activeBattleUnits[i];
            battleUnit.Release();
            assetCache.DestroyInstantiateObj(battleUnit.gameObject);
        }
        activeBattleUnits.Clear();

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
    /// <summary>플레이어를 생성하고 갱신 대상에 넣는다. 부를 때마다 새로 만들므로 같은 에셋으로 여러 명을 만들 수 있다.</summary>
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

        activeBattleUnits.Add(player);
        player.OnStart();
        return player;
    }

    /// <summary>
    /// 게임 내에서 사용할 데이터는 미리 생성하고 들어가게 적용
    /// 가능한 async로 인한 일부 데이터가 안보이는 경우 자체를 아예 없애려면 이러한 방법이 좋아보임..
    /// </summary>
    /// <typeparam name="T"></typeparam>
    /// <param name="assetName"></param>
    /// <returns></returns>
    public T CreateBattleUnit<T>(string assetName) where T : BattleUnit
    {
        this.units.TryGetValue(assetName, out List<BattleUnit> units);
        Debug.Assert(units.Count > 0);

        BattleUnit unit = units[^1];
        Debug.Assert(unit != null);
        units.RemoveAt(units.Count - 1);
        unit.gameObject.SetActive(true);

        activeBattleUnits.Add(unit);
        unit.OnStart();

        if (units.Count < 8)
        {
            TryCreateBattleUnits(assetName, 16);
        }

        return unit as T;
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
        actionObjects.Add(actionobject);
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
        int count = actionObjects.Count;
        if (count > 0)
        {
            actionObject = actionObjects[^1];
            actionObjects.RemoveAt(count - 1);
        }
        else
        {
            GameObject obj = assetCache.Instantiate("ActionObject", entityRoot);
            actionObject = obj.GetComponent<ActionObject>();
            actionObject.Init();
        }
        actionObject.ResetVariables(owner, baseActionData);

        return actionObject;
    }

    public void ReleaseActionObject(ActionObject actionObject)
    {
        actionObject.Release();
        actionObjects.Add(actionObject);
    }
    #endregion
}

