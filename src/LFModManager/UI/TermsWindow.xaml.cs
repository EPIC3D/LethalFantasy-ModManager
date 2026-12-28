using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using LFModManager.Core;

namespace LFModManager.UI
{
    /// <summary>Security information, terms and license: accepted before the first use, readable again at any time.</summary>
    public partial class TermsWindow : Window
    {
        public TermsWindow(bool readOnly)
        {
            InitializeComponent(); DarkTitle.Use(this);
            Add("⚠  Security and dangers", 18, "Warn");
            Section(Terms.Security);
            Add("Terms of use", 18, "Accent");
            Section(Terms.Use);
            Add("License (zlib)", 18, "Accent");
            Add(Terms.License, 13, "Soft");
            if (!readOnly) return;
            Heading.Text = "Security and license";
            Risk.Visibility = Agree.Visibility = Yes.Visibility = Visibility.Collapsed;
            No.Content = "Close";
            No.Margin = new Thickness(0);
        }

        void Section(string[][] items)
        {
            foreach (var i in items) { Add(i[0], 14, "Text", true); Add(i[1], 14, "Soft"); }
        }

        void Add(string text, double size, string color, bool bold = false) => Body.Children.Add(new TextBlock
        {
            Text = text, FontSize = size, Foreground = (Brush)FindResource(color), FontWeight = bold || size > 14 ? FontWeights.SemiBold : FontWeights.Normal,
            Margin = new Thickness(0, size > 14 && Body.Children.Count > 0 ? 16 : 0, 0, bold ? 2 : 10)
        });

        void OnTick(object sender, RoutedEventArgs e) => Yes.IsEnabled = Risk.IsChecked == true && Agree.IsChecked == true;
        void OnYes(object sender, RoutedEventArgs e) => DialogResult = true;
    }
}
