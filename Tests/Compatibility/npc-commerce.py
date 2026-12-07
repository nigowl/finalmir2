"""隔离原TCP与Godot：制造、寄售、分页、重登和正常停服后的资产恢复。"""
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
parser.add_argument('--source-data', type=Path, required=True)
args = parser.parse_args()
program, source = args.program_root.resolve(), args.source_data.resolve()
root = Path(tempfile.mkdtemp(prefix='mir2-spatial.fix.commerce.', dir='/private/tmp'))
data = root / 'version'
compat = program / 'Tests/Compatibility/bin/Debug/net8.0/Compatibility.dll'
server = program / 'src/Server/bin/Debug/net8.0/Mir2.Server.dll'
godot = os.environ.get('GODOT_BIN') or '/Applications/Godot_mono.app/Contents/MacOS/Godot'
print('隔离证据：' + str(root), flush=True)

def port():
    with socket.socket() as listener:
        listener.bind(('127.0.0.1', 0))
        return listener.getsockname()[1]

game, http = port(), port()
address = f'http://127.0.0.1:{http}'
env = os.environ | {'MIR2_PROJECT_ROOT': str(program), 'MIR2_DATA_ROOT': str(data),
    'MIR2_RUNTIME_ROOT': str(data / 'runtime'), 'MIR2_BIND_ADDRESS': '127.0.0.1',
    'MIR2_GAME_PORT': str(game), 'MIR2_RESOURCE_PORT': str(http),
    'MIR2_CLIENT_CACHE': str(root / 'cache'), 'MIR2_CLIENT_SETTINGS': str(root / 'settings.json'),
    'DOTNET_ENVIRONMENT': 'Development', 'ASPNETCORE_ENVIRONMENT': 'Development'}

def run(command, name, custom_env=None):
    with (root / (name + '.log')).open('w') as log:
        result = subprocess.run(command, cwd=root, env=custom_env or env, stdout=log, stderr=subprocess.STDOUT, timeout=240)
    output = (root / (name + '.log')).read_text()
    assert result.returncode == 0 and 'ERROR:' not in output and 'FAIL' not in output, name + '\n' + output[-7000:]
    print(output[-1800:], flush=True)

process = log = None
starts = 0

def start():
    global process, log, starts
    starts += 1
    log = (root / f'server-{starts}.log').open('w')
    process = subprocess.Popen(['dotnet', str(server), f'--mir2-instance={program}:{data / "runtime"}:server'], cwd=root, env=env, stdout=log, stderr=subprocess.STDOUT)
    deadline = time.monotonic() + 100
    while time.monotonic() < deadline:
        assert process.poll() is None, (root / f'server-{starts}.log').read_text()[-4000:]
        try:
            with urllib.request.urlopen(address + '/health', timeout=2) as reply:
                if json.load(reply)['ready']:
                    return
        except OSError:
            pass
        time.sleep(.2)
    raise AssertionError('隔离服务端启动超时')

def stop():
    global process, log
    if process is None:
        return
    process.terminate()
    process.wait(90)
    assert process.returncode == 0, (root / f'server-{starts}.log').read_text()[-4000:]
    process = None
    log.close()
    log = None

try:
    run(['dotnet', str(compat), '--fixture', str(data), '--trade-fixture'], 'fixture',
        env | {'MIR2_DATA_ROOT': str(source), 'MIR2_RUNTIME_ROOT': str(root / 'seed-runtime')})
    run(['dotnet', str(compat), '--npc-commerce-fixture'], 'commerce-fixture')
    start()
    client = [godot, '--path', str(program / 'src/Client'), '--max-fps', '60', '--',
        '--server=' + address, f'--mir2-instance={program}:{data / "runtime"}:client', '--verify-npc-commerce',
        '--commerce-record=' + str(root / 'assets.json'), '--screenshot=' + str(root / 'client.png')]
    run(client, 'native-commerce')
    stop()
    with sqlite3.connect(f'file:{data}/runtime/mir2.sqlite3?mode=ro', uri=True) as database:
        assert database.execute('pragma integrity_check').fetchone()[0] == 'ok'
    start()
    run(client + ['--verify-commerce-saved'], 'native-commerce-saved')
    stop()
    print('PASS 制造与寄售原TCP、确认/取消/重复保护、分页、重登、重启及SQLite完整性。', flush=True)
finally:
    stop()
