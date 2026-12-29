# -*- coding: utf-8 -*-
import os, shutil, sys, glob, re

T = r'D:\Creation\MyGame\KKS\.temp'
SRC = os.path.join(T, 'stringgoo_src_0203', 'KKS_IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin-0.20.3')
DST = os.path.join(T, 'stringgoo_zh')

if os.path.isdir(DST):
    shutil.rmtree(DST)
shutil.copytree(SRC, DST)

src_dir = os.path.join(DST, 'src')

# ---------- 1. patches FIRST (they match the original source text)
pat = 0
for ln, line in enumerate(open(os.path.join(T, 'zh_patches.tsv'), encoding='utf-8').read().split('\n'), 1):
    if line.strip() == '':
        continue
    p = line.split('\t')
    if len(p) != 3:
        print('BAD PATCH', ln, len(p), repr(line[:160])); continue
    fn, old, new = p
    path = os.path.join(src_dir, fn)
    s = open(path, encoding='utf-8').read()
    c = s.count(old)
    if c != 1:
        print('PATCH COUNT', ln, fn, 'count=', c, '::', old[:120]); continue
    s = s.replace(old, new)
    open(path, 'w', encoding='utf-8', newline='').write(s)
    pat += 1
print('patches applied:', pat)

# ---------- 2. literal map
m = {}
conflicts = []
for fn in ('zh_map_a.tsv', 'zh_map_b.tsv', 'zh_map_c.tsv'):
    for ln, line in enumerate(open(os.path.join(T, fn), encoding='utf-8').read().split('\n'), 1):
        if line == '':
            continue
        if '\t' not in line:
            print('BAD LINE', fn, ln, repr(line)); continue
        a, b = line.split('\t', 1)
        if a in m and m[a] != b:
            conflicts.append((fn, ln, a, m[a], b))
        m[a] = b

print('map entries:', len(m), 'conflicts:', len(conflicts))
for c in conflicts:
    print('CONFLICT', c)

files = sorted(glob.glob(os.path.join(src_dir, '*.cs')))
hits = {}
for f in files:
    s = open(f, encoding='utf-8').read()
    orig_s = s
    for a, b in m.items():
        tok = '"' + a + '"'
        c = s.count(tok)
        if c:
            s = s.replace(tok, '"' + b + '"')
            hits[a] = hits.get(a, 0) + c
    if s != orig_s:
        open(f, 'w', encoding='utf-8', newline='').write(s)

unused = [a for a in m if a not in hits]
print('applied entries:', len(hits), 'unused:', len(unused))
for u in unused:
    print('  UNUSED:', repr(u[:120]))

# ---------- 3. leftover check: literals in UI files still containing latin words
ui = ['GooWindow.cs', 'Params.cs', 'GooUI.cs', 'GooInterpolables.cs', 'GooPresets.cs', 'GooPlugin.cs', 'MeshScan.cs', 'MeshFinder.cs', 'PaintTool.cs', 'TimelineKeys.cs', 'StrokeKeys.cs']
print('\n=== leftover literals with >=4 latin letters in UI files ===')
seen = set()
for fn in ui:
    s = open(os.path.join(src_dir, fn), encoding='utf-8').read()
    for mm in re.finditer(r'"((?:[^"\\]|\\.)*)"', s):
        v = mm.group(1)
        if len(re.findall(r'[A-Za-z]{4,}', v)) >= 1 and not v.startswith('g_') and v not in seen:
            seen.add(v)
            print(fn, '|', v[:140])
