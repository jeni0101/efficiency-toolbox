using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

/// <summary>
/// 7.0 Minimal Empty-Workspace Monochrome Linear Icon Art.
/// Strictly adheres to the 24x24 grid / 20x20 live area / 1.5px base stroke spec
/// with restrained single-line prompt and action button (no large heavy headers or boxed frames).
/// </summary>
public static class ToolArt
{
    public static FrameworkElement BuildEmptyState(
        string iconGeoKey,
        string title,
        string hint,
        FrameworkElement actionButton,
        double iconSize)
    {
        if (iconSize <= 0) iconSize = 28.0;
        if (iconSize < 24.0) iconSize = 24.0;
        if (iconSize > 32.0) iconSize = 32.0;
        UiTheme.EnsureLoaded();

        var stack = new StackPanel();
        stack.Orientation = Orientation.Vertical;
        stack.HorizontalAlignment = HorizontalAlignment.Center;
        stack.VerticalAlignment = VerticalAlignment.Center;
        stack.UseLayoutRounding = true;
        stack.SnapsToDevicePixels = false;
        UiTheme.ApplyTypographyToElement(stack);

        FrameworkElement icon = UiTheme.BuildStrokeIcon(
            string.IsNullOrEmpty(iconGeoKey) ? "IconGeoExt" : iconGeoKey,
            iconSize,
            "IconMutedBrush");
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        icon.Margin = new Thickness(0, 0, 0, 12);
        stack.Children.Add(icon);

        if (!string.IsNullOrEmpty(title))
        {
            var titleBlock = new TextBlock();
            titleBlock.Text = title;
            titleBlock.FontSize = 14;
            titleBlock.FontWeight = FontWeights.Normal;
            titleBlock.HorizontalAlignment = HorizontalAlignment.Center;
            titleBlock.TextAlignment = TextAlignment.Center;
            titleBlock.TextWrapping = TextWrapping.Wrap;
            titleBlock.MaxWidth = 280;
            titleBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
            stack.Children.Add(titleBlock);
        }

        if (!string.IsNullOrEmpty(hint))
        {
            var hintBlock = new TextBlock();
            hintBlock.Text = hint;
            hintBlock.FontSize = 12;
            hintBlock.HorizontalAlignment = HorizontalAlignment.Center;
            hintBlock.TextAlignment = TextAlignment.Center;
            hintBlock.TextWrapping = TextWrapping.Wrap;
            hintBlock.MaxWidth = 300;
            hintBlock.Margin = new Thickness(0, 6, 0, 0);
            hintBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            stack.Children.Add(hintBlock);
        }

        if (actionButton != null)
        {
            actionButton.HorizontalAlignment = HorizontalAlignment.Center;
            actionButton.Margin = new Thickness(0, 16, 0, 0);
            stack.Children.Add(actionButton);
        }

        return stack;
    }

    public static FrameworkElement BuildEmptyState(string iconGeoKey, string title, string hint)
    {
        return BuildEmptyState(iconGeoKey, title, hint, null, 28.0);
    }

    public static FrameworkElement BuildExtractorEmptyState(FrameworkElement actionButton)
    {
        return BuildEmptyState(
            "IconGeoArt",
            "拖入 PDF 文版",
            null,
            actionButton,
            28.0);
    }

    public static FrameworkElement BuildSerialEmptyState(FrameworkElement actionButton)
    {
        return BuildEmptyState(
            "IconGeoSerial",
            "补齐编码规则以预览条码",
            null,
            actionButton,
            28.0);
    }

    public static FrameworkElement BuildProofEmptyState(FrameworkElement actionButton)
    {
        return BuildEmptyState(
            "IconGeoProof",
            "拖入或选择旧版与新版稿件",
            "支持 PDF 及兼容 AI 稿件",
            actionButton,
            28.0);
    }

    public static FrameworkElement BuildDielineEmptyState(FrameworkElement actionButton)
    {
        return BuildEmptyState(
            "IconGeoDieline",
            "请检查右侧结构参数",
            "修正尺寸或切换盒型后自动刷新刀线预览",
            actionButton,
            28.0);
    }

    public static FrameworkElement BuildGenericEmptyState(string iconGeoKey, string title, string hint, FrameworkElement actionButton)
    {
        return BuildEmptyState(iconGeoKey, title, hint, actionButton, 28.0);
    }

    private static ImageSource BuildMonochromeGlyphImage(string iconGeoKey, double size)
    {
        UiTheme.EnsureLoaded();
        Geometry baseGeo = UiTheme.Geo(iconGeoKey);
        if (baseGeo == null)
        {
            baseGeo = UiTheme.Geo("IconGeoExt");
        }

        double scale = size / 24.0;
        double stroke = UiTheme.OpticalStrokeWidth(size);
        var brush = new SolidColorBrush(UiTheme.ColorOf("IconMutedBrush"));
        brush.Freeze();

        var group = new DrawingGroup();
        using (DrawingContext dc = group.Open())
        {
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, size, size));
            if (baseGeo != null)
            {
                dc.PushTransform(new ScaleTransform(scale, scale));
                var unscaledPen = new Pen(brush, stroke / scale);
                unscaledPen.StartLineCap = PenLineCap.Round;
                unscaledPen.EndLineCap = PenLineCap.Round;
                unscaledPen.LineJoin = PenLineJoin.Round;
                unscaledPen.Freeze();
                dc.DrawGeometry(null, unscaledPen, baseGeo);
                dc.Pop();
            }
        }
        group.Freeze();
        var img = new DrawingImage(group);
        img.Freeze();
        return img;
    }

    public static ImageSource Keyboard()
    {
        return BuildMonochromeGlyphImage("IconGeoArt", 32.0);
    }

    public static ImageSource Labels()
    {
        return BuildMonochromeGlyphImage("IconGeoSerial", 32.0);
    }

    public static ImageSource Proof()
    {
        return BuildMonochromeGlyphImage("IconGeoProof", 32.0);
    }

    public static ImageSource Dieline()
    {
        return BuildMonochromeGlyphImage("IconGeoDieline", 32.0);
    }
}
