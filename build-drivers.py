# SPDX-License-Identifier: BSD-3-Clause
"""Repeat the x86_64 kext build. No local driver installation or EFI access.
Only 'fetch' accesses the network. See docs/Drivers.md for tool requirements.
"""
import argparse, hashlib, json, re, subprocess, sys, zipfile
from pathlib import Path
from urllib.request import Request, urlopen
if not __debug__ or sys.version_info < (3, 11):
    sys.exit('Use Python 3.11+ with assertions enabled')
here = Path(__file__).resolve().parent
manifest = json.loads((here/'driver-sources.json').read_bytes())
sources, targets = manifest['archives'], manifest['targets']
limit = 128 * 1024 * 1024
magic = bytes.fromhex('cffaedfe0700000103000000')

def digest(b):
    return hashlib.sha256(b).hexdigest()

def child(folder, name):
    if not re.fullmatch('[a-zA-Z0-9_.+-]+', name) or '..' in name:
        raise ValueError('Not a file name')
    p = folder / name
    if p.is_symlink() or p.resolve() != p:
        raise ValueError('Expected a regular local file')
    return p

def source(folder, name, acquire):
    row = sources[name]
    p = child(folder, name)
    if not p.exists() and acquire:
        url = row['url']
        if not url.startswith('https://codeload.github.com/'):
            raise ValueError('Source host')
        req = Request(url, headers={'User-Agent':'Navi24-Source-Check/1.9'})
        with urlopen(req, timeout=100) as response:
            assert response.status == 200 and response.geturl() == url
            data = response.read(limit+1)
        if len(data) > limit or digest(data) != row['sha256']:
            raise ValueError('Archive differs from the build input: '+name)
        with p.open('xb') as f:
            f.write(data)
    if not p.is_file() or p.stat().st_size > limit or digest(p.read_bytes()) != row['sha256']:
        raise ValueError('Missing or mismatched file: '+name)
    if not zipfile.is_zipfile(p):
        raise ValueError(name)
    return p

def verify(tool, item):
    if not tool.is_file() or tool.stat().st_size > 4*1024*1024:
        raise ValueError('Missing or too large: '+str(tool))
    data = tool.read_bytes()
    if not data.startswith(magic+b'\x0b\0\0\0') or digest(data) != item['sha256']:
        raise ValueError('Kext file or hash mismatch: '+tool.name)
    print('Verified',tool.name,len(data),digest(data),flush=True)

def order(folder, module, item):
    names = json.loads(child(folder,'objects.json').read_bytes())
    if len(names) != item['objects'] or len(set(names)) != len(names):
        raise ValueError('Object count or duplicate')
    common = ['-arch','x86_64','-kext','-no_uuid','-platform_version','macos']
    minimum = '10.15' if module in ('wireless','bluetooth','ethernet') else '11.0'
    flags = common + [minimum,'15.0','-Z','-dead_strip']
    if flags != json.loads(child(folder,'ld-flags.json').read_bytes()):
        raise ValueError('Unexpected ld64 options')
    objs = []
    for name in names:
        p = child(child(folder,'obj'),name)
        if not name.endswith('.o') or not p.is_file() or p.stat().st_size>limit:
            raise ValueError(name)
        with p.open('rb') as f:
            if f.read(16) != magic+b'\x01\0\0\0':
                raise ValueError('Not an x86_64 Mach-O object: '+p.name)
        objs.append(p)
    return flags, objs

def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument('action',choices=('fetch','check','objects','link','verify','reference'))
    ap.add_argument('folder',type=Path,help='source cache for fetch/check, build tree otherwise, data directory for reference')
    ap.add_argument('--inputs',type=Path,help='local verified source ZIP directory')
    ap.add_argument('--zig',type=Path)
    ap.add_argument('--ld64',type=Path,help='trusted linker executable with -kext support')
    ap.add_argument('--module',choices=list(targets))
    args = ap.parse_args()
    root = args.folder.absolute().resolve()
    chosen = [(name,info) for name,info in targets.items() if not args.module or args.module==name]
    if args.action in ('fetch','check'):
        if args.action == 'fetch':
            root.mkdir(parents=True,exist_ok=True)
        inputs = sources if not args.module else chosen[0][1]['inputs']
        for name in inputs:
            print('Checked',source(root,name,args.action=='fetch').name,flush=True)
        return
    if args.action=='objects':
        if not args.inputs or not args.zig or not args.zig.is_file():
            ap.error('objects requires --inputs and --zig')
        root.mkdir(parents=True,exist_ok=True)
    if args.action=='link' and (not args.ld64 or not args.ld64.is_file()):
        ap.error('link requires --ld64')
    for name,item in chosen:
        folder = child(root,name)
        leaf = item['binary']
        if args.action=='reference':
            verify(child(root,leaf if leaf.endswith('.template') else leaf+'.driver'),item)
            continue
        output = child(folder,leaf)
        if args.action=='objects':
            if folder.exists():
                raise FileExistsError('Use a new directory: '+str(folder))
            archives = [source(args.inputs.resolve(),n,False) for n in item['inputs']]
            subprocess.run([sys.executable,'-B',here/name/'build.py',*archives,folder,'--zig',args.zig.resolve()],check=True)
        if args.action in ('objects','link'):
            flags, objs = order(folder,name,item)
            if args.action=='objects':
                print('Checked',name,len(objs),'objects and link order',flush=True)
                continue
            if output.exists():
                raise FileExistsError('Refusing to replace '+str(output))
            subprocess.run([args.ld64.resolve(),*flags,'-o',output,*objs],check=True)
        verify(output,item)

if __name__ == '__main__':
    main()
