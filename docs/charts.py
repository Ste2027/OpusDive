"""Benchmark pictures for the README, from docs/benchmark.json."""
import json,statistics as st,sys,os
R=os.path.dirname(os.path.abspath(__file__))
D=json.load(open(R+r'\benchmark.json',encoding='utf8'))
F="-apple-system,'Segoe UI',Helvetica,Arial,sans-serif"
MODES={'light':dict(bg='#ffffff',ink='#191919',soft='#666666',grid='#e6e6e6',c=['#f47230','#257de0','#b8960a','#00b894']),
       'dark':dict(bg='#191919',ink='#efefef',soft='#9c9c9c',grid='#333333',c=['#e76624','#338ced','#b8960a','#00a888'])}
AG=[('opusdive','OpusDive'),('cc-opusdive','Claude Code with OpusDive'),('cc-localdive','Claude Code with localdive'),('openskydive','Open Skydive')]
T=[('form','Fill in a web form'),('table','Find a value in a table'),('calc','Calculator'),('shop','Compare, then order'),('shapes','Click in a picture')]
def allr(a,t): return [r for r in D['runs'] if r['agent']==a and r['task']==t]
def runs(a,t): return [r for r in allr(a,t) if r['ok']]
def draw(m):
    c=MODES[m]; W,L,X0,X1=880,40,250,800; o=[]
    t=lambda x,y,s,size=14,fill=None,w=400,a='start': o.append(f'<text x="{x}" y="{y}" font-size="{size}" font-weight="{w}" fill="{fill or c["ink"]}" text-anchor="{a}">{s}</text>')
    med={(a,k):st.median([r['seconds'] for r in runs(a,k)] or [0]) for a,_ in AG for k,_ in T}
    top=max(r['seconds'] for r in D['runs'] if r['ok']); step=10 if top<=60 else 20; top=(int(top/step)+1)*step
    t(L,42,'Seconds from request to finished task',20,w=600)
    t(L,66,'Median of the correct runs (at most 3 each), shorter is better. Dots are single runs. Same PC, same plan, same model.',13,c['soft'])
    x=L
    for i,(a,name) in enumerate(AG):
        o.append(f'<rect x="{x}" y="86" width="12" height="12" rx="3" fill="{c["c"][i]}"/>'); t(x+18,97,name,13); x+=38+len(name)*7.0
    y=128; sx=lambda v:X0+(X1-X0)*v/top; bottom=y+len(T)*132-14
    for v in range(0,top+1,step):
        o.append(f'<line x1="{sx(v):.1f}" x2="{sx(v):.1f}" y1="{y-8}" y2="{bottom}" stroke="{c["grid"]}"/>'); t(f'{sx(v):.1f}',bottom+20,f'{v} s',12,c['soft'],a='middle')
    for k,label in T:
        t(X0-16,y+58,label,14,w=600,a='end')
        for i,(a,_) in enumerate(AG):
            yy=y+i*28; v=med[a,k]; w=sx(v)-X0; h=20; good,al=len(runs(a,k)),len(allr(a,k))
            if not al: t(X0+8,yy+15,'not measured',13,c['soft']); continue
            if not good: t(X0+8,yy+15,f'0 of {al} correct',13,c['soft']); continue
            o.append(f'<path d="M{X0} {yy}h{w-4:.1f}a4 4 0 0 1 4 4v{h-8}a4 4 0 0 1 -4 4h-{w-4:.1f}z" fill="{c["c"][i]}"/>')
            far=max(r['seconds'] for r in runs(a,k))
            for r in runs(a,k): o.append(f'<circle cx="{sx(r["seconds"]):.1f}" cy="{yy+h/2}" r="4" fill="{c["ink"]}" stroke="{c["bg"]}" stroke-width="2"/>')
            t(f'{sx(max(v,far))+12:.1f}',yy+15,f'{v:.1f} s',14,w=600)
            if good<al: t(f'{sx(max(v,far))+66:.1f}',yy+15,f'only {good} of {al} correct',13,c['soft'])
        y+=132
    H=bottom+72
    ok=[(name.split(',')[0]+(' '+name.split(', ')[1] if ', ' in name else ''),sum(r['ok'] for r in D['runs'] if r['agent']==a),sum(1 for r in D['runs'] if r['agent']==a)) for a,name in AG]
    t(L,bottom+52,'Correct: '+'  ·  '.join(f'{n.replace(" (automatic model)","")} {a} of {b}' for n,a,b in ok),13,c['soft'])
    return f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {W} {H}" width="{W}" height="{H}" font-family="{F}" role="img" aria-label="Median seconds per task"><rect width="{W}" height="{H}" rx="12" fill="{c["bg"]}"/>'+''.join(o)+'</svg>'
for m in MODES: open(R+rf'\benchmark-{m}.svg','w',encoding='utf8').write(draw(m))
for k,_ in T: print(k,[(a,round(st.median(r['seconds'] for r in runs(a,k)),1) if runs(a,k) else None,f"{sum(r['ok'] for r in runs(a,k))}/{len(allr(a,k))}") for a,_ in AG])
