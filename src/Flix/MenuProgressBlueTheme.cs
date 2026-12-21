using System.Windows;
using System.Windows.Media;

namespace Flix;

/// <summary>Palette Blue Identity campionata da Dialogo FLIX con avanzamento conversione.png (UI-HF01).</summary>
internal static class MenuProgressBlueTheme
{
    // Campioni (coordinate immagine 1672×941, area card centrata)
    internal const string ReferenceAsset = "Dialogo FLIX con avanzamento conversione.png";
    // card_top (836,208) #0D2749 | card_bottom (836,704) #06142E
    // file (336,318) #0D2A4A | status (461,378) #0D2241 | track_fill (441,438) #0B203D
    // track_empty (1251,438) #071B39 | accent bar (420,522) #00FBFF | percent (1357,401) #00DFF0
    // btn (1281,493) #061934 | badge bg (1291,318) #0A1D39

    static readonly FontFamily FontFace = new("Segoe UI");

    internal static FontFamily UiFont => FontFace;

    internal static SolidColorBrush Accent => Freeze(0x00, 0xFB, 0xFF);
    internal static SolidColorBrush AccentSoft => Freeze(0x00, 0xDF, 0xF0);
    internal static SolidColorBrush AccentInk => Freeze(0x04, 0x1C, 0x29);
    internal static SolidColorBrush TitleBrush => Freeze(0xF4, 0xF8, 0xFC);
    internal static SolidColorBrush FileBrush => Freeze(0xE6, 0xEE, 0xF7);
    internal static SolidColorBrush Muted => Freeze(0x93, 0xA8, 0xBE);
    internal static SolidColorBrush Body => Freeze(0xD2, 0xDC, 0xE8);
    internal static SolidColorBrush Neutral => Freeze(0xA8, 0xB6, 0xC6);
    internal static SolidColorBrush Success => Freeze(0x3D, 0xE8, 0xF0);
    internal static SolidColorBrush SuccessInk => Freeze(0x08, 0x1E, 0x2B);
    internal static SolidColorBrush Red => Freeze(0xF0, 0x71, 0x78);
    internal static SolidColorBrush RedSoft => Freeze(0xF0, 0xC2, 0xC6);
    internal static SolidColorBrush GhostText => Freeze(0xE3, 0xEC, 0xF5);
    internal static SolidColorBrush GhostFill => Freeze(0xFF, 0xFF, 0xFF, 12);
    internal static SolidColorBrush GhostBorder => Freeze(0x8A, 0xA8, 0xC3, 56);
    internal static SolidColorBrush TrackBrush => Freeze(0xFF, 0xFF, 0xFF, 22);
    internal static SolidColorBrush Hairline => Freeze(0xFF, 0xFF, 0xFF, 28);
    internal static SolidColorBrush PillBrush => Freeze(0x00, 0xE8, 0xFF, 40);
    internal static SolidColorBrush PillInk => Freeze(0x00, 0xF6, 0xFF);

    internal static Brush CardBrush { get; } = CreateCardBrush();
    internal static Brush VeilBrush { get; } = CreateVeilBrush();
    internal static Brush SliderBrush { get; } = CreateSliderBrush();

    internal static SolidColorBrush Freeze(byte r, byte g, byte b, byte a = 255)
    {
        var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
        brush.Freeze();
        return brush;
    }

    static Brush CreateCardBrush()
    {
        var linear = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        linear.GradientStops.Add(new GradientStop(Color.FromRgb(0x13, 0x2D, 0x50), 0));
        linear.GradientStops.Add(new GradientStop(Color.FromRgb(0x0D, 0x27, 0x49), 0.42));
        linear.GradientStops.Add(new GradientStop(Color.FromRgb(0x06, 0x14, 0x2E), 1));

        var glow = new RadialGradientBrush
        {
            GradientOrigin = new Point(0.30, 0.06),
            Center = new Point(0.30, 0.06),
            RadiusX = 0.92,
            RadiusY = 0.78,
            Opacity = 0.55
        };
        glow.GradientStops.Add(new GradientStop(Color.FromArgb(96, 0x22, 0x63, 0x8A), 0));
        glow.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0x06, 0x14, 0x2E), 1));

        var group = new DrawingGroup();
        group.Children.Add(new GeometryDrawing(linear, null, new RectangleGeometry(new Rect(0, 0, 1, 1))));
        group.Children.Add(new GeometryDrawing(glow, null, new RectangleGeometry(new Rect(0, 0, 1, 1))));
        group.Freeze();

        var brush = new DrawingBrush(group) { Stretch = Stretch.Fill };
        brush.Freeze();
        return brush;
    }

    static Brush CreateVeilBrush()
    {
        var brush = new RadialGradientBrush { GradientOrigin = new Point(0.5, 0.5), Center = new Point(0.5, 0.5), RadiusX = 0.62, RadiusY = 0.75 };
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(150, 4, 10, 22), 0));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(186, 5, 12, 26), 0.45));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(210, 4, 9, 20), 1));
        brush.Freeze();
        return brush;
    }

    static Brush CreateSliderBrush()
    {
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0.5), EndPoint = new Point(1, 0.5) };
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0x00, 0xFB, 0xFF), 0));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(255, 0x00, 0xFB, 0xFF), 0.38));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(255, 0x00, 0xFB, 0xFF), 0.62));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0x00, 0xFB, 0xFF), 1));
        brush.Freeze();
        return brush;
    }
}