#!/bin/bash
# short list of a rigt run's failures: name, message
python3 -c "
import sys,re
t=sys.stdin.read().split('\n'); i=0
while i<len(t):
    l=t[i]
    if re.match(r'^  Failed ',l):
        print('-',l[9:150]); m=[]
        j=i+2
        while j<len(t) and 'Stack Trace' not in t[j]: m.append(t[j].strip()); j+=1
        print('     ',' | '.join(m)[:int('${1:-300}')]); i=j
    elif 'error CS' in l or 'Passed!' in l or 'Failed!' in l: print(l[:260])
    i+=1
"
