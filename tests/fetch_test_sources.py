"""Optional, read-only compatibility tests only. No Apple files or machine IDs."""
import json,sys,urllib.request,hashlib,os
from pathlib import Path
root=Path(__file__).resolve().parents[1]
dest=Path(os.environ.get('N24_LAB',root)).resolve()/'upstream'
dest.mkdir(parents=True,exist_ok=True)
names={'HackbookRadeon':'HackbookRadeon-0.2.2-source.zip','RealtekBluetoothFirmware':'bt103-source.zip','RestrictEvents':'RestrictEvents-1.1.6-source.zip','AirportRTW':'srtw233-source.zip','AMDZen':'AMDZen-source.zip','RTL812xLucy':'RTL812xLucy-source.zip'}
seen=0
for obj in json.loads((root/'dependencies.json').read_text(encoding='utf-8')):
 if obj['component'] not in names:continue
 path=dest/names[obj['component']]
 if path.exists():
  raw=path.read_bytes()
 else:
  url=obj['source']
  if not url.startswith('https://codeload.github.com/'):raise ValueError('URL')
  with urllib.request.urlopen(url,timeout=90) as r:raw=r.read(60*1024*1024)
 if hashlib.sha256(raw).hexdigest()!=obj['source_sha256']:raise ValueError('Check release source digest '+path.name)
 if not path.exists():
  with path.open('xb') as out:out.write(raw)
 seen+=1;print('verified',path.name,len(raw))
if seen!=len(names):raise ValueError('incomplete index')
