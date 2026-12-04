using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Rectangle = System.Windows.Shapes.Rectangle;

namespace Telemetry
{
    static class InterfaceFont
    {
        public static readonly FontFamily Family = Resolve();

        static FontFamily Resolve()
        {
            var installed = Fonts.SystemFontFamilies.FirstOrDefault(IsPingFang);
            if (installed != null) return installed;
            var directory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Fonts");
            if (Directory.Exists(directory))
            {
                try
                {
                    var folder = new Uri(directory + Path.DirectorySeparatorChar);
                    var sidecar = Fonts.GetFontFamilies(folder).FirstOrDefault(IsPingFang);
                    if (sidecar != null)
                        return new FontFamily(folder, "./#" + sidecar.FamilyNames.Values.First(IsPingFangName));
                }
                catch (IOException) {}
                catch (UnauthorizedAccessException) {}
                catch (ArgumentException) {}
            }
            return new FontFamily("PingFang SC, Microsoft YaHei UI");
        }

        static bool IsPingFang(FontFamily family)
        {
            return family.FamilyNames.Values.Any(IsPingFangName);
        }

        static bool IsPingFangName(string name)
        {
            return name.IndexOf("PingFang SC", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("苹方-简", StringComparison.Ordinal) >= 0 ||
                name.IndexOf("苹方 简", StringComparison.Ordinal) >= 0;
        }
    }

    sealed class FrostedBackdrop : Grid
    {
        readonly Rectangle baseLayer = new Rectangle();

        public FrostedBackdrop()
        {
            IsHitTestVisible = false;
            Children.Add(baseLayer);
            baseLayer.Fill = AppBrush("BackdropBase");
            Children.Add(new Rectangle { Fill = AppBrush("BackdropGlow") });
            Children.Add(new Rectangle { Fill = AppBrush("BackdropWarmth") });
            Children.Add(new Rectangle { Fill = Grain() });
        }

        static Brush AppBrush(string name) { return (Brush)Application.Current.FindResource(name); }

        public void EnableAcrylic(Window window)
        {
            if (!NativeBackdrop.Apply(window)) return;
            window.Background = Brushes.Transparent;
            baseLayer.Fill = AppBrush("AcrylicTint");
        }

        static ImageBrush Grain()
        {
            const int size = 48;
            var pixels = new byte[size * size * 4];
            var random = new Random(24);
            for (int pixel = 0; pixel < pixels.Length; pixel += 4)
            {
                byte alpha = (byte)random.Next(1, 7);
                byte shade = random.Next(2) == 0 ? (byte)0 : alpha;
                pixels[pixel] = pixels[pixel + 1] = pixels[pixel + 2] = shade;
                pixels[pixel + 3] = alpha;
            }
            var image = BitmapSource.Create(size, size, 96, 96, PixelFormats.Pbgra32, null, pixels, size * 4);
            image.Freeze();
            var brush = new ImageBrush(image)
            {
                Viewport = new Rect(0, 0, size, size),
                ViewportUnits = BrushMappingMode.Absolute,
                TileMode = TileMode.Tile
            };
            brush.Freeze();
            return brush;
        }
    }

    static class NativeBackdrop
    {
        const int SystemBackdropType = 38;
        const int DesktopAcrylic = 3;

        [StructLayout(LayoutKind.Sequential)]
        struct Margins
        {
            public int Left, Right, Top, Bottom;
        }

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        [DllImport("dwmapi.dll")]
        static extern int DwmExtendFrameIntoClientArea(IntPtr window, ref Margins margins);

        public static bool Apply(Window window)
        {
            if (SystemParameters.HighContrast || !SystemParameters.IsGlassEnabled) return false;
            var source = PresentationSource.FromVisual(window) as HwndSource;
            if (source == null || source.CompositionTarget == null) return false;
            int material = DesktopAcrylic;
            if (DwmSetWindowAttribute(source.Handle, SystemBackdropType, ref material, sizeof(int)) != 0)
                return false;

            var margins = new Margins { Left = -1, Right = -1, Top = -1, Bottom = -1 };
            if (DwmExtendFrameIntoClientArea(source.Handle, ref margins) != 0)
            {
                material = 0;
                DwmSetWindowAttribute(source.Handle, SystemBackdropType, ref material, sizeof(int));
                return false;
            }
            source.CompositionTarget.BackgroundColor = Colors.Transparent;
            return true;
        }
    }

    static class EntranceMotion
    {
        public static void Slide(FrameworkElement section, int order)
        {
            int delay = order * 72;
            const double start = -32;
            // Set the initial values before the first animation tick, including on startup.
            var movement = new TranslateTransform(0, start);
            section.RenderTransform = movement;
            section.Opacity = 0;
            var slide = Track(start, delay);
            Curve(slide, 5.5, delay + 240, .2, .65, .3, 1);
            Curve(slide, -1.4, delay + 338, .36, 0, .56, 1);
            Curve(slide, 0, delay + 432, .32, 0, .6, 1);
            movement.BeginAnimation(TranslateTransform.YProperty, slide);

            var fade = Track(0, delay);
            Curve(fade, 1, delay + 162, .22, .42, .42, 1);
            section.BeginAnimation(UIElement.OpacityProperty, fade);
        }

        public static void Reset(FrameworkElement section)
        {
            section.BeginAnimation(UIElement.OpacityProperty, null);
            section.ClearValue(UIElement.OpacityProperty);
            section.ClearValue(UIElement.RenderTransformProperty);
        }

        public static void Select(FrameworkElement button, int delay = 0)
        {
            var scale = new ScaleTransform(1, 1);
            button.RenderTransformOrigin = new Point(.5, .5);
            button.RenderTransform = scale;
            var press = Track(1, delay);
            Curve(press, .965, delay + 62, .25, 0, .6, 1);
            Curve(press, 1.045, delay + 164, .24, 0, .54, 1);
            Curve(press, 1, delay + 280, .32, 0, .58, 1);
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, press);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, press);
        }

        static DoubleAnimationUsingKeyFrames Track(double start, int delay)
        {
            var track = new DoubleAnimationUsingKeyFrames();
            track.KeyFrames.Add(new DiscreteDoubleKeyFrame(start, At(0)));
            if (delay > 0) track.KeyFrames.Add(new DiscreteDoubleKeyFrame(start, At(delay)));
            return track;
        }

        static void Curve(DoubleAnimationUsingKeyFrames track, double value, int time, double x1, double y1, double x2, double y2)
        {
            track.KeyFrames.Add(new SplineDoubleKeyFrame(value, At(time), new KeySpline(x1, y1, x2, y2)));
        }

        static KeyTime At(int milliseconds) { return KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(milliseconds)); }
    }
}
