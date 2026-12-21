using System;
using System.Windows;
using System.Windows.Controls;
using Toolbox.Extractor;
using Box = System.Drawing.RectangleF;

partial class Studio
{
    const int Frame = 3, Free = 5, PointTool = 6;

    int tool
    {
        get
        {
            ExtractorSession s = ActiveExtractorSession;
            return s != null ? (int)s.ActiveTool : 0;
        }
    }

    Grid Area
    {
        get
        {
            ExtractorView v = ResolveActiveExtractor();
            return v != null ? v.ViewportGrid : null;
        }
    }

    void SyncSettings()
    {
        ExtractorView v = ResolveActiveExtractor();
        if (v != null) v.SyncFileSettings();
    }

    void RefreshStyle()
    {
        ExtractorView v = ResolveActiveExtractor();
        if (v != null) v.RefreshStyle();
    }

    void Render()
    {
        ExtractorView v = ResolveActiveExtractor();
        if (v != null) v.RenderCurrentPage();
    }

    void Move(double dx, double dy)
    {
        ExtractorView v = ResolveActiveExtractor();
        if (v != null) v.Move(dx, dy);
    }

    void Zoom(double value, Point? pos = null)
    {
        ExtractorView v = ResolveActiveExtractor();
        if (v != null) v.Zoom(value, pos);
    }

    void EndGesture()
    {
        ExtractorView v = ResolveActiveExtractor();
        if (v != null) v.EndGesture();
    }

    void CancelTool()
    {
        ExtractorView v = ResolveActiveExtractor();
        if (v != null) v.CancelTool();
    }

    void ChooseTool(int value)
    {
        ExtractorView v = ResolveActiveExtractor();
        if (v != null) v.ChooseTool(value);
    }

    void ConfigureRegion(int type, Box box)
    {
        ExtractorView v = ResolveActiveExtractor();
        if (v != null) v.ConfigureRegion(type, box);
    }

    Point Local(Point p)
    {
        ExtractorView v = ResolveActiveExtractor();
        return v != null ? v.Local(p) : new Point();
    }

    int Hit(Point p)
    {
        ExtractorView v = ResolveActiveExtractor();
        return v != null ? v.Hit(p) : -1;
    }

    void Hover(Point p)
    {
        ExtractorView v = ResolveActiveExtractor();
        if (v != null) v.Hover(p);
    }

    void Begin(Point p)
    {
        ExtractorView v = ResolveActiveExtractor();
        if (v != null) v.Begin(p);
    }

    void Drag(Point p)
    {
        ExtractorView v = ResolveActiveExtractor();
        if (v != null) v.Drag(p);
    }

    void Finish(Point p)
    {
        ExtractorView v = ResolveActiveExtractor();
        if (v != null) v.Finish(p);
    }

    void Undo()
    {
        ExtractorView v = ResolveActiveExtractor();
        if (v != null) v.Undo();
    }
}
