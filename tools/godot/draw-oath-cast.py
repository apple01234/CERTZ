"""Original pixel models for 기억의 서약. Offline only: uv run --with pillow tools/godot/draw-oath-cast.py

Draw the same head for portraits and actor poses. Coordinates for all animation
tracks are relative to the ground, never the bounding box of a swinging weapon.
"""
from functools import lru_cache
from math import cos, sin, pi
from pathlib import Path
from random import Random
from PIL import Image, ImageDraw, ImageColor

ART = Path(__file__).resolve().parents[2] / 'godot/assets'
OUT = ART / 'cast'
INK, GOLD, LEMON, WHITE = '#15132b', '#edac54', '#fff1ad', '#fff7ea'
SKIN, BLUSH, SHADE = '#ffe1cb', '#ea998b', '#bd656d'
W, H, FRAMES = 128, 96, 12

# Hair, coat, gem/iris, cut, insignia, weapon. Story keys are stable across saves.
DESIGNS = '''
haru          29304b 23558e 59eeff wind star katana
lilac         d4baf8 e9dfff ad6cff long lily wand
dio           774148 442353 d73afd wind crystal shard
register      b8bccd 5d3042 ff934c braid wing dagger
sisters       55304b 782943 ffaf66 knot band dagger
riel          31324c 644377 8cfafb knot paper fan
vellica       425382 24539a 56caff long wing bow
cartel        243760 2498ac 62fff2 knot wave trident
ari           c88048 ae392f ffb62e braid sun katana
lucy          85ba69 387d55 93ef74 long lily wand
dean          a491b9 462e69 b07aff split eye wand
veronica      dd407c 502f70 97ffd1 long eye wand
harold        b32246 252f68 43ede3 long pirate trident
rasion        c4c0cc 3d3148 f26e46 mane horn great
feron         35344c 342651 b878ff split horn darkblade
scarlet       b42143 812038 ff4358 long crown katana
desknis       676390 382550 c342fc mane void claw
littlestar    ffd48e 484279 ff739b curl lens rose
jade          844735 b25832 50ebc1 wind goggles hammer
fabian        404166 304578 65b8ff knot band fist
snorikaking   d3f5ff 4984bd 6dfaff mane frost ice
fiona         395443 336a4d a8e844 braid leaf bow
archivist     f27732 972d33 ffcd51 wind sun book
scribe        464466 5575a1 89ccfa knot lens book
investigator  344835 535639 d3fa93 split lens katana
navigator     ece8ff 4069a0 54cfef long hat bow
rail_guide    d9d1ed 3d3a6b 98baf9 split hat wand
recorder      e0c493 5e4642 eda671 braid paper book
sailor        553747 41778c 46e8ec wind band trident
scrapkeeper   563246 732b4c f0a949 knot goggles hammer
sky_ferryman  8a3034 733746 63ecde split hat trident
star_keeper   465375 717da3 89f3fa mane wing great
storyteller   e6924e 9d5967 fbb460 curl lily book
union_guide   393b61 536996 69cffb split wing great
chess         9ae4fa 859dd7 447ce0 braid frost wand
iris          7965c3 534aad f5abfe long goggles hammer
elbert        69a1bf 335384 87e4fc split crystal ice
patrick       e8895d 685245 ffba50 curl goggles book
rian          a0a3bd 524379 83edd9 wind lilac chakram
ran           434272 4c629e 6ae9e1 knot palette brush
jennifer      cd5634 442540 ffad3c long flame pistol
master        dad6eb 60526e 6afff5 knot beard fan
zer           733b83 603e7f 9d5dd7 wind eye book
nurse         e198ad e3effc e65a83 braid lily wand
resident      ca8242 4c8b78 97edb4 knot leaf book
quartermaster 77504a 385786 ffc059 knot goggles hammer
trainee       6f53a3 5a438b da94fb split paper fan
researcher    437892 317492 75d2ef curl lens book
guest         c88052 883a38 f3c774 wind band fist
arin          4a5986 5472a8 eeb544 wind wing great
yuna          ffe9bd eed1e1 d769a7 braid lily wand
seren         398982 31665f 95f580 long leaf bow
sion          b66530 af4025 f8a858 wind wing great
luna          b99ae7 684681 b2faff long star katana
kai           496893 347565 7ddbc6 split leaf bow
deckhand      345275 39747a 4df6bf split pirate katana
dokkaebi      b82e33 79412d ffb532 mane horn club
'''
MODELS = {name: ('#'+hair, '#'+coat, '#'+gem, cut, badge, arm)
          for name, hair, coat, gem, cut, badge, arm in (line.split() for line in DESIGNS.strip().splitlines())}
MODELS['scarlet_blood'] = MODELS['scarlet']
MODELS['scarlet_dark'] = ('#99204a', '#412057', '#b85dfd', 'long', 'horn', 'katana')
MODELS['scarlet_seal'] = ('#bc2d53', '#efe0e9', '#ffbf44', 'long', 'sun', 'katana')


@lru_cache(None)
def mix(a, b, t):
    return '#%02x%02x%02x' % tuple(round(x*(1-t)+y*t) for x, y in zip(ImageColor.getrgb(a), ImageColor.getrgb(b)))


def dim(c, t=.46): return mix(c, INK, t)
def lit(c, t=.46): return mix(c, WHITE, t)


