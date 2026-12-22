// =============================================================================
// REFERENCE TEMPLATE: Minimal Linux WPF Stubs for C# 7.3 Compilation & Tests
// Copy directly to tests/WpfStubs.cs (NEVER include in main.cs, import.sb, or update.sb!).
//
// Add to your .csproj:
//   <PropertyGroup>
//     <OutputType>Exe</OutputType>
//     <TargetFramework>net10.0</TargetFramework>
//     <LangVersion>7.3</LangVersion>
//     <Nullable>disable</Nullable>
//     <ImplicitUsings>disable</ImplicitUsings>
//     <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
//     <NoWarn>$(NoWarn);SYSLIB0014</NoWarn>
//   </PropertyGroup>
//   <ItemGroup>
//     <PackageReference Include="Newtonsoft.Json" Version="13.0.3" />
//     <Compile Include="WpfStubs.cs" />
//     <Compile Include="Tests.cs" />
//   </ItemGroup>
//   <Target Name="GenerateTestableMainCs" BeforeTargets="CoreCompile">
//     <PropertyGroup>
//       <TestableMainCsPath>$(IntermediateOutputPath)TestableMain.g.cs</TestableMainCsPath>
//     </PropertyGroup>
//     <Exec Command="python3 -c &quot;import pathlib; s = pathlib.Path('../main.cs').read_text(encoding='utf-8').replace('public class CPHInline', 'public class CPHInline : MockCPHBase', 1); p = pathlib.Path(r'$(TestableMainCsPath)'); p.parent.mkdir(parents=True, exist_ok=True); p.write_text(s, encoding='utf-8')&quot;" />
//     <ItemGroup>
//       <Compile Include="$(TestableMainCsPath)" />
//     </ItemGroup>
//   </Target>
// =============================================================================

using System;
using System.Collections.Generic;
using System.Windows.Media;
using System.Windows.Threading;

namespace System.Windows
{
    public static class Clipboard
    {
        public static void SetText(string text) { }
        public static string GetText() => "";
    }
    public enum WindowState
    {
        Normal,
        Minimized,
        Maximized
    }

    public enum Visibility
    {
        Visible,
        Hidden,
        Collapsed
    }

    public enum TextWrapping
    {
        NoWrap,
        Wrap
    }

    public enum VerticalAlignment
    {
        Top,
        Center,
        Bottom,
        Stretch
    }

    public enum HorizontalAlignment
    {
        Left,
        Center,
        Right,
        Stretch
    }

    public enum MessageBoxButton
    {
        OK,
        OKCancel,
        YesNoCancel,
        YesNo
    }

    public enum MessageBoxImage
    {
        None,
        Error,
        Question,
        Warning,
        Information
    }

    public enum MessageBoxResult
    {
        None,
        OK,
        Cancel,
        Yes,
        No
    }

    public struct Thickness
    {
        public double Left, Top, Right, Bottom;
        public Thickness(double uniformLength) { Left = Top = Right = Bottom = uniformLength; }
        public Thickness(double left, double top, double right, double bottom) { Left = left; Top = top; Right = right; Bottom = bottom; }
    }

    public struct CornerRadius
    {
        public double TopLeft, TopRight, BottomRight, BottomLeft;
        public CornerRadius(double uniformRadius) { TopLeft = TopRight = BottomRight = BottomLeft = uniformRadius; }
    }

    public struct Point
    {
        public double X, Y;
        public Point(double x, double y) { X = x; Y = y; }
    }

    public struct Rect
    {
        public double X, Y, Width, Height;
        public Rect(double x, double y, double width, double height) { X = x; Y = y; Width = width; Height = height; }
    }

    public class FontWeight { }

    public static class FontWeights
    {
        public static readonly FontWeight Normal = new FontWeight();
        public static readonly FontWeight Medium = new FontWeight();
        public static readonly FontWeight SemiBold = new FontWeight();
        public static readonly FontWeight Bold = new FontWeight();
    }

    public class RoutedEventArgs : EventArgs { }
    public class SizeChangedEventArgs : RoutedEventArgs { }
    public class ScrollChangedEventArgs : RoutedEventArgs
    {
        public double ViewportWidthChange { get; set; }
    }
    public delegate void RoutedEventHandler(object sender, RoutedEventArgs e);
    public delegate void SizeChangedEventHandler(object sender, SizeChangedEventArgs e);
    public delegate void ScrollChangedEventHandler(object sender, ScrollChangedEventArgs e);

    public class DependencyObject { }

    public class UIElement : DependencyObject
    {
        public Visibility Visibility { get; set; }
        public bool IsEnabled { get; set; } = true;
        public double Opacity { get; set; } = 1.0;
        public Thickness Margin { get; set; }
        public VerticalAlignment VerticalAlignment { get; set; }
        public HorizontalAlignment HorizontalAlignment { get; set; }
        public double Width { get; set; }
        public double Height { get; set; }
        public double ActualWidth { get; set; }
        public double ActualHeight { get; set; }
        public object Cursor { get; set; }
        public bool Focus() { return true; }
    }

