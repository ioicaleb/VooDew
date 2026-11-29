"""Copies Flipbook's runtime files into VooDew, so VooDew can play animations without Flipbook installed.

Run from the VooDew repo after changing those files in Flipbook: python3 tools/sync_flipbook.py
With --check, it only reports whether the copies match (and exits 1 if not)."""
import filecmp, os, shutil, sys

HERE = os.path.dirname(os.path.abspath(__file__))
SOURCE = os.path.normpath(os.path.join(HERE, "..", "..", "Animator", "Animator"))
TARGET = os.path.normpath(os.path.join(HERE, "..", "VooDew", "Flipbook"))
FILES = ["AnimationData.cs", "AnimationParser.cs", "AnimationPlayer.cs"]


def main():
    check = "--check" in sys.argv
    stale = [f for f in FILES if not os.path.exists(os.path.join(TARGET, f))
             or not filecmp.cmp(os.path.join(SOURCE, f), os.path.join(TARGET, f), shallow=False)]
    if check:
        print("in sync" if not stale else "out of date: " + ", ".join(stale))
        sys.exit(1 if stale else 0)
    os.makedirs(TARGET, exist_ok=True)
    for f in FILES:
        shutil.copyfile(os.path.join(SOURCE, f), os.path.join(TARGET, f))
    print(f"copied {len(FILES)} files" + (f" ({len(stale)} changed)" if stale else ", no changes"))


main()
