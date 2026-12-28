using System;
using System.Text;

namespace LFModManager.Core
{
    /// <summary>
    /// Ed25519 check of a release zip. Same format as Voice Crucible, but a key of its own:
    /// "name.zip.sig" holds the base64 signature over the whole zip.
    /// </summary>
    public class SignatureChecker
    {
        public const string MaintainerKey = "hFeWiMo8oBTqLa6AM7+DPrpYz7uTmDdYukNTcL7xNec=";
        readonly byte[] key;

        public SignatureChecker(string publicKeyBase64 = MaintainerKey) => key = Convert.FromBase64String(publicKeyBase64);

        public bool IsValid(byte[] data, byte[] signatureFile)
        {
            byte[] sig;
            try { sig = Convert.FromBase64String(Encoding.ASCII.GetString(signatureFile).Trim()); }
            catch (FormatException) { return false; }
            return Ed25519.Verify(key, data, sig);
        }

        public void Require(byte[] data, byte[] signatureFile)
        {
            if (signatureFile == null) throw new ManagerException("This package has no signature. Only signed packages can be installed.");
            if (!IsValid(data, signatureFile))
                throw new ManagerException("The signature is NOT valid: this package was changed or was not made by the maintainer. Nothing was installed.");
        }
    }
}
