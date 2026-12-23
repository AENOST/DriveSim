# Builds the pictures the Unity houses are covered with (SwedishHouse.cs). Run it only to change them:
#   python3 scripts/unity/house_textures.py <folder with the Poly Haven 1k files> <output folder>
# Sources, all CC0: roof_09, red_brick, granite_wall and painted_plaster_wall (diff as NAME.jpg, nor_gl as NAME_n.jpg)
# from polyhaven.com. Everything else (panel, sheet metal, hedge, windows, shops, signs) is drawn here.
# Needs numpy, Pillow and the DejaVu fonts. The shop names are made up of plain trade words, no real businesses.
import numpy as np, sys
from PIL import Image, ImageDraw, ImageFont, ImageFilter
src,out=sys.argv[1],sys.argv[2]; S=1024; rng=np.random.default_rng(7)
def load(n): return np.asarray(Image.open(f'{src}/{n}.jpg').convert('RGB').resize((S,S)),np.float32)/255
def save(a,n,q=88): Image.fromarray((np.clip(a,0,1)*255).astype('uint8')).save(f'{out}/{n}.jpg',quality=q)
def blur(a,r):
    f=np.fft.fft2(a); y=np.fft.fftfreq(S)[:,None]; x=np.fft.fftfreq(S)[None]
    return np.real(np.fft.ifft2(f*np.exp(-2*(np.pi*r)**2*(x*x+y*y))))
def neutral(a,mean,contrast,keep):   # even out big patches, keep the grain, keep some of the hue variation
    l=a.mean(2); l=l-blur(l,90)+l.mean(); l=(l/l.mean()-1)*contrast+1
    hue=a/np.maximum(a.mean(2,keepdims=True),.05); hue=hue/hue.mean((0,1))
    return l[...,None]*mean*(1+(hue-1)*keep)
def nmap(h,k):
    dx=(np.roll(h,-1,1)-np.roll(h,1,1))*k; dy=(np.roll(h,1,0)-np.roll(h,-1,0))*k
    n=np.dstack([-dx,-dy,np.ones_like(h)]); n/=np.linalg.norm(n,axis=2,keepdims=True); return n*.5+.5
def noise(sx,sy): 
    a=rng.standard_normal((S,S)); f=np.fft.fft2(a); y=np.fft.fftfreq(S)[:,None]; x=np.fft.fftfreq(S)[None]
    a=np.real(np.fft.ifft2(f*np.exp(-2*np.pi**2*((sx*x)**2+(sy*y)**2)))); return a/a.std()
# roof tiles, brick, stone, plaster from Poly Haven
save(neutral(load('roof_09'),.80,1.0,.5),'tile'); save(load('roof_09_n'),'tile_n',90)
save(neutral(load('red_brick'),1,1,0)*np.array([.80,.60,.53])*.92*(1+(load('red_brick')/load('red_brick').mean((0,1))-1)*.35),'brick'); save(load('red_brick_n'),'brick_n',90)
save(neutral(load('granite_wall'),.86,.75,.12),'stone'); save(load('granite_wall_n'),'stone_n',90)
save(neutral(load('painted_plaster_wall'),.95,1.3,.3),'plaster'); save(load('painted_plaster_wall_n'),'plaster_n',90)
# how rough: the maps' own variation round half grey, which means "as the material says" (NAME_rough.jpg from Poly Haven, 512 px)
for n,o in(('red_brick','brick'),('granite_wall','stone'),('painted_plaster_wall','plaster'),('roof_09','tile')):
    r=np.asarray(Image.open(f'{src}/{n}_rough.jpg').convert('L').resize((512,512),Image.LANCZOS)).astype(np.float32)/255; save((r-r.mean())*min(2.,.13/max(r.std(),.01))+.5,o+'_r',80)