    public class FrameworkElement : UIElement
    {
        public object Tag { get; set; }
        public object ToolTip { get; set; }
        public event RoutedEventHandler Loaded;
        public event SizeChangedEventHandler SizeChanged;
        public void RaiseLoaded() { Loaded?.Invoke(this, new RoutedEventArgs()); }
        public void RaiseSizeChanged() { SizeChanged?.Invoke(this, new SizeChangedEventArgs()); }
    }

    public static class LogicalTreeHelper
    {
        public static System.Collections.IEnumerable GetChildren(DependencyObject current)
        {
            return new object[0];
        }
    }

    public class Window : FrameworkElement
    {
        public string Title { get; set; }
        public ImageSource Icon { get; set; }
        public WindowState WindowState { get; set; }
        public bool Topmost { get; set; }
        public Dispatcher Dispatcher { get; } = Dispatcher.CurrentDispatcher;
        public event EventHandler SourceInitialized;
        public event EventHandler Closed;

        public object FindName(string name) { return null; }
        public void Show() { SourceInitialized?.Invoke(this, EventArgs.Empty); RaiseLoaded(); }
        public bool Activate() { return true; }
        public void Close() { Closed?.Invoke(this, EventArgs.Empty); }
    }

    public static class MessageBox
    {
        public static MessageBoxResult Show(Window owner, string messageBoxText, string caption, MessageBoxButton button, MessageBoxImage icon)
        {
            return MessageBoxResult.OK;
        }
    }
}

namespace System.Windows.Controls
{
    public enum Orientation
    {
        Horizontal,
        Vertical
    }

    public enum Dock
    {
        Left,
        Top,
        Right,
        Bottom
    }

    public class ContentControl : FrameworkElement
    {
        public object Content { get; set; }
    }

    public class Button : ContentControl
    {
        public Brush Background { get; set; }
        public Brush Foreground { get; set; }
        public Brush BorderBrush { get; set; }
        public Thickness BorderThickness { get; set; }
        public Thickness Padding { get; set; }
        public FontFamily FontFamily { get; set; }
        public double FontSize { get; set; }
        public FontWeight FontWeight { get; set; }
        public event EventHandler Click;
        public void RaiseClick() { Click?.Invoke(this, EventArgs.Empty); }
    }

    public class TextBlock : FrameworkElement
    {
        public string Text { get; set; }
        public Brush Foreground { get; set; }
        public FontFamily FontFamily { get; set; }
        public double FontSize { get; set; }
        public FontWeight FontWeight { get; set; }
        public TextWrapping TextWrapping { get; set; }
    }

    public class TextBox : FrameworkElement
    {
        public string Text { get; set; }
        public int CaretIndex { get; set; }
        public bool IsReadOnly { get; set; }
        public event EventHandler TextChanged;
        public void RaiseTextChanged() { TextChanged?.Invoke(this, EventArgs.Empty); }
    }

    public class PasswordBox : FrameworkElement
    {
        public string Password { get; set; }
        public event EventHandler PasswordChanged;
        public void RaisePasswordChanged() { PasswordChanged?.Invoke(this, EventArgs.Empty); }
    }

    public class CheckBox : ContentControl
    {
        public bool? IsChecked { get; set; }
    }

    public class RadioButton : UIElement
    {
        public bool? IsChecked { get; set; }
        public event EventHandler Checked;
        public void RaiseChecked() { Checked?.Invoke(this, EventArgs.Empty); }
    }

    public class ComboBox : UIElement
    {
        public List<object> Items { get; } = new List<object>();
        public object SelectedItem { get; set; }
        public int SelectedIndex { get; set; } = -1;
        public event EventHandler SelectionChanged;
        public void RaiseSelectionChanged() { SelectionChanged?.Invoke(this, EventArgs.Empty); }
    }

    public class ComboBoxItem : UIElement
    {
        public object Content { get; set; }
        public object Tag { get; set; }
    }

    public class ListBox : UIElement
    {
        public List<object> Items { get; } = new List<object>();
        public object SelectedItem { get; set; }
        public int SelectedIndex { get; set; } = -1;
        public event EventHandler SelectionChanged;
        public void RaiseSelectionChanged() { SelectionChanged?.Invoke(this, EventArgs.Empty); }
    }

    public class Slider : UIElement
    {
        public double Value { get; set; }
        public event EventHandler ValueChanged;
        public void RaiseValueChanged() { ValueChanged?.Invoke(this, EventArgs.Empty); }
    }

    public class Border : UIElement
    {
        public Brush Background { get; set; }
        public Brush BorderBrush { get; set; }
        public Thickness BorderThickness { get; set; }
        public CornerRadius CornerRadius { get; set; }
        public Thickness Padding { get; set; }
        public UIElement Child { get; set; }
    }

