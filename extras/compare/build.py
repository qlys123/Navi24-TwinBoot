# SPDX-License-Identifier: BSD-3-Clause
"""Build the one-file offline worksheet and deterministic ZIP with Python 3.11+."""
from pathlib import Path
import re,base64,hashlib,zipfile,sys
src=Path(__file__).resolve().parent
def read(name):
 p=src/name
 assert p.resolve()==p and p.is_file()
 return p.read_text(encoding='utf-8').strip().replace('\r\n','\n')
def digest(b):return hashlib.sha256(b).hexdigest()
def csp(s):return base64.b64encode(hashlib.sha256(s.encode()).digest()).decode()
def emit(name,raw):
 p=src/name
 assert p.resolve()==p and not p.is_symlink()
 if p.exists():
  assert p.read_bytes()==raw,'Build into a fresh directory or check generated file '+name
 else:
  with p.open('xb') as f:f.write(raw)
 return p
def build():
 s=read('worksheet.html.in')
 js='\n'.join(read(n) for n in ['summary.js','worksheet.js'])
 css=read('worksheet.css')
 assert not re.search(r'</(?:script|style)',js+css,re.I)
 for n,content in [('__JSHASH__',csp(js)),('__CSSHASH__',csp(css)),('__JS__',js),('__CSS__',css)]:
  assert s.count(n)==1
  s=s.replace(n,content)
 assert not re.search(r'(?i)https?:|<iframe|<object|<base|<link |<form |localstorage|sessionstorage|innerhtml|postmessage|XMLHttpRequest|websocket|navigator[.]|[.](?:fetch|sendBeacon)|eval\(|document.cookie|unsafe-inline|unsafe-eval',s)
 assert s.count('<script>')==s.count('<style>')==1
 for tag in ('style','script'):
  content=s.split('<'+tag+'>',1)[1].split('</'+tag+'>',1)[0]
  assert "'sha256-"+csp(content)+"'" in s
 names=re.findall(r'\bid="([^"]+)"',s);assert len(names)==len(set(names))
 for n in re.findall(r'(?:set|\$)\("([A-Za-z]*)"',js):
  assert n in names,n
 name='Navi24-Compare.html'
 page=emit(name,(s+'\n').encode())
 print('PASS single page, no external resource URLs, JS and CSS limited by CSP digests',page.stat().st_size,digest(page.read_bytes()))
 if sys.argv[1:]==['--preview']:return
 assert len(sys.argv)==1
 items={n:(src/n).read_bytes() for n in [name,'Guide-zh-CN.txt','LICENSE.txt']}
 checks=lambda d:''.join(digest(b)+'  '+n+'\n' for n,b in d.items()).encode('ascii')
 parts=dict(items);parts['SHA256SUMS.txt']=checks(items)
 import io
 zipname='Navi24-Compare.zip'
 data=io.BytesIO()
 with zipfile.ZipFile(data,'w',zipfile.ZIP_DEFLATED) as z:
  for n,b in parts.items():
   info=zipfile.ZipInfo('Navi24-Compare/'+n,(2026,12,31,0,0,0))
   info.create_system=3;info.external_attr=0o100644<<16;info.compress_type=zipfile.ZIP_DEFLATED
   z.writestr(info,b)
 target=emit(zipname,data.getvalue())
 with zipfile.ZipFile(target) as z:
  assert z.testzip() is None and len(z.infolist())==4
  for n,b in parts.items():assert z.read('Navi24-Compare/'+n)==b
 items[zipname]=target.read_bytes();emit('SHA256SUMS.txt',checks(items))
 print('PASS archive',zipname,len(items[zipname]),digest(items[zipname]))
if __name__=='__main__':build()