# lockpanel: 10 boards of 20 cm on 2 m, a batten over every joint
x=(np.arange(S)+.5)/S*10; fx=x%1; bi=np.floor(x).astype(int)
bat=np.clip((.5-np.abs(fx-.5))*-1+.16,-1,1)                       # >0 inside the batten (joint at 0/1)
prof=np.where(bat>0,np.minimum(bat/.03,1),0.)
H=np.tile(prof,(S,1)); grain=noise(1.2,60)*.5+noise(2.5,140)*.5
tone=1+np.take(rng.uniform(-.03,.03,10),bi)[None]+grain*.022+noise(60,120)*.018
dist=np.maximum(0,(.5-np.abs(fx-.5))-.16); shade=1-.42*np.exp(-dist/.018)*(prof==0)   # shadow line beside the batten
save((tone*shade*.93)[...,None]*np.ones(3),'panel'); save(nmap(blur(H,1.2)*7+grain*.10,1.),'panel_n',90)
# standing-seam sheet metal: 4 sheets of 60 cm on 2.4 m
x=(np.arange(S)+.5)/S*4; fx=np.abs(x%1-.5); seam=np.clip((fx-.475)/.012,0,1); H=np.tile(seam,(S,1))
y=(np.arange(S)+.5)/S*2; cross=np.exp(-((np.abs(y%1-.5)-.5)/.006)**2)[:,None]
tone=.9+noise(40,120)*.03+noise(3,3)*.008; tone=tone*(1-.35*np.tile(np.exp(-np.abs(fx-.465)/.008),(S,1)))*(1-.18*cross)
save(tone[...,None]*np.ones(3),'metal'); save(nmap(blur(H,1.5)*8,1.),'metal_n',90)
# hedge
h=noise(5,5)*.6+noise(11,11)*.5; l=np.clip(.62+h*.2+noise(1.5,1.5)*.08,.12,1.1); save(np.dstack([l*.95,l,l*.85]),'hedge'); save(nmap(h*1.6,1.),'hedge_n',90)
save(np.dstack([np.full((S//64,)*2,.5)]*2+[np.ones((S//64,)*2)]),'flat_n',95)

F='/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf'
def lerp(a,b,t): return tuple(int(a[i]+(b[i]-a[i])*t) for i in range(3))
# windows: top half (v>=.5) what is behind the glass, bottom half the same with frame and casing painted for far away
def room(i,W=512,Hh=512):
    r=np.random.default_rng(40+i); im=Image.new('RGB',(W,Hh)); d=ImageDraw.Draw(im)
    a,b=((58,68,78),(26,29,33)) if i%4!=1 else ((104,88,66),(48,40,33))
    for y in range(Hh): d.line([(0,y),(W,y)],fill=lerp(a,b,y/Hh))
    d.rectangle([W*.55,Hh*.25,W*.8,Hh*.55],fill=lerp(a,(150,130,100),.25))     # a picture on the far wall
    im=im.filter(ImageFilter.GaussianBlur(14)); d=ImageDraw.Draw(im,'RGBA')
    if i in(0,1,3,4,6):                                                      # curtains
        w=W*(.16+.07*r.random()); c=[(236,232,222),(226,214,190),0,(196,206,214),(240,238,232),0,(214,186,160),0][i]
        for s in(0,1):
            for k in range(int(w)):
                sh=.80+.20*np.sin(k/w*np.pi*7+i); x0=k if s==0 else W-1-k; dr=(k/w)**2*30
                d.line([(x0,0),(x0,Hh-dr)],fill=tuple(int(v*sh) for v in c)+(255,))
    if i in(2,5): d.rectangle([0,0,W,Hh*(.30 if i==2 else .45)],fill=(222,218,206,255)); d.rectangle([0,Hh*(.30 if i==2 else .45)-6,W,Hh*(.30 if i==2 else .45)],fill=(170,166,156,255))
    if i in(0,3,5,7):                                                        # pot plants on the sill
        for px in ([.35,.68] if i!=3 else [.5]):
            cx=W*px; d.polygon([(cx-34,Hh-70),(cx+34,Hh-70),(cx+25,Hh),(cx-25,Hh)],fill=[(176,96,66,255),(232,228,220,255)][i%2])
            for _ in range(46):
                an=r.uniform(-2.6,-.5); L=r.uniform(40,120); ex,ey=cx+np.cos(an)*L*.7,Hh-70+np.sin(an)*L; g=int(r.uniform(70,130))
                d.ellipse([ex-15,ey-10,ex+15,ey+10],fill=(int(g*.55),g,int(g*.5),255))
            if i!=7:
                for _ in range(9): ex,ey=cx+r.uniform(-50,50),Hh-70-r.uniform(50,120); d.ellipse([ex-9,ey-9,ex+9,ey+9],fill=(214,84,92,255))
    if i in(1,6):                                                            # the lamp every Swedish window has
        cx=W*.5; d.line([(cx,0),(cx,Hh*.42)],fill=(40,40,40,255),width=5); d.pieslice([cx-70,Hh*.36,cx+70,Hh*.36+130],180,360,fill=(248,226,170,255))
    ov=Image.new('RGBA',(W,Hh)); o=ImageDraw.Draw(ov)                      # sky in the glass
    for y in range(Hh): o.line([(0,y),(W,y)],fill=(176,200,222,int(95*(1-y/Hh)**1.5)))
    return Image.alpha_composite(im.convert('RGBA'),ov).convert('RGB')
at=Image.new('RGB',(1024,1024))
for i in range(8):
    im=room(i); x,row=i%4*256,i//4
    at.paste(im.resize((256,256),Image.LANCZOS),(x,256-256*row))             # v .5-.75 = row 0, .75-1 = row 1
    f=Image.new('RGB',(512,512),(236,234,226)); f.paste(im.resize((400,400)),(56,56)); d=ImageDraw.Draw(f)
    for r in([56,56,456,84],[56,428,456,456],[56,56,82,456],[430,56,456,456],[244,56,268,456],[56,176,456,196]): d.rectangle(r,fill=(238,236,229))
    d.rectangle([0,0,511,511],outline=(196,193,184),width=5); d.rectangle([52,52,460,460],outline=(120,118,112),width=4)
    at.paste(f.resize((256,256),Image.LANCZOS),(x,1024-256*(row+1)))         # v 0-.25 = row 0
at.save(f'{out}/window.jpg',quality=90)
# shops: top half four window displays, bottom half eight signs
sh=Image.new('RGB',(1024,1024))
for i in range(4):
    r=np.random.default_rng(90+i); W,Hh=1024,512; im=Image.new('RGB',(W,Hh)); d=ImageDraw.Draw(im)
    a,b=[((214,184,138),(120,92,64)),((206,210,206),(110,116,118)),((196,170,140),(86,66,52)),((214,206,190),(120,112,102))][i]
    for y in range(Hh): d.line([(0,y),(W,y)],fill=lerp(a,b,y/Hh))
    pal=[[(190,130,70),(214,166,96),(160,96,50),(236,214,170)],[(80,130,150),(220,220,214),(200,90,80),(236,200,90)],[(150,50,50),(50,80,110),(60,100,70),(214,190,130)],[(200,120,130),(90,130,90),(230,220,210),(120,90,150)]][i]
    for sy in((.30,.52,.74) if i<2 else (.40,)):                                                  # shelves
        y=Hh*sy; x=20
        while x<W-40:
            w=r.integers(14,54); h=r.integers(34,92); d.rectangle([x,y-h,x+w,y],fill=lerp(pal[r.integers(4)],(40,34,30),r.uniform(.1,.45))); x+=w+r.integers(3,16)
        d.rectangle([0,y,W,y+9],fill=(74,56,42))
    if i>=2:                                                                 # a counter and tables, or a room with plants
        d.rectangle([0,Hh*.40,W,Hh*.43],fill=(70,56,44)); d.rectangle([W*.1,Hh*.62,W*.55,Hh*.92],fill=(84,64,50)); d.rectangle([W*.1,Hh*.60,W*.55,Hh*.63],fill=(206,196,180))
        for k in range(3): cx=W*(.66+.13*k); d.rectangle([cx-52,Hh*.68,cx+52,Hh*.70],fill=(150,112,76)); d.rectangle([cx-4,Hh*.70,cx+4,Hh*.95],fill=(48,44,42))
    im=im.filter(ImageFilter.GaussianBlur(5)); d=ImageDraw.Draw(im)
    for k in range(5):                                                       # lamps, then the display on the sill, sharper
        cx=W*(k+.5)/5; d.ellipse([cx-34,30,cx+34,76],fill=(255,240,200))
    im=im.filter(ImageFilter.GaussianBlur(3)); d=ImageDraw.Draw(im); d.rectangle([0,Hh-46,W,Hh],fill=(92,72,54)); x=30
    while x<W-70:
        w,h=r.integers(30,90),r.integers(40,130); c=pal[r.integers(4)]
        (d.ellipse if r.random()<.5 else d.rectangle)([x,Hh-46-h,x+w,Hh-46],fill=c); d.rectangle([x,Hh-52,x+w,Hh-46],fill=lerp(c,(20,20,20),.5)); x+=w+r.integers(14,60)
    ov=Image.new('RGBA',(W,Hh)); o=ImageDraw.Draw(ov); o.polygon([(120,0),(420,0),(180,Hh),(-120,Hh)],fill=(220,232,240,34)); o.polygon([(640,0),(760,0),(520,Hh),(400,Hh)],fill=(220,232,240,26))
    im=Image.alpha_composite(im.convert('RGBA'),ov).convert('RGB'); sh.paste(im.resize((512,256),Image.LANCZOS),(i%2*512,256-256*(i//2)))
names=[('BAGERI',(112,42,34),(246,226,180)),('KAFÉ',(38,66,56),(240,230,206)),('BOKHANDEL',(36,52,84),(236,232,220)),('BLOMMOR',(70,104,70),(248,244,232)),('FRISÖR',(40,42,46),(236,236,232)),('LIVSMEDEL',(170,44,40),(255,250,240)),('OPTIKER',(232,228,218),(36,60,96)),('KONDITORI',(226,206,170),(96,46,34))]
for i,(t,bg,fg) in enumerate(names):
    im=Image.new('RGB',(1024,128),bg); d=ImageDraw.Draw(im); f=ImageFont.truetype(F,78); d.rectangle([5,5,1018,122],outline=lerp(bg,fg,.55),width=4)
    w=sum(d.textlength(c,font=f)+12 for c in t)-12; x=(1024-w)/2
    for c in t: d.text((x,64),c,font=f,fill=fg,anchor='lm'); x+=d.textlength(c,font=f)+12
    sh.paste(im.resize((512,128//2),Image.LANCZOS).resize((512,128),Image.LANCZOS),(i%2*512,1024-128*(i//2+1)))
sh.save(f'{out}/shop.jpg',quality=90)
