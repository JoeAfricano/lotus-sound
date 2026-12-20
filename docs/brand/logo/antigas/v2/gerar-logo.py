import math, cairosvg, sys
OUT='/home/user/logo2/out'
CX, BY = 256, 300          # lotus base = centre of headband circle
R = 176                    # headband radius
W = 8                      # master line weight
RG='url(#rg)'
def lens(L,w):
    r=(L*L/4+w*w)/(2*w)
    return f'M0 0 A{r:.2f} {r:.2f} 0 0 1 0 {-L} A{r:.2f} {r:.2f} 0 0 1 0 0Z'
def petal(L,w,ang,fill,extra=''):
    return f'<path d="{lens(L,w)}" transform="translate({CX} {BY}) rotate({ang})" fill="{fill}" stroke="{RG}" stroke-width="{W}" stroke-linejoin="round" {extra}/>'
DEFS='''<defs>
<linearGradient id="rg" gradientUnits="userSpaceOnUse" x1="80" y1="100" x2="432" y2="420">
 <stop offset="0" stop-color="#FCE6D6"/><stop offset=".5" stop-color="#EBB89F"/><stop offset="1" stop-color="#C08070"/></linearGradient>
<linearGradient id="pC" x1="0" y1="1" x2="0" y2="0"><stop offset="0" stop-color="#7E1240"/><stop offset=".55" stop-color="#DC3E88"/><stop offset="1" stop-color="#F98DBE"/></linearGradient>
<linearGradient id="pS" x1="0" y1="1" x2="0" y2="0"><stop offset="0" stop-color="#650C36"/><stop offset=".55" stop-color="#B5226A"/><stop offset="1" stop-color="#E85C9F"/></linearGradient>
<linearGradient id="pO" x1="0" y1="1" x2="0" y2="0"><stop offset="0" stop-color="#4E0928"/><stop offset=".55" stop-color="#8E1550"/><stop offset="1" stop-color="#CC3479"/></linearGradient>
<linearGradient id="gem" x1="0" y1="0" x2="0" y2="1">
 <stop offset="0" stop-color="#FFF3EA"/><stop offset="1" stop-color="#E2A58C"/></linearGradient>
<radialGradient id="cup" cx=".4" cy=".35" r=".75">
 <stop offset="0" stop-color="#3C1428"/><stop offset="1" stop-color="#16080F"/></radialGradient>
<radialGradient id="halo" cx=".5" cy=".5" r=".5"><stop offset="0" stop-color="#E0408A" stop-opacity=".28"/><stop offset="1" stop-color="#E0408A" stop-opacity="0"/></radialGradient>
<radialGradient id="bg" cx=".5" cy=".5" r=".62">
 <stop offset="0" stop-color="#4A1530"/><stop offset=".55" stop-color="#220C18"/><stop offset="1" stop-color="#120A0F"/></radialGradient>
<linearGradient id="edge" x1="0" y1="0" x2="0" y2="1">
 <stop offset="0" stop-color="#7A3A55" stop-opacity=".9"/><stop offset="1" stop-color="#7A3A55" stop-opacity=".15"/></linearGradient>
</defs>'''
def wave_path(y0=370, x0=80, x1=432, A=22, period=64, sigma=52):
    pts=[]
    n=320
    for i in range(n+1):
        x=x0+(x1-x0)*i/n
        a=A*math.exp(-((x-CX)/sigma)**2)
        y=y0-a*math.cos(2*math.pi*(x-CX)/period)
        pts.append(f'{x:.2f} {y:.2f}')
    return 'M'+' L'.join(pts)
def mark(variant='full'):
    global W
    W = 12 if variant=='small' else 8
    g=[]
    g.append(f'<circle cx="{CX}" cy="{BY-90}" r="170" fill="url(#halo)"/>')
    # headband: semicircle centred on lotus base
    mid=f'mask{variant}'
    g.append(f'<mask id="{mid}" maskUnits="userSpaceOnUse" x="0" y="0" width="512" height="512"><rect width="512" height="512" fill="#fff"/><path d="{lens(200,46)}" transform="translate({CX} {BY})" fill="#000" stroke="#000" stroke-width="{W+22}" stroke-linejoin="round"/></mask>')
    g.append(f'<path d="M{CX-R} {BY} A{R} {R} 0 0 1 {CX+R} {BY}" fill="none" stroke="{RG}" stroke-width="{W+4}" stroke-linecap="round" mask="url(#{mid})"/>')
    # ear cups (speakers) on the band ends, ±90°
    for x in (CX-R, CX+R):
        g.append(f'<circle cx="{x}" cy="{BY}" r="42" fill="url(#cup)" stroke="{RG}" stroke-width="{W}"/>')
        if variant!='small': g.append(f'<circle cx="{x}" cy="{BY}" r="24" fill="none" stroke="#E86A9E" stroke-width="{W-2}"/>')
        g.append(f'<circle cx="{x}" cy="{BY}" r="9" fill="url(#pC)"/>')
    # petals: 0°, ±30°, ±60° — same lens construction, scaled
    g.append(petal(132,29,-60,'url(#pO)')); g.append(petal(132,29,60,'url(#pO)'))
    g.append(petal(154,34,-30,'url(#pS)')); g.append(petal(154,34,30,'url(#pS)'))
    g.append(petal(200,46,0,'url(#pC)'))
    if variant!='small': g.append(f'<path d="{lens(96,19)}" transform="translate({CX} {BY-46})" fill="url(#gem)"/>')
    # apex jewel on the band
    ay=BY-R
    if variant=='small': return ''.join(g)

    # sound wave = the water line
    if variant=='full':
        g.append(f'<path d="{wave_path()}" fill="none" stroke="{RG}" stroke-width="{W}" stroke-linecap="round" stroke-linejoin="round"/>')
    return ''.join(g)
