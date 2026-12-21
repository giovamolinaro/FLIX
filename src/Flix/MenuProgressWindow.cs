using System.IO;
using System.Linq;
using IO = System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Flix;

internal sealed class MenuProgressWindow : Window
{
    internal const double CardWidth = 440;
    internal const double CardHeight = 210;
    const double ShadowPad = 40;
    internal const double BarHeight = 4;
#if FLIX_LAB
    const double DemoFraction = 0.40;
#endif
    internal const string PreviewFileName = "foto.png";
    internal const string PreviewFormatName = "JPG";
    internal const string PrerequisiteStatus = "Verifica prerequisiti...";
    internal const string WaitingEngineStatus = "Attesa disponibilità motore...";
    internal const string DownloadStatus = "Download motore...";
    internal const string IntegrityStatus = "Verifica integrità...";
    internal const string InstallStatus = "Installazione motore...";
    internal const string PreparingConversionStatus = "Preparazione conversione...";
    internal const string RunningStatus = "Conversione in corso...";
    internal const string CompletingStatus = "Completamento...";
#if FLIX_LAB
    internal const string PartialPercentText = "40%";
#endif
    internal const string SuccessStatus = "Conversione completata";
    internal const string ErrorStatus = "Conversione non riuscita.";
    internal const string ErrorDetail = "Il file originale non è stato modificato.";
    internal const string CloseText = "Chiudi";
    internal const bool OpensFolderOnSuccess = false;
    internal const int SuccessAutoCloseMilliseconds = 0;
    internal const string CancelledStatus = "Conversione annullata";
    internal const string CancelText = "Annulla";
    internal const string BusyDetail = "Nessuna nuova conversione è stata avviata.";

    static readonly FontFamily FontFace = MenuProgressBlueTheme.UiFont;
    static readonly SolidColorBrush Accent = MenuProgressBlueTheme.Accent;
    static readonly SolidColorBrush AccentSoft = MenuProgressBlueTheme.AccentSoft;
    static readonly SolidColorBrush AccentInk = MenuProgressBlueTheme.AccentInk;
    static readonly SolidColorBrush TitleBrush = MenuProgressBlueTheme.TitleBrush;
    static readonly SolidColorBrush FileBrush = MenuProgressBlueTheme.FileBrush;
    static readonly SolidColorBrush Muted = MenuProgressBlueTheme.Muted;
    static readonly SolidColorBrush Body = MenuProgressBlueTheme.Body;
    static readonly SolidColorBrush Neutral = MenuProgressBlueTheme.Neutral;
    static readonly SolidColorBrush SuccessInk = MenuProgressBlueTheme.SuccessInk;
    static readonly SolidColorBrush SuccessBrush = MenuProgressBlueTheme.Success;
    static readonly SolidColorBrush Red = MenuProgressBlueTheme.Red;
    static readonly SolidColorBrush RedSoft = MenuProgressBlueTheme.RedSoft;
    static readonly SolidColorBrush GhostText = MenuProgressBlueTheme.GhostText;
    static readonly SolidColorBrush GhostFill = MenuProgressBlueTheme.GhostFill;
    static readonly SolidColorBrush GhostBorder = MenuProgressBlueTheme.GhostBorder;
    static readonly SolidColorBrush TrackBrush = MenuProgressBlueTheme.TrackBrush;
    static readonly SolidColorBrush Hairline = MenuProgressBlueTheme.Hairline;
    static readonly SolidColorBrush PillBrush = MenuProgressBlueTheme.PillBrush;
    static readonly SolidColorBrush PillInk = MenuProgressBlueTheme.PillInk;
    static readonly Brush CardBrush = MenuProgressBlueTheme.CardBrush;
    static readonly Brush VeilBrush = MenuProgressBlueTheme.VeilBrush;
    static readonly Brush SliderBrush = MenuProgressBlueTheme.SliderBrush;
    static readonly ControlTemplate ButtonTemplate = CreateButtonTemplate();

