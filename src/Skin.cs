global using System.Windows;
global using System.Windows.Controls;
global using System.Windows.Media;
global using System.Windows.Media.Imaging;
global using System.Windows.Media.Effects;
global using System.Windows.Input;
global using System.Windows.Interop;
global using System.Windows.Threading;
global using System.Windows.Automation;
global using System.Windows.Shell;
global using System.Windows.Markup;
global using static Watts.Skin;
global using Brush = System.Windows.Media.Brush;
global using Align = System.Windows.HorizontalAlignment;
global using VA = System.Windows.VerticalAlignment;
global using Point = System.Windows.Point;
global using Path = System.IO.Path;
namespace Watts;

static class Skin
{
    public static bool Dark;
    public static string Ink => Dark ? "EFF4FF" : "16243C";
    public static string Mid => Dark ? "B7C4DB" : "4A5C76";
    public static string Muted => Dark ? "A0AFC6" : "60728E";
    public static string Line => Dark ? "344358" : "E2EAF4";
    public static string Blue => Dark ? "76BBFF" : "0766D8";
    public static string Mint => Dark ? "43DFC0" : "00856E";
    public static string Orange => Dark ? "FFBA75" : "AA5804";
    public static string Plum => Dark ? "B6A0FF" : "714EDD";
    public static string Surface => Dark ? "1C283E" : "FFFFFF";
    public static string Soft => Dark ? "293850" : "EDF3FB";
    public static string LightBlue => Dark ? "183D64" : "E6F1FF";
    public static string Honey => Dark ? "4A3527" : "FFF0D8";
    public static string Sea => Dark ? "163E3D" : "DDF7EF";
    public static string Stroke => Dark ? "374763" : "FBFFFFFF";
    public static string Background => Dark ? "10192B" : "EDF3FA";
    public static FontFamily Sans = new("Segoe UI Variable Text, Microsoft YaHei UI");
    public static FontFamily Digits = new("Segoe UI Variable Display, Segoe UI, Microsoft YaHei UI");
    public static FontFamily Icons = new("Segoe Fluent Icons, Segoe MDL2 Assets");
    static Dictionary<string, SolidColorBrush> colors = new();
    public static Color C(string s) => B(s).Color;
    public static SolidColorBrush B(string s)
    {
        if (!colors.TryGetValue(s, out var b))
        {
            b = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#" + s)); b.Freeze(); colors[s] = b;
        }
        return b;
    }
    public static LinearGradientBrush Grad(string a, string b, double angle = 0)
    {
        var g = new LinearGradientBrush(C(a), C(b), angle); g.Freeze(); return g;
    }
    public static LinearGradientBrush Grad(string a, string b, string c, double angle)
    {
        var g = new LinearGradientBrush(new GradientStopCollection { new(C(a), 0), new(C(b), .52), new(C(c), 1) }, angle); g.Freeze(); return g;
    }
    public static TextBlock T(string text, double size = 14, string? color = null, bool bold = false, bool numeric = false)
    {
        return new TextBlock { Text = text, FontSize = size, FontFamily = numeric ? Digits : Sans, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, Foreground = B(color ?? Ink), VerticalAlignment = VA.Center, TextWrapping = TextWrapping.NoWrap };
    }
    public static TextBlock Glyph(string glyph, double size = 16, string? color = null)
    {
        var t = T(glyph, size, color); t.FontFamily = Icons; t.HorizontalAlignment = Align.Center; return t;
    }
    public static T Put<T>(Canvas body, T child, double x, double y, double w = double.NaN, double h = double.NaN) where T : FrameworkElement
    {
        if (!double.IsNaN(w)) child.Width = w; if (!double.IsNaN(h)) child.Height = h;
        Canvas.SetLeft(child, x); Canvas.SetTop(child, y); body.Children.Add(child); return child;
    }
    public static Border Box(UIElement? content, string fill, double radius = 16, string? edge = null)
    {
        return new Border { Child = content, CornerRadius = new(radius), Background = B(fill), BorderBrush = edge == null ? null : B(edge), BorderThickness = new(edge == null ? 0 : 1) };
    }
    public static Canvas Card(Canvas main, double x, double y, double w, double h, bool tinted = false)
    {
        var c = new Canvas(); var b = Box(c, Surface, 23, Stroke);
        b.Background = tinted ? (Dark ? Grad("202D49", "19273E", "152E3C", 25) : Grad("FFFFFF", "F9FBFF", "F0FCFE", 23)) : B(Surface);
        b.Effect = new DropShadowEffect { ShadowDepth = 4, BlurRadius = 19, Opacity = Dark ? .13 : .065, Color = C(Dark ? "000000" : "365691"), Direction = 270, RenderingBias = RenderingBias.Performance };
        // Only the empty plate casts a shadow, not the dynamic content.
        b.Child = null; Put(main, b, x, y, w, h); Put(main, c, x, y, w, h); return c;
    }
    public static Border Badge(string text, string ink, string fill, double size = 12)
    {
        var t = T(text, size, ink, true); t.HorizontalAlignment = Align.Center;
        var b = Box(t, fill, 14); b.Padding = new Thickness(9, 3, 9, 4); return b;
    }
    public static StackPanel H(params UIElement[] items)
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VA.Center };
        foreach (var el in items) p.Children.Add(el); return p;
    }
    public static T Gap<T>(T e, double left = 0, double top = 0, double right = 0, double bottom = 0) where T : FrameworkElement { e.Margin = new Thickness(left, top, right, bottom); return e; }
    static ControlTemplate? buttonTpl, inputTpl;
    public static Button Btn(object label, Action action, string tip = "", string? fill = null, string? ink = null, double radius = 12, double font = 13)
    {
        buttonTpl ??= (ControlTemplate)XamlReader.Parse("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="{x:Type Button}">
          <Grid>
            <Border Background="{TemplateBinding Background}" CornerRadius="{Binding Tag, RelativeSource={RelativeSource TemplatedParent}}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}"/>
            <Border x:Name="over" Background="#218AB5ED" Opacity="0" CornerRadius="{Binding Tag, RelativeSource={RelativeSource TemplatedParent}}"/>
            <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center" Margin="{TemplateBinding Padding}" RecognizesAccessKey="True"/>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="over" Property="Opacity" Value="1"/></Trigger>
            <Trigger Property="IsPressed" Value="True"><Setter TargetName="over" Property="Background" Value="#484B88D9"/></Trigger>
            <Trigger Property="IsKeyboardFocused" Value="True"><Setter Property="BorderBrush" Value="#208AFF"/><Setter Property="BorderThickness" Value="2"/></Trigger>
            <Trigger Property="IsEnabled" Value="False"><Setter Property="Opacity" Value=".43"/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
        """);
        var b = new Button
        {
            Content = label,
            Background = B(fill ?? "00000000"),
            Foreground = B(ink ?? Mid),
            FontFamily = Sans,
            FontWeight = FontWeights.SemiBold,
            FontSize = font,
            Padding = new Thickness(0),
            Tag = new CornerRadius(radius),
            BorderThickness = new Thickness(0),
            Template = buttonTpl,
            Cursor = Cursors.Hand
        };
        b.Click += (_, _) => action();
        if (tip != "") { b.ToolTip = tip; AutomationProperties.SetName(b, tip); }
        else if (label is string s) AutomationProperties.SetName(b, s);
        return b;
    }
    public static Button IconBtn(string gs, string tip, Action action, bool chosen = false) => Btn(Glyph(gs, 15, chosen ? Blue : Mid), action, tip, chosen ? LightBlue : null, radius: 16);
    public static TextBox Input(string text, string name)
    {
        inputTpl ??= (ControlTemplate)XamlReader.Parse("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="{x:Type TextBox}">
            <Border Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="1.4" CornerRadius="10" Padding="6,0">
              <ScrollViewer x:Name="PART_ContentHost" VerticalAlignment="Center"/>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property="IsKeyboardFocused" Value="True"><Setter Property="BorderBrush" Value="#248CFF"/></Trigger>
            </ControlTemplate.Triggers>
        </ControlTemplate>
        """);
        var t = new TextBox { Text = text, FontFamily = Sans, FontSize = 15, Foreground = B(Ink), Background = B(Soft), BorderBrush = B(Soft), CaretBrush = B(Blue), TextAlignment = TextAlignment.Center, MaxLength = 12, Template = inputTpl };
        t.GotKeyboardFocus += (_, _) => t.SelectAll();
        AutomationProperties.SetName(t, name); return t;
    }
    public static Canvas Seg(string[] labels, int selected, Action<int> click, double width, double height = 34, double size = 13)
    {
        var c = new Canvas { Width = width, Height = height }; Put(c, Box(null, Dark ? "142035" : "DFE8F3", height / 2), 0, 0, width, height);
        double w = (width - 6) / labels.Length;
        for (int i = 0; i < labels.Length; i++)
        {
            int n = i; var active = n == selected;
            var b = Btn(labels[i], () => click(n), "", active ? (Dark ? "354961" : "FFFFFF") : null, active ? Ink : Mid, height / 2 - 2, size);
            b.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
            if (active)
            {
                var plate = Box(null, Dark ? "354961" : "FFFFFF", height / 2 - 2);
                plate.Effect = new DropShadowEffect { BlurRadius = 5, ShadowDepth = 1, Opacity = .15, Color = C("243752"), Direction = 270 };
                Put(c, plate, 3 + w * i, 3, w, height - 6);
            }
            Put(c, b, 3 + w * i, 3, w, height - 6);
        }
        return c;
    }
    public static void Rule(Canvas c, double x, double y, double w) => Put(c, Box(null, Line, 0), x, y, w, 1);
    public static TextBlock Right(Canvas c, string s, double x, double y, double w, double size = 14, string? col = null, bool bold = false, bool numeric = false)
    {
        var t = T(s, size, col, bold, numeric); t.TextAlignment = TextAlignment.Right; return Put(c, t, x, y, w);
    }
    public static TextBlock Label(Canvas c, string s, double x, double y, double size = 14, string? col = null, bool bold = false, bool numeric = false) => Put(c, T(s, size, col, bold, numeric), x, y);
    public static void SetBadge(Border b, string s, string ink, string fill)
    {
        var t = (TextBlock)b.Child; t.Text = s; t.Foreground = B(ink); b.Background = B(fill);
    }
    public static void Accessible(FrameworkElement e, string title, string help = "") { AutomationProperties.SetName(e, title); if (help != "") AutomationProperties.SetHelpText(e, help); }
}
