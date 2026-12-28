using System.Diagnostics;
using System.Windows;

namespace LFModManager.UI
{
    /// <summary>Two links, shown only when the user asks for them.</summary>
    public partial class SupportWindow : Window
    {
        const string Game = "https://www.patreon.com/cw/LadyAliceR18", Mods = "https://www.patreon.com/cw/Epycopy", Kofi = "https://ko-fi.com/E6Z42AUOBQ";

        public SupportWindow()
        {
            InitializeComponent(); DarkTitle.Use(this);
            GameUrl.Text = Game;
            ModsUrl.Text = Mods + "\n" + Kofi;
        }

        void OnOpen(object sender, RoutedEventArgs e) => Process.Start(sender == GameButton ? Game : sender == KofiButton ? Kofi : Mods);
    }
}