    readonly Border card;
    readonly Border veil;
    readonly TranslateTransform cardShift = new();
    readonly Grid track = new() { Height = BarHeight, SnapsToDevicePixels = true, ClipToBounds = true };
    readonly Border fill;
    readonly Border slider;
    readonly TranslateTransform sliderShift = new();
    readonly Grid mark = new() { Width = 36, Height = 36, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed, RenderTransformOrigin = new Point(0.5, 0.5) };
    readonly Grid copy;
    readonly ScaleTransform markScale = new(1, 1);
    readonly Ellipse circle;
    readonly Polyline check;
    readonly Line stem;
    readonly Ellipse dot;
    readonly TextBlock status = new() { FontFamily = FontFace, FontSize = 13.5, Foreground = Body, TextWrapping = TextWrapping.NoWrap, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock detail = new() { FontFamily = FontFace, FontSize = 12, Foreground = RedSoft, Margin = new Thickness(0, 2, 0, 0), Visibility = Visibility.Collapsed, TextWrapping = TextWrapping.Wrap };
    readonly TextBlock percent = new() { FontFamily = FontFace, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = Accent, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
    readonly Button button;
    readonly double circleUnits;
    readonly double checkUnits;
    readonly double stemUnits;
    Phase phase;
    TextBlock sourceName = null!;
    TextBlock formatName = null!;
    readonly bool previewMode;
    MenuProgressModel? live;
    MenuProgressModel.View applied;
    int? measuredPercent;
    bool rendered;
    bool shown;
    bool veiled;
    bool closed;
    bool loopPending;
    bool entrancePlayed;
    int veilGeneration;
    int fillGeneration;

#if FLIX_LAB
    internal static int ShowPreview()
    {
        var application = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
        application.Run(new MenuProgressWindow());
        return 0;
    }
#endif

    MenuProgressWindow(bool preview = true)
    {
        Title = "FLIX — Conversione";
        Width = CardWidth + ShadowPad * 2;
        Height = CardHeight + ShadowPad * 2;
        WindowStartupLocation = preview ? WindowStartupLocation.CenterScreen : WindowStartupLocation.Manual;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = true;
        Topmost = false;
        UseLayoutRounding = true;
        FontFamily = FontFace;
        Icon = LoadWindowIcon();
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        TextOptions.SetTextRenderingMode(this, TextRenderingMode.Grayscale);

        var root = new Grid { Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)) };
        veil = new Border { Background = VeilBrush, Opacity = 0, Visibility = Visibility.Collapsed };
        root.Children.Add(veil);

        card = new Border
        {
            Width = CardWidth,
            Height = CardHeight,
            CornerRadius = new CornerRadius(18),
            Background = CardBrush,
            BorderBrush = Hairline,
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            RenderTransform = cardShift,
            Effect = new DropShadowEffect
            {
                BlurRadius = 22,
                ShadowDepth = 5,
                Direction = 270,
                Opacity = 0.40,
                Color = Colors.Black,
                RenderingBias = RenderingBias.Performance
            }
        };
        root.Children.Add(card);

        var body = new Grid { Margin = new Thickness(24, 0, 24, 0), VerticalAlignment = VerticalAlignment.Center };
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        card.Child = body;

        var header = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var logo = new Image
        {
            Source = LoadHeaderLogo(),
            Width = 24,
            Height = 24,
            Margin = new Thickness(0, 0, 10, 0),
            VerticalAlignment = VerticalAlignment.Center,
            SnapsToDevicePixels = true
        };
        RenderOptions.SetBitmapScalingMode(logo, BitmapScalingMode.HighQuality);
        Grid.SetColumn(logo, 0);
        header.Children.Add(logo);
        var title = new TextBlock
        {
            Text = "FLIX — Conversione",
            FontFamily = FontFace,
            FontSize = 15,
            FontWeight = FontWeights.SemiBold,
            Foreground = TitleBrush,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(title, 1);
        header.Children.Add(title);
        Grid.SetRow(header, 0);
        body.Children.Add(header);

        var meta = BuildMeta();
        Grid.SetRow(meta, 1);
        body.Children.Add(meta);

        var statusHost = new Grid { Height = 44, VerticalAlignment = VerticalAlignment.Center };
        statusHost.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        statusHost.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        statusHost.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        mark.RenderTransform = markScale;
        mark.Children.Add(BuildMark(out circle, out check, out stem, out dot, out circleUnits, out checkUnits, out stemUnits));
        Grid.SetColumn(mark, 0);
        statusHost.Children.Add(mark);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(status);
        words.Children.Add(detail);
        Grid.SetColumn(words, 1);
        statusHost.Children.Add(words);
        Grid.SetColumn(percent, 2);
        statusHost.Children.Add(percent);
        Grid.SetRow(statusHost, 2);
        body.Children.Add(statusHost);
        copy = statusHost;

        track.Margin = new Thickness(0);
        var bar = new Border
        {
            Height = BarHeight,
            Margin = new Thickness(0, 12, 0, 16),
            CornerRadius = new CornerRadius(2),
            Background = TrackBrush,
            SnapsToDevicePixels = true,
            ClipToBounds = true,
            Child = track
        };
        fill = new Border { Height = BarHeight, Width = 0, CornerRadius = new CornerRadius(2), Background = Accent, HorizontalAlignment = HorizontalAlignment.Left, Visibility = Visibility.Collapsed };
        slider = new Border { Width = 112, Height = BarHeight, CornerRadius = new CornerRadius(2), Background = SliderBrush, HorizontalAlignment = HorizontalAlignment.Left, Visibility = Visibility.Collapsed, RenderTransform = sliderShift, IsHitTestVisible = false };
        track.Children.Add(fill);
        track.Children.Add(slider);
        Grid.SetRow(bar, 3);
        body.Children.Add(bar);

        button = new Button
        {
            Height = 32,
            MinWidth = 108,
            Padding = new Thickness(0),
            FontFamily = FontFace,
            FontSize = 12.5,
            Cursor = Cursors.Hand,
            FocusVisualStyle = null,
            Template = ButtonTemplate,
            HorizontalAlignment = HorizontalAlignment.Right,
            OverridesDefaultStyle = true
        };
        button.Click += (_, _) => OnAction();
        Grid.SetRow(button, 4);
        body.Children.Add(button);

        Content = root;
        if (!preview)
        {
            card.Cursor = Cursors.SizeAll;
            card.MouseLeftButtonDown += OnLiveDragStart;
        }
        PreviewKeyDown += OnPreviewKeyDown;
        track.SizeChanged += OnTrackSize;
        previewMode = preview;
        ContentRendered += (_, _) =>
        {
            rendered = true;
            if (!entrancePlayed)
            {
                entrancePlayed = true;
                PlayEntrance();
            }
#if FLIX_LAB
            if (previewMode)
            {
                ApplyPreviewFromEnvironment();
                if (phase == Phase.Indeterminate) ApplyPhase(Phase.Indeterminate);
                SchedulePreviewCapture();
            }
            else
#endif
            ApplyLive();
            Activate();
            Focus();
        };
    }

    internal void Refresh()
    {
        if (!rendered || closed || previewMode) return;
        ApplyLive();
    }

    Grid BuildMeta()
    {
        var meta = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        meta.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        meta.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        sourceName = new TextBlock
        {
            Text = PreviewFileName,
            FontFamily = FontFace,
            FontSize = 13.5,
            Foreground = FileBrush,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        meta.Children.Add(sourceName);
        var destination = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        destination.Children.Add(new TextBlock
        {
            Text = "Destinazione",
            FontFamily = FontFace,
            FontSize = 11.5,
            Foreground = Muted,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(12, 0, 8, 0)
        });
        destination.Children.Add(new Border
        {
            Background = PillBrush,
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(8, 2, 8, 2),
            Child = formatName = new TextBlock
            {
                Text = PreviewFormatName,
                FontFamily = FontFace,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = PillInk,
                VerticalAlignment = VerticalAlignment.Center
            }
        });
        Grid.SetColumn(destination, 1);
        meta.Children.Add(destination);
        return meta;
    }

    static Canvas BuildMark(out Ellipse circle, out Polyline check, out Line stem, out Ellipse dot, out double circleUnits, out double checkUnits, out double stemUnits)
    {
        const double thickness = 2.25;
        circle = new Ellipse
        {
            Width = 29.2,
            Height = 29.2,
            StrokeThickness = thickness,
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = new RotateTransform(-90),
            IsHitTestVisible = false
        };
        Canvas.SetLeft(circle, 3.4);
        Canvas.SetTop(circle, 3.4);
        circleUnits = ApplyDash(circle, 2 * Math.PI * 14.6 / thickness);
        var points = new PointCollection { new Point(0, 6.2), new Point(5.4, 11.4), new Point(15, 0) };
        points.Freeze();
        check = new Polyline { Points = points, StrokeThickness = thickness, StrokeLineJoin = PenLineJoin.Round, IsHitTestVisible = false };
        Canvas.SetLeft(check, 11);
        Canvas.SetTop(check, 12.6);
        checkUnits = ApplyDash(check, Length(points) / thickness);
        stem = new Line { X1 = 1.2, Y1 = 0, X2 = 1.2, Y2 = 7.8, StrokeThickness = thickness, IsHitTestVisible = false };
        Canvas.SetLeft(stem, 16.8);
        Canvas.SetTop(stem, 11.4);
        stemUnits = ApplyDash(stem, 7.8 / thickness);
        dot = new Ellipse { Width = 2.8, Height = 2.8, Fill = Red, Opacity = 0, IsHitTestVisible = false };
        Canvas.SetLeft(dot, 16.6);
        Canvas.SetTop(dot, 22.1);
        var canvas = new Canvas { Width = 36, Height = 36, IsHitTestVisible = false };
        canvas.Children.Add(circle);
        canvas.Children.Add(check);
        canvas.Children.Add(stem);
        canvas.Children.Add(dot);
        return canvas;
    }

    static double ApplyDash(Shape shape, double units)
    {
        double span = Math.Max(0.1, units * 1.02);
        shape.StrokeStartLineCap = PenLineCap.Round;
        shape.StrokeEndLineCap = PenLineCap.Round;
        var dashes = new DoubleCollection { span, span };
        dashes.Freeze();
        shape.StrokeDashArray = dashes;
        shape.StrokeDashOffset = span;
        shape.Fill = Brushes.Transparent;
        return span;
    }

    static double Length(PointCollection points)
    {
        double length = 0;
        for (int i = 1; i < points.Count; i++) length += Distance(points[i - 1], points[i]);
        return length;
    }

    void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (!previewMode)
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            if (live != null && live.Phase is MenuProgressModel.View.Indeterminate or MenuProgressModel.View.Determinate) live.RequestCancel();
            else Close();
            return;
        }
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
            return;
        }
        if (e.Key == Key.B)
        {
            e.Handled = true;
            ToggleVeil();
            return;
        }
        Phase? next = e.Key switch
        {
            Key.D1 or Key.NumPad1 => Phase.Indeterminate,
            Key.D2 or Key.NumPad2 => Phase.Partial,
            Key.D3 or Key.NumPad3 => Phase.Success,
            Key.D4 or Key.NumPad4 => Phase.Error,
            Key.D5 or Key.NumPad5 => Phase.Cancelled,
            _ => null
        };
        if (next == null) return;
        e.Handled = true;
        ApplyPhase(next.Value);
    }

    void OnAction()
    {
        if (closed) return;
        var view = previewMode ? ViewOf(phase) : (live?.Phase ?? MenuProgressModel.View.Idle);
        switch (DecideClick(previewMode, view))
        {
            case Click.CancelJob:
                live?.RequestCancel();
                return;
            case Click.ShowCancelled:
                ApplyPhase(Phase.Cancelled);
                return;
            default:
                Close();
                return;
        }
    }

    void ApplyPhase(Phase value)
    {
        if (closed) return;
        phase = value;
        StopLoop();
        StopMark();
        detail.Visibility = Visibility.Collapsed;
        percent.Visibility = Visibility.Collapsed;
        track.Background = TrackBrush;
        switch (value)
        {
            case Phase.Indeterminate:
                status.Text = RunningStatus;
                status.Foreground = Body;
                Relabel(ActionLabel(MenuProgressModel.View.Indeterminate), false, null);
                HideMark();
                ShowIndeterminate();
                break;
            case Phase.Partial:
#if FLIX_LAB
                status.Text = RunningStatus;
                status.Foreground = Body;
                percent.Text = PartialPercentText;
                percent.Visibility = Visibility.Visible;
                Relabel(ActionLabel(MenuProgressModel.View.Determinate), false, null);
                HideMark();
                AnimateFill(DemoFraction, 460);
#else
                status.Text = RunningStatus;
                status.Foreground = Body;
                Relabel(ActionLabel(MenuProgressModel.View.Determinate), false, null);
                HideMark();
#endif
                break;
            case Phase.Success:
                status.Text = SuccessStatus;
                status.Foreground = SuccessBrush;
                Relabel(ActionLabel(MenuProgressModel.View.Success), ActionIsPrimary(MenuProgressModel.View.Success), null);
                AnimateFill(1, 360, fill.Visibility == Visibility.Visible ? fill.ActualWidth / Math.Max(track.ActualWidth, 1) : 0);
                PlayMark(true);
                break;
            case Phase.Error:
                status.Text = ErrorStatus;
                status.Foreground = Red;
                detail.Text = ErrorDetail;
                detail.Visibility = Visibility.Visible;
                Relabel(ActionLabel(MenuProgressModel.View.Error), false, null);
                ClearFill();
                PlayMark(false);
                break;
            default:
                status.Text = CancelledStatus;
                status.Foreground = Neutral;
                Relabel(ActionLabel(MenuProgressModel.View.Cancelled), false, null);
                HideMark();
                ShrinkFill();
                break;
        }
        if (shown) Fade(copy);
        shown = true;
    }

    void ShowIndeterminate()
    {
        fill.BeginAnimation(WidthProperty, null);
        fill.Width = 0;
        fill.Visibility = Visibility.Collapsed;
        slider.Visibility = Visibility.Visible;
        if (track.ActualWidth < 8)
        {
            loopPending = true;
            return;
        }
        StartLoop();
    }

    void StartLoop()
    {
        loopPending = false;
        double width = track.ActualWidth;
        if (width < 8 || phase != Phase.Indeterminate) return;
        var animation = new DoubleAnimation(-slider.Width, width, TimeSpan.FromMilliseconds(980))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        };
        sliderShift.BeginAnimation(TranslateTransform.XProperty, animation);
    }

    void StopLoop()
    {
        loopPending = false;
        sliderShift.BeginAnimation(TranslateTransform.XProperty, null);
        sliderShift.X = 0;
        slider.Visibility = Visibility.Collapsed;
    }

    void AnimateFill(double fraction, int milliseconds, double? fromFraction = null)
    {
        fillGeneration++;
        StopLoop();
        double span = track.ActualWidth;
        fill.Background = Accent;
        fill.Visibility = Visibility.Visible;
        if (span < 8)
        {
            fill.BeginAnimation(WidthProperty, null);
            fill.Width = 0;
            return;
        }
        double from = Math.Clamp((fromFraction ?? 0) * span, 0, span);
        double to = Math.Clamp(fraction * span, 0, span);
        fill.BeginAnimation(WidthProperty, null);
        fill.Width = from;
        fill.BeginAnimation(WidthProperty, new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(milliseconds))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.HoldEnd
        });
    }

    void ClearFill()
    {
        fillGeneration++;
        StopLoop();
        fill.BeginAnimation(WidthProperty, null);
        fill.Width = 0;
        fill.Visibility = Visibility.Collapsed;
    }

    void ShrinkFill()
    {
        if (fill.Visibility != Visibility.Visible)
        {
            ClearFill();
            return;
        }
        int generation = ++fillGeneration;
        double from = fill.ActualWidth;
        var animation = new DoubleAnimation(from, 0, TimeSpan.FromMilliseconds(200))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn },
            FillBehavior = FillBehavior.HoldEnd
        };
        animation.Completed += (_, _) =>
        {
            if (closed || generation != fillGeneration || phase != Phase.Cancelled) return;
            double current = fill.ActualWidth;
            fill.BeginAnimation(WidthProperty, null);
            fill.Width = current;
            fill.Width = 0;
            fill.Visibility = Visibility.Collapsed;
        };
        fill.BeginAnimation(WidthProperty, animation);
    }

    void HideMark()
    {
        StopMark();
        mark.Visibility = Visibility.Collapsed;
    }

    void PlayMark(bool success)
    {
        StopMark();
        mark.Visibility = Visibility.Visible;
        mark.Opacity = 0;
        markScale.ScaleX = 0.94;
        markScale.ScaleY = 0.94;
        circle.Stroke = success ? SuccessBrush : Red;
        check.Visibility = success ? Visibility.Visible : Visibility.Collapsed;
        stem.Visibility = success ? Visibility.Collapsed : Visibility.Visible;
        dot.Visibility = success ? Visibility.Collapsed : Visibility.Visible;
        dot.Opacity = 0;
        check.Stroke = SuccessBrush;
        stem.Stroke = Red;
        ResetDash(circle, circleUnits);
        ResetDash(check, checkUnits);
        ResetDash(stem, stemUnits);
        DrawDash(circle, circleUnits, success ? 420 : 260, success ? 30 : 20);
        if (success) DrawDash(check, checkUnits, 340, 250);
        else
        {
            DrawDash(stem, stemUnits, 220, 160);
            dot.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160))
            {
                BeginTime = TimeSpan.FromMilliseconds(220),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                FillBehavior = FillBehavior.HoldEnd
            });
        }
        mark.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)) { FillBehavior = FillBehavior.HoldEnd });
        var scale = new DoubleAnimation(0.94, 1, TimeSpan.FromMilliseconds(success ? 320 : 220))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.HoldEnd
        };
        markScale.BeginAnimation(ScaleTransform.ScaleXProperty, scale);
        markScale.BeginAnimation(ScaleTransform.ScaleYProperty, scale.Clone());
    }

    static void ResetDash(Shape shape, double units)
    {
        shape.BeginAnimation(Shape.StrokeDashOffsetProperty, null);
        shape.StrokeDashOffset = units;
    }

    static void DrawDash(Shape shape, double units, int durationMs, int delayMs)
    {
        shape.BeginAnimation(Shape.StrokeDashOffsetProperty, new DoubleAnimation(units, 0, TimeSpan.FromMilliseconds(durationMs))
        {
            BeginTime = TimeSpan.FromMilliseconds(delayMs),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut },
            FillBehavior = FillBehavior.HoldEnd
        });
    }

    void StopMark()
    {
        circle.BeginAnimation(Shape.StrokeDashOffsetProperty, null);
        check.BeginAnimation(Shape.StrokeDashOffsetProperty, null);
        stem.BeginAnimation(Shape.StrokeDashOffsetProperty, null);
        dot.BeginAnimation(OpacityProperty, null);
        mark.BeginAnimation(OpacityProperty, null);
        markScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        markScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        mark.Opacity = 1;
        markScale.ScaleX = 1;
        markScale.ScaleY = 1;
    }

    void Relabel(string text, bool primary, string? tip)
    {
        button.Content = text;
        button.ToolTip = tip;
        button.Background = primary ? SuccessBrush : GhostFill;
        button.BorderBrush = primary ? AccentSoft : GhostBorder;
        button.BorderThickness = new Thickness(1);
        button.Foreground = primary ? SuccessInk : GhostText;
        button.FontWeight = primary ? FontWeights.SemiBold : FontWeights.Normal;
        if (!shown) return;
        button.BeginAnimation(OpacityProperty, null);
        button.Opacity = 1;
        button.BeginAnimation(OpacityProperty, new DoubleAnimation(0.4, 1, TimeSpan.FromMilliseconds(140))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.Stop
        });
    }

    static void Fade(UIElement element)
    {
        element.BeginAnimation(OpacityProperty, null);
        element.Opacity = 1;
        element.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.Stop
        });
    }

    void PlayEntrance()
    {
        card.Opacity = 0;
        cardShift.Y = 8;
        Opacity = 1;
        card.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.HoldEnd
        });
        cardShift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(8, 0, TimeSpan.FromMilliseconds(280))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.HoldEnd
        });
    }

    void ToggleVeil()
    {
        if (closed) return;
        veiled = !veiled;
        int generation = ++veilGeneration;
        veil.BeginAnimation(OpacityProperty, null);
        if (veiled)
        {
            PlaceVeil();
            veil.Opacity = 0;
            veil.Visibility = Visibility.Visible;
            veil.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                FillBehavior = FillBehavior.HoldEnd
            });
            Activate();
            return;
        }
        double current = veil.Opacity;
        veil.Opacity = current;
        var hide = new DoubleAnimation(current, 0, TimeSpan.FromMilliseconds(140))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn },
            FillBehavior = FillBehavior.Stop
        };
        hide.Completed += (_, _) =>
        {
            if (closed || generation != veilGeneration || veiled) return;
            veil.BeginAnimation(OpacityProperty, null);
            veil.Opacity = 0;
            veil.Visibility = Visibility.Collapsed;
            PlaceCard();
            Activate();
        };
        veil.BeginAnimation(OpacityProperty, hide);
    }

    void PlaceVeil()
    {
        double left = SystemParameters.VirtualScreenLeft;
        double top = SystemParameters.VirtualScreenTop;
        double width = SystemParameters.VirtualScreenWidth;
        double height = SystemParameters.VirtualScreenHeight;
        if (width < 200 || height < 200)
        {
            var area = SystemParameters.WorkArea;
            left = area.Left;
            top = area.Top;
            width = area.Width;
            height = area.Height;
        }
        Left = left;
        Top = top;
        Width = width;
        Height = height;
    }

    void PlaceCard()
    {
        double width = CardWidth + ShadowPad * 2;
        double height = CardHeight + ShadowPad * 2;
        var area = SystemParameters.WorkArea;
        Width = width;
        Height = height;
        Left = area.Left + Math.Max(0, (area.Width - width) / 2);
        Top = area.Top + Math.Max(0, (area.Height - height) / 2);
    }

    void OnTrackSize(object sender, SizeChangedEventArgs e)
    {
        if (closed) return;
        if (phase == Phase.Indeterminate && loopPending)
        {
            if (e.NewSize.Width < 8) return;
            StartLoop();
            return;
        }
        if (!previewMode && phase == Phase.Partial && measuredPercent is int percent && e.NewSize.Width >= 8 && fill.Width < 1)
            AnimateFill(percent / 100.0, 460, 0);
    }

    protected override void OnClosed(EventArgs e)
    {
        closed = true;
        if (!previewMode && live != null && live.Phase is MenuProgressModel.View.Indeterminate or MenuProgressModel.View.Determinate)
            live.RequestCancel();
        veilGeneration++;
        StopLoop();
        StopMark();
        fill.BeginAnimation(WidthProperty, null);
        veil.BeginAnimation(OpacityProperty, null);
        card.BeginAnimation(OpacityProperty, null);
        cardShift.BeginAnimation(TranslateTransform.YProperty, null);
        button.BeginAnimation(OpacityProperty, null);
        status.BeginAnimation(OpacityProperty, null);
        track.SizeChanged -= OnTrackSize;
        PreviewKeyDown -= OnPreviewKeyDown;
        base.OnClosed(e);
    }

    static double Distance(Point a, Point b)
    {
        double x = a.X - b.X;
        double y = a.Y - b.Y;
        return Math.Sqrt(x * x + y * y);
    }

    static ImageSource? LoadWindowIcon()
    {
        string path = IO.Path.Combine(AppContext.BaseDirectory, ContextMenuNext.ParentIconFileName);
        if (!IO.File.Exists(path)) return TryLoadTaskbarIconFromPng();
        try
        {
            using var stream = IO.File.OpenRead(path);
            using var icon = new System.Drawing.Icon(stream, 32, 32);
            ImageSource source = Imaging.CreateBitmapSourceFromHIcon(
                icon.Handle,
                Int32Rect.Empty,
                BitmapSizeOptions.FromWidthAndHeight(32, 32));
            if (source.CanFreeze) source.Freeze();
            return source;
        }
        catch (IOException)
        {
            return TryLoadTaskbarIconFromPng();
        }
    }

    static ImageSource? TryLoadTaskbarIconFromPng()
    {
        string? png = ResolveTransparentLogoPng();
        if (png == null || !IO.File.Exists(png)) return null;
        var image = new BitmapImage();
        image.BeginInit();
        image.UriSource = new Uri(png, UriKind.Absolute);
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.EndInit();
        if (image.CanFreeze) image.Freeze();
        return image;
    }

    static string? ResolveTransparentLogoPng()
    {
        string assets = IO.Path.Combine(AppContext.BaseDirectory, "Assets", "Square44x44Logo.targetsize-32_altform-unplated.png");
        if (IO.File.Exists(assets)) return assets;
        assets = IO.Path.Combine(AppContext.BaseDirectory, "Assets", "Square44x44Logo.png");
        return IO.File.Exists(assets) ? assets : null;
    }

    static ImageSource? LoadHeaderLogo()
    {
        string path = IO.Path.Combine(AppContext.BaseDirectory, ContextMenuNext.ParentIconFileName);
        if (!IO.File.Exists(path)) return null;
        using var stream = IO.File.OpenRead(path);
        var decoder = new IconBitmapDecoder(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        if (decoder.Frames.Count == 0) return null;
        BitmapFrame? pick = null;
        foreach (var frame in decoder.Frames)
            if (frame.PixelWidth == 24) { pick = frame; break; }
        pick ??= decoder.Frames.OrderBy(frame => Math.Abs(frame.PixelWidth - 24)).First();
        if (pick.CanFreeze) pick.Freeze();
        return pick;
    }

#if FLIX_LAB
    void ApplyPreviewFromEnvironment()
    {
        string? file = Environment.GetEnvironmentVariable("FLIX_UI_PREVIEW_FILE");
        if (!string.IsNullOrWhiteSpace(file)) sourceName.Text = file;
        string? format = Environment.GetEnvironmentVariable("FLIX_UI_PREVIEW_FORMAT");
        if (!string.IsNullOrWhiteSpace(format)) formatName.Text = format;
        string? phaseToken = Environment.GetEnvironmentVariable("FLIX_UI_PREVIEW_PHASE");
        if (string.IsNullOrWhiteSpace(phaseToken)) return;
        Phase? mapped = phaseToken.Trim().ToLowerInvariant() switch
        {
            "indeterminate" or "1" or "preparation" or "preparing" => Phase.Indeterminate,
            "partial" or "2" or "conversion" or "running" => Phase.Partial,
            "success" or "3" or "completed" => Phase.Success,
            "error" or "4" => Phase.Error,
            "cancelled" or "5" or "cancel" => Phase.Cancelled,
            _ => null
        };
        if (mapped != null) ApplyPhase(mapped.Value);
    }

    void SchedulePreviewCapture()
    {
        string? shot = Environment.GetEnvironmentVariable("FLIX_UI_PREVIEW_SHOT");
        if (string.IsNullOrWhiteSpace(shot) || !previewMode) return;
        _ = Dispatcher.InvokeAsync(() =>
        {
            try
            {
                if (closed) return;
                UpdateLayout();
                var bounds = new Rect(0, 0, ActualWidth, ActualHeight);
                if (bounds.Width < 8 || bounds.Height < 8) return;
                double dpi = 96;
                if (int.TryParse(Environment.GetEnvironmentVariable("FLIX_UI_PREVIEW_DIP_SCALE"), out int scale) && scale is >= 100 and <= 400)
                    dpi = scale;
                var bitmap = new RenderTargetBitmap((int)Math.Ceiling(bounds.Width), (int)Math.Ceiling(bounds.Height), dpi, dpi, PixelFormats.Pbgra32);
                bitmap.Render(this);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                string? directory = IO.Path.GetDirectoryName(shot);
                if (!string.IsNullOrWhiteSpace(directory)) IO.Directory.CreateDirectory(directory);
                using var stream = IO.File.Create(shot);
                encoder.Save(stream);
                if (!closed) Close();
            }
            catch (IOException) { }
            catch (InvalidOperationException) { }
        }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
    }
#endif

    static ControlTemplate CreateButtonTemplate()
    {
        var border = new FrameworkElementFactory(typeof(Border));
        border.Name = "bd";
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
        border.SetValue(Border.PaddingProperty, new Thickness(16, 0, 16, 0));
        border.SetBinding(Border.BackgroundProperty, new Binding(nameof(Background)) { RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent) });
        border.SetBinding(Border.BorderBrushProperty, new Binding(nameof(BorderBrush)) { RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent) });
        border.SetBinding(Border.BorderThicknessProperty, new Binding(nameof(BorderThickness)) { RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent) });
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        presenter.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
        presenter.SetValue(ContentPresenter.RecognizesAccessKeyProperty, false);
        border.AppendChild(presenter);
        var template = new ControlTemplate(typeof(Button)) { VisualTree = border };
        template.Triggers.Add(new Trigger { Property = UIElement.IsMouseOverProperty, Value = true });
        ((Trigger)template.Triggers[0]).Setters.Add(new Setter(UIElement.OpacityProperty, 0.88, "bd"));
        var pressed = new Trigger { Property = ButtonBase.IsPressedProperty, Value = true };
        pressed.Setters.Add(new Setter(UIElement.OpacityProperty, 0.74, "bd"));
        template.Triggers.Add(pressed);
        return template;
    }

    enum Phase { Indeterminate, Partial, Success, Error, Cancelled }

    internal const bool LiveWindowDraggable = true;

    internal static MenuProgressWindow ShowLive(MenuProgressModel model)
    {
        var window = new MenuProgressWindow(false);
        window.Bind(model);
        var lease = MenuWindowPlacement.Acquire();
        window.Closed += (_, _) => lease.Dispose();
        lease.ApplyTo(window);
        window.Opacity = 0;
        window.Show();
        return window;
    }

    void OnLiveDragStart(object sender, MouseButtonEventArgs e)
    {
        if (closed || previewMode) return;
        if (e.ButtonState != MouseButtonState.Pressed) return;
        e.Handled = true;
        try { DragMove(); }
        catch (InvalidOperationException) { }
    }

    internal void Attach(MenuProgressModel model)
    {
        Bind(model);
        measuredPercent = null;
        Refresh();
    }

    void Bind(MenuProgressModel model)
    {
        live = model;
        sourceName.Text = string.IsNullOrWhiteSpace(model.FileName) ? "—" : model.FileName;
        formatName.Text = string.IsNullOrWhiteSpace(model.Format) ? "—" : model.Format;
    }

    void ApplyLive()
    {
        if (live == null || closed) return;
        var view = live.Phase;
        button.IsEnabled = view is not (MenuProgressModel.View.Indeterminate or MenuProgressModel.View.Determinate)
            || !live.CancelLocked;
        if (view == MenuProgressModel.View.Determinate)
        {
            if (live.Percent is not int percent || percent is < 1 or > 99) return;
            if (applied == view && measuredPercent == percent && status.Text == live.Status) return;
            measuredPercent = percent;
            applied = view;
            ShowMeasured(percent);
            if (!string.IsNullOrWhiteSpace(live.Status)) status.Text = live.Status;
            return;
        }
        if (view is MenuProgressModel.View.Indeterminate)
        {
            if (live.Percent is int hold and >= 1 and <= 99)
            {
                ShowMeasured(hold);
                status.Text = string.IsNullOrWhiteSpace(live.Status) ? RunningStatus : live.Status;
                if (!string.IsNullOrWhiteSpace(live.Detail) && !live.CancelLocked)
                {
                    detail.Text = live.Detail;
                    detail.Foreground = Muted;
                    detail.Visibility = Visibility.Visible;
                }
                else if (live.CancelLocked && !string.IsNullOrWhiteSpace(live.Detail))
                {
                    detail.Text = live.Detail;
                    detail.Foreground = Muted;
                    detail.Visibility = Visibility.Visible;
                }
                else detail.Visibility = Visibility.Collapsed;
                Relabel(ActionLabel(view), false, live.CancelLocked ? live.Detail : null);
                applied = view;
                return;
            }
            if (applied != view && applied != MenuProgressModel.View.Determinate)
            {
                applied = view;
                ApplyPhase(Phase.Indeterminate);
            }
            else if (applied != view)
                applied = view;
            status.Text = string.IsNullOrWhiteSpace(live.Status) ? RunningStatus : live.Status;
            if (!string.IsNullOrWhiteSpace(live.Detail) && !live.CancelLocked)
            {
                detail.Text = live.Detail;
                detail.Foreground = Muted;
                detail.Visibility = Visibility.Visible;
            }
            else if (live.CancelLocked && !string.IsNullOrWhiteSpace(live.Detail))
            {
                detail.Text = live.Detail;
                detail.Foreground = Muted;
                detail.Visibility = Visibility.Visible;
            }
            else
            {
                detail.Visibility = Visibility.Collapsed;
            }
            Relabel(ActionLabel(view), false, live.CancelLocked ? live.Detail : null);
            return;
        }
        if (applied == view) return;
        applied = view;
        switch (view)
        {
            case MenuProgressModel.View.Success:
                ApplyPhase(Phase.Success);
                if (!string.IsNullOrWhiteSpace(live.ResultName)) sourceName.Text = live.ResultName;
                percent.Text = "100%";
                percent.Visibility = Visibility.Visible;
#if FLIX_LAB
                ScheduleLaboratoryClose();
#endif
                break;
            case MenuProgressModel.View.Error:
                ApplyPhase(Phase.Error);
                status.Text = string.IsNullOrWhiteSpace(live.Status) ? ErrorStatus : live.Status;
                detail.Text = string.IsNullOrWhiteSpace(live.Detail) ? ErrorDetail : live.Detail;
                detail.Foreground = RedSoft;
                detail.Visibility = Visibility.Visible;
#if FLIX_LAB
                ScheduleLaboratoryClose();
#endif
                break;
            case MenuProgressModel.View.Busy:
                ApplyPhase(Phase.Error);
                status.Text = string.IsNullOrWhiteSpace(live.Status) ? MenuConversion.BusyMessage : live.Status;
                detail.Text = string.IsNullOrWhiteSpace(live.Detail) ? BusyDetail : live.Detail;
                detail.Foreground = RedSoft;
                detail.Visibility = Visibility.Visible;
                percent.Visibility = Visibility.Collapsed;
#if FLIX_LAB
                ScheduleLaboratoryClose();
#endif
                break;
            case MenuProgressModel.View.Cancelled:
                ApplyPhase(Phase.Cancelled);
#if FLIX_LAB
                ScheduleLaboratoryClose();
#endif
                break;
            default:
                ApplyPhase(Phase.Indeterminate);
                break;
        }
    }

