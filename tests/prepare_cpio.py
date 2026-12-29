"""Prepare the optional local CPIO cache using the original signed package."""
import hashlib,struct,zlib,lzma,sys,xml.etree.ElementTree as ET
from pathlib import Path
def chunked(file):
 h=hashlib.sha256()
 while True:
  b=file.read(4*1024**2)
  if not b:return h.hexdigest()
  h.update(b)
def good(ok):
 if not ok:raise ValueError('Unsupported or corrupted package')
pkg=Path(sys.argv[1]).resolve()
out=pkg.with_name('Assistant.cpio')
with pkg.open('rb') as f:
 good(chunked(f)=='545eaf52ee93ba09f5a6be082736d8f92ee6cd65062fd7a471e1e4434125e4ad')
 f.seek(0)
 sig,size,v,csize,n,alg=struct.unpack('>4sHHQQI',f.read(28))
 good(sig==b'xar!' and v==1)
 toc=ET.fromstring(zlib.decompress(f.read(csize)))
 payload=next(x for x in toc.findall('./toc/file') if x.findtext('name')=='Payload')
 f.seek(size+csize+int(payload.findtext('data/offset')))
 b=f.read(int(payload.findtext('data/length')))
 good(b[:4]==b'pbzx')
 i=12;expanded=bytearray()
 while i<len(b):
  size,n=struct.unpack_from('>QQ',b,i);i+=16;part=b[i:i+n];i+=n
  block=lzma.decompress(part) if part.startswith(b'\xfd7z') else part
  good(size==len(block));expanded.extend(block)
 good(i==len(b) and len(expanded)==58429952)
 expected='2ba4b9e0b649bc2791c726006fd694753dfa5d528ba924df46d1671bb5595f40'
 good(hashlib.sha256(expanded).hexdigest()==expected)
 i=0;paths=set()
 while i+76<=len(expanded) and expanded[i:i+6]==b'070707':
  nl=int(expanded[i+59:i+65],8);s=int(expanded[i+65:i+76],8)
  p=expanded[i+76:i+76+nl-1].decode('utf-8')
  if p=='TRAILER!!!':break
  good(not p.startswith('/') and '..' not in p.split('/'))
  paths.add(p.removeprefix('./'));i+=76+nl+s
 good('Applications/Install macOS Sequoia.app/Contents/MacOS/InstallAssistant' in paths)
 print('Apple CPIO verified',len(paths),'paths,',len(expanded),'bytes',expected)
 if out.exists():
  with out.open('rb') as cache:good(chunked(cache)==expected)
 else:
  with out.open('xb') as dest:dest.write(expanded)
 print('Optional local cache ready. Do not publish.')
