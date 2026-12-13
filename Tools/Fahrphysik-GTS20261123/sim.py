import math,sys
def curve(rpm,T,P,pf,pu,wf,wu,red,idle=900):
    rpm=min(rpm,red)
    i=T*.5
    if rpm<idle: t=i*rpm/idle
    elif rpm<pf: t=i+(T-i)*(rpm-idle)/(pf-idle)
    elif rpm<=pu: t=T
    elif rpm<wf:
        a=P*1000/(wf*math.pi/30); t=T+(a-T)*(rpm-pu)/(wf-pu)
    else:
        p=P*1000
        if rpm>wu and red>wu: p*=1-.1*(rpm-wu)/(red-wu)
        t=p/(rpm*math.pi/30)
    return min(t,T,P*1000/(rpm*math.pi/30))
def run(name,m,T,P,pf,pu,wf,wu,red,ratios,fd,r,eff,mu,shift,cda=.67,rearload=.5,launch=3000):
    v=0;t=0;g=0;dt=.002;out={}
    while v<200/3.6 and t<40:
        wheel=v/r*60/(2*math.pi); rpm=max(wheel*ratios[g]*fd, launch if g==0 else 0)
        if rpm>=red*.97 and g<len(ratios)-1: g+=1; t+=shift; continue
        F=curve(rpm,T,P,pf,pu,wf,wu,red)*ratios[g]*fd*eff/r
        F=min(F,mu*9.81*m*rearload*1.1)
        a=(F-.5*1.225*cda*v*v-m*9.81*.012)/m
        v+=a*dt;t+=dt
        for k in (100,200):
            if k not in out and v>=k/3.6: out[k]=t
    print(name,{k:round(x,2) for k,x in out.items()})
E=[4.055,2.369,1.582,1.192,1.0,.872]
run("E92 now",1655,400,309,3900,3900,8300,8300,8400,E,3.846,.35,.82,1.0,.22)
run("E92 eff.92",1655,400,309,3900,3900,8300,8300,8400,E,3.846,.35,.92,1.0,.22)
