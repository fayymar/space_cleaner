#!/usr/bin/env python3
"""Reassemble the exact approved SPACE CLEANER ZIP from Git blobs, without checkout.
Python 3 standard library only. Run inside the game repo or pass --repo.
Do not execute code inside the payload before verifying the full ZIP hash.
"""
import argparse, hashlib, json, os, pathlib, subprocess, sys, tempfile, zipfile

PREFIX = "art-delivery/v1"
REF = "refs/remotes/origin/art-delivery-v1"
EXPECTED = "f2f76c6c8482a979183ed7226323b41f33e65f8dfb33efc1ecc6b8f80b78e700"
EXPECTED_SIZE = 85257752
FILENAME = "SPACE_CLEANER_ART_DELIVERY_V1.zip"

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--repo", default=".")
    ap.add_argument("--ref", default=REF)
    ap.add_argument("--out", default=str(pathlib.Path(tempfile.gettempdir()) / "space_cleaner_art_delivery_v1" / FILENAME))
    args = ap.parse_args()
    repo = pathlib.Path(args.repo).resolve()
    if not repo.is_dir():
        raise SystemExit("Repository directory does not exist")
    def git(*a):
        return subprocess.check_output(["git", "-C", str(repo), *a])
    rev = git("rev-parse", "--verify", args.ref).decode().strip()
    manifest = json.loads(git("cat-file", "blob", rev + ":" + PREFIX + "/manifest.json"))
    if (manifest["filename"], manifest["sha256"], manifest["bytes"]) != (FILENAME, EXPECTED, EXPECTED_SIZE):
        raise SystemExit("Unexpected manifest. Fetch the verified delivery branch/revision.")
    output = pathlib.Path(args.out).resolve()
    output.parent.mkdir(parents=True, exist_ok=True)
    if output.exists():
        h = hashlib.sha256(output.read_bytes()).hexdigest()
        if h == EXPECTED and output.stat().st_size == EXPECTED_SIZE:
            print(f"Already verified: {output}")
            return
        raise SystemExit(f"Refusing to overwrite existing file with different hash: {output}")
    tmp = output.with_suffix(output.suffix + ".partial")
    if tmp.exists():
        raise SystemExit(f"Partial path already exists; inspect and remove it yourself: {tmp}")
    digest = hashlib.sha256()
    size = 0
    try:
        with tmp.open("xb") as stream:
            for index, part in enumerate(manifest["parts"]):
                if part["index"] != index or part["name"] != f"part-{index:03d}.bin":
                    raise ValueError("Bad part sequence")
                content = git("cat-file", "blob", rev+":"+PREFIX+"/parts/"+part["name"])
                if len(content) != part["bytes"] or hashlib.sha256(content).hexdigest() != part["sha256"]:
                    raise ValueError(f"Corrupt Git part: {part['name']}")
                stream.write(content)
                digest.update(content)
                size += len(content)
        if size != EXPECTED_SIZE or digest.hexdigest() != EXPECTED:
            raise ValueError("Full ZIP integrity check failed")
        with zipfile.ZipFile(tmp) as z:
            damaged = z.testzip()
            if damaged: raise ValueError("ZIP entry CRC failed: "+damaged)
        os.replace(tmp, output)
    except BaseException:
        if tmp.exists(): tmp.unlink()
        raise
    print(f"Verified archive: {output}\nBytes: {size}\nSHA-256: {digest.hexdigest()}\nGit commit: {rev}")

if __name__ == "__main__":
    main()
