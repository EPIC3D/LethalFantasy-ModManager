using System.Linq;
using System.Windows;

namespace LFModManager.UI
{
    /// <summary>Messages and questions in the style of the program. Esc and closing the window mean "no".</summary>
    public partial class MessageWindow : Window
    {
        MessageWindow(string title, string text, string yes, string no, bool warning)
        {
            InitializeComponent(); DarkTitle.Use(this);
            Title = Heading.Text = title;
            Message.Text = text;
            Yes.Content = yes;
            No.Content = no;
            Mark.Glyph = warning ? Badge.Warning : no == null ? Badge.Info : Badge.Question;
            if (warning) Mark.Tone = "Warn";
            if (no == null) { No.Visibility = Visibility.Collapsed; Yes.IsDefault = Yes.IsCancel = true; }
            Owner = Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w != this && w.IsActive)
                ?? Application.Current.Windows.OfType<Window>().LastOrDefault(w => w != this && w.IsVisible);
            WindowStartupLocation = Owner == null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
            ShowInTaskbar = Owner == null;
            Loaded += (s, e) => (no == null ? Yes : No).Focus(); // Enter by mistake accepts nothing
        }

        void OnYes(object sender, RoutedEventArgs e) => DialogResult = true;

        public static void Tell(string title, string text, bool warning = false) => new MessageWindow(title, text, "OK", null, warning).ShowDialog();
        public static bool Ask(string title, string text, string yes, string no, bool warning = false) => new MessageWindow(title, text, yes, no, warning).ShowDialog() == true;
    }
}
