using UnityEngine;
using UnityEngine.AddressableAssets;


public abstract class BaseActionDataSO : ScriptableObject
{
    [SerializeField] private bool isSelfExecuted;
    public bool IsSelfExecuted => isSelfExecuted;

    public abstract ActionDataType ActionType { get; }

    [SerializeField] private SearchMethodType searchMethodType;
    public SearchMethodType SearchMethodType => searchMethodType;

    [SerializeField] private SearchMethodProperty searchMethod;
    public SearchMethodProperty SearchMethod => searchMethod;

    [SerializeField] private bool searchIgnoreCaster;
    public bool SearchIgnoreCaster => searchIgnoreCaster;

    [SerializeField] private float coolTime;
    public float CoolTime => coolTime;

    [SerializeField] private ActionResourceType actionResourceType;
    public ActionResourceType ActionResourceType => actionResourceType;
    [SerializeField] private int actionResource;
    public int ActionResource => actionResource;

    [Tooltip("쓴 자원 1 마다 늘어나는 피해 비율. 0.04 면 자원 10 을 썼을 때 1.4배.")]
    [SerializeField] private float damagePerResource;
    public float DamagePerResource => damagePerResource;

    [Tooltip("한 명을 맞힐 때마다 오르는 파티 콤보. 플레이어의 액션에만 쓴다.")]
    [SerializeField] private int comboGain;
    public int ComboGain => comboGain;

    [SerializeField] private ActionParameterSO[] actionParameters;
    public ActionParameterSO[] ActionParameters => actionParameters;

    [SerializeField] private float runDelay;
    public float RunDelay => runDelay;

    [Tooltip("액션 전체 길이(초). 판정이 끝난 뒤의 뒷동작을 포함한다. 파라미터가 더 늦게 끝나면 그때까지 이어진다.")]
    [SerializeField] private float duration;
    public float Duration => duration;

    [Tooltip("다음 공격으로 이어갈 수 있는 시점(초). 애니메이션을 보고 직접 넣는다. 판정이 끝나기 전으로 두면 남은 타격이 사라질 수 있다.")]
    [SerializeField] private float nextActionTime;
    public float NextActionTime => nextActionTime;

    [SerializeField] private ObjectReference<Sprite> icon;
    public string IconName => icon.AssetName;

    [SerializeField] private BaseActionDataSO _afterActionSO;
    public BaseActionDataSO AfterActionSO => _afterActionSO;

    private void OnValidate()
    {
        if (nextActionTime > duration)
        {
            Debug.LogWarning($"nextActionTime 이 duration 보다 늦어 다음 공격으로 이어갈 수 없습니다. action: {name}");
        }
    }
}
