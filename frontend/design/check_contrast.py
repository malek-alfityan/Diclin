import re,sys
src=open(sys.argv[1],encoding='utf-8').read()
src=re.sub(r'/\*.*?\*/','',src,flags=re.S)
T=dict(re.findall(r'(--[\w-]+)\s*:\s*([^;]+);',src))
def res(n):
    v=T[n].strip()
    m=re.fullmatch(r'var\((--[\w-]+)\)',v)
    return res(m.group(1)) if m else v
def L(h):
    h=h.lstrip('#');c=[int(h[i:i+2],16)/255 for i in (0,2,4)]
    c=[x/12.92 if x<=0.03928 else ((x+0.055)/1.055)**2.4 for x in c]
    return .2126*c[0]+.7152*c[1]+.0722*c[2]
def cr(a,b):
    a,b=L(res(a)),L(res(b));return (max(a,b)+.05)/(min(a,b)+.05)
P=[('--color-text-heading','--color-bg-page',4.5),('--color-text','--color-surface',4.5),('--color-text','--color-bg-page',4.5),('--color-text-secondary','--color-bg-page',4.5),('--color-text-secondary','--color-surface-muted',4.5),('--color-text-muted','--color-surface',4.5),('--color-text-muted','--color-bg-page',4.5),('--color-text-muted','--color-surface-hover',4.5),('--color-link','--color-surface',4.5),('--color-link','--color-bg-page',4.5),('--color-text-on-primary','--color-primary',4.5),('--color-text-on-primary','--color-primary-hover',4.5),('--color-text-on-primary','--color-approve',4.5),('--color-text-on-primary','--color-danger',4.5),('--color-danger','--color-surface',4.5),('--color-secondary-text','--color-secondary-bg',4.5),('--color-ghost-text','--color-ghost-hover',4.5),('--color-border-input','--color-surface',3),('--color-icon-brand','--color-surface',3),('--color-sidebar-item','--color-sidebar-bg',4.5),('--color-sidebar-subtitle','--color-sidebar-bg',4.5),('--color-on-gradient','--blue-700',4.5),('--color-on-gradient-secondary','--blue-700',4.5),('--color-on-gradient-secondary','--blue-800',4.5)]
for s in ['success','warning','danger','info','neutral']:
    P.append((f'--status-{s}-text',f'--status-{s}-bg',4.5))
    if s!='info': P.append(('--white',f'--status-{s}-solid',4.5 if s!='neutral' else 4.5))
bad=0
for a,b,need in P:
    r=cr(a,b);ok=r>=need;bad+=not ok
    print(f"{'OK ' if ok else 'FAIL'} {r:5.2f} (need {need}) {a} on {b}")
print('failures:',bad)
