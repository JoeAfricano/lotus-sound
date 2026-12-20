import re, math, resvg_py
SRC=open('/mnt/user-data/uploads/Lotus/docs/brand/lotus-mark.svg').read()
OUT='/home/user/logo4/out'
defs=re.search(r'<defs>(.*?)</defs>',SRC,re.S).group(1)
body=SRC[SRC.index('</defs>')+7:SRC.rindex('</svg>')]
body=re.sub(r'<!--.*?-->','',body,flags=re.S)
# drop original sparks (we place our own) and keep ground
body=re.sub(r'<path fill="url\(#rim\)" d="M32,0\.5[^"]*"/>','',body)
EXTRA_T='''
<filter id="soft" x="-30%" y="-30%" width="160%" height="160%"><feGaussianBlur stdDeviation="0.9"/></filter>
<filter id="softL" x="-30%" y="-30%" width="160%" height="160%"><feGaussianBlur stdDeviation="1.8"/></filter>
<linearGradient id="wglow" gradientUnits="userSpaceOnUse" x1="4" y1="0" x2="60" y2="0"><stop offset=".15" stop-color="#E0408A" stop-opacity="0"/><stop offset=".5" stop-color="#E0408A" stop-opacity=".7"/><stop offset=".85" stop-color="#E0408A" stop-opacity="0"/></linearGradient>
<filter id="glowW" x="-10%" y="-200%" width="120%" height="500%"><feGaussianBlur stdDeviation="0.8"/></filter>
<radialGradient id="tube" gradientUnits="userSpaceOnUse" cx="32" cy="{BCY}" r="{RO}"><stop offset="{I0}" stop-color="#3A0820"/><stop offset="{I1}" stop-color="#B02466"/><stop offset="{I2}" stop-color="#7A1442"/><stop offset="1" stop-color="#3A0820"/></radialGradient>
<linearGradient id="tubeV" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#FFE6F1" stop-opacity=".22"/><stop offset=".55" stop-color="#FFE6F1" stop-opacity="0"/><stop offset="1" stop-color="#200010" stop-opacity=".35"/></linearGradient>
<radialGradient id="cupshade" cx=".35" cy=".3" r=".85"><stop offset="0" stop-color="#FFFFFF" stop-opacity=".10"/><stop offset=".55" stop-color="#000" stop-opacity="0"/><stop offset="1" stop-color="#000" stop-opacity=".45"/></radialGradient>
<radialGradient id="coneAO" cx=".5" cy=".5" r=".5"><stop offset=".6" stop-color="#000" stop-opacity="0"/><stop offset="1" stop-color="#000" stop-opacity=".55"/></radialGradient>
<linearGradient id="spec" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="#FFFFFF" stop-opacity=".85"/><stop offset="1" stop-color="#FFFFFF" stop-opacity="0"/></linearGradient>
'''
EXTRA='''
<linearGradient id="plum" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#4A1530"/><stop offset="1" stop-color="#1A0710"/></linearGradient>
<linearGradient id="bandfill" x1="0" y1="0" x2="1" y2="0"><stop offset="0" stop-color="#5A0F33"/><stop offset=".5" stop-color="#8E1A50"/><stop offset="1" stop-color="#4A0C2A"/></linearGradient>
<radialGradient id="cupfill" cx=".38" cy=".32" r=".8"><stop offset="0" stop-color="#5C1A3A"/><stop offset=".7" stop-color="#2A0A1A"/><stop offset="1" stop-color="#14060D"/></radialGradient>
<radialGradient id="cone" cx=".4" cy=".35" r=".75"><stop offset="0" stop-color="#E0408C"/><stop offset=".6" stop-color="#A8155A"/><stop offset="1" stop-color="#4A0824"/></radialGradient>
<linearGradient id="rimH" gradientUnits="userSpaceOnUse" x1="0" y1="4" x2="20" y2="64"><stop offset="0" stop-color="#FFF8EF"/><stop offset="0.25" stop-color="#F4D2B8"/><stop offset="0.5" stop-color="#D49276"/><stop offset="0.72" stop-color="#F6D8C2"/><stop offset="1" stop-color="#A9684F"/></linearGradient>
<linearGradient id="rimW" gradientUnits="userSpaceOnUse" x1="4" y1="0" x2="60" y2="0"><stop offset="0" stop-color="#A9684F" stop-opacity="0"/><stop offset="0.2" stop-color="#D49276"/><stop offset="0.5" stop-color="#FFF3E6"/><stop offset="0.8" stop-color="#D49276"/><stop offset="1" stop-color="#A9684F" stop-opacity="0"/></linearGradient>
<radialGradient id="tglow" cx=".5" cy=".45" r=".5"><stop offset="0" stop-color="#D6306F" stop-opacity=".30"/><stop offset="1" stop-color="#D6306F" stop-opacity="0"/></radialGradient>
<linearGradient id="tile" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="#321125"/><stop offset="1" stop-color="#0F070D"/></linearGradient>
'''
P=dict(S=0.84, CUPY=43.5, BCY=35, R=27.5, BW=3.4, CUPR=7.6, WAVEY=58.5, SHIFT=0)
def mark(p=P, small=False, cups_front=False):
    S=p['S']; cy=p['BCY']; R=p['R']; bw=p['BW']; cr=p['CUPR']
    xl, xr = 32-R, 32+R
    g=[]
    # headband: filled ring segment with rose-gold rim (same language as petals)
    ro, ri = R+bw/2, R-bw/2
    cu=p['CUPY']
    band=(f'M{32-ro} {cu} V{cy} A{ro} {ro} 0 0 1 {32+ro} {cy} V{cu} H{32+ri} V{cy} A{ri} {ri} 0 0 0 {32-ri} {cy} V{cu} Z')
    g.append(f'<path d="{band}" fill="#000" opacity=".55" transform="translate(.6 1.4)" filter="url(#soft)"/>')
    g.append(f'<path d="{band}" fill="url(#tube)"/>')
    g.append(f'<path d="{band}" fill="url(#tubeV)"/>')
    rs=R+bw*0.18
    g.append(f'<path d="M{32-rs*math.cos(math.radians(30)):.2f} {cy-rs*math.sin(math.radians(30)):.2f} A{rs} {rs} 0 0 1 {32+rs*math.cos(math.radians(70)):.2f} {cy-rs*math.sin(math.radians(70)):.2f}" fill="none" stroke="#FFD6E8" stroke-opacity=".35" stroke-width=".5" stroke-linecap="round"/>')
    g.append(f'<path d="{band}" fill="none" stroke="url(#rimH)" stroke-width="1.3" stroke-linejoin="round"/>')
    # ear cups = speakers
    cyy=cy; cy=p['CUPY']
    gc=[]
    for x in (xl, xr):
        gc.append(f'<circle cx="{x+.8}" cy="{cy+1.6}" r="{cr+.6}" fill="#000" opacity=".6" filter="url(#softL)"/>')
        gc.append(f'<circle cx="{x}" cy="{cy}" r="{cr}" fill="url(#cupfill)"/>')
        gc.append(f'<circle cx="{x}" cy="{cy}" r="{cr}" fill="url(#cupshade)"/>')
        gc.append(f'<circle cx="{x}" cy="{cy}" r="{cr}" fill="none" stroke="url(#rimH)" stroke-width="2.0"/>')
        gc.append(f'<path d="M{x-cr*0.95:.2f} {cy-cr*0.31:.2f} A{cr} {cr} 0 0 1 {x+cr*0.31:.2f} {cy-cr*0.95:.2f}" fill="none" stroke="#FFF8EF" stroke-opacity=".75" stroke-width=".55" stroke-linecap="round"/>')
        if not small:
            gc.append(f'<circle cx="{x+.3}" cy="{cy+.6}" r="{cr*0.64:.2f}" fill="#000" opacity=".5" filter="url(#soft)"/>')
            gc.append(f'<circle cx="{x}" cy="{cy}" r="{cr*0.62:.2f}" fill="url(#cone)"/>')
            gc.append(f'<circle cx="{x}" cy="{cy}" r="{cr*0.62:.2f}" fill="url(#coneAO)"/>')
            gc.append(f'<circle cx="{x}" cy="{cy}" r="{cr*0.62:.2f}" fill="none" stroke="url(#rimH)" stroke-width="0.9"/>')
            gc.append(f'<circle cx="{x+.25}" cy="{cy+.45}" r="{cr*0.29:.2f}" fill="#000" opacity=".45" filter="url(#soft)"/>')
            gc.append(f'<circle cx="{x}" cy="{cy}" r="{cr*0.27:.2f}" fill="url(#core)"/>')
            gc.append(f'<ellipse cx="{x-cr*0.12:.2f}" cy="{cy-cr*0.14:.2f}" rx="{cr*0.08:.2f}" ry="{cr*0.05:.2f}" fill="#fff" opacity=".8"/>')
    cy=cyy
    if not cups_front: g+=gc
    # official lotus, scaled around its base
    sil=''.join(f'<use href="#{i}"/>' for i in ('bl','br','ml','mr','f'))
    g.append(f'<g transform="translate(32.7 51.4) scale({S}) translate(-32 -50)" fill="#000" opacity=".55" filter="url(#softL)">{sil}</g>')
    g.append(f'<g transform="translate(32 50) scale({S}) translate(-32 -50)">{body}</g>')
    if cups_front: g+=gc
    # top spark on the band apex
    ay=cy-R-bw/2
    g.append(f'<path fill="url(#rimH)" d="M32 {ay-5.4} L33.5 {ay-2.2} L32 {ay+0.4} L30.5 {ay-2.2} Z"/>')
    if not small:
        g.append(f'<path fill="url(#rimH)" d="M{xl+9.5} {cy-15.5} l1.1 2 l-1.1 2 l-1.1 -2 Z M{xr-9.5} {cy-15.5} l1.1 2 l-1.1 2 l-1.1 -2 Z"/>')
    # sound wave as the water line
    wy=p['WAVEY']; pts=[]
    for i in range(241):
        x=xl+(xr-xl)*i/240
        a=3.0*math.exp(-((x-32)/8.5)**2)
        pts.append(f'{x:.2f} {wy-a*math.cos(2*math.pi*(x-32)/7.2):.2f}')
    if not small:
        g.append(f'<path d="M{" L".join(pts)}" fill="none" stroke="url(#wglow)" stroke-width="2.6" stroke-linecap="round" filter="url(#glowW)"/>')
        g.append(f'<path d="M{" L".join(pts)}" fill="none" stroke="url(#rimW)" stroke-width="1.25" stroke-linecap="round" stroke-linejoin="round"/>')
    return ''.join(g)