#if FLIX_LAB
    void ScheduleLaboratoryClose()
    {
        string? raw = Environment.GetEnvironmentVariable("FLIX_TEST_CLOSE_AFTER_SETTLED_MS");
        if (!int.TryParse(raw, out int delay) || delay < 0) return;
        _ = Dispatcher.InvokeAsync(async () =>
        {
            try
            {
                await Task.Delay(delay).ConfigureAwait(true);
                if (!closed) Close();
            }
            catch (InvalidOperationException) { }
        });
    }
#endif

    void ShowMeasured(int value)
    {
        if (closed || phase is Phase.Success or Phase.Error or Phase.Cancelled) return;
        int shown = Math.Clamp(value, 1, 99);
        if (phase != Phase.Partial)
        {
            phase = Phase.Partial;
            status.Text = string.IsNullOrWhiteSpace(live?.Status) ? RunningStatus : live.Status;
            status.Foreground = Body;
            if (string.IsNullOrWhiteSpace(live?.Detail)) detail.Visibility = Visibility.Collapsed;
            Relabel(ActionLabel(MenuProgressModel.View.Determinate), false, live?.CancelLocked == true ? live.Detail : null);
            HideMark();
            Fade(copy);
        }
        percent.Text = shown + "%";
        percent.Visibility = Visibility.Visible;
        double from = fill.Visibility == Visibility.Visible && track.ActualWidth > 1 ? fill.ActualWidth / track.ActualWidth : 0;
        AnimateFill(shown / 100.0, 460, from);
    }

    internal enum Click { CancelJob, ShowCancelled, CloseWindow }

    internal static Click DecideClick(bool preview, MenuProgressModel.View view)
    {
        bool running = view is MenuProgressModel.View.Indeterminate or MenuProgressModel.View.Determinate;
        if (!running) return Click.CloseWindow;
        return preview ? Click.ShowCancelled : Click.CancelJob;
    }

    internal static string ActionLabel(MenuProgressModel.View view) =>
        view is MenuProgressModel.View.Indeterminate or MenuProgressModel.View.Determinate ? CancelText : CloseText;

    internal static bool ActionIsPrimary(MenuProgressModel.View view) => view == MenuProgressModel.View.Success;

    static MenuProgressModel.View ViewOf(Phase phase) => phase switch
    {
        Phase.Indeterminate => MenuProgressModel.View.Indeterminate,
        Phase.Partial => MenuProgressModel.View.Determinate,
        Phase.Success => MenuProgressModel.View.Success,
        Phase.Error => MenuProgressModel.View.Error,
        _ => MenuProgressModel.View.Cancelled
    };
}

