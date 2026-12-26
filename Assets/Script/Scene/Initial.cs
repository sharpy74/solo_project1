using UnityEngine;

public class Initial : SceneInstance
{
    public override void PreLoad()
    {
        GameManager.Instance.LoadScene("Title");
    }

    protected override void OnStart()
    {
    }

    protected override void Update()
    {
    }

    public override void Release()
    {
    }
}
