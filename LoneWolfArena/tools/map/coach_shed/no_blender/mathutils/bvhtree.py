"""the rays of check_eyes.py without Blender: tree.c, built with  cc -O2 -shared -fPIC -o tree.so tree.c -lm ; then PYTHONPATH=no_blender python3 check_eyes.py -- --dir <built models>"""
import ctypes, os
import numpy as np
L = ctypes.CDLL(os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), 'tree.so')); D3, D4 = ctypes.c_double * 3, ctypes.c_double * 4


class BVHTree:
    @staticmethod
    def FromPolygons(v, f, all_triangles=True):
        v = np.array(v, np.float32); f = np.array(f, np.int32); L.make(v.ctypes.data_as(ctypes.c_void_p), len(v), f.ctypes.data_as(ctypes.c_void_p), len(f)); return BVHTree()

    def ray_cast(s, o, d):
        out = D4(); h = L.look(D3(*o), D3(*d), out); return (None, None, None, None) if h < 0 else ((out[0], out[1], out[2]), None, h, out[3])
