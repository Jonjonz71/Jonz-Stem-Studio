from pathlib import Path
import hashlib
import urllib.request
import tempfile

ROOT = Path(__file__).resolve().parent
HASHES = {
    "deformer_s.pt": "b29e871046261030f0d8a589d7d5f6db57b5779897cd9c0c4ede0c9f18dd2718",
    "deformer_m.pt": "71e7349625f591af13ecfb2a6dee3411f80609be7066bb278826ef0952d6f7ae",
}

def verify(path):
    if path.name not in HASHES:
        raise ValueError("Unrecognized checkpoint")
    with path.open("rb") as stream:
        digest = hashlib.file_digest(stream, "sha256").hexdigest()
    if digest != HASHES[path.name]:
        raise ValueError(f"Unexpected checksum for {path.name}. If a local copy exists, move it out of models and rerun setup. If repeated, check for an updated Jonz release.")

def download(name, folder):
    import time
    from urllib.error import URLError
    from http.client import IncompleteRead
    for attempt in range(3):
        try:
            return _download(name, folder)
        except (URLError, TimeoutError, ConnectionError, IncompleteRead):
            if attempt == 2:
                raise
            print("Network interrupted. Retrying download...")
            time.sleep(2 ** attempt)

def _download(name, folder):
    digest = HASHES[name]
    folder.mkdir(exist_ok=True, parents=True)
    path = folder / name
    if path.exists():
        verify(path)
        print("Already verified", name)
        return
    url = "https://huggingface.co/facebook/DeFormer/resolve/main/" + name
    with tempfile.TemporaryDirectory(dir=folder) as tmp:
        partial = Path(tmp) / name
        print("Downloading", name, flush=True)
        with urllib.request.urlopen(url, timeout=90) as response, partial.open("wb") as out:
            size = 0
            while chunk := response.read(1024 * 1024):
                size += len(chunk)
                if size > 800_000_000:
                    raise ValueError("Unexpected checkpoint size")
                out.write(chunk)
                if size % (32 * 1024 * 1024) == 0:
                    print(size // 1048576, "MiB", flush=True)
        verify(partial)
        partial.rename(path)
        print("Verified", name, digest)

if __name__ == "__main__":
    import sys
    for name in sys.argv[1:]:
        download(name, ROOT / "models")
