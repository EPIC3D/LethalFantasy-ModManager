using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using LFModManager.Core;

namespace LFModManager.UI
{
    /// <summary>Shows the read me, the license and other texts of a mod.</summary>
    public partial class DocumentWindow : Window
    {
        readonly Game game;
        readonly IDownloader web;
        readonly Dictionary<ModDoc, Button> tabs = new Dictionary<ModDoc, Button>();
        ModDoc shown;

        public DocumentWindow(Game game, IDownloader web, string name, List<ModDoc> docs, ModDoc first)
        {
            this.game = game; this.web = web;
            InitializeComponent(); DarkTitle.Use(this);
            Title = Heading.Text = name;
            foreach (var d in docs)
            {
                var b = new Button { Content = d.Name, Margin = new Thickness(0, 0, 8, 8), Padding = new Thickness(12, 5, 12, 5) };
                b.Click += (s, e) => Open(d);
                tabs[d] = b;
                Tabs.Children.Add(b);
            }
            Loaded += (s, e) => Open(first);
        }

        async void Open(ModDoc doc)
        {
            shown = doc;
            foreach (var t in tabs) t.Value.BorderBrush = (Brush)FindResource(t.Key == doc ? "Accent" : "Line");
            Source.Text = doc.Source;
            Body.Children.Clear();
            Body.Children.Add(new TextBlock { Text = "Loading…", Style = (Style)FindResource("SoftText") });
            string text, problem = null;
            try { text = await ModDocs.Read(game, web, doc); }
            catch (Exception ex) when (ex is ManagerException || ex is System.IO.IOException || ex is UnauthorizedAccessException) { text = null; problem = ex.Message; }
            if (shown != doc) return; // another one was chosen in the meantime
            Body.Children.Clear();
            Scroll.ScrollToHome();
            if (problem != null) Body.Children.Add(new TextBlock { Text = problem, Foreground = (Brush)FindResource("Warn") });
            else if (doc.IsMarkdown) Markdown.Show(Body, text);
            else Body.Children.Add(new TextBlock { Text = text, Style = (Style)FindResource("SoftText") });
        }
    }
}
