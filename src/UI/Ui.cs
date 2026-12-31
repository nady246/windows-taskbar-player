using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using Microsoft.Win32;

namespace TaskbarPlayer
{
    /// <summary>Small builders and the light/dark/high-contrast colours, matched to the taskbar.</summary>
    static class Ui
    {
        public const string Play = "\uE768", Pause = "\uE769", Next = "\uE893", Previous = "\uE892", Heart = "\uEB51", HeartFill = "\uEB52", Check = "\uE73E",
            Close = "\uE8BB", Gear = "\uE713", Note = "\uE8D6", Back = "\uE72B", Forward = "\uE72A";

        public static void LoadStyles(Application app)
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Styles.xaml"))
                app.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Load(s));
            ApplyTheme(app);
        }

        public static void ApplyTheme(Application app)
        {
            var r = app.Resources;
            r["Clear"] = B(1, 128, 128, 128);                 // nearly invisible, but still catches the mouse
            if (SystemParameters.HighContrast)
            {
                r["Fg"] = SystemColors.WindowTextBrush; r["Fg2"] = SystemColors.WindowTextBrush; r["Bg"] = SystemColors.WindowBrush;
                r["Line"] = SystemColors.GrayTextBrush; r["Hover"] = new SolidColorBrush(Color.FromArgb(90, SystemColors.HighlightColor.R, SystemColors.HighlightColor.G, SystemColors.HighlightColor.B));
                r["Heart"] = SystemColors.WindowTextBrush; r["Card"] = SystemColors.WindowBrush; r["PurpleBg"] = SystemColors.WindowBrush; r["PurpleLine"] = SystemColors.HighlightBrush; return;
            }
            bool light = false;
            try { light = Convert.ToInt32(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", 0) ?? 0) != 0; }
            catch (Exception e) { Log.Write("theme", e); }
            r["Fg"] = light ? B(255, 26, 26, 26) : B(255, 255, 255, 255);
            r["Fg2"] = light ? B(255, 92, 92, 92) : B(255, 200, 200, 200);
            r["Bg"] = light ? B(255, 243, 243, 243) : B(255, 36, 36, 36);
            r["Heart"] = light ? B(255, 200, 24, 66) : B(255, 255, 92, 122);
            r["Card"] = light ? B(255, 251, 251, 251) : B(255, 45, 45, 45);
            r["Line"] = light ? B(255, 205, 205, 205) : B(255, 84, 84, 84);
            r["Hover"] = light ? B(150, 255, 255, 255) : B(24, 255, 255, 255);
            r["PurpleBg"] = light ? B(255, 237, 230, 252) : B(255, 62, 46, 94);
            r["PurpleLine"] = light ? B(255, 134, 98, 214) : B(255, 166, 138, 232);
        }

        static SolidColorBrush B(byte a, byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromArgb(a, r, g, b)); x.Freeze(); return x; }

        public static Style Style(string key) { return (Style)Application.Current.FindResource(key); }

        public static Button Icon(string glyph, string name, double w, double h, Action click)
        {
            var b = new Button { Content = glyph, Width = w, Height = h, Style = Style("Icon") };
            Name(b, name); b.Click += delegate { click(); };
            return b;
        }

        public static void Name(FrameworkElement e, string name)
        {
            if ((e.ToolTip as string) != name) e.ToolTip = name;
            AutomationProperties.SetName(e, name);
        }

        /// <summary>The heart button: empty, or filled and coloured when the song is in Liked Songs.</summary>
        public static void Like(Button b, bool liked)
        {
            b.Content = liked ? HeartFill : Heart;
            if (liked) b.SetResourceReference(Control.ForegroundProperty, "Heart"); else b.ClearValue(Control.ForegroundProperty);
            Name(b, liked ? S.InLiked : S.AddLiked);
        }

        /// <summary>One thin drawing: a speaker, with up and down arrows where the sound waves would be.</summary>
        public static FrameworkElement VolumeIcon()
        {
            var p = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M1.5,6 H4 L7.5,3 V13 L4,10 H1.5 Z M10.5,6.2 L12.75,4 L15,6.2 M10.5,9.8 L12.75,12 L15,9.8"), Width = 16, Height = 16,
                StrokeThickness = 1.1, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round
            };
            p.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "Fg");
            return p;
        }

        public static TextBlock Text(double size, bool strong, bool secondary)
        {
            var t = new TextBlock { FontSize = size, TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal };
            t.SetResourceReference(TextBlock.ForegroundProperty, secondary ? "Fg2" : "Fg");
            return t;
        }

        /// <summary>Text that may be Hebrew or English: the reading direction follows its first letter.</summary>
        public static void SetText(TextBlock t, string text, bool alignLeft)
        {
            text = text ?? "";
            if (t.Text != text) t.Text = text;
            bool rtl = false;
            foreach (char c in text)
            {
                if (c >= 0x0590 && c <= 0x08FF) { rtl = true; break; }
                if (char.IsLetter(c)) break;
            }
            t.FlowDirection = rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            // TextAlignment is relative to FlowDirection
            bool wantLeft = alignLeft;
            t.TextAlignment = rtl == wantLeft ? TextAlignment.Right : TextAlignment.Left;
        }

        public static Border Art(double size, double radius)
        {
            var note = new TextBlock { Text = Note, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = size * 0.45, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            note.SetResourceReference(TextBlock.ForegroundProperty, "Fg2");
            var b = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(radius), Child = note, FlowDirection = FlowDirection.LeftToRight };
            b.SetResourceReference(Border.BackgroundProperty, "Hover");
            RenderOptions.SetBitmapScalingMode(b, BitmapScalingMode.HighQuality);
            return b;
        }

        public static void SetArt(Border b, ImageSource art)
        {
            if (art == null) { b.SetResourceReference(Border.BackgroundProperty, "Hover"); b.Child.Visibility = Visibility.Visible; }
            else if (b.Background is ImageBrush && ReferenceEquals(((ImageBrush)b.Background).ImageSource, art)) return;      // it is there already
            else { b.Background = new ImageBrush(art) { Stretch = Stretch.UniformToFill }; b.Child.Visibility = Visibility.Collapsed; }
        }
    }
}
