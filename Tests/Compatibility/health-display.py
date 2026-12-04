#!/usr/bin/env python3
"""隔离原TCP/Godot：玩家名称、双方英雄精确血量及设置重启保存。"""
import argparse
import json
import os
from pathlib import Path
import shutil
import socket
import sqlite3
import subprocess
import tempfile
import time
import urllib.request

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('--program-root', type=Path, required=True)
parser.add_argument('--source-version', type=Path, required=True)
args = parser.parse_args()
program = args.program_root.resolve()
source = args.source_version.resolve()
root = Path(tempfile.mkdtemp(prefix='mir2-health.', dir='/private/tmp'))
data = root / 'version'
compat = program / 'Tests/Compatibility/bin/Release/net8.0/Compatibility.dll'
server = program / 'src/Server/bin/Release/net8.0/Mir2.Server.dll'
godot = os.environ.get('GODOT_BIN') or shutil.which('godot') or '/Applications/Godot_mono.app/Contents/MacOS/Godot'
print('EVIDENCE', root, flush=True)


def port():
    with socket.socket() as sock:
        sock.bind(('127.0.0.1', 0))
        return sock.getsockname()[1]


env = os.environ | {'MIR2_PROJECT_ROOT': str(program), 'MIR2_DATA_ROOT': str(data),
    'MIR2_RUNTIME_ROOT': str(data / 'runtime'), 'MIR2_BIND_ADDRESS': '127.0.0.1',
    'MIR2_GAME_PORT': str(port()), 'MIR2_RESOURCE_PORT': str(port()),
    'MIR2_CLIENT_SETTINGS': str(root / 'settings.json'), 'MIR2_CLIENT_CACHE': str(root / 'cache')}
for key in ['MIR2_LOGIN_ACCOUNT', 'MIR2_LOGIN_PASSWORD']:
    env.pop(key, None)
address = 'http://127.0.0.1:' + env['MIR2_RESOURCE_PORT']


def run(command, name, custom=None, timeout=240):
    with (root / (name + '.log')).open('w') as log:
        result = subprocess.run(command, cwd=root, env=custom or env, stdout=log, stderr=subprocess.STDOUT, timeout=timeout)
    output = (root / (name + '.log')).read_text()
    assert result.returncode == 0 and 'ERROR:' not in output and 'FAIL' not in output, name + '\n' + output[-8000:]
    print(name, output[-2000:], flush=True)
    return output


process = None
try:
    run(['dotnet', str(compat), '--fixture', str(data), '--skill-fixture', '--health-display-fixture'], 'fixture',
        env | {'MIR2_DATA_ROOT': str(source), 'MIR2_RUNTIME_ROOT': str(root / 'seed-runtime')})
    run([godot, '--headless', '--editor', '--path', str(program / 'src/Client'), '--import', '--quit'], 'import')
    for phase in ['first', 'saved']:
        with (root / ('server-' + phase + '.log')).open('w') as log:
            process = subprocess.Popen(['dotnet', str(server), f'--mir2-instance={program}:{data / "runtime"}:server'],
                cwd=root, env=env, stdout=log, stderr=subprocess.STDOUT)
            deadline = time.monotonic() + 120
            while True:
                assert process.poll() is None, (root / ('server-' + phase + '.log')).read_text()[-6000:]
                try:
                    with urllib.request.urlopen(address + '/health', timeout=2) as response:
                        if json.load(response)['ready']:
                            break
                except OSError:
                    pass
                assert time.monotonic() < deadline, 'server timeout'
                time.sleep(.2)
            output = run([godot, '--path', str(program / 'src/Client'), '--max-fps', '60', '--',
                '--verify-health-display', '--server=' + address, '--screenshot=' + str(root / 'native.png'),
                f'--mir2-instance={program}:{data / "runtime"}:client'] + (['--verify-health-save'] if phase == 'saved' else []), 'native-' + phase)
            assert ('PASS native player/hero health' if phase == 'first' else 'PASS native health/settings after full restart') in output
            process.terminate()
            process.wait(90)
            assert process.returncode == 0, 'server did not stop normally'
            process = None
        with sqlite3.connect('file:' + str(data / 'runtime/mir2.sqlite3') + '?mode=ro', uri=True) as db:
            assert db.execute('pragma integrity_check').fetchone()[0] == 'ok'
    print('PASS isolated health/name settings, exact peer/hero HP, real clicks, full restart and SQLite integrity.', flush=True)
finally:
    if process is not None:
        process.terminate()
        process.wait(90)
