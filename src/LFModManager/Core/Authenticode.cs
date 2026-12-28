using System;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace LFModManager.Core
{
    /// <summary>Windows' own signature check of a program file. Looks up nothing on the internet.</summary>
    public static class Authenticode
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct FileInfo { public uint Size; public string Path; public IntPtr File, Subject; }
        [StructLayout(LayoutKind.Sequential)]
        struct TrustData { public uint Size; public IntPtr Policy, Sip; public uint Ui, Revocation, Choice; public IntPtr File; public uint Action; public IntPtr State, Url; public uint Flags, Context; public IntPtr Signature; }

        [DllImport("wintrust.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int WinVerifyTrust(IntPtr window, [MarshalAs(UnmanagedType.LPStruct)] Guid action, ref TrustData data);

        /// <summary>Name in the certificate if the signature is valid and trusted by Windows, else null.</summary>
        public static string ValidSigner(string path)
        {
            var info = new FileInfo { Size = (uint)Marshal.SizeOf(typeof(FileInfo)), Path = path };
            var memory = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(FileInfo)));
            try
            {
                Marshal.StructureToPtr(info, memory, false);
                // no window, no revocation lookup, a file, only cached urls
                var data = new TrustData { Size = (uint)Marshal.SizeOf(typeof(TrustData)), Ui = 2, Revocation = 0, Choice = 1, File = memory, Flags = 0x1000 };
                if (WinVerifyTrust(new IntPtr(-1), new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE"), ref data) != 0) return null;
                using (var c = new X509Certificate2(X509Certificate.CreateFromSignedFile(path))) return c.GetNameInfo(X509NameType.SimpleName, false);
            }
            catch (CryptographicException) { return null; }
            finally { Marshal.DestroyStructure(memory, typeof(FileInfo)); Marshal.FreeHGlobal(memory); }
        }
    }
}
