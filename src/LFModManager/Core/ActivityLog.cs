using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace LFModManager.Core
{
    public class Activity
    {
        public string Time { get; set; }
        public string Task { get; set; }
        public string Step { get; set; }
        public string Result { get; set; }   // accepted, declined, done, failed
        public string Text { get; set; }
        public List<string> Details { get; set; } = new List<string>();
    }

    /// <summary>
    /// ModManager\activity.jsonl: every step the user accepted or declined and every file changed; lines are only added.
    /// ModManager\Installation-report.html is made from it and from what is on disk now.
    /// </summary>
    public class ActivityLog
    {
        readonly Game game;
        public string LogFile => game.Resolve(Game.DataName + "/activity.jsonl");
        public string ReportFile => game.Resolve(Game.DataName + "/Installation-report.html");
        public ActivityLog(Game game) => this.game = game;

        public void Add(string task, string step, string result, string text, IEnumerable<string> details = null)
        {
            var a = new Activity { Time = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"), Task = task, Step = step, Result = result, Text = text,
                Details = (details ?? new string[0]).ToList() };
            Directory.CreateDirectory(game.Data);
            var file = LogFile;
            Util.OnlyHere(file);
            for (int i = 0; ; i++)
                try { File.AppendAllText(file, Util.ToJson(a) + Environment.NewLine, new UTF8Encoding(false)); return; }
                catch (IOException) when (i < 10) { System.Threading.Thread.Sleep(50); } // read by another program just now
        }

        public List<Activity> Read()
        {
            var list = new List<Activity>();
            if (!File.Exists(LogFile)) return list;
            foreach (var line in File.ReadAllLines(LogFile))
            {
                if (line.Trim().Length == 0) continue;
                try { if (Util.FromJson<Activity>(line) is Activity a) list.Add(a); }
                catch (Exception) { list.Add(new Activity { Task = "(unreadable line in the log)", Result = "", Text = line }); }
            }
            return list;
        }

        static string H(string s) => System.Net.WebUtility.HtmlEncode(s ?? "");

        public void WriteReport(ScanResult now)
        {
            var b = new StringBuilder();
            b.Append("<!DOCTYPE html><html lang=\"en\"><meta charset=\"utf-8\"><title>LethalFantasy – installation report</title><style>")
             .Append("body{font:15px/1.5 'Segoe UI',sans-serif;max-width:1000px;margin:32px auto;padding:0 20px;color:#222;background:#fff}h2{margin-top:40px}")
             .Append("table{border-collapse:collapse;width:100%}td,th{text-align:left;vertical-align:top;padding:6px 10px;border-bottom:1px solid #ddd}")
             .Append("code{font:12px Consolas,monospace;overflow-wrap:anywhere}.ok{color:#06704f}.warn{color:#a34400;font-weight:600}</style>")
             .Append("<h1>LethalFantasy – installation report</h1><p>Game folder: <code>").Append(H(game.Root)).Append("</code><br>Written: ")
             .Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")).Append("</p><p>The Mod Manager writes only inside this game folder. Only exception, if you accepted it: one line of text that registers the game in SimHub. It changes no Windows settings and no registry entries.</p>")
             .Append("<h2>Installed now</h2><p>Game version: ").Append(H(GameSupport.Show(now.GameVersion, now.OtherBuildOf))).Append("<br>BepInEx: ").Append(H(now.BepInExText)).Append("</p><table><tr><th>Mod<th>Version<th>Signature<th>Files (SHA-256)</tr>");
            foreach (var m in now.Installed)
            {
                b.Append("<tr><td>").Append(H(m.Name)).Append("<td>").Append(H(Util.Show(m.Version))).Append("<td class=\"").Append(m.Proven ? "ok" : "warn")
                 .Append("\">").Append(H(m.TrustText)).Append(m.Mod == null ? "" : "<br>" + H(GameSupport.Text(m.GameVersions, now.GameVersion, now.OtherBuildOf))).Append(m.Guid == null ? "" : "<br>ID: " + H(m.Guid)).Append("<td>");
                foreach (var f in m.Files) b.Append("<code>").Append(H(f.Key)).Append("<br>&nbsp;&nbsp;").Append(f.Value).Append("</code><br>");
            }
            b.Append("</table><h2>Everything the Mod Manager did</h2><p>Newest first. Declined steps are listed too.</p><table><tr><th>Time<th>Task<th>Step<th>Result<th>What</tr>");
            foreach (var a in Enumerable.Reverse(Read()))
            {
                b.Append("<tr><td>").Append(H(a.Time)).Append("<td>").Append(H(a.Task)).Append("<td>").Append(H(a.Step)).Append("<td class=\"")
                 .Append(a.Result == "failed" ? "warn" : "ok").Append("\">").Append(H(a.Result)).Append("<td>").Append(H(a.Text));
                if (a.Details != null && a.Details.Count > 0)
                    b.Append("<details><summary>").Append(a.Details.Count).Append(" details</summary><code>").Append(string.Join("<br>", a.Details.Select(H))).Append("</code></details>");
            }
            b.Append("</table></html>");
            Directory.CreateDirectory(game.Data);
            Util.WriteOwn(ReportFile, b.ToString());
        }
    }
}
