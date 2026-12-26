#!/usr/bin/env python3
# build first:  cc -O2 -o rays rays.c -lm ; then BLENDER=no_blender/like_blender.py python3 build.py ... (the shade differs from Blender's by 0.0004 at most)
# stands where build.py calls Blender for bake_shade.py: the same numbers from rays.c (Blender gets no time on this machine)
import os, subprocess, sys, numpy as np
src, dst = sys.argv[-2:]; d = np.load(src); H = os.path.dirname(os.path.abspath(__file__)); a, b = src + '.raw', dst + '.raw'
with open(a, 'wb') as f:
    np.array([len(d['V']), len(d['F']), len(d['P'])], '<i4').tofile(f); d['V'].astype('<f4').tofile(f); d['F'].astype('<i4').tofile(f); d['G'].astype('u1').tofile(f); d['P'].astype('<f4').tofile(f); d['N'].astype('<f4').tofile(f)
subprocess.run([H + '/rays', a, b], check=True); o = np.fromfile(b, '<f8').reshape(3, -1); np.savez(dst, near=o[0], day=o[1], hid=o[2])
