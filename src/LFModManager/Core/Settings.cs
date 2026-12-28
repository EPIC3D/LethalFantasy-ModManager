using System;
using System.IO;

namespace LFModManager.Core
{
    /// <summary>Optional functions, kept in ModManager\settings.json.</summary>
    public class Settings
    {
        /// <summary>null = the user was not asked yet.</summary>
        public bool? CheckAtStart { get; set; }
        /// <summary>After the check at start, open the steps of the signed updates one after the other.</summary>
        public bool OfferUpdates { get; set; }

        /// <summary>Copy the saved game before each start; null = the user was not asked yet.</summary>
        public bool? BackupSaves { get; set; }

        /// <summary>When the manager last started the game (local time, yyyy-MM-dd HH:mm:ss); null = never.</summary>
        public string LastStart { get; set; }
        const string TimeFormat = "yyyy-MM-dd HH:mm:ss";
        /// <summary>That start was one without mods.</summary>
        public bool LastClean { get; set; }
        public void Started(DateTime t, bool clean = false) { LastStart = t.ToString(TimeFormat, System.Globalization.CultureInfo.InvariantCulture); LastClean = clean; }
        /// <summary>The last start, if it was one with mods.</summary>
        public DateTime? StartedAt() => LastClean ? null : Start();
        /// <summary>The last start, if it was one without mods.</summary>
        public DateTime? CleanAt() => LastClean ? Start() : null;
        DateTime? Start() => DateTime.TryParseExact(LastStart, TimeFormat, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var t) ? t : (DateTime?)null;

        /// <summary>Version of the terms the user accepted; 0 = not yet.</summary>
        public int AcceptedTerms { get; set; }

        public static void AcceptTerms(Game g)
        {
            var s = Load(g);
            if (s.AcceptedTerms == Terms.Version) return;
            s.AcceptedTerms = Terms.Version;
            s.Save(g);
            new ActivityLog(g).Add("Terms of use", "Security information, terms and license (version " + Terms.Version + ")", "accepted", "You read and accepted them.");
        }

        static string File_(Game g) => g.Resolve(Game.DataName + "/settings.json");
        public static Settings Load(Game g)
        {
            try { if (File.Exists(File_(g))) return Util.FromJson<Settings>(File.ReadAllText(File_(g))) ?? new Settings(); }
            catch (Exception) { /* damaged file: defaults, so the user is asked again */ }
            return new Settings();
        }
        public void Save(Game g) { Directory.CreateDirectory(g.Data); Util.WriteOwn(File_(g), Util.ToJson(this)); }
    }
}