    public class StackPanel : UIElement
    {
        public Orientation Orientation { get; set; }
        public List<UIElement> Children { get; } = new List<UIElement>();
    }

    public class WrapPanel : UIElement
    {
        public List<UIElement> Children { get; } = new List<UIElement>();
    }

    public class DockPanel : UIElement
    {
        public bool LastChildFill { get; set; }
        public List<UIElement> Children { get; } = new List<UIElement>();
        public static void SetDock(UIElement element, Dock dock) { }
    }
}

namespace System.Windows.Controls.Primitives
{
    public class ToggleButton : System.Windows.Controls.Button { }
    public class Popup : System.Windows.UIElement { }
}

namespace System.Windows.Input
{
    public static class Cursors
    {
        public static readonly object Hand = new object();
    }
}

namespace System.Windows.Interop
{
    public class WindowInteropHelper
    {
        public WindowInteropHelper(Window window) { }
        public IntPtr Handle { get { return IntPtr.Zero; } }
    }
}

namespace System.Windows.Markup
{
    public static class XamlReader
    {
        public static object Parse(string xamlText) { return new Window(); }
    }
}

namespace System.Windows.Media
{
    public struct Color
    {
        public byte R, G, B, A;
        public static Color FromRgb(byte r, byte g, byte b) { return new Color { A = 255, R = r, G = g, B = b }; }
    }

    public class Brush
    {
        public void Freeze() { }
    }

    public class SolidColorBrush : Brush
    {
        public Color Color { get; }
        public SolidColorBrush(Color color) { Color = color; }
    }

    public static class Brushes
    {
        public static readonly Brush Transparent = new SolidColorBrush(new Color());
        public static readonly Brush White = new SolidColorBrush(Color.FromRgb(255, 255, 255));
    }

    public static class ColorConverter
    {
        public static object ConvertFromString(string value) { return new Color(); }
    }

    public class Pen { public PenLineCap StartLineCap { get; set; } public PenLineCap EndLineCap { get; set; }
        public Pen(Brush brush, double thickness) { }
    }

    public class FontFamily
    {
        public FontFamily(string familyName) { }
    }

    public class ImageSource
    {
        public void Freeze() { }
    }

    public static class PixelFormats
    {
        public static readonly object Pbgra32 = new object();
    }

    public class DrawingContext : IDisposable
    {
        public void DrawRoundedRectangle(Brush brush, Pen pen, Rect rectangle, double radiusX, double radiusY) { }
        public void DrawEllipse(Brush brush, Pen pen, Point center, double radiusX, double radiusY) { }
        public void DrawLine(Pen pen, Point point0, Point point1) { }
        public void Dispose() { }
    }

    public class DrawingVisual
    {
        public DrawingContext RenderOpen() { return new DrawingContext(); }
    }
}

namespace System.Windows.Media.Imaging
{
    public class RenderTargetBitmap : ImageSource
    {
        public RenderTargetBitmap(int pixelWidth, int pixelHeight, double dpiX, double dpiY, object pixelFormat) { }
        public void Render(DrawingVisual visual) { }
    }
}

namespace System.Windows.Shapes
{
    // Intentionally defines Path to detect accidental 'using System.Windows.Shapes;' (CS0104 with System.IO.Path)
    public class Path : UIElement { }

    public class Ellipse : UIElement
    {
        public Brush Fill { get; set; }
    }
}

namespace System.Windows.Threading
{
    public enum DispatcherPriority
    {
        Background,
        Loaded,
        Normal
    }

    public class Dispatcher
    {
        public static Dispatcher CurrentDispatcher { get; } = new Dispatcher();
        public object Invoke(Delegate method) { return method?.DynamicInvoke(); }
        public object BeginInvoke(DispatcherPriority priority, Delegate method) { return method?.DynamicInvoke(); }
        public void InvokeShutdown() { }
        public static void Run() { }
    }

    public class DispatcherTimer
    {
        public TimeSpan Interval { get; set; }
        public event EventHandler Tick;
        public void Start() { }
        public void Stop() { }
        public void RaiseTick() { Tick?.Invoke(this, EventArgs.Empty); }
    }
}

namespace System.Windows.Controls
{
    public class ScrollViewer : FrameworkElement
    {
        public Visibility ComputedVerticalScrollBarVisibility { get; set; }
        public event ScrollChangedEventHandler ScrollChanged;
        public void RaiseScrollChanged(double viewportWidthChange = 0) { ScrollChanged?.Invoke(this, new ScrollChangedEventArgs { ViewportWidthChange = viewportWidthChange }); }
    }
}
namespace System.Windows.Media
{
    public enum PenLineCap { Flat, Square, Round, Triangle }
    public class LinearGradientBrush : Brush
    {
        public LinearGradientBrush() { } public LinearGradientBrush(Color startColor, Color endColor, double angle) { }
        public LinearGradientBrush(Color startColor, Color endColor, Point startPoint, Point endPoint) { }
    }
}
