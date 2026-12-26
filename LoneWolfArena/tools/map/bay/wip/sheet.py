# sheet.py <folder> <out.jpg> <columns> names...
import sys
from PIL import Image
d, out, c = sys.argv[1], sys.argv[2], int(sys.argv[3]); n = sys.argv[4:]
ims = [Image.open(f'{d}/{x}.jpg') for x in n]; w = 1400 // c; h = int(w * ims[0].height / ims[0].width)
S = Image.new('RGB', (w * c, h * ((len(n) + c - 1) // c)))
for i, m in enumerate(ims): S.paste(m.resize((w, h), Image.LANCZOS), (i % c * w, i // c * h))
S.save(out, quality=86)
