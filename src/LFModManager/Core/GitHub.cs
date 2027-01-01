using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace LFModManager.Core
{
    public class Release
    {
        public string Repo, Tag, Notes, ZipName, ZipUrl, SigUrl;
        public long Size;
        public Version Version => Util.ParseVersion(Tag);
        public bool HasSignature => SigUrl != null;
        public string ChangesUrl => Repo == null ? null : "https://github.com/" + Repo + "/releases";
        public string ReadmeUrl => Repo == null ? null : "https://github.com/" + Repo + "#readme";
        /// <summary>The release notes as plain text, only for reading. They are not part of the signed package.</summary>
        public string NotesText
        {
            get
            {
                var t = new string((Notes ?? "").Replace("\r\n", "\n").Where(c => c == '\n' || c == '\t' || !char.IsControl(c) && char.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.Format).ToArray()).Trim();
                return t.Length == 0 ? "The release has no notes." : t.Length > 20000 ? t.Substring(0, 20000) + "\n… (the rest is on GitHub)" : t;
            }
        }
    }

    public interface IDownloader { Task<byte[]> Get(string url, long limit, Action<long, long?> progress = null, CancellationToken stop = default); }

    /// <summary>HTTPS downloads from GitHub only; every redirect is checked too. Sends nothing but the request.</summary>
    public class GitHub : IDownloader
    {
        static readonly string[] Hosts = { "api.github.com", "github.com", "objects.githubusercontent.com", "release-assets.githubusercontent.com" };
        static readonly HttpClient Http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false }) { Timeout = TimeSpan.FromMinutes(5) };

        public async Task<byte[]> Get(string url, long limit, Action<long, long?> progress = null, CancellationToken stop = default)
        {
            var uri = new Uri(url);
            for (int hop = 0; hop < 5; hop++)
            {
                if (uri.Scheme != "https" || !Hosts.Contains(uri.Host) && uri.AbsoluteUri != GameSupport.LatestUrl && uri.AbsoluteUri != NewMod.ListUrl && !ModDocs.Allowed(uri.AbsoluteUri) && !Compatibility.Allowed(uri.AbsoluteUri)) throw new ManagerException("Download from an unexpected address refused: " + uri.Host);
                var req = new HttpRequestMessage(HttpMethod.Get, uri);
                req.Headers.UserAgent.ParseAdd("LFModManager");
                HttpResponseMessage res;
                try { res = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, stop).ConfigureAwait(false); }
                catch (Exception) when (stop.IsCancellationRequested) { throw new OperationCanceledException(stop); }
                catch (Exception ex) when (ex is HttpRequestException || ex is TaskCanceledException) { throw new ManagerException("GitHub cannot be reached. Check your internet connection.", ex); }
                using (res)
                {
                    int code = (int)res.StatusCode;
                    if (code >= 300 && code < 400 && res.Headers.Location != null) { uri = new Uri(uri, res.Headers.Location); continue; }
                    if (res.StatusCode == HttpStatusCode.NotFound) return null;
                    if (code == 403 || code == 429) throw new ManagerException("GitHub is limiting requests from your address. Try again in an hour.");
                    if (code != 200) throw new ManagerException("GitHub answered with error " + code + ".");
                    using (var s = await res.Content.ReadAsStreamAsync().ConfigureAwait(false))
                        return await Receive(s, limit, res.Content.Headers.ContentLength, progress, stop).ConfigureAwait(false);
                }
            }
            throw new ManagerException("Too many redirects.");
        }

        /// <summary>Reads a download into memory. Stopping closes the connection, so it works even when no data arrives.</summary>
        internal static async Task<byte[]> Receive(Stream s, long limit, long? total, Action<long, long?> progress, CancellationToken stop)
        {
            using (stop.Register(s.Dispose))
            using (var ms = new MemoryStream())
            {
                var buf = new byte[81920];
                var shown = System.Diagnostics.Stopwatch.StartNew();
                try
                {
                    for (int n; (n = await s.ReadAsync(buf, 0, buf.Length).ConfigureAwait(false)) > 0;)
                    {
                        if (ms.Length + n > limit) throw new ManagerException("The file is larger than expected – refused.");
                        ms.Write(buf, 0, n);
                        if (shown.ElapsedMilliseconds >= 100) { progress?.Invoke(ms.Length, total); shown.Restart(); }
                    }
                }
                catch (Exception) when (stop.IsCancellationRequested) { throw new OperationCanceledException(stop); }
                catch (Exception ex) when (ex is IOException || ex is HttpRequestException || ex is WebException) { throw new ManagerException("The download was interrupted.", ex); }
                stop.ThrowIfCancellationRequested();
                progress?.Invoke(ms.Length, total);
                return ms.ToArray();
            }
        }

        /// <summary>For small answers: gives up after 30 seconds, also when the connection just stops.</summary>
        public static async Task<T> InTime<T>(Func<CancellationToken, Task<T>> get, int seconds = 30)
        {
            using (var time = new CancellationTokenSource(TimeSpan.FromSeconds(seconds)))
                try { return await get(time.Token).ConfigureAwait(false); }
                catch (OperationCanceledException ex) { throw new ManagerException("GitHub did not answer in time. Try again later.", ex); }
        }

        /// <summary>Latest release of a repository, or null if there is none.</summary>
        public static async Task<Release> Latest(IDownloader web, string repo)
        {
            var data = await InTime(stop => web.Get("https://api.github.com/repos/" + repo + "/releases/latest", 8 * 1024 * 1024, null, stop)).ConfigureAwait(false);
            if (data == null) return null;
            var json = (Dictionary<string, object>)Util.FromJson(System.Text.Encoding.UTF8.GetString(data));
            var assets = ((object[])json["assets"]).Cast<Dictionary<string, object>>().ToDictionary(a => (string)a["name"]);
            var zips = assets.Keys.Where(n => n.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) && !VoicePacks.IsVoiceZip(n)).ToList();
            var zip = zips.FirstOrDefault(n => assets.ContainsKey(n + ".sig")) ?? zips.FirstOrDefault();
            if (zip == null) return null;
            string Url(string name)
            {
                var u = (string)assets[name]["browser_download_url"];
                if (!u.StartsWith("https://github.com/" + repo + "/releases/download/", StringComparison.OrdinalIgnoreCase))
                    throw new ManagerException("Unexpected download address refused.");
                return u;
            }
            return new Release { Repo = repo, Tag = (string)json["tag_name"], Notes = json["body"] as string ?? "", ZipName = zip, ZipUrl = Url(zip),
                SigUrl = assets.ContainsKey(zip + ".sig") ? Url(zip + ".sig") : null, Size = Convert.ToInt64(assets[zip]["size"]) };
        }
    }
}
