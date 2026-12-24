/// <summary>에셋 로드와 생성 요청의 결과.</summary>
public enum AssetLoadStatus
{
    Succeeded,

    /// <summary>하나 이상 실패했다. 성공한 에셋은 요청한 묶음이 계속 가진다.</summary>
    Failed,

    /// <summary>끝나기 전에 묶음이 해제되었다. 받은 쪽은 아무것도 하지 않고 돌아간다.</summary>
    Canceled,
}
