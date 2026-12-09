"""Build the word list the app ships with.

Inputs (downloaded by tools/fetch_sources.ps1 into tools/sources/):
  en-US.dic / en-US.aff   Hunspell US English    (wooorm/dictionaries, MIT AND BSD)
  en-GB.dic / en-GB.aff   Hunspell British English (wooorm/dictionaries, MIT AND BSD)
  en_50k.txt              Word frequencies from OpenSubtitles (hermitdave/FrequencyWords, CC-BY-SA-4.0)

Output: src/WordPredictor.Core/Data/words.tsv
  word <TAB> frequency <TAB> region   (region: B = both, U = US only, G = UK only)

Usage: python tools/build_dictionaries.py [sources_dir] [output_file]
"""
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
SRC = sys.argv[1] if len(sys.argv) > 1 else os.path.join(HERE, "sources")
OUT = sys.argv[2] if len(sys.argv) > 2 else os.path.join(HERE, "..", "src", "WordPredictor.Core", "Data", "words.tsv")

SKIP_FLAGS = {"!", "c"}  # NOSUGGEST (profanity), ONLYINCOMPOUND (1th, 2th...)
VALID = re.compile(r"^[A-Za-z]+(?:'[A-Za-z]+)?$")


def read_lines(path):
    with open(path, encoding="utf-8", errors="replace") as f:
        return f.read().splitlines()


def parse_aff(path):
    rules = {}  # flag -> (kind, cross, [(strip, add, regex)])
    lines = read_lines(path)
    i = 0
    while i < len(lines):
        parts = lines[i].split()
        if len(parts) == 4 and parts[0] in ("PFX", "SFX") and parts[2] in ("Y", "N"):
            kind, flag, cross, count = parts[0], parts[1], parts[2] == "Y", int(parts[3])
            entries = []
            for j in range(1, count + 1):
                p = lines[i + j].split()
                strip = "" if p[2] == "0" else p[2]
                add = p[3].split("/")[0]
                add = "" if add == "0" else add
                cond = p[4] if len(p) > 4 else "."
                rx = re.compile(("^" + cond) if kind == "PFX" else (cond + "$"))
                entries.append((strip, add, rx))
            rules[flag] = (kind, cross, entries)
            i += count + 1
        else:
            i += 1
    return rules


def apply(word, rule):
    kind, _, entries = rule
    out = []
    for strip, add, rx in entries:
        if not rx.search(word):
            continue
        if kind == "SFX":
            if strip and not word.endswith(strip):
                continue
            out.append(word[: len(word) - len(strip)] + add)
        else:
            if strip and not word.startswith(strip):
                continue
            out.append(add + word[len(strip):])
    return out


def expand(dic_path, aff_path):
    rules = parse_aff(aff_path)
    words = set()
    for line in read_lines(dic_path)[1:]:
        if not line or line.startswith("#"):
            continue
        stem, _, flags = line.partition("/")
        flags = flags.split()[0] if flags else ""
        if any(f in SKIP_FLAGS for f in flags):
            continue
        forms = {stem}
        sfx = [rules[f] for f in flags if f in rules and rules[f][0] == "SFX"]
        pfx = [rules[f] for f in flags if f in rules and rules[f][0] == "PFX"]
        suffixed = []
        for r in sfx:
            for w in apply(stem, r):
                forms.add(w)
                if r[1]:
                    suffixed.append(w)
        for r in pfx:
            for w in apply(stem, r):
                forms.add(w)
            if r[1]:
                for s in suffixed:
                    forms.update(apply(s, r))
        for w in forms:
            if VALID.match(w) and not w.lower().endswith("'s") and len(w) > 1 or w in ("I", "a"):
                words.add(w)
    return words


# Single replacements that turn a British spelling into an American one.
GB_TO_US = [("our", "or"), ("isation", "ization"), ("ise", "ize"), ("is", "iz"), ("ys", "yz"),
            ("tre", "ter"), ("ll", "l"), ("ogue", "og"), ("ence", "ense"), ("ae", "e"), ("oe", "e")]


def variants(word, pairs):
    out = []
    for a, b in pairs:
        start = 0
        while True:
            k = word.find(a, start)
            if k < 0:
                break
            out.append(word[:k] + b + word[k + len(a):])
            start = k + 1
    return out


def main():
    freq = {}
    for line in read_lines(os.path.join(SRC, "en_50k.txt")):
        parts = line.split()
        if len(parts) == 2 and parts[1].isdigit():
            freq.setdefault(parts[0].lower(), int(parts[1]))

    us = expand(os.path.join(SRC, "en-US.dic"), os.path.join(SRC, "en-US.aff"))
    gb = expand(os.path.join(SRC, "en-GB.dic"), os.path.join(SRC, "en-GB.aff"))
    us_lower = {w.lower() for w in us}
    gb_lower = {w.lower() for w in gb}
    us_to_gb = [(b, a) for a, b in GB_TO_US]

    rows = {}
    for w in us | gb:
        lw = w.lower()
        in_us, in_gb = lw in us_lower, lw in gb_lower
        region = "B" if in_us and in_gb else ("U" if in_us else "G")
        f = freq.get(lw, 0)
        if f == 0 and "'" in lw:
            # The subtitle list splits contractions: "don't" is counted as "don" + "t".
            head, tail = lw.split("'", 1)
            f = freq.get(head, 0) if tail == "t" else freq.get(head, 0) // 10
            f = max(f, freq.get(head + tail, 0))
        if f == 0 and region != "B":
            # Borrow the frequency of the other region's spelling (colour <- color).
            pairs = GB_TO_US if region == "G" else us_to_gb
            other = us_lower if region == "G" else gb_lower
            for v in variants(lw, pairs):
                if v in other and freq.get(v, 0):
                    f = freq[v]
                    break
        # Prefer the lowercase form when a word exists in both cases (e.g. "Mark" and "mark").
        key = lw
        if key in rows and rows[key][0].islower():
            continue
        rows[key] = (w, f, region)

    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    ordered = sorted(rows.values(), key=lambda r: (-r[1], r[0].lower()))
    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        for w, fr, region in ordered:
            f.write(f"{w}\t{fr}\t{region}\n")
    print(f"US forms: {len(us)}  UK forms: {len(gb)}  written: {len(ordered)} -> {OUT}")


if __name__ == "__main__":
    main()
