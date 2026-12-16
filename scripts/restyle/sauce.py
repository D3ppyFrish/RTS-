"""Sauce pass on the Settlers' models: each unit wears its owner's colour (magenta voxels, drawn in the team's
colour by Sculpted.Imported) on a big, readable piece of cloth, and gets a bit of flair that makes its job read
at a glance (plumes, capes, crests). Writes game/models/sauce/NAME.vox.gz from the models in game/models.
Run: python3 sauce.py [names...]"""
import os, sys
sys.dont_write_bytecode = True
import kb

M = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'game', 'models') + os.sep
OUT = M + 'sauce' + os.sep
TEAM = (255, 0, 255)          # magenta: drawn in the owner's colour, its brightness kept as the shade
TEAM_D = (170, 0, 170)
WHITE = (236, 232, 220)
GOLD, GOLD_D = (230, 184, 56), (170, 122, 30)
STEEL = (170, 180, 198)

blue = lambda h, s, v: 0.55 < h < 0.68 and s > 0.5
red = lambda h, s, v: (h < 0.03 or h > 0.95) and s > 0.5 and v > 0.3
cloth_white = lambda h, s, v: s < 0.25 and v > 0.62


def team(m, pick, box=None):
    """Recolour what `pick` accepts to the owner's colour, keeping each voxel's shading."""
    return m.recolour(pick, TEAM, box=box)


def plume(m, x, y, z, h, rgb, back=4):
    """A tall crest of feathers standing on a helmet at (x, y, z), sweeping back as it rises."""
    for k in range(h):
        zz = z - (k * back) // max(1, h)
        m.box(x - 1, y + k, zz - 1, x + 1, y + k, zz + 1, rgb, only_empty=True, shade=0.06)
    m.box(x - 1, y + h - 1, z - back - 3, x + 1, y + h, z - back, rgb, only_empty=True, shade=0.06)


def militia():
    m = kb.Model(M + 'militia.vox.gz').grow(ny1=6)
    team(m, cloth_white, box=(0, 14, 0, 32, 38, 23))           # the white smock in the owner's colour
    plume(m, 14, 53, 13, 4, TEAM, back=2)                       # a feather in the hat
    return m


def spearman():
    m = kb.Model(M + 'spearman.vox.gz').grow(ny1=10, nz0=3)
    team(m, red)                                                # tunic and shield in the owner's colour
    plume(m, 14, 51, 13, 9, WHITE, back=4)                      # a white horsehair crest on the helm
    m.box(4, 24, 0, 6, 27, 25, GOLD, only_full=True)            # a gold boss band across the shield
    return m


def knight():
    m = kb.Model(M + 'knight.vox.gz').grow(nz0=6, ny1=8)
    team(m, blue)                                               # the tabard in the owner's colour
    team(m, red, box=(0, 55, 0, 40, 80, 51))                    # and the plume
    plume(m, 17, 64, 18, 7, TEAM, back=6)                       # a bigger plume, swept back
    kb.cape(m, 46, 8, 11, 27, TEAM_D, (120, 0, 120), hem=GOLD_D, flare=5)
    return m


MODELS = {'militia': militia, 'spearman': spearman, 'knight': knight}

if __name__ == '__main__':
    os.makedirs(OUT, exist_ok=True)
    names = sys.argv[1:] or list(MODELS)
    built = []
    for n in names:
        m = MODELS[n]()
        m.save(OUT + n + '.vox.gz')
        built.append((n, m))
        print('built', n, m.shape)
    if os.environ.get('SHEET'):
        kb.sheet(built, os.environ['SHEET'], sides=('front', 'left', 'back'), scale=5)