internal static class MenuProgressRouter
{
    internal enum Kind { Ignored, Busy, Started, Validation }
    internal const bool UsesBalloon = false;

    internal static Kind Classify(string? message, bool sessionOpen, out string format)
    {
        format = "";
        if (string.IsNullOrWhiteSpace(message)) return sessionOpen ? Kind.Ignored : Kind.Validation;
        if (message == MenuConversion.BusyMessage) return Kind.Busy;
        if (TryStarted(message, out format)) return sessionOpen ? Kind.Ignored : Kind.Started;
        return sessionOpen ? Kind.Ignored : Kind.Validation;
    }

    internal static bool TryStarted(string message, out string format)
    {
        format = "";
        const string prefix = "Conversione in ";
        if (!message.StartsWith(prefix, StringComparison.Ordinal) || message.Length < prefix.Length + 2 || message[^1] != '.') return false;
        string token = message[prefix.Length..^1];
        if (token.Length is < 1 or > 8 || token.Any(ch => !char.IsAsciiLetterOrDigit(ch))) return false;
        format = token;
        return true;
    }

    internal static string DisplayFormat(string format)
    {
        if (string.IsNullOrWhiteSpace(format)) return "";
        return format.All(char.IsAsciiLetterOrDigit) ? format.ToUpperInvariant() : format;
    }
}

