using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace GeminiQuotaWidget.Controls;

/// <summary>
/// 12時方向から時計回りに伸びるリングゲージコントロール
/// </summary>
public partial class RingGauge : System.Windows.Controls.UserControl
{
    private const double CanvasSize = 126.0;
    private const double CenterX = CanvasSize / 2.0;
    private const double CenterY = CanvasSize / 2.0;
    private const double ArcRadius = 47.25; // (104 - 9.5) / 2

    public static readonly DependencyProperty ProgressProperty =
        DependencyProperty.Register(nameof(Progress), typeof(double), typeof(RingGauge),
            new PropertyMetadata(0.0, OnVisualPropertyChanged));

    public static readonly DependencyProperty ValueTextProperty =
        DependencyProperty.Register(nameof(ValueText), typeof(string), typeof(RingGauge),
            new PropertyMetadata("0%", OnVisualPropertyChanged));

    public static readonly DependencyProperty LabelTextProperty =
        DependencyProperty.Register(nameof(LabelText), typeof(string), typeof(RingGauge),
            new PropertyMetadata("USAGE", OnVisualPropertyChanged));

    public static readonly DependencyProperty ArcBrushProperty =
        DependencyProperty.Register(nameof(ArcBrush), typeof(System.Windows.Media.Brush), typeof(RingGauge),
            new PropertyMetadata(new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x00, 0xE8, 0xD5)), OnVisualPropertyChanged));

    public static readonly DependencyProperty LabelBrushProperty =
        DependencyProperty.Register(nameof(LabelBrush), typeof(System.Windows.Media.Brush), typeof(RingGauge),
            new PropertyMetadata(new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x1C, 0xEA, 0xD8)), OnVisualPropertyChanged));

    public static readonly DependencyProperty TrackBrushProperty =
        DependencyProperty.Register(nameof(TrackBrush), typeof(System.Windows.Media.Brush), typeof(RingGauge),
            new PropertyMetadata(new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x25, 0x4A, 0x6E)), OnVisualPropertyChanged));

    public static readonly DependencyProperty ShowOuterDashedRingProperty =
        DependencyProperty.Register(nameof(ShowOuterDashedRing), typeof(bool), typeof(RingGauge),
            new PropertyMetadata(false, OnVisualPropertyChanged));

    public RingGauge()
    {
        InitializeComponent();
        UpdateVisuals();
    }

    /// <summary>進捗率（0.0〜1.0）</summary>
    public double Progress
    {
        get => (double)GetValue(ProgressProperty);
        set => SetValue(ProgressProperty, value);
    }

    /// <summary>中央の大きな数値テキスト</summary>
    public string ValueText
    {
        get => (string)GetValue(ValueTextProperty);
        set => SetValue(ValueTextProperty, value);
    }

    /// <summary>中央下部のラベルテキスト</summary>
    public string LabelText
    {
        get => (string)GetValue(LabelTextProperty);
        set => SetValue(LabelTextProperty, value);
    }

    /// <summary>円弧のストローク色</summary>
    public System.Windows.Media.Brush ArcBrush
    {
        get => (System.Windows.Media.Brush)GetValue(ArcBrushProperty);
        set => SetValue(ArcBrushProperty, value);
    }

    /// <summary>ラベルの文字色</summary>
    public System.Windows.Media.Brush LabelBrush
    {
        get => (System.Windows.Media.Brush)GetValue(LabelBrushProperty);
        set => SetValue(LabelBrushProperty, value);
    }

    /// <summary>背景トラック円のストローク色</summary>
    public System.Windows.Media.Brush TrackBrush
    {
        get => (System.Windows.Media.Brush)GetValue(TrackBrushProperty);
        set => SetValue(TrackBrushProperty, value);
    }

    /// <summary>外周に白い点線リングを表示するか</summary>
    public bool ShowOuterDashedRing
    {
        get => (bool)GetValue(ShowOuterDashedRingProperty);
        set => SetValue(ShowOuterDashedRingProperty, value);
    }

    private static void OnVisualPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is RingGauge gauge)
        {
            gauge.UpdateVisuals();
        }
    }

    private void UpdateVisuals()
    {
        ValueTextBlock.Text = ValueText;
        LabelTextBlock.Text = LabelText;
        LabelTextBlock.Foreground = LabelBrush;
        TrackRing.Stroke = TrackBrush;
        ProgressArc.Stroke = ArcBrush;
        OuterDashedRing.Visibility = ShowOuterDashedRing ? Visibility.Visible : Visibility.Collapsed;

        var clamped = Math.Clamp(Progress, 0.0, 1.0);
        if (clamped <= 0.001)
        {
            ProgressArc.Data = null;
            return;
        }

        // 360度ちょうどだと ArcSegment が描画されないため 359.9度として扱う
        var angle = clamped >= 0.999 ? 359.9 : clamped * 360.0;
        var isLargeArc = angle > 180.0;

        var startPoint = new System.Windows.Point(CenterX, CenterY - ArcRadius);
        var radians = (angle - 90.0) * Math.PI / 180.0;
        var endPoint = new System.Windows.Point(
            CenterX + ArcRadius * Math.Cos(radians),
            CenterY + ArcRadius * Math.Sin(radians));

        var figure = new PathFigure
        {
            StartPoint = startPoint,
            IsClosed = false,
            IsFilled = false
        };

        figure.Segments.Add(new ArcSegment
        {
            Point = endPoint,
            Size = new System.Windows.Size(ArcRadius, ArcRadius),
            IsLargeArc = isLargeArc,
            SweepDirection = SweepDirection.Clockwise,
            IsStroked = true
        });

        ProgressArc.Data = new PathGeometry([figure]);
    }
}
