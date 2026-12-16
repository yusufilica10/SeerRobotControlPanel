using Microsoft.Maui.Graphics;

namespace SeerRobotControlPanel.Services;

/// <summary>Harita JSON'undan yalnızca görselleştirme yapar; robot hareketini yönetmez.</summary>
public sealed class AreaMapDrawing : IDrawable
{
    public Dictionary<string, (float X,float Y)> Points { get; } = new();
    public List<(string From,string To)> Edges { get; } = new();
    public List<string> OrderedRoute { get; set; } = new();
    public (float X,float Y)? Robot { get; set; }
    public int CompletedCount { get; set; }
    public Action? Changed { get; set; }

    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
        canvas.FillColor = Color.FromArgb("#101C27");
        canvas.FillRectangle(dirtyRect);
        if (Points.Count == 0) return;

        float minX = Points.Values.Min(p => p.X), maxX = Points.Values.Max(p => p.X);
        float minY = Points.Values.Min(p => p.Y), maxY = Points.Values.Max(p => p.Y);
        float padding = 20;
        float scale = Math.Min((dirtyRect.Width - padding*2)/Math.Max(1,maxX-minX),
                               (dirtyRect.Height-padding*2)/Math.Max(1,maxY-minY));
        float cx = (dirtyRect.Width - (maxX-minX)*scale)/2;
        float cy = (dirtyRect.Height - (maxY-minY)*scale)/2;
        PointF Pos((float X,float Y) v) => new(cx+(v.X-minX)*scale,
            dirtyRect.Height-cy-(v.Y-minY)*scale);

        canvas.StrokeColor = Color.FromArgb("#345569");
        canvas.StrokeSize = 1.4f;
        var seen = new HashSet<string>();
        foreach (var (from,to) in Edges)
        {
            if (!Points.TryGetValue(from,out var a)||!Points.TryGetValue(to,out var b)) continue;
            var key = string.CompareOrdinal(from,to)<0?from+"|"+to:to+"|"+from;
            if(!seen.Add(key)) continue;
            var pa=Pos(a);var pb=Pos(b);
            canvas.DrawLine(pa.X,pa.Y,pb.X,pb.Y);
        }
        canvas.StrokeColor = Color.FromArgb("#2ED3B7");
        canvas.StrokeSize = 3.1f;
        for (int i=1; i<Math.Min(CompletedCount,OrderedRoute.Count); i++)
        {
            if(!Points.TryGetValue(OrderedRoute[i-1],out var a)||!Points.TryGetValue(OrderedRoute[i],out var b)) continue;
            var pa=Pos(a);var pb=Pos(b);
            canvas.DrawLine(pa.X,pa.Y,pb.X,pb.Y);
        }
        foreach(var p in Points.Values)
        {
            var pos=Pos(p);
            canvas.FillColor=Color.FromArgb("#90AFC2");
            canvas.FillCircle(pos.X,pos.Y,2.3f);
        }
        if(Robot is { } robot)
        {
            var pos=Pos(robot);
            canvas.FillColor=Color.FromArgb("#FFC857");
            canvas.FillCircle(pos.X,pos.Y,7f);
            canvas.StrokeColor=Colors.White;
            canvas.StrokeSize=2;
            canvas.DrawCircle(pos.X,pos.Y,7f);
        }
    }
}
