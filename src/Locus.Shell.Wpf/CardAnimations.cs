using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Locus.Shell.Wpf;

/// <summary>
/// Locus 动效引擎 — 封装全部 WPF 原生动画逻辑。
/// 彻底消除卡片闪烁：在启动 Storyboard 前立即同步赋予初始状态（Opacity=0、偏移量），
/// 确保 WPF 渲染管线在任何帧都不会出现瞬态可见闪烁。
/// </summary>
public static class CardAnimations
{
    private const int IdxScale = 0;
    private const int IdxTranslate = 1;
    private const int IdxRotate = 2;

    /// <summary>为元素初始化标准 TransformGroup（如果尚未设置）。</summary>
    public static void EnsureTransform(UIElement el)
    {
        if (el.RenderTransform is TransformGroup tg && tg.Children.Count >= 3) return;
        el.RenderTransform = new TransformGroup
        {
            Children =
            {
                new ScaleTransform(1, 1),
                new TranslateTransform(0, 0),
                new RotateTransform(0)
            }
        };
        el.RenderTransformOrigin = new Point(0.5, 0.5);
    }

    public static (ScaleTransform Scale, TranslateTransform Trans, RotateTransform Rotate) GetTransforms(UIElement el)
    {
        EnsureTransform(el);
        var tg = (TransformGroup)el.RenderTransform;
        return (
            (ScaleTransform)tg.Children[IdxScale],
            (TranslateTransform)tg.Children[IdxTranslate],
            (RotateTransform)tg.Children[IdxRotate]
        );
    }

    // =========================================================================
    //  1. 窗口唤醒与隐藏 (Window Reveal & Hide — 零闪烁 DWM 深度优化)
    // =========================================================================
    public static void RevealWindow(FrameworkElement root)
    {
        EnsureTransform(root);

        var (scale, _, _) = GetTransforms(root);
        scale.ScaleX = 0.94;
        scale.ScaleY = 0.94;
        root.Opacity = 0;

        var sb = new Storyboard();
        sb.Children.Add(MakeDouble(root, ScaleXPath, 0.94, 1, 300, new CubicEase { EasingMode = EasingMode.EaseOut }));
        sb.Children.Add(MakeDouble(root, ScaleYPath, 0.94, 1, 300, new CubicEase { EasingMode = EasingMode.EaseOut }));
        sb.Children.Add(MakeDouble(root, OpacityPath, 0, 1, 260, new CubicEase { EasingMode = EasingMode.EaseOut }));
        sb.Begin();
    }

    public static void HideWindow(FrameworkElement root, Action onComplete)
    {
        EnsureTransform(root);
        var sb = new Storyboard();
        sb.Children.Add(MakeDouble(root, ScaleXPath, null, 0.95, 130, new CubicEase { EasingMode = EasingMode.EaseIn }));
        sb.Children.Add(MakeDouble(root, ScaleYPath, null, 0.95, 130, new CubicEase { EasingMode = EasingMode.EaseIn }));
        sb.Children.Add(MakeDouble(root, OpacityPath, null, 0, 120, new CubicEase { EasingMode = EasingMode.EaseIn }));
        sb.Completed += (_, _) => onComplete();
        sb.Begin();
    }

