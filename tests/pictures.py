# Puts the pictures of "tests.exe --pictures" together for the README. Needs Pillow; run Bauen.ps1 first.
import glob, os, subprocess, tempfile
from PIL import Image, ImageDraw

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
mask = Image.new('L', (576, 576)); ImageDraw.Draw(mask).rounded_rectangle((0, 0, 575, 575), 80, fill=255); mask = mask.resize((288, 288), Image.LANCZOS)


def key(f):
    im = Image.open(f).convert('RGB').resize((288, 288), Image.LANCZOS).convert('RGBA'); im.putalpha(mask); return im


for lang, end in (('en', ''), ('de', '-de')):
    with tempfile.TemporaryDirectory() as d:
        subprocess.run([os.path.join(ROOT, 'build', 'tests.exe'), '--pictures', d, lang], check=True)
        for i in range(1, 5): key(os.path.join(d, 'state-%d.png' % i)).save(os.path.join(ROOT, 'docs', 'state-%d%s.png' % (i, end)), optimize=True)
        film = [key(f) for f in sorted(glob.glob(os.path.join(d, 'film-*.png')))]
        film[0].save(os.path.join(ROOT, 'docs', 'demo%s.webp' % end), save_all=True, append_images=film[1:], duration=100, loop=0, quality=90, method=6)