internal sealed class MenuProgressModel
{
    internal enum View { Idle, Indeterminate, Determinate, Success, Error, Cancelled, Busy }

    readonly CancellationTokenSource? job;
    bool measured;
    int pipelineFloor;
    internal View Phase { get; private set; } = View.Idle;
    internal string FileName { get; private set; } = "";
    internal string Format { get; private set; } = "";
    internal string Status { get; private set; } = "";
    internal string? Detail { get; private set; }
    internal int? Percent { get; private set; }
    internal bool ShowCheck { get; private set; }
    internal bool CancelRequested { get; private set; }
    internal string? Folder { get; private set; }
    internal string? ResultName { get; private set; }
    internal bool OpensWheel => false;

    MenuProgressModel(string fileName, string format, CancellationTokenSource? job)
    {
        FileName = fileName ?? "";
        Format = format ?? "";
        this.job = job;
    }

    internal static MenuProgressModel Start(string fileName, string format, CancellationTokenSource? job, string? status = null)
    {
        return new MenuProgressModel(fileName, format, job)
        {
            Phase = View.Indeterminate,
            Status = string.IsNullOrWhiteSpace(status) ? MenuProgressWindow.RunningStatus : status
        };
    }

    internal static MenuProgressModel Cancelled(string fileName, string format)
    {
        return new MenuProgressModel(fileName, format, null)
        {
            Phase = View.Cancelled,
            Status = MenuProgressWindow.CancelledStatus,
            Detail = MenuConversion.CancelledMessage
        };
    }