class Canvas:
    def __init__(self, size=(W, H)):
        self.im = Image.new('RGBA', size)
        self.d = ImageDraw.Draw(self.im)

    def p(self, c, *points, edge=None):
        self.d.polygon([round(x) for x in points], fill=c, outline=edge)

    def l(self, c, *points, w=1):
        self.d.line([round(x) for x in points], fill=c, width=w)

    def e(self, c, x, y, r, h=None, edge=None):
        if h is None: h = r
        self.d.ellipse((round(x-r), round(y-h), round(x+r), round(y+h)), fill=c, outline=edge)

    def gem(self, x, y, r, color):
        self.p(color, x-r,y, x,y-r*1.35, x+r,y, x,y+r*1.35, edge=INK)
        self.p(lit(color,.65), x-r+1,y, x,y-r*1.35+1, x,y+1)
        self.l(dim(color), x+r-1,y, x,y+r*1.35-1)

    def star(self, x, y, r, color):
        self.p(color, x-r,y, x-1,y-1, x,y-r-1, x+1,y-1, x+r,y, x+1,y+1, x,y+r+1, x-1,y+1)
        self.l(WHITE, x-1,y, x+1,y)

    def flower(self, x, y, r, color):
        for i in range(5):
            t = i*2*pi/5
            self.e(color, x+cos(t)*r*.66,y+sin(t)*r*.66,r*.54,edge=dim(color))
        self.e(LEMON, x,y,r*.38,edge=GOLD)


def mantle(a, coat, gem, badge):
    p,l = a.p,a.l
    p(dim(coat), -3,98, 3,83, 25,72, 25,60, 48,71, 71,60, 71,72, 93,83, 99,98, edge=INK)
    p(coat, 6,96, 15,82, 48,73, 81,82, 90,96)
    p(dim(coat,.73), 23,64, 48,75, 73,64, 62,96, 34,96, edge=INK)
    for s in (-1,1):
        x = lambda t: 48+s*t
        p(lit(coat,.25),x(1),88,x(26),62,x(23),80,x(8),97,x(0),97,edge=INK)
        l(LEMON,x(2),88,x(25),64,x(22),78)
        l(dim(coat),x(8),89,x(19),79,x(14),94,w=3)
        p(dim(coat,.2),x(21),84,x(32),75,x(43),78,x(49),91,x(40),87,x(28),90,edge=INK)
        l(GOLD,x(22),84,x(32),76,x(42),79,x(47),88,w=2)
        l(LEMON,x(26),82,x(32),76,x(40),78)
        if badge in ('wing','crown','frost','horn','sun','star'):
            p(lit(coat),x(28),84,x(41),76,x(46),69,x(42),84,x(34),87,edge=INK)
            l(WHITE,x(29),84,x(44),74)
        for i in range(3): a.e(GOLD,x(30+i*4),92-i,1)
    a.e(INK,48,86,9,8); a.e(GOLD,48,86,7); a.gem(48,86,5,gem)
    if badge in ('star','sun'): a.star(48,85,4,WHITE)
    if badge == 'lily': a.flower(48,86,6,lit(gem))


