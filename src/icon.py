from PIL import Image, ImageDraw, ImageFilter
S=1024
def rr(size,box,r,fill):
    m=Image.new('L',size,0);ImageDraw.Draw(m).rounded_rectangle(box,r,fill=255);return m
def grad(size,c1,c2,vertical=True):
    w,h=size;g=Image.new('RGBA',size)
    d=ImageDraw.Draw(g)
    n=h if vertical else w
    for i in range(n):
        t=i/(n-1);c=tuple(int(c1[k]+(c2[k]-c1[k])*t) for k in range(4))
        if vertical: d.line([(0,i),(w,i)],fill=c)
        else: d.line([(i,0),(i,h)],fill=c)
    return g
img=Image.new('RGBA',(S,S),(0,0,0,0))
pad=40
# drop shadow
sh=Image.new('RGBA',(S,S),(0,0,0,0));sm=rr((S,S),(pad,pad+18,S-pad,S-pad+18),210,None)
sh.putalpha(sm.point(lambda v:int(v*.45)));sh=sh.filter(ImageFilter.GaussianBlur(22))
img.alpha_composite(sh)
# body
body=grad((S,S),(38,44,78,255),(12,14,26,255))
mask=rr((S,S),(pad,pad,S-pad,S-pad),210,None)
img.paste(body,(0,0),mask)
# rim highlight
rim=Image.new('RGBA',(S,S),(0,0,0,0));ImageDraw.Draw(rim).rounded_rectangle((pad+3,pad+3,S-pad-3,S-pad-3),207,outline=(255,255,255,40),width=6)
img.alpha_composite(rim)
# tiles
cols=[((96,170,255),(37,99,235)),((255,138,101),(234,72,72)),((52,224,150),(16,163,110)),((255,205,80),(245,150,20))]
ts=300;gap=56;ox=(S-2*ts-gap)//2;oy=ox
for i,(a,b) in enumerate(cols):
    x=ox+(i%2)*(ts+gap);y=oy+(i//2)*(ts+gap)
    # glow
    gl=Image.new('RGBA',(S,S),(0,0,0,0));ImageDraw.Draw(gl).rounded_rectangle((x,y+14,x+ts,y+ts+14),78,fill=b+(150,))
    img.alpha_composite(gl.filter(ImageFilter.GaussianBlur(26)))
    t=grad((ts,ts),a+(255,),b+(255,))
    tm=rr((ts,ts),(0,0,ts-1,ts-1),78,None)
    img.paste(t,(x,y),tm)
    # gloss
    gs=Image.new('RGBA',(ts,ts),(0,0,0,0));ImageDraw.Draw(gs).rounded_rectangle((10,8,ts-10,ts*0.48),68,fill=(255,255,255,46))
    gm=Image.new('L',(ts,ts),0);gm.paste(gs.getchannel('A'),(0,0),tm)
    gs.putalpha(gm);img.alpha_composite(gs,(x,y))
img.save('/root/ld/art/icon-1024.png')
sizes=[256,128,64,48,40,32,24,20,16]
ims=[img.resize((s,s),Image.LANCZOS) for s in sizes]
ims[0].save('/root/ld/art/LaunchDock.ico',sizes=[(s,s) for s in sizes],append_images=ims[1:])
img.resize((512,512),Image.LANCZOS).save('/root/ld/art/icon-512.png')
# preview sheet of small sizes on dark & light
sheet=Image.new('RGBA',(760,300),(32,34,40,255));d=ImageDraw.Draw(sheet)
sheet.paste((235,236,240,255),(0,150,760,300))
x=20
for s in [256,64,48,32,24,16]:
    im=img.resize((s,s),Image.LANCZOS)
    for yb in (0,150):
        sheet.alpha_composite(im if s<=128 else im.resize((128,128),Image.LANCZOS),(x,yb+(150-min(s,128))//2))
    x+=min(s,128)+40
sheet.save('/root/ld/art/icon-sizes.png')