    internal void ApplyPipeline(string status, string? detail, int? percent)
    {
        if (Phase is View.Success or View.Error or View.Cancelled or View.Busy) return;
        Status = status;
        Detail = string.IsNullOrWhiteSpace(detail) ? null : Clean(detail);
        ShowCheck = false;
        if (percent is >= 1 and <= 99)
        {
            pipelineFloor = Math.Max(pipelineFloor, percent.Value);
            Percent = Math.Max(Percent ?? 0, percent.Value);
            Phase = View.Determinate;
            measured = true;
        }
        else
        {
            if (pipelineFloor > 0)
                Percent = pipelineFloor;
            Phase = View.Indeterminate;
        }
    }

    internal bool CancelLocked { get; private set; }

    internal void SetCancelLocked(bool locked) => CancelLocked = locked;

    internal static MenuProgressModel Reject(string fileName, string format, string? message, bool busy)
    {
        return new MenuProgressModel(fileName, format, null)
        {
            Phase = busy ? View.Busy : View.Error,
            Status = busy ? MenuConversion.BusyMessage : MenuProgressWindow.ErrorStatus,
            Detail = busy ? MenuProgressWindow.BusyDetail : Clean(message)
        };
    }

    internal static MenuProgressModel FromOutcome(MenuConversion.Outcome outcome)
    {
        var model = new MenuProgressModel("", "", null);
        model.Complete(outcome);
        return model;
    }

