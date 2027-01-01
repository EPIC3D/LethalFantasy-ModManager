using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using LFModManager.Core;
using LFModManager.UI;

namespace LFModManager
{
    public static class Program
    {
        public static Version Version => Assembly.GetExecutingAssembly().GetName().Version;
        public static string ExePath => Assembly.GetExecutingAssembly().Location;

        /// <summary>After an update: the old program may need a moment to end before its file can go.</summary>
        static async void RemoveOld(string file)
        {
            for (int i = 0; i < 20 && File.Exists(file); i++)
            {
                try { File.Delete(file); }
                catch (Exception) { await System.Threading.Tasks.Task.Delay(500).ConfigureAwait(false); } // else at the next start
            }
        }

        [STAThread]
        public static void Main()
        {
            using (var once = new Mutex(false, "LFModManager-single"))
            {
                // the restarted program waits until the old one is gone
                bool mine;
                try { mine = once.WaitOne(TimeSpan.FromSeconds(5)); } catch (AbandonedMutexException) { mine = true; }
                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/LFModManager;component/UI/Theme.xaml", UriKind.Relative) });
                System.Globalization.CultureInfo.DefaultThreadCurrentCulture = Thread.CurrentThread.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture; // dates and numbers in files look the same on every computer
                if (!mine) { MessageWindow.Tell("LethalFantasy Mod Manager", "The Mod Manager is already open."); return; }
                try
                {
                    RemoveOld(ExePath + ".lfmm-old");
                    app.DispatcherUnhandledException += (s, e) =>
                    {
                        e.Handled = true;
                        try { MessageWindow.Tell("Something went wrong", e.Exception.Message, true); }
                        catch (Exception) { MessageBox.Show(e.Exception.Message, "LethalFantasy Mod Manager", MessageBoxButton.OK, MessageBoxImage.Warning); } // if even our own window fails
                    };
                    var root = Game.Around(Path.GetDirectoryName(ExePath));
                    var placed = root != null && Game.IsPlace(root, Path.GetDirectoryName(ExePath));
                    // nothing is searched, checked or written before the terms are accepted
                    if (root == null || Settings.Load(new Game(root)).AcceptedTerms != Terms.Version)
                    {
                        if (new TermsWindow(false).ShowDialog() != true) return;
                        if (placed) Settings.AcceptTerms(new Game(root));
                    }
                    Window first;
                    if (placed) first = new MainWindow(new Game(root)); else first = new SetupWindow(root);
                    app.MainWindow = first;
                    app.ShutdownMode = ShutdownMode.OnMainWindowClose;
                    app.Run(first);
                }
                catch (UnauthorizedAccessException ex)
                {
                    MessageWindow.Tell("The game folder cannot be written to", "Windows does not allow this program to write into the game folder:\n\n" + ex.Message + "\n\nMove the game to a folder of your own, for example C:\\Games. Folders under Program Files are protected.", true);
                }
                catch (Exception ex) when (ex is ManagerException || ex is IOException) { MessageWindow.Tell("The Mod Manager could not start", ex.Message, true); }
                finally { once.ReleaseMutex(); }
            }
        }
    }
}
