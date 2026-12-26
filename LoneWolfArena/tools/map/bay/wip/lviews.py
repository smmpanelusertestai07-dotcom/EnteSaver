# lviews.py <folder with bay.bytes>: prints cameras for every landing, for view/view.sh: L<i> on the pier looking inland, O<i> out over the river
import math, sys, rd
for i, (x, y, z, w) in enumerate(rd.read(sys.argv[1] + '/bay.bytes')['landings']):
    print('place %.2f %.2f %.2f %.3f .03\nsnap L%d' % (x - math.sin(w) * 1.2, y + .02, z - math.cos(w) * 1.2, w + math.pi, i)); print('place %.2f %.2f %.2f %.3f 0\nsnap O%d' % (x, y + .02, z, w, i))