    internal bool Report(int percent)
    {
        if (Phase is not (View.Indeterminate or View.Determinate)) return false;
        if (percent is < 1 or > 99) return false;
        // Per un solo file il motore emette 2 all'avvio, 25 sulle immagini e 35 sui dati senza misurare il lavoro.
        // Il 100 del contatore arriva prima che Outcome confermi il successo: non va mai mostrato qui.
        if (!measured)
        {
            if (percent is 2 or 25 or 35) return false;
            measured = true;
        }
        int mapped = pipelineFloor >= 68
            ? Math.Clamp(70 + percent * 29 / 100, 1, 99)
            : percent;
        if (mapped < pipelineFloor) mapped = pipelineFloor;
        if (Percent is int prior && mapped < prior) return false;
        if (Percent == mapped && Phase == View.Determinate) return false;
        pipelineFloor = Math.Max(pipelineFloor, mapped);
        Percent = mapped;
        Phase = View.Determinate;
        Status = MenuProgressWindow.RunningStatus;
        ShowCheck = false;
        Detail = null;
        return true;
    }

    internal void RequestCancel()
    {
        if (Phase is not (View.Indeterminate or View.Determinate)) return;
        if (CancelLocked) return;
        if (CancelRequested) return;
        CancelRequested = true;
        Evidence.Log("conversion.cancel.requested", new { file = FileName, format = Format });
        try { job?.Cancel(); }
        catch (ObjectDisposedException) { }
    }

