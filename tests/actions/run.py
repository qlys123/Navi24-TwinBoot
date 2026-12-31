# SPDX-License-Identifier: GPL-2.0-or-later
"""Rebuild two isolated tests of the desktop action handlers. No host device calls."""
import argparse
from pathlib import Path
import subprocess

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]


def read(name):
    path = ROOT / name
    if not path.is_file() or path.resolve() != path or not path.is_relative_to(ROOT):
        raise ValueError('Expected ordinary test input')
    return path.read_text(encoding='utf-8-sig')


def fragment(name):
    return read('tests/actions/' + name)


def between(source, start, end):
    if source.count(start) != 1 or source.count(end) != 1:
        raise ValueError('Unexpected source layout, review the extraction boundary')
    i = source.index(start)
    return source[i:source.index(end, i)]


def input_test():
    # Use the existing object and event doubles, retaining the production mapping
    # implementation and the event tap. Only the message targets are substitutes.
    parts = []
    for module in ('Keyboard', 'Mouse'):
        body = read('input/tests/' + module + 'Sim.c')
        head, _ = body.split('int main(void)')
        parts.append(head)
    application = read('input/InputDesk.c')
    actions = between(application, 'static bool checked', 'static void openSettings')
    actions += between(application, 'static void press', 'static R observe')
    rename = ('\n#undef CHECK\n#undef CF\n#undef API\n#undef TRY\n'
              '#define optional mouseOptional\n#define drop mouseDrop\n')
    combined = parts[0] + rename + parts[1] + '\n#undef drop\n#undef optional\n'
    return (combined + fragment('Controls.inc') +
            fragment('InputFlow.inc').replace('@@KEYS@@', actions)), 'input/tests'


def air_test():
    # Keep the single-job dispatcher and UI transitions intact. A deterministic
    # queue stands in for worker scheduling, and no host network is linked.
    application = read('wireless/app/AirDesk.c')
    dispatcher = read('wireless/app/AirWork.h')
    platform = read('wireless/app/AirPortSetup.h')
    guard = between(platform, 'enum PortResult', 'static int portMatches')
    body = dispatcher[dispatcher.index('enum Request'):].strip()
    ui = between(application, 'static void clearPending', 'static R popup')
    ui += between(application, 'static void resetMenu', 'static R menu(')
    ui += between(application, 'static B onClose', 'static void makeWindow')
    generated = (fragment('AirFlow.inc').replace('@@STUBS@@', fragment('Controls.inc'))
                 .replace('@@PORT@@', guard)
                 .replace('@@WORK@@', body).replace('@@APP@@', ui))
    forbidden = ['getaddrinfo(', 'KeyDerivation', 'IOServiceOpen(', 'SecItem',
                 'dlopen(', 'socket(', 'connect(', 'SCPreferences', 'AuthorizationCreate', 'SCNetwork']
    if any(s in generated for s in forbidden):
        raise ValueError('Update the simulated boundary before testing this version')
    return generated, 'wireless/app'


def main():
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument('zig', type=Path, help='Full path to a trusted Zig 0.13.0 executable')
    cli.add_argument('output', type=Path, help='New local directory')
    args = cli.parse_args()
    zig = args.zig.resolve(strict=True)
    folder = args.output.absolute()
    if folder != folder.resolve():
        raise ValueError('Use an ordinary local directory')
    folder.mkdir(parents=True, exist_ok=False)
    for name, build in [('InputFlow', input_test), ('AirFlow', air_test)]:
        text, includes = build()
        generated = folder / (name + '.c')
        binary = folder / (name + '.exe')
        if '@@' in text:
            raise ValueError('Unfilled test slot')
        with generated.open('xb') as stream:
            stream.write(text.encode())
        subprocess.run([zig, 'cc', '-std=c11', '-O2', '-Wall', '-Wextra',
                        '-Wno-unused-function', '-Wno-unused-variable', '-Wno-unused-parameter',
                        '-Werror', '-I', ROOT / includes, generated, '-o', binary],
                       check=True, cwd=folder)
        subprocess.run([binary], check=True, cwd=folder, timeout=30)


if __name__ == '__main__':
    main()
