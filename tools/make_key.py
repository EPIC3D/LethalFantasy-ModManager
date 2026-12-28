"""Maintainer tool: make the signing key of the Mod Manager and the mods. Needed once.

  python tools/make_key.py <new-private-key-file>

Writes the private key, encrypted with a passphrase you type, and prints the PUBLIC key, which belongs into
src/LFModManager/Core/Signature.cs (MaintainerKey). Never overwrites a file and refuses a folder inside a repository.
Nobody can restore a lost key or passphrase: keep a copy of the file in another place, and the passphrase apart from it.
"""
import base64
import getpass
import sys
from pathlib import Path

from cryptography.hazmat.primitives import serialization
from cryptography.hazmat.primitives.asymmetric.ed25519 import Ed25519PrivateKey


def main() -> None:
    if len(sys.argv) != 2:
        sys.exit(__doc__)
    path = Path(sys.argv[1]).resolve()
    if path.exists():
        sys.exit(f"Nothing made: {path} already exists")
    if not path.parent.is_dir():
        sys.exit(f"Nothing made: the folder {path.parent} does not exist")
    if any((p / ".git").exists() for p in path.parents):
        sys.exit("Nothing made: this folder is inside a git repository, where the key could be uploaded by accident")
    word = getpass.getpass("New passphrase (at least 12 characters, not shown while typing): ")
    if len(word) < 12:
        sys.exit("Nothing made: the passphrase is too short")
    if getpass.getpass("The same passphrase again: ") != word:
        sys.exit("Nothing made: the two passphrases differ")
    key = Ed25519PrivateKey.generate()
    pem = key.private_bytes(serialization.Encoding.PEM, serialization.PrivateFormat.PKCS8,
                            serialization.BestAvailableEncryption(word.encode()))
    with open(path, "xb") as f:
        f.write(pem)
    again = serialization.load_pem_private_key(path.read_bytes(), word.encode())  # what is on the disk can be opened
    public = again.public_key().public_bytes(serialization.Encoding.Raw, serialization.PublicFormat.Raw)
    print(f"\nPrivate key (secret, make a backup): {path}")
    print("Public key (not secret):             " + base64.b64encode(public).decode())


if __name__ == "__main__":
    main()
