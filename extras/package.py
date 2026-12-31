# SPDX-License-Identifier: BSD-3-Clause
"""Build a deterministic archive of the stand-alone input checker. Python 3.11+."""
import argparse
import base64
import hashlib
from pathlib import Path
import re
import zipfile

HERE = Path(__file__).resolve().parent
PAGE = 'Navi24-Input-Check.html'
GUIDE = 'Guide-zh-CN.txt'
ARCHIVE = 'Navi24-Input-Check.zip'
LICENSE = 'LICENSE.txt'
CATALOG = 'SHA256SUMS.txt'


def digest(data):
    return hashlib.sha256(data).hexdigest()


def read(path):
    if path.is_symlink() or not path.is_file() or path.stat().st_size > 200000:
        raise ValueError('Expected a small, ordinary source file')
    return path.read_text(encoding='utf-8-sig').rstrip() + '\n'


def write(path, content):
    with path.open('xb') as stream:
        stream.write(content)
    if path.read_bytes() != content:
        raise OSError('Write verification failed')


def package(folder, refresh=False):
    folder = folder.absolute()
    if folder.resolve() != folder:
        raise ValueError('Use a new local directory')
    page = read(HERE / PAGE)
    guide = read(HERE / GUIDE)
    license_text = read(HERE.parent / 'notices' / 'N24Code-BSD-3-Clause.txt')
    script, = re.findall(r'<script>(.*?)</script>', page, re.S)
    value = base64.b64encode(hashlib.sha256(script.encode()).digest()).decode()
    csp = r"script-src 'sha256-[a-zA-Z0-9+/]{43}='"
    updated, n = re.subn(csp, "script-src 'sha256-" + value + "'", page)
    if n != 1 or "connect-src 'none'" not in page or "default-src 'none'" not in page:
        raise ValueError('Unexpected policy')
    updated_guide, n = re.subn('^[0-9a-f]{64}$', digest(updated.encode()), guide, flags=re.M)
    if n != 1:
        raise ValueError('Guide must list one HTML checksum')
    if not refresh and (updated != page or updated_guide != guide):
        raise ValueError('Source digest mismatch')
    folder.mkdir(parents=True, exist_ok=False)
    files = {PAGE: updated.encode(), GUIDE: updated_guide.encode(), LICENSE: license_text.encode()}
    target = folder / ARCHIVE
    with zipfile.ZipFile(target, 'x', compression=zipfile.ZIP_STORED) as archive:
        for name, data in files.items():
            write(folder / name, data)
            entry = zipfile.ZipInfo(name, (2026, 12, 31, 0, 0, 0))
            entry.create_system = 3
            entry.external_attr = 0o100644 << 16
            archive.writestr(entry, data)
    with zipfile.ZipFile(target) as archive:
        if archive.testzip() or archive.namelist() != list(files):
            raise ValueError('Archive validation failed')
        for name, data in files.items():
            if archive.read(name) != data:
                raise ValueError('Archive changed')
    files[ARCHIVE] = target.read_bytes()
    text = ''.join(digest(data) + '  ' + name + '\n' for name, data in files.items())
    write(folder / CATALOG, text.encode('ascii'))
    print(text, end='')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('folder', type=Path, help='New directory outside the source tree')
    parser.add_argument('--refresh', action='store_true', help='Refresh the local script pin after editing')
    args = parser.parse_args()
    package(args.folder, args.refresh)
