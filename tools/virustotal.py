"""Maintainer tool: check release zips with VirusTotal before publishing.

  set VT_API_KEY=<your key>      (from your VirusTotal profile; never put it into a repository)
  python tools/virustotal.py <release.zip> [more.zip ...]

First asks VirusTotal by SHA-256 only. If the file is unknown there, it asks you before uploading: an UPLOADED FILE IS SHARED
with antivirus companies and cannot be taken back, so upload only what you are about to publish. Exit code 1 = something was reported.
"""
import hashlib, json, os, sys, time, urllib.error, urllib.request, uuid
from pathlib import Path

API = os.environ.get("VT_API_URL", "https://www.virustotal.com/api/v3")  # the variable is only for tests
WAIT = float(os.environ.get("VT_WAIT", "20"))  # the free API allows 4 questions a minute


def ask(url, data=None, kind=None):
    headers = {"x-apikey": os.environ["VT_API_KEY"], "Accept": "application/json"}
    if kind:
        headers["Content-Type"] = kind
    try:
        with urllib.request.urlopen(urllib.request.Request(url, data, headers), timeout=300) as r:
            return json.load(r)["data"]
    except urllib.error.HTTPError as e:
        if e.code == 404:
            return None
        sys.exit({401: "VirusTotal refused the API key", 429: "VirusTotal: limit reached, try later"}.get(e.code, f"VirusTotal answered with error {e.code}"))
    except urllib.error.URLError as e:
        sys.exit(f"VirusTotal cannot be reached: {e.reason}")


def upload(path):
    data = path.read_bytes()
    url = API + "/files" if len(data) < 32_000_000 else ask(API + "/files/upload_url")
    mark = uuid.uuid4().hex
    body = (f'--{mark}\r\nContent-Disposition: form-data; name="file"; filename="{path.name}"\r\nContent-Type: application/zip\r\n\r\n').encode() + data + f"\r\n--{mark}--\r\n".encode()
    job = ask(url, body, "multipart/form-data; boundary=" + mark)["id"]
    print("   uploaded, waiting for the result (some minutes)...")
    for _ in range(45):
        time.sleep(WAIT)
        if (ask(API + "/analyses/" + job) or {}).get("attributes", {}).get("status") == "completed":
            return
    sys.exit("   not finished yet: run this again later")


def main():
    if len(sys.argv) < 2 or not os.environ.get("VT_API_KEY"):
        sys.exit(__doc__)
    reported = False
    for path in map(Path, sys.argv[1:]):
        sha = hashlib.sha256(path.read_bytes()).hexdigest()
        print(f"\n{path.name}\n   SHA-256 {sha}")
        found = ask(API + "/files/" + sha)
        if found is None:
            if input("   VirusTotal does not know this file. Upload it (it is then shared for good)? [y/N] ").strip().lower() != "y":
                print("   not checked")
                reported = True
                continue
            upload(path)
            found = ask(API + "/files/" + sha) or sys.exit("   no result yet: run this again later")
        engines = found["attributes"].get("last_analysis_results") or sys.exit("   no result yet: run this again later")
        hits = {n: e.get("result") for n, e in engines.items() if e["category"] in ("malicious", "suspicious")}
        print(f"   {len(hits)} of {len(engines)} engines report something")
        for n, r in hits.items():
            print(f"   ! {n}: {r}")
        print(f"   https://www.virustotal.com/gui/file/{sha}")
        reported |= bool(hits)
    sys.exit(reported)


if __name__ == "__main__":
    main()
