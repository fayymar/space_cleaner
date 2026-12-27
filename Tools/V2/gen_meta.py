#!/usr/bin/env python3
"""Idempotent .meta generator for files created outside the Unity Editor (cloud sessions).

Creates a missing .meta next to every asset under the given roots (default: V2 folders).
GUIDs are md5(repo-relative path) so reruns and other machines agree. Existing .meta files are never touched,
and Unity completes the importer block on first open. Usage: python3 Tools/V2/gen_meta.py [path ...]
"""
import hashlib
import os
import sys

REPO = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
DEFAULT_ROOTS = [
    "Assets/SpaceCleaner/Scripts/Core/V2",
    "Assets/SpaceCleaner/Scripts/Runtime/V2",
    "Assets/SpaceCleaner/Scripts/Editor/V2",
    "Assets/SpaceCleaner/Tests/EditMode/Core/V2",
    "Assets/SpaceCleaner/Tests/PlayMode/V2",
]
SKIP_EXT = {".meta"}


def guid_for(rel):
    return hashlib.md5(rel.replace(os.sep, "/").encode("utf-8")).hexdigest()


def write_meta(path, rel, folder):
    meta = path + ".meta"
    if os.path.exists(meta):
        return False
    if folder:
        text = ("fileFormatVersion: 2\nguid: %s\nfolderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n"
                "  userData: \n  assetBundleName: \n  assetBundleVariant: \n" % guid_for(rel))
    else:
        text = "fileFormatVersion: 2\nguid: %s" % guid_for(rel)
    with open(meta, "w", newline="\n") as f:
        f.write(text)
    return True


def main(argv):
    roots = argv or DEFAULT_ROOTS
    created = 0
    for root in roots:
        top = os.path.join(REPO, root)
        if not os.path.isdir(top):
            continue
        # the root folder itself (and its parents up to Assets) need metas too
        parts = root.replace("\\", "/").split("/")
        for i in range(2, len(parts) + 1):
            rel = "/".join(parts[:i])
            p = os.path.join(REPO, rel)
            if os.path.isdir(p) and write_meta(p, rel, True):
                created += 1
        for dirpath, dirnames, filenames in os.walk(top):
            for d in dirnames:
                p = os.path.join(dirpath, d)
                if write_meta(p, os.path.relpath(p, REPO), True):
                    created += 1
            for f in filenames:
                if os.path.splitext(f)[1] in SKIP_EXT:
                    continue
                p = os.path.join(dirpath, f)
                if write_meta(p, os.path.relpath(p, REPO), False):
                    created += 1
    print("created %d .meta files" % created)


if __name__ == "__main__":
    main(sys.argv[1:])
