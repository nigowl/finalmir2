"""隔离原TCP/Godot：弹窗布局、公开行会、原版光标及鉴定与挂机并行。"""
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
program = args.program_root.resolve()
source = args.source_data.resolve()
root = Path(tempfile.mkdtemp(prefix='mir2-heroes.presentation.windows.')).resolve()
data = root / 'version'
server = program / 'src/Server/bin/Debug/net8.0/Mir2.Server.dll'
compat = program / 'Tests/Compatibility/bin/Debug/net8.0/Compatibility.dll'
godot = os.environ.get('GODOT_BIN') or shutil.which('godot') or '/Applications/Godot_mono.app/Contents/MacOS/Godot'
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


def run(command, name, custom_env=None, timeout=180):
    with (root / (name + '.log')).open('w') as log:
        result = subprocess.run(command, cwd=root, env=custom_env or env, stdout=log, stderr=subprocess.STDOUT, timeout=timeout)
    output = (root / (name + '.log')).read_text()
    assert result.returncode == 0, name + '\n' + output[-10000:]
    assert 'ERROR:' not in output and 'FAIL' not in output, name + '\n' + output[-10000:]
    print(output[-3000:], flush=True)


def api(path):
    with urllib.request.urlopen(address + path, timeout=10) as response:
        return json.load(response)


process = log = None
starts = 0


def start():
    global process, log, starts
    starts += 1
    log = (root / f'server-{starts}.log').open('w')
    process = subprocess.Popen(['dotnet', str(server), f'--mir2-instance={program}:{data / "runtime"}:server'], cwd=root, env=env, stdout=log, stderr=subprocess.STDOUT)
    deadline = time.monotonic() + 120
    while time.monotonic() < deadline:
        assert process.poll() is None, (root / f'server-{starts}.log').read_text()[-5000:]
        try:
            if api('/health')['ready']:
                return
        except OSError:
            pass
        time.sleep(.25)
    raise AssertionError('隔离服务端启动超时')


def stop():
    global process, log
    if process is None:
        return
    process.terminate()
    process.wait(90)
    assert process.returncode == 0, (root / f'server-{starts}.log').read_text()[-5000:]
    process = None
    log.close()
    log = None


try:
    run(['dotnet', str(compat), '--fixture', str(data), '--trade-fixture', '--guild-fixture', '--skill-fixture'], 'fixture',
        env | {'MIR2_DATA_ROOT': str(source), 'MIR2_RUNTIME_ROOT': str(root / 'seed-runtime')})
    run(['dotnet', str(compat), '--window-polish-fixture'], 'window-fixture')
    run([godot, '--headless', '--editor', '--path', str(program / 'src/Client'), '--import', '--quit'], 'godot-import', timeout=90)
    start()
    assert api('/assets/manifest')['guildDirectory'] is True
    directory = api('/game/guild-directory?page=2147483647')
    assert directory['total'] == 1 and directory['page'] == 0 and directory['items'][0]['leader'] == 'NativeGuildLead'
    assert set(directory['items'][0]) == {'id', 'name', 'level', 'members', 'capacity', 'leader', 'recruiter'}
    (root / 'public-guild-directory.json').write_text(json.dumps(directory, ensure_ascii=False, indent=2))
    client = [godot, '--path', str(program / 'src/Client'), '--max-fps', '60', '--',
        '--server=' + address, f'--mir2-instance={program}:{data / "runtime"}:client', '--verify-window-polish', '--window-record=' + str(root / 'assets.json'),
        '--screenshot=' + str(root / 'client.png')]
    run(client, 'native', timeout=300)
    stop()
    start()
    run(client + ['--verify-window-polish-saved'], 'native-restart', timeout=120)
    stop()
    with sqlite3.connect(f'file:{data}/runtime/mir2.sqlite3?mode=ro', uri=True) as database:
        assert database.execute('pragma integrity_check').fetchone()[0] == 'ok'
    print('PASS 原TCP鉴定/战斗、行会邀请/入退会、弹窗/光标、完整重启资产及SQLite完整性。', flush=True)
finally:
    stop()
