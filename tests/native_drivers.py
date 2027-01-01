# SPDX-License-Identifier: BSD-3-Clause
"""Compile and run only user-space, synthetic Windows regression harnesses."""
from pathlib import Path
import argparse, shutil, subprocess, sys
root = Path(__file__).resolve().parents[1]
if sys.platform != 'win32' or not __debug__:
    sys.exit('Use x64 Windows, Python 3.11+, assertions on')
p = argparse.ArgumentParser(description=__doc__)
p.add_argument('zig',type=Path)
p.add_argument('output',type=Path)
p.add_argument('--radeon',type=Path,help='pristine N24Radeon src/kext directory')
p.add_argument('--fixtures',type=Path,help='read-only output of tests/prepare_hbr.py')
args = p.parse_args()
if bool(args.radeon) != bool(args.fixtures):
    p.error('provide both --radeon and --fixtures or neither')
zig, out = args.zig.resolve(), args.output.resolve()
assert subprocess.check_output([zig,'version'],text=True).strip() == '0.13.0'
out.mkdir(parents=True,exist_ok=False)
def run(cmd,cwd=out,timeout=180):
    subprocess.run(cmd,cwd=cwd,timeout=timeout,check=True)
jobs = [
    'input/tests/KeyboardSim.c','input/tests/MouseSim.c',
    'tests/SelectorCases.c','tests/BootMouseCases.c','tests/TransferCases.c','tests/PresentCases.c',
    'wireless/tests/AirSim.cpp','wireless/tests/TxSim.cpp','wireless/tests/FrameSim.cpp','wireless/tests/CoexSim.cpp',
    'wireless/tests/SurveySim.cpp','wireless/tests/PortCases.c','wireless/tests/RouteCases.c',
    'wireless/tests/PowerSim.cpp','bluetooth/tests/BtSim.cpp',
    'bluetooth/tests/BtEvents.cpp','bluetooth/tests/BtVersion.cpp',
    'bluetooth/tests/BtHandoff.cpp',
    'ethernet/tests/LinkSim.cpp','audio/tests/AudioSim.cpp',
    'processor/tests/PowerMeter.cpp']
for test in jobs:
    source = root / test
    binary = out / (source.stem+'.exe')
    cmd = [zig,'cc','-target','x86_64-windows-gnu','-O2','-Wall','-Werror','-UNDEBUG']
    if source.stem != 'SelectorCases':
        cmd += ['-Wextra']
    if source.suffix == '.cpp':
        cmd += ['-x','c++','-std=c++17','-fno-rtti','-fno-exceptions']
    else:
        cmd += ['-std=c11']
    if source.stem == 'PowerSim':
        cmd += ['-I',source.parent/'mock']
    print('Case',source.stem,flush=True)
    run(cmd+[source,'-o',binary])
    run([binary])
print('PASS',len(jobs),'simulation programs. No live drivers or devices.',flush=True)
if args.radeon:
    folder = out/'gpu'
    origin, fixtures = args.radeon.resolve(), args.fixtures.resolve()
    assert fixtures.is_dir() and (origin/'N24Report.hpp').is_file()
    assert not (origin/'GpuMatrix.cpp').exists()
    assert not out.is_relative_to(origin)
    shutil.copytree(origin,folder)
    run([sys.executable,'-B',root/'radeon/tests/prepare.py',folder])
    binary=folder/'GpuMatrix.exe'
    run([zig,'c++','-target','x86_64-windows-gnu','-std=c++17','-O1',
         '-UNDEBUG','-Itest','-I.','GpuMatrix.cpp','-o',binary],folder,300)
    run([binary,'lifetime'],fixtures)
    for kind in ('revisions','mixed','absent','unknown','different-vendor','topology','missing','positive','orders'):
        for platform in ('system','recovery'):
            print('Case',platform,kind,flush=True)
            run([binary,platform,kind],fixtures)
    print('PASS additional N24Radeon simulations on copies. No GPU or Metal execution.')
