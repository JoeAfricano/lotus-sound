import math, resvg_py
OUT='/home/user/logo3/out'
CX=256
def lens(L,w):
    r=(L*L/4+w*w)/(2*w)
    return f'M0 0 A{r:.2f} {r:.2f} 0 0 1 0 {-L} A{r:.2f} {r:.2f} 0 0 1 0 0Z'
def petal_d(L,w):
    # organic lotus petal: wider in upper half, sharp tip, built from cubic beziers
    return (f'M0 0 C {-w*1.05:.1f} {-L*0.18:.1f}, {-w*1.15:.1f} {-L*0.62:.1f}, 0 {-L} '
            f'C {w*1.15:.1f} {-L*0.62:.1f}, {w*1.05:.1f} {-L*0.18:.1f}, 0 0Z')
def squircle(cx=256,cy=256,a=236,n=5,steps=240):
    pts=[]
    for i in range(steps):
        t=2*math.pi*i/steps; c,s=math.cos(t),math.sin(t)
        pts.append(f'{cx+a*math.copysign(abs(c)**(2/n),c):.2f} {cy+a*math.copysign(abs(s)**(2/n),s):.2f}')
    return 'M'+' L'.join(pts)+'Z'

P=dict(
 BASE=372, G=12,
 BAND_R=162, BAND_W=30, BAND_CY=272,
 CUP_W=70, CUP_H=136, CUP_X=70,
 C=(232,54), S=(186,46,32), O=(106,36,62),
)
GAPC='#1B0E16'
def build(p=P, mono=None):
    B=p['BASE']; G=p['G']
    defs=f'''<defs>
<linearGradient id="hs" gradientUnits="userSpaceOnUse" x1="0" y1="100" x2="0" y2="{B}">
 <stop offset="0" stop-color="#FBDCCB"/><stop offset="1" stop-color="#D8987F"/></linearGradient>
<linearGradient id="lc" x1="0" y1="0" x2="0" y2="1">
 <stop offset="0" stop-color="#FF9CC6"/><stop offset=".55" stop-color="#E8478F"/><stop offset="1" stop-color="#B0175E"/></linearGradient>
<linearGradient id="ls" x1="0" y1="0" x2="0" y2="1">
 <stop offset="0" stop-color="#F0609E"/><stop offset="1" stop-color="#9A1452"/></linearGradient>
<linearGradient id="lo" x1="0" y1="0" x2="0" y2="1">
 <stop offset="0" stop-color="#C92A73"/><stop offset="1" stop-color="#6E0D3A"/></linearGradient>
<radialGradient id="bg" cx=".5" cy=".42" r=".7"><stop offset="0" stop-color="#2A1220"/><stop offset="1" stop-color="#110B0F"/></radialGradient>
</defs>'''
    def fill(k): return mono or f'url(#{k})'
    def pet(L,w,a,k,extra=''):
        d=petal_d(L,w); t=f'translate({CX} {B}) rotate({a})'
        return f'<path d="{d}" transform="{t}" fill="{fill(k)}" {extra}/>'
    def pet_mask(L,w,a):
        return f'<path d="{petal_d(L,w)}" transform="translate({CX} {B}) rotate({a})" fill="#000" stroke="#000" stroke-width="{2*G}" stroke-linejoin="round"/>'
    Lc,wc=p['C']; Ls,ws,as_=p['S']; Lo,wo,ao=p['O']
    masks=f'''<mask id="mO" maskUnits="userSpaceOnUse" x="0" y="0" width="512" height="512"><rect width="512" height="512" fill="#fff"/>{pet_mask(Ls,ws,-as_)}{pet_mask(Ls,ws,as_)}{pet_mask(Lc,wc,0)}</mask>
<mask id="mS" maskUnits="userSpaceOnUse" x="0" y="0" width="512" height="512"><rect width="512" height="512" fill="#fff"/>{pet_mask(Lc,wc,0)}</mask>
<mask id="mH" maskUnits="userSpaceOnUse" x="0" y="0" width="512" height="512"><rect width="512" height="512" fill="#fff"/>{pet_mask(Lc,wc,0)}{pet_mask(Ls,ws,-as_)}{pet_mask(Ls,ws,as_)}{pet_mask(Lo,wo,-ao)}{pet_mask(Lo,wo,ao)}</mask>'''
    g=[]
    # headset
    R=p['BAND_R']; cy=p['BAND_CY']; bw=p['BAND_W']
    cw,ch,cx0=p['CUP_W'],p['CUP_H'],p['CUP_X']
    hs=[f'<path d="M{CX-R} {cy+30} V{cy} A{R} {R} 0 0 1 {CX+R} {cy} V{cy+30}" fill="none" stroke="{fill("hs")}" stroke-width="{bw}" stroke-linecap="butt"/>']
    sw=48; cu=20; gp=8
    for side in (0,1):
        if side==0: xs=cx0; xc=cx0+sw+gp
        else: xs=512-cx0-sw; xc=512-cx0-sw-gp-cu
        hs.append(f'<rect x="{xs}" y="{B-ch}" width="{sw}" height="{ch}" rx="{sw/2:.1f}" fill="{fill("hs")}"/>')
        hs.append(f'<rect x="{xc}" y="{B-ch+14}" width="{cu}" height="{ch-28}" rx="{cu/2:.1f}" fill="{fill("hs")}"/>')
    g.append(f'<g mask="url(#mH)">{"".join(hs)}</g>')
    g.append(f'<g mask="url(#mO)">{pet(Lo,wo,-ao,"lo")}{pet(Lo,wo,ao,"lo")}</g>')
    g.append(f'<g mask="url(#mS)">{pet(Ls,ws,-as_,"ls")}{pet(Ls,ws,as_,"ls")}</g>')
    g.append(pet(Lc,wc,0,'lc'))
    return defs+masks+''.join(g)

def svg(inner,tile=False,w=512,h=512,vb='0 0 512 512',shift=0):
    t=f'<path d="{squircle()}" fill="url(#bg)"/>' if tile else ''
    return f'<svg xmlns="http://www.w3.org/2000/svg" width="{w}" height="{h}" viewBox="{vb}">{t}<g transform="translate(0 {shift})">{inner}</g></svg>'
def save(n,s,w=None,h=None):
    open(f'{OUT}/{n}.svg','w').write(s); open(f'{OUT}/{n}.png','wb').write(bytes(resvg_py.svg_to_bytes(svg_string=s,width=w,height=h)))
if __name__=='__main__':
    m=build()
    # tile needs bg gradient defined: it's in build defs, place tile after defs
    save('icone', svg(m,tile=True,shift=22))
    save('logo', svg(m,shift=22))
    save('logo-mono-branco', svg(build(mono='#F2ECEF'),shift=22))
    # lockup: mark scaled, text with Inter Display
    sc=0.62; tx=20; ty=-8
    base=198
    for nm,bgr in (('horizontal','<rect width="1240" height="300" fill="#0B0A0C"/>'),('horizontal-transparente','')):
        body=f'{bgr}<g transform="translate({tx} {ty}) scale({sc})"><g transform="translate(0 22)">{m}</g></g><text x="346" y="{base:.1f}" font-family="Inter Display" font-size="132" letter-spacing="-4"><tspan font-weight="600" fill="#F2ECEF">Lotus</tspan><tspan font-weight="400" fill="#F2A7BE" dx="26">Sound</tspan></text>'
        save(nm, f'<svg xmlns="http://www.w3.org/2000/svg" width="1240" height="300" viewBox="0 0 1240 300">{body}</svg>')