@lru_cache(None)
def portrait(name, facing='front', eyes=True, bust=True):
    hair,coat,gem,cut,badge,arm = MODELS[name]
    a = Canvas((97,97)); p,l,e = a.p,a.l,a.e
    long = cut in ('long','braid','mane')
    back, side = facing == 'back', facing == 'side'
    dx = 9 if side else 0
    # Hair mass behind the collar. All faces are drawn around x=48, including asymmetrical hats.
    if long:
        for s in (-1,1):
            x = lambda n: 48+n*s
            p(dim(hair),x(0),22,x(28),23,x(30),56,x(39),79,x(30),74,x(26),95,x(6),73,x(0),64,edge=INK)
            l(hair,x(27),46,x(29),63,x(35),75,x(29),71,x(27),82,w=3)
    if bust: mantle(a,coat,gem,badge)
    if cut == 'knot':
        e(dim(hair),43,13,16,12,INK); e(hair,40,11,11,8);l(GOLD,28,15,56,18,w=3)
    e(dim(hair),47,39,31,31,INK)
    e(hair,46,35,29,28)
    for s in (-1,1):
        x = lambda n: 48+s*n
        if cut in ('wind','mane','split'):
            for j in range(4):
                y = 22+j*10; tip = x(39-j%2*4 + (4 if cut=='mane' else 0))
                p(dim(hair,.13+j*.09),x(17),y-8,tip,y+5,x(30),y+6,x(34),y+15,x(16),y+9,edge=INK)
                l(lit(hair,.3),x(20),y-5,tip-s*3,y+3)
        if cut == 'curl':
            for j in range(4):
                xx,y=x(25+j%2*4),23+j*11
                e(dim(hair),xx,y,10,9,INK); e(hair,xx-1,y-2,8,6); l(lit(hair),xx-6,y,xx-4,y-5,xx,y-5,w=2)
        if not back:
            e(BLUSH,x(24)+dx//2,50,5,6,INK)
            a.gem(x(25)+dx//2,58,3,gem)
    if not back:
        cx = 48+dx
        p(BLUSH,cx-22,29,cx+21,30,cx+20,56,cx+14,65,cx+3,72,cx-3,72,cx-16,64,cx-23,54,edge=INK)
        p(SKIN,cx-20,39,cx+18,38,cx+19,54,cx+13,64,cx+2,70,cx-3,70,cx-15,62,cx-19,54)
        for s in (-1,1):
            if side and s==-1: continue
            x = cx+s*11-(4 if side else 0)
            l('#f6b1a0',x+s*6,57,x+s,57,w=2)
            if eyes:
                e(WHITE,x,50,7,5); e(INK,x,50,5,6);e(dim(gem),x,50,4,5);e(gem,x,52,4,3)
                e(INK,x,49,2,4);e(WHITE,x-2,47,1.6);l(WHITE,x+2,52,x+3,52)
                tilt = 3 if badge in ('horn','crystal','pirate','band','void') or name in ('scarlet','scarlet_blood','ari','jade') else 0
                l(INK,x-s*6,46+tilt,x+s*3,44,x+s*8,44,x+s*6,47,w=2)
                l(dim(hair,.6),x-s*5,42+tilt,x+s*5,39,w=2)
            else: l(INK,x-5,50,x,52,x+6,49,w=2)
        l(BLUSH,cx+1,56,cx+2,57); l(SHADE,cx-2,63,cx+3,63)
        if name in ('lilac','lucy','yuna','haru','littlestar','fiona','chess','iris','storyteller'):
            l(SHADE,cx-4,62,cx-1,64,cx+2,64,cx+4,62)
        if name in ('dio','feron','harold','rasion','fabian'):
            l(INK,cx-17,48,cx-13,50,cx-5,49,w=2);l(INK,cx+17,48,cx+13,50,cx+5,49,w=2)
            l(SHADE,cx-5,64,cx+2,63,cx+5,61)
        if name in ('register','fabian','harold'): l(SHADE,cx-13,53,cx-17,59)
        if badge=='beard':
            p(dim(hair),cx-19,55,cx-10,62,cx,59,cx+10,62,cx+19,55,cx+15,70,cx+3,81,cx-13,72,edge=INK)
            l(hair,cx-12,65,cx,61,cx+12,65,w=3); l(hair,cx-7,68,cx+2,77,cx+10,68,w=4)
        if badge == 'lens':
            for x in (cx-11,cx+11): e(None,x,51,9,9,dim(GOLD)); l(WHITE,x-6,48,x-4,46)
            l(GOLD,cx-2,50,cx+2,50)
        if badge == 'void':
            p(INK,22,42,74,42,67,62,48,74,28,60)
            for s in (-1,1): l(gem,48+s*17,47,48+s*6,51,w=3)
            a.gem(48,56,5,gem)
    # Layered tapered locks, with separate reflected and key lights.
    if back:
        e(hair,47,41,28,26)
        ends = [(18,53),(26,63),(34,66),(43,70),(56,68),(65,63),(77,57)]
    elif cut == 'wind': ends = [(11,40),(15,24),(24,51),(36,40),(42,47),(55,34),(71,51),(83,36)]
    elif cut in ('long','braid','curl'): ends = [(19,65),(25,49),(32,39),(40,42),(50,39),(58,42),(68,41),(75,65)]
    elif cut in ('mane','split'): ends = [(16,56),(23,43),(31,39),(39,37),(55,44),(63,40),(73,55),(80,50)]
    else: ends = [(19,49),(26,39),(34,33),(42,29),(54,31),(65,37),(75,49)]
    if side: ends = [(14,55),(23,60),(31,52),(38,59),(42,43),(54,37),(62,44),(79,36)]
    root = 57 if cut in ('wind','split') else 44
    for i,(x,y) in enumerate(ends):
        u = (x*2+root)//3; v=12+abs(48-u)//3
        if x<34 or x>65: v+=5
        c = dim(hair,.18) if i%3==0 else hair
        p(dim(hair,.52),root,10,u-9,v+5,x,y,u+9,v+12,root+2,12)
        p(c,root,10,u-8,v+5,x,y-3,u+7,v+9,root+1,11)
        l(lit(hair,.18),root,11,u-5,v+5,x,y-6)
        if y>30:
            t = (u+x)//2; k = (v*2+y)//3
            p(lit(hair,.38),t-5,k+1,t+2,k-2,t+4,k+1,t-1,k+1,t-4,k+4)
            l(lit(hair,.64),t-4,k+1,t-2,k)
    if cut == 'braid' and not back:
        for j in range(6): e(hair,23-j%2*3,58+j*6,5,5,dim(hair)); l(lit(hair),20,56+j*6,24,59+j*6)
        a.gem(20,92,5,gem)
    if cut == 'wind':
        p(hair,37,16,30,4,48,10,61,2,56,14,edge=INK);l(lit(hair,.36),35,8,47,13,56,7)
    if badge in ('crown','sun','frost'):
        metal = '#a5e9ff' if badge=='frost' else GOLD
        p(dim(metal),27,5,39,15,48,1,56,15,69,5,63,23,48,28,33,23,edge=INK)
        l(metal,29,10,39,18,48,5,57,18,67,10,62,22,48,26,34,22,29,10,w=3)
        l(WHITE,35,21,48,24,61,21);a.gem(48,18,6,gem)
    if badge in ('horn','void'):
        for s in (-1,1):
            x=lambda n: 48+n*s
            p(dim(coat),x(18),30,x(29),18,x(39),4,x(38),25,x(26),37,edge=INK)
            l(gem,x(37),10,x(35),22,x(26),32,w=2)
            l(GOLD,x(23),27,x(29),32,w=2)
    if badge in ('hat','pirate'):
        p(dim(coat,.55),6,19,24,22,34,6,63,6,72,22,91,19,78,35,17,35,edge=INK)
        if badge=='hat':p(INK,23,21,25,4,71,4,74,21,95,31,1,31)
        l(GOLD,13,23,20,32,76,32,84,23,w=2);l(lit(coat),29,18,33,8,57,8,w=2)
        a.gem(48,24,6,gem)
    if badge == 'goggles':
        l(dim(GOLD),19,23,77,23,w=6)
        for x in (36,60):
            e(GOLD,x,21,11,10,INK);e(dim(gem),x,21,8,7,INK);l(gem,x-4,25,x+4,17,w=3);l(WHITE,x,25,x+5,20)
    if badge == 'band':l(dim(coat),19,29,47,25,77,29,w=7);l(GOLD,19,31,47,27,77,31)
    if badge == 'palette':
        e(LEMON,73,30,13,10,INK);e(hair,78,35,5,4,INK)
        for x,y,c in [(65,30,'#e35b70'),(71,25,'#faa542'),(79,27,'#2098c0')]:e(c,x,y,3,edge=dim(c))
    if badge == 'flame':
        p('#fc6e34',19,38,10,31,13,20,18,26,23,8,28,27,33,23,30,37,edge=INK)
        p(LEMON,21,36,18,30,22,32,24,22,27,33,25,36)
    if badge == 'lilac':
        l(GOLD,20,31,22,48,25,56,w=2);e(gem,25,55,3,edge=INK)
        for x,y in [(14,30),(22,23),(28,31),(20,37)]:a.flower(x,y,6,'#d5adff')
    if badge in ('paper','leaf','wing','lily','eye','star','wave','crystal'):
        s = 1 if badge in ('lily','paper','star') else -1
        x = 48+25*s
        for j in range(3):
            c=lit(gem,.14+j*.27)
            p(c,x,34,x+s*(3+5*j),14+j*6,x+s*(7+5*j),22+j*6,x,37,edge=dim(coat))
        l(GOLD,x,34,x+s*4,50);e(LEMON,x+s*4,50,2)
        if badge=='lily':a.flower(x,33,8,WHITE);a.flower(x+s*7,41,4,lit(gem))
        elif badge=='star':a.star(x,33,7,GOLD)
        elif badge=='paper':p(LEMON,x-4,29,x+4,30,x+9,57,x,58,edge=INK);l('#b33536',x,34,x+4,50,w=2)
        else:a.gem(x,34,6,gem)
    return a.im


def weapon(a, kind, gem, x, y, angle, pulse):
    # Local coordinates along the blade, tip turns around the hand.
    u,v=cos(angle),sin(angle)
    def pt(d,n=0): return (x+d*u-n*v, y+d*v+n*u)
    def path(*pts): return [z for q in pts for z in pt(*q)]
    p,l,e=a.p,a.l,a.e
    l(INK,*pt(-7),*pt(13),w=5);l('#865251',*pt(-6),*pt(12),w=3)
    for d in (-5,-2,1,4):l(GOLD,*pt(d,-1),*pt(d,1))
    if kind=='chakram':
        for r,c in [(16,INK),(15,LEMON),(14,gem),(12,INK)]:e(None,*pt(15),r,edge=c)
        for i in (-1,1):a.gem(*pt(15,i*14),3,gem)
    elif kind=='dagger':
        p('#b2cfe8',*path((4,-3),(15,-3),(23,0),(15,3),(4,3)),edge=INK)
        l(WHITE,*pt(5),*pt(20));l(GOLD,*pt(4,-6),*pt(4,6),w=3);a.gem(*pt(4),3,gem)
    elif kind=='brush':
        l(INK,*pt(-9),*pt(22),w=5);l(GOLD,*pt(-8),*pt(21),w=2)
        p(WHITE,*path((19,-3),(26,-5),(34,1),(26,5),(19,3)),edge=INK)
        p(gem,*path((25,-4),(33,1),(26,4)));l(INK,*pt(19,-4),*pt(19,4),w=3)
    elif kind=='pistol':
        p(dim(GOLD),*path((-4,-5),(25,-5),(25,1),(8,1),(6,5),(-3,5)),edge=INK)
        l(LEMON,*pt(-4,-4),*pt(24,-4),w=2);l(INK,*pt(22,-6),*pt(22,2),w=3)
        a.gem(*pt(5,-1),4,gem);a.star(*pt(29,-2),4,'#fc6634')
    elif kind in ('trident','wand','rose','hammer','club'):
        l(INK,*pt(-12),*pt(26),w=4);l(GOLD,*pt(-12),*pt(27),w=2)
        if kind=='trident':
            for i in (-6,0,6):
                l(INK,*pt(19),*pt(22,i),*pt(32,i),w=4)
                l(gem,*pt(19),*pt(22,i),*pt(32,i),w=2)
                p(LEMON,*path((30,i-2),(35-abs(i)/2,i),(30,i+2)))
        elif kind in ('hammer','club'):
            p(dim(GOLD,.7),*path((17,-10),(30,-10),(30,11),(17,11)),edge=INK)
            for i in (-9,7):
                l(INK,*pt(16,i),*pt(31,i),w=6);l(GOLD,*pt(16,i),*pt(31,i),w=4)
                l(LEMON,*pt(17,i-1),*pt(30,i-1))
            a.gem(*pt(24),5,gem)
        elif kind=='rose':
            for s in (-1,1):p('#37aa8a',*path((19,0),(26,9*s),(21,8*s)),edge=INK)
            a.flower(*pt(27),7,'#fa3c63');a.flower(*pt(27),4,'#ad1848')
        else:
            e(INK,*pt(26),8);e(GOLD,*pt(26),7);e(dim(gem),*pt(26),6);a.gem(*pt(26),4,gem)
    elif kind=='bow':
        l(WHITE,*pt(2,-19),*pt(-5),*pt(2,19));l(INK,*pt(2,-19),*pt(10),*pt(2,19),w=4)
        l(GOLD,*pt(2,-19),*pt(10),*pt(2,19),w=2);l(gem,*pt(-6),*pt(25),w=2)
    elif kind in ('fan','book'):
        p(LEMON,*path((3,0),(15,-12),(21,0),(15,12)),edge=INK)
        for i in range(-9,10,3):l(dim(GOLD),*pt(2),*pt(19-abs(i)*.35,i))
        a.gem(*pt(13),4,gem)
    elif kind in ('fist','claw'):
        e(dim(gem),x,y,7,edge=INK);a.gem(x,y,5,gem)
        for i in (-4,0,4):p(LEMON,*path((4,i-2),(17 if kind=='claw' else 9,i),(4,i+2)),edge=INK)
    else:
        width = {'ice':5,'great':5,'shard':4,'darkblade':6}.get(kind,2)
        metal = '#483065' if kind in ('darkblade','shard') else '#92bbd9'
        p(metal,*path((5,-width),(26,-width),(35,0),(29,width),(5,width)),edge=INK)
        p(gem,*path((6,0),(32,0),(26,width-1),(6,width-1)))
        l(WHITE,*pt(7,1-width),*pt(26,1-width),*pt(32))
        l(INK,*pt(4,-7),*pt(4,7),w=4);l(GOLD,*pt(4,-7),*pt(4,7),w=2)
        a.gem(*pt(5),3,gem)
    if pulse>0:a.star(*pt(30),pulse,gem)


def person(name, row, k):
    hair,coat,gem,cut,badge,arm=MODELS[name]
    a=Canvas();p,l,e=a.p,a.l,a.e
    t=2*pi*k/FRAMES
    run=row in (1,8,10); back=row in (9,10); side=row in (7,8,11)
    attack=row in (2,3,4); hit=row==5; fall=row==6; dash=row==11
    # Frame 4: contact. An anticipation held by the AI never advances past frame 3.
    swing=[-2,-4,-5,-4,8,7,6,5,4,2,1,0][k] if attack else 0
    step=sin(t) if run else 0
    drift=sin(t+.5)
    drop=round(k*2.2) if fall else 0
    x=64+swing+(-round(8*sin(pi*k/12)) if hit else 0)+(6 if dash else 0)
    y=49+round(-abs(step)*4 if run else sin(t)*1.6)+drop+(7 if dash else 0)
    if attack: y += [0,1,3,4,0,-2,-1,0,2,1,1,0][k]
    if row==3:y-=round(6*sin(k*pi/12))
    if row==4:y+=round(3*cos(t))
    if dash:y+=round(3*sin(t))
    front=not (back or side)
    sil=dim(coat,.69); seam=lit(coat,.24)
    # Windward fabric, braid and pennant each peak on a different frame.
    tail=round(4*cos(t))-(11 if run or attack else 0)-(16 if dash else 0)
    if name in ('feron','desknis','scarlet_dark','snorikaking','rasion','scarlet_seal'):
        # Split mantles: obsidian blades, ragged shadow wings or a crown of glacial shards.
        for s in (-1,1):
            for j in range(4):
                tx=x+s*(36-j*4+round(3*drift));ty=y-25+j*16+round(4*cos(t+j))
                p(dim(coat,.28),x,y+9,tx,ty,tx-s*(8+j),ty+13,x+s*10,y+15,edge=INK)
                l(gem,tx-s,ty+2,tx-s*10,ty+10,x+s*12,y+8)
                l(seam,tx-s*3,ty+6,tx-s*9,ty+12)
    for s in (-1,1):
        u=x+s*8; v=x+s*17+tail
        p(dim(coat),u,y-6,u+4*s,y,v+s*3,y+26,v,y+23,x+tail//2,y+30,x,y+4,edge=INK)
        l(seam,u+3*s,y,v+s,y+23,x+tail//2,y+28)
        l(GOLD,v,y+23,x+tail//2,y+28)
        if cut in ('long','braid','mane'):
            p(dim(hair),u,y-19,u+s*5,y-14,v+s*2,y+19,u,y+8,edge=INK)
            l(hair,u+s*4,y-13,v,y+14,w=3);l(lit(hair),u+s*4,y-11,v,y+12)
    if name in ('haru','register','fabian','sion'):
        tip=x-24+tail
        p(dim(gem),x,y,x-14,y-1,tip,y+8+3*drift,tip+3,y,x-16,y-6,x,y-4,edge=INK)
        l(gem,x-6,y-4,x-15,y-5,tip+2,y+2*drift)
    for s in (-1,1):
        stride=round(s*step*11) if side else round(s*step*2)
        foot=64+s*(5 if not side else 2)+stride+(s*6 if attack or dash else 0)
        ground=86-round(max(0,-s*sin(t+.5))*8 if run else 0)
        if fall:foot+=s*k
        knee=(foot+x)//2+s*4+round(3*abs(step))
        l(INK,x+s*4,y+11,knee,y+21,foot,ground-4,w=10)
        l(sil,x+s*4,y+11,knee,y+21,foot,ground-4,w=7)
        l(dim(coat,.25),knee-2,y+20,foot-2,ground-5,w=2)
        toe=foot+(2 if side else s)
        e(INK,toe,ground-3,6,3);l('#564255',toe-4,ground-3,toe+3,ground-4,w=2)
        l(GOLD,foot-3,ground-9,foot+3,ground-10)
    robe=cut in ('long','braid') or arm in ('wand','rose')
    skirt=26 if robe else 16
    p(coat,x-12,y-4,x+12,y-4,x+9,y+10,x+14,y+skirt,x,y+skirt-2,x-14,y+skirt,x-9,y+10,edge=INK)
    p(sil,x+5,y-2,x+10,y-1,x+8,y+10,x+12,y+skirt-2,x,y+skirt-4)
    l(seam,x-10,y-2,x-7,y+9,x-10,y+skirt-3,w=2)
    l(GOLD,x-12,y+skirt-2,x,y+skirt-4,x+12,y+skirt-2)
    l(INK,x-9,y+10,x+9,y+11,w=5);l('#97563f',x-9,y+9,x+9,y+10,w=2)
    if robe:
        p(lit(coat,.25),x-8,y+12,x+8,y+12,x+16,y+skirt,x,y+skirt+2,x-16,y+skirt,edge=INK)
        for j in (-2,-1,1,2):p(dim(coat,.3),x+3*j,y+12,x+7*j,y+skirt,x+5*j,y+skirt)
        l(LEMON,x-14,y+skirt-2,x,y+skirt,x+14,y+skirt-2)
        a.gem(x,y+skirt-5,3,gem)
    elif arm in ('hammer','book','club'):
        p('#945332',x-7,y-2,x+5,y-2,x+9,y+15,x-9,y+15,edge=INK)
        l('#e09658',x-5,y+5,x+6,y+4,x+6,y+13,x-5,y+13,x-5,y+5)
    e(GOLD,x+1,y+10,2,2,INK)
    for s in (-1,1):
        sx=x+s*(10 if not side else 6)
        ex=sx+s*4+round(step*s*5);ey=y+6+round(drift*s)
        hx=sx+s*3+round(step*s*10);hy=y+12+round(s*cos(t))
        if attack and s==1:
            hx=x+[6,3,-2,0,19,18,17,15,14,13,12,12][k];hy=y+[6,1,-1,-4,3,4,6,7,9,10,10,11][k]
            if row==4:hy-=6
            ex=(sx+hx)//2;ey=hy+3
        if dash:hx-=14;hy-=6
        l(INK,sx,y,ex,ey,hx,hy,w=9);l(dim(coat,.18),sx,y,ex,ey,hx,hy,w=6)
        if robe:
            e(seam,sx,y,5,4,INK);l(LEMON,sx-3,y+1,sx+3,y+1)
        else:
            e(sil,sx,y,6,5,INK);l(GOLD,sx-5,y,sx,y-3,sx+5,y,w=2);l(LEMON,sx-4,y-1,sx,y-3)
        if s==1 and not back:
            ang=-1.25+.06*drift
            if arm in ('bow','fan','book','fist','claw','pistol','chakram'):ang=-.38+.08*drift
            elif arm in ('katana','shard','great','darkblade','ice','dagger'):ang=.47+.08*drift
            if attack:
                ang=[-1.7,-1.94,-2.12,-1.58,-.06,.14,.28,.5,.65,.72,.58,.47][k]
                if row==3:ang=[.52,.68,.85,.9,.22,-.22,-.74,-1.1,-1.28,-.9,-.1,.3][k]
                if row==4:ang=[-1.32,-1.48,-1.75,-1.46,-.84,-.62,-.53,-.45,-.55,-.7,-.91,-1.13][k]
            if dash:ang=-2.9+.15*drift
            if not (hit or fall):weapon(a,arm,gem,hx,hy,ang,5 if row in (3,4) and 3<=k<=7 else 0)
        if arm not in ('fist','claw') or s==-1:
            e(dim(coat),hx,hy,4,4,INK);l(GOLD,hx-3,hy-2,hx+3,hy-2);l(SKIN,hx-2,hy,hx+1,hy,w=2)
    if back:
        p(dim(coat,.18),x-11,y-4,x+11,y-4,x+17+tail,y+24,x+tail,y+30,x-17+tail,y+24,edge=INK)
        l(GOLD,x-15+tail,y+23,x+tail,y+28,x+15+tail,y+23)
        a.star(x+tail//2,y+11,6,gem)
        l(seam,x-6,y+7,x+round(6*sin(t)),y+20,x+tail,y+25)
        if arm=='katana':l(INK,x+14,y-7,x-14,y+26,w=5);l(GOLD,x+12,y-6,x-16,y+23)
    else:
        l(GOLD,x-8,y-3,x,y+6,x+8,y-3);a.gem(x,y+5,3,gem)
        if name=='haru':a.star(x,y+5,3,WHITE)
    direction='back' if back else 'side' if side or attack else 'front'
    head=portrait(name,direction,not (hit or fall or (row==0 and k==9)),False)
    head=head.resize((44,44),Image.Resampling.NEAREST)
    a.im.alpha_composite(head,(x-22+(3 if side else 0),y-35))
    if name in ('dio','feron','desknis','scarlet_dark','scarlet_seal','snorikaking','rasion','littlestar'):
        for i in range(3):
            tx=x-24+round(6*cos(t+i*2));ty=y-8+i*13+round(5*sin(t+i*2))
            if name=='littlestar':a.flower(tx,ty,4,'#e5325b')
            elif name=='scarlet_seal':a.star(tx,ty,5,LEMON)
            else:a.gem(tx,ty,3+i%2,gem)
    if row in (3,4) and 3<=k<10:
        for i in range(3):a.star(90+round(18*cos(t+i*1.3)),y+round(21*sin(t+i*1.3)),3,gem)
    return a.im


def creature(name,row,k):
    a=Canvas();p,l,e=a.p,a.l,a.e
    t=2*pi*k/FRAMES
    attack=row in (2,3,4)
    strike=[-2,-5,-7,-9,11,9,8,6,3,1,0,0][k] if attack else 0
    x=64+strike-(round(6*sin(t/2)) if row==5 else 0)
    y=52+round(3*sin(t))+(round(2*k) if row==6 else 0)
    if name=='harold': y-=4;x-=strike//2
    if row==1: y-=round(6*abs(sin(t))); x+=round(3*cos(t))
    if row==3: y-=round(10*sin(t/2))
    if row==4: x-=round(5*sin(t));y-=round(6*cos(t))
    radius=round(5+2*cos(t))+(3 if attack else 0)
    if name=='reversecore':
        for s in (-1,1):
            for b in (-1,1):
                u=x+s*(31+radius);v=y+b*14
                l(INK,x,y,u,v,w=10);l('#4ca7b9',x,y,u,v,w=6);l('#96fafa',x,y,u,v)
                p('#466078',u-s*6,v-13,u+s*10,v-5,u+s*10,v+5,u-s*6,v+13,edge=INK)
                l(GOLD,u-s*4,v-9,u+s*6,v-4,u+s*6,v+4,u-s*4,v+9,w=2)
                a.gem(u,v,4,'#ff4a63')
        for r,c in ((28,INK),(26,'#496684'),(23,'#182538'),(18,'#39dedc'),(16,INK)):
            e(c,x,y,r)
        for j in range(8):
            z=t+j*pi/4
            u,v=round(cos(z)*22),round(sin(z)*22)
            a.gem(x+u,y+v,3,LEMON if j%2 else '#42fff9')
        e('#bd164e',x,y,radius+3);e('#ff5464',x,y,radius);a.star(x,y,radius,WHITE)
    elif name=='harold':
        for s in (-1,1):
            for j in range(4):
                # Each tentacle follows its own curved wake, not a translated body frame.
                pts=[]
                for n in range(18):
                    u=n/17;wave=t+s+j*.9+u*5
                    pts.append((x+s*(8+u*(40-9*j)+sin(wave)*5), y+6+u*(8*j-4)+sin(wave)*9-strike*.6))
                for n in range(17):
                    r=12-n//2
                    for c,w in ((INK,r+2),('#25627c',r),('#42bbbd',max(1,r//3))):l(c,*pts[n],*pts[n+1],w=w)
                    if n%3==1:e('#df8e87',pts[n][0],pts[n][1]+r//3,1)
        e('#143255',x,y-5,26,24,INK);e('#325577',x-2,y-10,22,18)
        for s in (-1,1):
            p('#2295a4',x+s*25,y-5,x+s*19,y-21,x+s*6,y-25,x+s*13,y-17,x+s*12,y-6,edge=INK)
            l(INK,x+s*19,y-3,x+s*7,y+3,w=8);l('#ff8342',x+s*18,y-2,x+s*8,y+3,w=4)
            l(LEMON,x+s*14,y,x+s*9,y+3)
        a.gem(x,y-12,7,'#fe426e');p(GOLD,x-5,y+8,x,y+20,x+5,y+8,edge=INK)
    elif name=='thought':
        for j in range(9):
            u=x-round(20+14*sin(t+j));v=y+12+round(17*cos(t+j*.6))
            p('#643994',x+6,y+13,u-8,v,u+8,v+7,x,y+28,edge=INK)
            a.star(u-8,v,2,'#c551ff')
        e('#472366',x,y+12,23,21,INK);e(INK,x+3,y+12,16,14)
        for s in (-1,1):
            p('#7937bb',x+s*9,y+4,x+s*(20+radius),y-22,x+s*19,y+12,edge=INK)
            l('#ee69ff',x+2+s*12,y+9,x+2+s*4,y+14,w=4)
        a.gem(x+2,y,4,'#ad49ed')
    else: # training rat
        y+=11
        l(INK,x-13,y+13,x-29,y+19,x-42,y+radius,x-32,y-3,w=5)
        l('#e99d9a',x-13,y+13,x-29,y+19,x-42,y+radius,x-32,y-3,w=3)
        for s in (-1,1):e('#d19198',x+s*(8+radius),y+19+round(2*s*sin(t)),6,3,INK)
        e('#806b93',x-5,y+6,21,14,INK);e('#a18caa',x+8,y,14,14,INK)
        e('#ce839d',x,y-10,9,9,INK);e('#fcbcaf',x,y-10,5)
        p('#e9c9ce',x+11,y-9,x+31,y+5,x+4,y+10,edge=INK)
        e('#ed6974',x+30,y+4,3,edge=INK);e(INK,x+13,y-3,3);e(WHITE,x+14,y-4,1)
        l(WHITE,x+18,y+6,x+34,y+10);l(WHITE,x+18,y+6,x+32,y+13)
    if row in (3,4):
        for j in range(4):
            z=t+j*pi/2
            a.star(x+33*cos(z),y+19*sin(z),3,'#44ffd2' if row==3 else '#ef88ff')
    return a.im


BOSSES = 'dio harold verodin rasion feron scarlet_blood scarlet_dark scarlet_seal desknis littlestar jade reversecore fabian snorikaking'.split()
MOBILE = 'haru lilac vellica scarlet union_guide lucy fiona harold riel navigator arin yuna seren sion luna kai'.split()
MONSTERS = 'rat thought deckhand dokkaebi'.split()


def draw(name,row,k,boss):
    if name in ('rat','thought','reversecore') or (boss and name=='harold'):
        im=creature(name,row,k)
    elif name=='verodin':
        im=Image.new('RGBA',(W,H))
        for x,y,actor,frame in [(2,5,'veronica',(k+3)%12 if row<2 else k),(31,15,'dean',k)]:
            layer=person(actor,row,frame).resize((96,78),0)
            im.alpha_composite(layer,(x,y))
    else: im=person(name,row,k)
    if row==6:
        h=round(96-k*4.5)
        small=im.resize((W,h),0);im=Image.new('RGBA',(W,H));im.alpha_composite(small,(0,round((H-h)*.9)))
    return im


def neocity():
    """A framed memory, looking back at the city rather than beyond the last chapter."""
    a=Canvas((468,74));rng=Random(19)
    for y in range(74):
        a.l(mix('#202056','#ffa9a1',(y/74)**1.6),0,y,467,y)
    for _ in range(110):
        x,y=rng.randrange(468),rng.randrange(42)
        if rng.randrange(12)==0:a.star(x,y,2,LEMON)
        else:a.d.point((x,y),'#eadcff')
    a.e('#fff0ca',298,27,19);a.e('#ffddaa',298,27,16)
    a.l('#ffc7b1',264,34,316,34);a.l('#ffbea7',286,39,340,39,w=2)
    for side in (0,1):
        for x in range(0,468,13):
            h=round(15+abs(x-240)*.08)+rng.randrange(-10,16)
            roof=63-h+side*10;wide=rng.randrange(9,22)
            c=['#625080','#2c285a'][side]
            a.d.rectangle((x,roof,x+wide,67),c)
            if rng.randrange(3)==0:
                a.l(c,x+4,roof,x+4,roof-9);a.e('#ffd58c',x+4,roof-9,1)
            a.l(lit(c,.21),x,roof,x+wide,roof)
            for j in range(x+2,x+wide-1,4):
                for y in range(roof+3,64,5):
                    if rng.randrange(3)==0:a.l(rng.choice(['#9ecdf5','#ffdb9e','#f39a96']),j,y,j+1,y)
    for x,y in ((81,17),(375,11)):
        a.p('#1c1b46',x-11,61,x-5,y+10,x,y,x+5,y+10,x+12,61)
        a.l('#8fe6ff',x,y-8,x,y+28);a.star(x,y-7,3,WHITE)
        for n in range(3):a.l(GOLD,x-6,y+10+n*3,x+6,y+10+n*3)
    a.l('#201939',0,66,467,66,w=14);a.l(GOLD,0,58,467,58)
    for x in range(0,468,18):a.l(INK,x,61,x,50,w=3)
    a.l(INK,0,49,467,49,w=2);a.l('#fab778',0,48,467,48)
    for i,name in enumerate(('ari','riel','haru','rian','lucy')):
        a.im.alpha_composite(person(name,9,i+2).resize((90,66),0),(125+i*32,7))
    a.im.save(OUT/'neocity-memory.png')


def generate():
    OUT.mkdir(exist_ok=True)
    neocity()
    for name in MODELS:
        portrait(name).save(ART/'portraits'/f'{name}.png')
    for name in ('haru','dio'):
        portrait(name).resize((192,192),0).save(ART/'sprites'/f'{name}-portrait.png')
    core=creature('reversecore',0,0).crop((11,0,118,92))
    core.save(ART/'portraits/aicore.png')
    for boss, names in [(False,list(MODELS)+['rat','thought']),(True,BOSSES)]:
        for name in names:
            if not boss and name.startswith('scarlet_'):continue
            rows=7 if boss or name in MONSTERS else 12 if name in MOBILE else 1
            sheet=Image.new('RGBA',(W*FRAMES,H*rows))
            for row in range(rows):
                frames=[draw(name,row,k,boss) for k in range(FRAMES)]
                for k,frame in enumerate(frames):
                    x,y,r,b=frame.getbbox()
                    if row!=6 and (x==0 or y==0 or r==W or b==H):
                        raise ValueError((name,row,k,x,y,r,b))
                    sheet.paste(frame,(k*W,row*H))
                if len({f.tobytes() for f in frames})!=FRAMES:
                    raise ValueError(('Repeated motion',name,row))
            sheet.save(OUT/(('boss-' if boss else '')+name+'.png'))


if __name__=='__main__':generate()
