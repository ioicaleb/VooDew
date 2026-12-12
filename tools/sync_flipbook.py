"""Copies Flipbook's runtime files into VooDew, so VooDew can play animations and emotes without Flipbook installed. Also copies
the shared code's English text into VooDew's i18n/default/flipbook.json (keys prefixed "flipbook."), so translators
of VooDew see it.

Run from the VooDew repo after changing those files in Flipbook: python3 tools/sync_flipbook.py
With --check, it only reports whether the copies match (and exits 1 if not)."""
import filecmp, os, shutil, sys

HERE = os.path.dirname(os.path.abspath(__file__))
SOURCE = os.path.normpath(os.path.join(HERE, "..", "..", "Flipbook", "Flipbook"))
TARGET = os.path.normpath(os.path.join(HERE, "..", "VooDew", "Flipbook"))
FILES = ["AnimationData.cs", "AnimationParser.cs", "AnimationPlayer.cs", "EmoteData.cs", "EmotePlayer.cs", "EmoteSheet.cs",
         "FarmerFrames.cs", "Text.cs"]


SHARED_KEYS = ("play.", "emotes.", "options.", "frames.", "find.", "convert.usage", "convert.not_frame")


def write_translations():
    import json, re
    with open(os.path.join(SOURCE, "i18n", "default.json"), encoding="utf-8") as f:
        strings = json.loads(re.sub(r"^\s*//.*$", "", f.read(), flags=re.M))
    shared = {"flipbook." + k: v for k, v in strings.items() if k.startswith(SHARED_KEYS)}
    path = os.path.join(HERE, "..", "VooDew", "i18n", "default", "flipbook.json")
    with open(path, "w", encoding="utf-8") as f:
        f.write("// Animation and emote errors from the code VooDew shares with Flipbook (copied by tools/sync_flipbook.py).\n")
        f.write("// Translate the text on the right. Keep the keys, words in {{double braces}}, and typed words like loop or flip.\n")
        f.write(json.dumps(shared, indent=2, ensure_ascii=False) + "\n")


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
    write_translations()
    print(f"copied {len(FILES)} files" + (f" ({len(stale)} changed)" if stale else ", no changes"))


main()
