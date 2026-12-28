using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace LFModManager.Core
{
    /// <summary>Something was refused or failed; the message is written for the user.</summary>
    public class ManagerException : Exception
    {
        public ManagerException(string message, Exception inner = null) : base(message, inner) { }
    }

    public static class Util
    {
        public static string Sha256(byte[] data)
        {
            using (var sha = SHA256.Create())
                return string.Concat(sha.ComputeHash(data).Select(b => b.ToString("x2")));
        }

        /// <summary>First x.y[.z[.w]] in the text (a tag such as "v0.2.1"), always with four parts; null if none.</summary>
        public static Version ParseVersion(string text)
        {
            var m = Regex.Match(text ?? "", @"\d+(\.\d+){1,3}");
            if (!m.Success || !Version.TryParse(m.Value, out var v)) return null;
            return new Version(v.Major, v.Minor, Math.Max(v.Build, 0), Math.Max(v.Revision, 0));
        }

        public static string Show(Version v) =>
            v == null ? "?" : v.Revision > 0 ? v.ToString(4) : v.ToString(3);

        static JavaScriptSerializer Serializer() => new JavaScriptSerializer { MaxJsonLength = 32 * 1024 * 1024 };
        public static string ToJson(object o) => Serializer().Serialize(o);
        public static T FromJson<T>(string s) => Serializer().Deserialize<T>(s);
        public static object FromJson(string s) => Serializer().DeserializeObject(s);

        /// <summary>Writes a text of the manager (settings, report). A hard link to a file elsewhere is not written through.</summary>
        public static void WriteOwn(string path, string text) { OnlyHere(path); File.WriteAllText(path, text); }

        /// <summary>If the file has a second name (hard link), it may be a file outside the game folder: replaces it with a copy of its own.</summary>
        public static void OnlyHere(string path)
        {
            if (!File.Exists(path)) return;
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                if (!GetFileInformationByHandle(f.SafeFileHandle, out var info) || info.Links <= 1) return;
            var data = File.ReadAllBytes(path);
            File.Delete(path); // only this name
            using (var f = new FileStream(path, FileMode.CreateNew)) f.Write(data, 0, data.Length);
        }

        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        struct FileInformation { public uint Attributes; public long Created, Accessed, Written; public uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow; }
        [DllImport("kernel32.dll", SetLastError = true), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern bool GetFileInformationByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle file, out FileInformation info);

        /// <summary>A name from a stranger's dll on one short line, without invisible characters.</summary>
        public static string Clean(string s, int most = 80)
        {
            s = new string((s ?? "").Where(c => !char.IsControl(c) && char.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.Format).Take(most).ToArray()).Trim();
            return s == "" ? null : s;
        }

        public static byte[] ReadAll(Stream s, long limit)
        {
            using (var ms = new MemoryStream())
            {
                var buf = new byte[81920];
                int n;
                while ((n = s.Read(buf, 0, buf.Length)) > 0)
                {
                    if (ms.Length + n > limit) throw new ManagerException("The file is larger than expected – refused.");
                    ms.Write(buf, 0, n);
                }
                return ms.ToArray();
            }
        }
    }
}