    internal void Complete(MenuConversion.Outcome outcome)
    {
        if (Phase is View.Success or View.Error or View.Cancelled or View.Busy) return;
        ShowCheck = false;
        Percent = null;
        Folder = null;
        ResultName = null;
        Detail = null;
        switch (outcome.Status)
        {
            case MenuConversion.Status.Success:
                Phase = View.Success;
                Status = MenuProgressWindow.SuccessStatus;
                Percent = 100;
                ShowCheck = true;
                Folder = outcome.Folder;
                ResultName = FileNameOf(outcome.Output);
                break;
            case MenuConversion.Status.Cancelled:
                Phase = View.Cancelled;
                Status = MenuProgressWindow.CancelledStatus;
                break;
            case MenuConversion.Status.Busy:
                Phase = View.Busy;
                Status = string.IsNullOrWhiteSpace(outcome.Message) ? MenuConversion.BusyMessage : Clean(outcome.Message);
                Detail = MenuProgressWindow.BusyDetail;
                break;
            default:
                Phase = View.Error;
                Status = MenuProgressWindow.ErrorStatus;
                Detail = Clean(outcome.Message);
                break;
        }
    }

    static string Clean(string? message)
    {
        if (string.IsNullOrWhiteSpace(message)) return MenuProgressWindow.ErrorDetail;
        return message.Replace('\r', ' ').Replace('\n', ' ').Trim();
    }

    static string? FileNameOf(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        try { return System.IO.Path.GetFileName(path); }
        catch (ArgumentException) { return null; }
    }
}