    // =========================================================================
    //  2. 级联交错渐现 (Stagger Grid — 零闪烁，平滑上限)
    // =========================================================================
    public static void StaggerCards(UIElementCollection cards)
    {
        if (cards.Count == 0) return;

        // 第一步：在同一个 UI tick 中立即把所有卡片设为初始隐藏偏移状态，杜绝任何一帧的先亮后闪
        for (var i = 0; i < cards.Count; i++)
        {
            if (cards[i] is not FrameworkElement fe) continue;
            EnsureTransform(fe);
            fe.Opacity = 0;
            var (scale, trans, _) = GetTransforms(fe);
            trans.Y = 20;
            scale.ScaleX = 0.92;
            scale.ScaleY = 0.92;
        }

        // 第二步：启动逐个交错动画（上限 180ms，大文件量也不会等待过长或闪烁）
        for (var i = 0; i < cards.Count; i++)
        {
            if (cards[i] is not FrameworkElement fe) continue;

            var delayMs = Math.Min(i * 16, 180);
            var delay = TimeSpan.FromMilliseconds(delayMs);
            var sb = new Storyboard { BeginTime = delay };

            sb.Children.Add(MakeDouble(fe, TransYPath, 20, 0, 320, new CubicEase { EasingMode = EasingMode.EaseOut }));
            sb.Children.Add(MakeDouble(fe, ScaleXPath, 0.92, 1, 320, new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.3 }));
            sb.Children.Add(MakeDouble(fe, ScaleYPath, 0.92, 1, 320, new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.3 }));
            sb.Children.Add(MakeDouble(fe, OpacityPath, 0, 1, 260, null));