def squircle(cx=256,cy=256,a=236,n=5,steps=240):
    pts=[]
    for i in range(steps):
        t=2*math.pi*i/steps
        c,s=math.cos(t),math.sin(t)
        x=cx+a*math.copysign(abs(c)**(2/n),c); y=cy+a*math.copysign(abs(s)**(2/n),s)
        pts.append(f'{x:.2f} {y:.2f}')
    return 'M'+' L'.join(pts)+'Z'
def svg(inner, tile=False, vb='0 0 512 512', w=512, h=512, bg=''):
    t=''
    if tile:
        t=f'<path d="{squircle()}" fill="url(#bg)"/><path d="{squircle(a=234.5)}" fill="none" stroke="url(#edge)" stroke-width="3"/>'
    return f'<svg xmlns="http://www.w3.org/2000/svg" width="{w}" height="{h}" viewBox="{vb}">{DEFS}{bg}{t}{inner}</svg>'
def save(name,s,w=None,h=None):
    open(f'{OUT}/{name}.svg','w').write(s)
    cairosvg.svg2png(bytestring=s.encode(),write_to=f'{OUT}/{name}.png',output_width=w,output_height=h)
# center composition vertically: content spans ~ (BY-R-20)=104 .. wave bottom ~396 → mid 250
shift=12
M=f'<g transform="translate(0 {shift})">{mark()}</g>'
save('lotus-sound-logo', svg(M))
save('lotus-sound-icone', svg(M,tile=True))

Ms=f'<g transform="translate(0 40)">{mark("small")}</g>'
save('lotus-sound-icone-pequeno', svg(Ms,tile=True))

# ---------- horizontal lockup ----------
s_=0.95; ty=-41.5; tx=4
base_y=(BY+shift)*s_+ty
lock=f'''<rect width="1400" height="400" fill="#0B0A0C"/>
<g transform="translate({tx} {ty}) scale({s_})"><g transform="translate(0 {shift})">{mark()}</g></g>
<text x="520" y="{base_y:.1f}" font-family="Inter Display" font-size="148" letter-spacing="-3"><tspan font-weight="600" fill="#F2ECEF">Lotus</tspan><tspan font-weight="300" fill="#F2A7BE" dx="34">Sound</tspan></text>'''
for nm,bgc in (('lotus-sound-horizontal','#0B0A0C'),('lotus-sound-horizontal-transparente',None)):
    body=lock if bgc else lock.replace('<rect width="1400" height="400" fill="#0B0A0C"/>','')
    save(nm, svg(body,vb='0 0 1400 400',w=1400,h=400))
# ---------- construction sheet ----------
g=[]
gl='stroke="#5FD3A0" stroke-opacity=".55" stroke-width="1.5" fill="none"'
gd='stroke="#F2C46B" stroke-opacity=".6" stroke-width="1.5" fill="none" stroke-dasharray="6 6"'
for i in range(0,513,32):
    g.append(f'<path d="M{i} 0V512M0 {i}H512" stroke="#ffffff" stroke-opacity=".05" stroke-width="1"/>')
gy=BY+shift
g.append(f'<circle cx="{CX}" cy="{gy}" r="{R}" {gd}/>')
for r in (200,154,132):
    g.append(f'<circle cx="{CX}" cy="{gy}" r="{r}" stroke="#ffffff" stroke-opacity=".12" fill="none" stroke-width="1"/>')
for a in (-90,-60,-30,0,30,60,90):
    x=CX+R*math.sin(math.radians(a)); y=gy-R*math.cos(math.radians(a))
    g.append(f'<path d="M{CX} {gy}L{x:.1f} {y:.1f}" {gl}/>')
    lx=CX+(R+22)*math.sin(math.radians(a)); ly=gy-(R+22)*math.cos(math.radians(a))
    if abs(a)<90: g.append(f'<text x="{lx:.1f}" y="{ly+5:.1f}" text-anchor="middle" font-family="Inter" font-size="13" fill="#5FD3A0">{a}°</text>')
g.append(f'<path d="M40 {gy}H472" {gd}/>')
g.append(f'<path d="M40 {370+shift}H472" stroke="#F2C46B" stroke-opacity=".35" stroke-width="1" stroke-dasharray="3 5"/>')
sheet=f'<rect width="512" height="512" fill="#0B0A0C"/><g opacity=".55"><g transform="translate(0 {shift})">{mark()}</g></g>'+''.join(g)
save('lotus-sound-construcao', svg(sheet))
