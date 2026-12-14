using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace AudioCombiner;

/// Історія рівня сигналу джерела: стовпчики біжать справа наліво
public sealed class LevelWave : FrameworkElement
{
    const double Step = 7, Bar = 4;
    readonly float[] history = new float[256];
    int head;

    public void Push(float level)
    {
        head = (head + 1) % history.Length;
        history[head] = level;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        var ink = (Brush)FindResource("Ink");
        var dim = (Brush)FindResource("Line");
        int n = Math.Min(history.Length, (int)(ActualWidth / Step));
        for (int i = 0; i < n; i++)
        {
            float v = history[(head - i + history.Length) % history.Length];
            double h = Bar + (ActualHeight - Bar) * v;
            dc.DrawRoundedRectangle(v > 0.02f ? ink : dim, null,
                new Rect(ActualWidth - i * Step - Bar, (ActualHeight - h) / 2, Bar, h), Bar / 2, Bar / 2);
        }
    }
}

/// Кабелі від джерела до ввімкнених пристроїв; під час роботи по них біжить сигнал
public sealed class CableLayer : FrameworkElement
{
    /// Відступ карток зліва — у ньому лежать кабелі
    const double Gutter = 64;

    public static readonly Color[] Palette =
        [Rgb(0xFF7A59), Rgb(0x4CB8FF), Rgb(0xF4C542), Rgb(0x45D6A0), Rgb(0xFF7FC0), Rgb(0xA99BFF)];

    static Color Rgb(int v) => Color.FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v);

    IReadOnlyList<DeviceCard> cards = [];
    ScrollViewer? list;
    double phase;
    float level;

    public CableLayer()
    {
        IsHitTestVisible = false;
        ClipToBounds = true;
    }

    public void Update(IReadOnlyList<DeviceCard> cards, ScrollViewer list, float level, double seconds)
    {
        this.cards = cards;
        this.list = list;
        this.level = level;
        if (SystemParameters.ClientAreaAnimation) phase = (phase + seconds * 90) % 10000;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (list == null) return;
        double listTop = list.TranslatePoint(new Point(), this).Y;
        var bg = (Brush)FindResource("Bg");
        var line = (Brush)FindResource("Line");

        var plugged = cards.Where(c => c.Plugged).ToList();
        double gap = plugged.Count > 1 ? Math.Min(11, 40.0 / (plugged.Count - 1)) : 0;

        // Гнізда: порожні — сірі, під'єднані — кольору кабелю
        dc.PushClip(new RectangleGeometry(new Rect(0, listTop, ActualWidth, Math.Max(0, ActualHeight - listTop))));
        foreach (var c in cards)
        {
            var p = Jack(c);
            dc.DrawEllipse(bg, new Pen(c.Plugged ? new SolidColorBrush(c.Color) : line, 3), p, 9, 9);
        }
        dc.Pop();

        for (int i = 0; i < plugged.Count; i++)
        {
            var c = plugged[i];
            var end = Jack(c);
            // Найближча картка — найправіша доріжка, тож кабелі не перетинаються
            double x = Gutter - 22 - i * gap;
            const double r = 16;
            var path = new StreamGeometry();
            using (var g = path.Open())
            {
                g.BeginFigure(new Point(x, 0), false, false);
                if (end.Y - r < listTop)
                {
                    // Картку прокручено вгору за край списку
                    continue;
                }
                g.LineTo(new Point(x, end.Y - r), true, true);
                g.QuadraticBezierTo(new Point(x, end.Y), new Point(Math.Min(x + r, end.X), end.Y), true, true);
                g.LineTo(end, true, true);
            }
            path.Freeze();

            Pen Cable(double alpha, double width) => new(new SolidColorBrush(c.Color) { Opacity = alpha }, width)
                { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, DashCap = PenLineCap.Round };

            if (c.Active)
            {
                dc.DrawGeometry(null, Cable(0.08 + 0.25 * level, 12), path);
                dc.DrawGeometry(null, Cable(0.45, 4), path);
                var pulse = Cable(1, 4);
                pulse.DashStyle = new DashStyle([4, 7], -phase / 4); // штрихи в одиницях товщини
                dc.DrawGeometry(null, pulse, path);
            }
            else dc.DrawGeometry(null, Cable(0.75, 4), path);

            if (end.Y > listTop) dc.DrawEllipse(new SolidColorBrush(c.Color), null, end, 5, 5);
        }
    }

    Point Jack(DeviceCard c) => c.TranslatePoint(new Point(0, 33), this);
}