            sb.Begin();
        }
    }

    // =========================================================================
    //  3. 搜索过滤聚光灯 (Spotlight Filter)
    // =========================================================================
    public static void SpotlightFilter(UIElementCollection cards, Func<UIElement, bool> matches)
    {
        foreach (UIElement el in cards)
        {
            if (el is not FrameworkElement fe) continue;
            EnsureTransform(fe);

            if (matches(fe))
            {
                var sb = new Storyboard();
                sb.Children.Add(MakeDouble(fe, ScaleXPath, null, 1.03, 220, new CubicEase { EasingMode = EasingMode.EaseOut }));
                sb.Children.Add(MakeDouble(fe, ScaleYPath, null, 1.03, 220, new CubicEase { EasingMode = EasingMode.EaseOut }));
                sb.Children.Add(MakeDouble(fe, OpacityPath, null, 1, 220, null));
                sb.Children.Add(MakeDouble(fe, TransYPath, null, 0, 200, null));
                sb.Begin();
            }
            else
            {
                var sb = new Storyboard();
                sb.Children.Add(MakeDouble(fe, ScaleXPath, null, 0.8, 220, new CubicEase { EasingMode = EasingMode.EaseOut }));
                sb.Children.Add(MakeDouble(fe, ScaleYPath, null, 0.8, 220, new CubicEase { EasingMode = EasingMode.EaseOut }));
                sb.Children.Add(MakeDouble(fe, OpacityPath, null, 0.15, 220, null));
                sb.Children.Add(MakeDouble(fe, TransYPath, null, 8, 200, null));
                sb.Begin();
            }
        }
    }

    public static void ResetFilter(UIElementCollection cards)
    {
        foreach (UIElement el in cards)
        {
            if (el is not FrameworkElement fe) continue;
            EnsureTransform(fe);

            var sb = new Storyboard();
            sb.Children.Add(MakeDouble(fe, ScaleXPath, null, 1, 250, new CubicEase { EasingMode = EasingMode.EaseOut }));
            sb.Children.Add(MakeDouble(fe, ScaleYPath, null, 1, 250, new CubicEase { EasingMode = EasingMode.EaseOut }));
            sb.Children.Add(MakeDouble(fe, OpacityPath, null, 1, 250, null));
            sb.Children.Add(MakeDouble(fe, TransYPath, null, 0, 200, null));
            sb.Begin();
        }
    }

    // =========================================================================
    //  7. 层级下钻 — 滑出 / 滑入 (Drill-Down & Up — 零闪烁平滑过渡)
    // =========================================================================
    public static void SlideOutLeft(UIElementCollection cards, Action onComplete)
    {
        if (cards.Count == 0) { onComplete(); return; }

        var remaining = 0;
        foreach (UIElement el in cards)
        {
            if (el is FrameworkElement fe)
            {
                remaining++;
                EnsureTransform(fe);
                var sb = new Storyboard();
                sb.Children.Add(MakeDouble(fe, TransXPath, null, -35, 180, new CubicEase { EasingMode = EasingMode.EaseIn }));
                sb.Children.Add(MakeDouble(fe, OpacityPath, null, 0, 160, null));
                sb.Completed += (_, _) =>
                {
                    remaining--;
                    if (remaining <= 0) onComplete();
                };
                sb.Begin();
            }
        }
        if (remaining == 0) onComplete();
    }

    public static void SlideInRight(UIElementCollection cards)
    {
        if (cards.Count == 0) return;

        // 立即赋初值：完全隐蔽 + 偏右，保证新卡片不会闪现
        for (var i = 0; i < cards.Count; i++)
        {
            if (cards[i] is not FrameworkElement fe) continue;
            EnsureTransform(fe);
            fe.Opacity = 0;
            var (scale, trans, _) = GetTransforms(fe);
            trans.X = 35;
            scale.ScaleX = 0.94;
            scale.ScaleY = 0.94;
        }

        for (var i = 0; i < cards.Count; i++)
        {
            if (cards[i] is not FrameworkElement fe) continue;
            var delayMs = Math.Min(i * 15, 160);
            var delay = TimeSpan.FromMilliseconds(delayMs);
            var sb = new Storyboard { BeginTime = delay };

            sb.Children.Add(MakeDouble(fe, TransXPath, 35, 0, 280, new CubicEase { EasingMode = EasingMode.EaseOut }));
            sb.Children.Add(MakeDouble(fe, ScaleXPath, 0.94, 1, 280, new CubicEase { EasingMode = EasingMode.EaseOut }));
            sb.Children.Add(MakeDouble(fe, ScaleYPath, 0.94, 1, 280, new CubicEase { EasingMode = EasingMode.EaseOut }));
            sb.Children.Add(MakeDouble(fe, OpacityPath, 0, 1, 240, null));
            sb.Begin();
        }
    }

    public static void SlideOutRight(UIElementCollection cards, Action onComplete)
    {
        if (cards.Count == 0) { onComplete(); return; }

        var remaining = 0;
        foreach (UIElement el in cards)
        {
            if (el is FrameworkElement fe)
            {
                remaining++;
                EnsureTransform(fe);
                var sb = new Storyboard();
                sb.Children.Add(MakeDouble(fe, TransXPath, null, 35, 180, new CubicEase { EasingMode = EasingMode.EaseIn }));
                sb.Children.Add(MakeDouble(fe, OpacityPath, null, 0, 160, null));
                sb.Completed += (_, _) =>
                {
                    remaining--;
                    if (remaining <= 0) onComplete();
                };
                sb.Begin();
            }
        }
        if (remaining == 0) onComplete();
    }

    public static void SlideInLeft(UIElementCollection cards)
    {
        if (cards.Count == 0) return;

        // 立即赋初值：完全隐蔽 + 偏左，保证返回时新卡片绝不闪烁
        for (var i = 0; i < cards.Count; i++)
        {
            if (cards[i] is not FrameworkElement fe) continue;
            EnsureTransform(fe);
            fe.Opacity = 0;
            var (scale, trans, _) = GetTransforms(fe);
            trans.X = -35;
            scale.ScaleX = 0.94;
            scale.ScaleY = 0.94;
        }

        for (var i = 0; i < cards.Count; i++)
        {
            if (cards[i] is not FrameworkElement fe) continue;
            var delayMs = Math.Min(i * 15, 160);
            var delay = TimeSpan.FromMilliseconds(delayMs);
            var sb = new Storyboard { BeginTime = delay };

            sb.Children.Add(MakeDouble(fe, TransXPath, -35, 0, 280, new CubicEase { EasingMode = EasingMode.EaseOut }));
            sb.Children.Add(MakeDouble(fe, ScaleXPath, 0.94, 1, 280, new CubicEase { EasingMode = EasingMode.EaseOut }));
            sb.Children.Add(MakeDouble(fe, ScaleYPath, 0.94, 1, 280, new CubicEase { EasingMode = EasingMode.EaseOut }));
            sb.Children.Add(MakeDouble(fe, OpacityPath, 0, 1, 240, null));
            sb.Begin();
        }
    }

    // =========================================================================
    //  9. 弹性新增 (Spring Add)
    // =========================================================================
    public static void SpringIn(FrameworkElement card)
    {
        EnsureTransform(card);
        card.Opacity = 0;
        var (scale, trans, _) = GetTransforms(card);
        scale.ScaleX = 0.2;
        scale.ScaleY = 0.2;
        trans.Y = 25;

        var sb = new Storyboard();
        sb.Children.Add(MakeDouble(card, ScaleXPath, 0.2, 1, 450, new ElasticEase { EasingMode = EasingMode.EaseOut, Oscillations = 1, Springiness = 4 }));
        sb.Children.Add(MakeDouble(card, ScaleYPath, 0.2, 1, 450, new ElasticEase { EasingMode = EasingMode.EaseOut, Oscillations = 1, Springiness = 4 }));
        sb.Children.Add(MakeDouble(card, TransYPath, 25, 0, 400, new CubicEase { EasingMode = EasingMode.EaseOut }));
        sb.Children.Add(MakeDouble(card, OpacityPath, 0, 1, 250, null));
        sb.Begin();
    }

    // =========================================================================
    //  10. 物理碎裂移除 (Disperse Remove)
    // =========================================================================
    public static void DisperseOut(FrameworkElement card, Action? onComplete = null)
    {
        EnsureTransform(card);
        var sb = new Storyboard();
        sb.Children.Add(MakeDouble(card, ScaleXPath, 1, 0.3, 300, new BackEase { EasingMode = EasingMode.EaseIn, Amplitude = 0.4 }));
        sb.Children.Add(MakeDouble(card, ScaleYPath, 1, 0.3, 300, new BackEase { EasingMode = EasingMode.EaseIn, Amplitude = 0.4 }));
        sb.Children.Add(MakeDouble(card, RotatePath, 0, 12, 300, new CubicEase { EasingMode = EasingMode.EaseIn }));
        sb.Children.Add(MakeDouble(card, TransYPath, 0, 25, 300, new CubicEase { EasingMode = EasingMode.EaseIn }));
        sb.Children.Add(MakeDouble(card, OpacityPath, 1, 0, 250, null));
        if (onComplete is not null)
        {
            sb.Completed += (_, _) => onComplete();
        }
        sb.Begin();
    }

    // =========================================================================
    //  内部工具方法
    // =========================================================================

    private static readonly PropertyPath ScaleXPath = new("(UIElement.RenderTransform).(TransformGroup.Children)[0].(ScaleTransform.ScaleX)");
    private static readonly PropertyPath ScaleYPath = new("(UIElement.RenderTransform).(TransformGroup.Children)[0].(ScaleTransform.ScaleY)");
    private static readonly PropertyPath TransXPath = new("(UIElement.RenderTransform).(TransformGroup.Children)[1].(TranslateTransform.X)");
    private static readonly PropertyPath TransYPath = new("(UIElement.RenderTransform).(TransformGroup.Children)[1].(TranslateTransform.Y)");
    private static readonly PropertyPath RotatePath = new("(UIElement.RenderTransform).(TransformGroup.Children)[2].(RotateTransform.Angle)");
    private static readonly PropertyPath OpacityPath = new("Opacity");

    private static DoubleAnimation MakeDouble(
        FrameworkElement target,
        PropertyPath path,
        double? from,
        double to,
        int durationMs,
        IEasingFunction? easing)
    {
        var anim = new DoubleAnimation
        {
            To = to,
            Duration = TimeSpan.FromMilliseconds(durationMs),
            EasingFunction = easing
        };
        if (from.HasValue) anim.From = from.Value;
        Storyboard.SetTarget(anim, target);
        Storyboard.SetTargetProperty(anim, path);
        return anim;
    }
}
