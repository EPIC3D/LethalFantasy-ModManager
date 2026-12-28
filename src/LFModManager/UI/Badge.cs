using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace LFModManager.UI
{
    /// <summary>A round sign beside a heading. The pictures come from the icon font of Windows, so no file is needed.</summary>
    public class Badge : Border
    {
        public const string Download = "\uE896", Save = "\uE74E", Shield = "\uEA18", Done = "\uE73E", Delete = "\uE74D", Power = "\uE7E8", Settings = "\uE713",
            Warning = "\uE7BA", Info = "\uE946", Question = "\uE897", Package = "\uE7B8", Undo = "\uE7A7", Stopped = "\uE711";

        readonly TextBlock sign = new TextBlock { FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 21, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        string tone = "Accent";

        public Badge()
        {
            Width = Height = 48;
            CornerRadius = new CornerRadius(24);
            BorderThickness = new Thickness(1.5);
            Margin = new Thickness(0, 0, 16, 0);
            VerticalAlignment = VerticalAlignment.Top;
            Child = sign;
            Tone = tone;
        }

        public string Glyph { get => sign.Text; set => sign.Text = value; }

        /// <summary>Name of a colour in the theme: Accent, Good, Warn or Bad.</summary>
        public string Tone
        {
            get => tone;
            set
            {
                tone = value;
                var brush = (SolidColorBrush)Application.Current.FindResource(value);
                sign.Foreground = BorderBrush = brush;
                Background = new SolidColorBrush(brush.Color) { Opacity = 0.13 };
            }
        }
    }
}