def doc(inner, vb='-8 -8 80 80', w=512, h=512, tile=False):
    t=''
    if tile:
        t=('<rect x="-7.5" y="-7.5" width="79" height="79" rx="17.8" fill="url(#tile)"/>'
           '<ellipse cx="32" cy="33" rx="32" ry="30" fill="url(#tglow)"/>'
           '<rect x="-7.5" y="-7.5" width="79" height="79" rx="17.8" fill="none" stroke="#EEC1A8" stroke-opacity=".35" stroke-width=".6"/>')
    ro=P['R']+P['BW']/2; ri=P['R']-P['BW']/2
    ex=EXTRA_T.replace('{BCY}',str(P['BCY'])).replace('{RO}',f'{ro+.01}').replace('{I0}',f'{ri/ro:.4f}').replace('{I1}',f'{(ri+P["BW"]*0.3)/ro:.4f}').replace('{I2}',f'{(ri+P["BW"]*0.65)/ro:.4f}')
    return f'<svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" width="{w}" height="{h}" viewBox="{vb}"><defs>{defs}{EXTRA}{ex}</defs>{t}{inner}</svg>'
def save(n,s,w=None,h=None):
    open(f'{OUT}/{n}.svg','w').write(s)
    open(f'{OUT}/{n}.png','wb').write(bytes(resvg_py.svg_to_bytes(svg_string=s,width=w,height=h)))
if __name__=='__main__':
    M=mark(cups_front=True)
    save('lotus-sound-icone', doc(M,tile=True))
    save('lotus-sound-logo', doc(M))
    save('lotus-sound-icone-pequeno', doc(mark(small=True,cups_front=True),tile=True))
    lock=(f'<rect x="-8" y="-8" width="248" height="80" fill="#0B0A0C"/>'
          f'<g>{M}</g>'
          f'<text x="80" y="43.5" font-family="Inter Display" font-size="27" letter-spacing="-.6"><tspan font-weight="600" fill="#F2ECEF">Lotus</tspan><tspan font-weight="300" fill="#F2A7BE" dx="7">Sound</tspan></text>')
    save('lotus-sound-horizontal', doc(lock,vb='-8 -8 248 80',w=1488,h=480))
    save('lotus-sound-horizontal-transparente', doc(lock.split('/>',1)[1],vb='-8 -8 248 80',w=1488,h=480))
