using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// 캔버스 격자. 캔버스 크기 그대로(줌·팬 변환 밖)에 두고, 현재 변환 값으로 선 위치를 계산해 그린다.
/// 선 색은 USS 사용자 속성 --grid-minor-color / --grid-major-color 로 지정한다.
/// </summary>
public sealed class GridBackground : VisualElement
{
    public const string USS_CLASS = "command-grid";

    /// <summary>보조선 간격(그래프 좌표).</summary>
    private const float MINOR_SPACING = 20.0f;
    /// <summary>주선은 보조선 이 개수마다 그린다.</summary>
    private const int MAJOR_EVERY = 10;
    /// <summary>화면상 보조선 간격이 이보다 좁으면 보조선을 생략한다.</summary>
    private const float MIN_SCREEN_SPACING = 6.0f;

    private static readonly CustomStyleProperty<Color> MINOR_COLOR_PROPERTY = new CustomStyleProperty<Color>("--grid-minor-color");
    private static readonly CustomStyleProperty<Color> MAJOR_COLOR_PROPERTY = new CustomStyleProperty<Color>("--grid-major-color");

    private Color minorColor = new Color(1.0f, 1.0f, 1.0f, 0.04f);
    private Color majorColor = new Color(1.0f, 1.0f, 1.0f, 0.10f);
    private Vector2 translate;
    private float scale = 1.0f;

    public GridBackground()
    {
        AddToClassList(USS_CLASS);
        pickingMode = PickingMode.Ignore;
        generateVisualContent += OnGenerateVisualContent;
        RegisterCallback<CustomStyleResolvedEvent>(OnCustomStyleResolved);
    }

    public void SetView(Vector2 translate, float scale)
    {
        this.translate = translate;
        this.scale = scale;
        MarkDirtyRepaint();
    }

    private void OnCustomStyleResolved(CustomStyleResolvedEvent evt)
    {
        if (evt.customStyle.TryGetValue(MINOR_COLOR_PROPERTY, out Color minor))
        {
            minorColor = minor;
        }
        if (evt.customStyle.TryGetValue(MAJOR_COLOR_PROPERTY, out Color major))
        {
            majorColor = major;
        }
        MarkDirtyRepaint();
    }

    private void OnGenerateVisualContent(MeshGenerationContext context)
    {
        Rect rect = contentRect;
        if (float.IsNaN(rect.width) || rect.width <= 0.0f || rect.height <= 0.0f)
        {
            return;
        }

        Painter2D painter = context.painter2D;
        painter.lineWidth = 1.0f;

        float minorScreen = MINOR_SPACING * scale;
        if (minorScreen >= MIN_SCREEN_SPACING)
        {
            painter.strokeColor = minorColor;
            painter.BeginPath();
            AppendLines(painter, rect, minorScreen, MAJOR_EVERY);
            painter.Stroke();
        }

        painter.strokeColor = majorColor;
        painter.BeginPath();
        AppendLines(painter, rect, minorScreen * MAJOR_EVERY, 0);
        painter.Stroke();
    }

    /// <summary>간격 spacing 으로 세로·가로 선을 경로에 추가한다. skipEvery 가 0 보다 크면 그 배수 위치(주선 자리)는 건너뛴다.</summary>
    private void AppendLines(Painter2D painter, Rect rect, float spacing, int skipEvery)
    {
        // 그래프 원점이 화면의 translate 위치에 있으므로, 첫 선의 화면 위치와 인덱스를 원점 기준으로 구한다.
        int firstX = Mathf.CeilToInt(-translate.x / spacing);
        int firstY = Mathf.CeilToInt(-translate.y / spacing);

        for (int i = firstX; ; i++)
        {
            float x = translate.x + i * spacing;
            if (x > rect.xMax)
            {
                break;
            }
            if (skipEvery > 0 && i % skipEvery == 0)
            {
                continue;
            }
            painter.MoveTo(new Vector2(x, rect.yMin));
            painter.LineTo(new Vector2(x, rect.yMax));
        }

        for (int i = firstY; ; i++)
        {
            float y = translate.y + i * spacing;
            if (y > rect.yMax)
            {
                break;
            }
            if (skipEvery > 0 && i % skipEvery == 0)
            {
                continue;
            }
            painter.MoveTo(new Vector2(rect.xMin, y));
            painter.LineTo(new Vector2(rect.xMax, y));
        }
    }
}
