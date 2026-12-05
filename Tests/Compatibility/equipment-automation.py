"""隔离原TCP/Godot：职业评分换装、损坏装备回收、修复神水商城与宠物瞬移。"""
import argparse
import hashlib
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
root = Path(tempfile.mkdtemp(prefix='mir2-gameplay-world.', dir='/private/tmp')).resolve()
data = root / 'version'
(data / 'runtime').mkdir(parents=True)
shutil.copytree(source / 'world', data / 'world')
(data / 'assets').mkdir()
for asset in (source / 'assets').iterdir():
    target = data / 'assets' / asset.name
    if asset.is_dir():
        target.symlink_to(asset.resolve(), target_is_directory=True)
    else:
        shutil.copy2(asset, target)
with sqlite3.connect('file:' + str(source / 'runtime/mir2.sqlite3') + '?mode=ro', uri=True) as original, sqlite3.connect(data / 'runtime/mir2.sqlite3') as copy:
    original.backup(copy)
    row = copy.execute('select data from snapshots where name=?', ('companions/settings.json',)).fetchone()
    if row:
        settings = json.loads(row[0])
        settings['Value']['Settings']['Enabled'] = False
        copy.execute('update snapshots set data=? where name=?', (json.dumps(settings).encode(), 'companions/settings.json'))

def port():
    with socket.socket() as sock:
        sock.bind(('127.0.0.1', 0))
        return sock.getsockname()[1]

http, game = port(), port()
address = f'http://127.0.0.1:{http}'
env = os.environ.copy()
for key in ['MIR2_LOGIN_ACCOUNT', 'MIR2_LOGIN_PASSWORD']:
    env.pop(key, None)
env.update(MIR2_PROJECT_ROOT=str(program), MIR2_DATA_ROOT=str(data), MIR2_RUNTIME_ROOT=str(data / 'runtime'), MIR2_GAME_PORT=str(game), MIR2_RESOURCE_PORT=str(http), MIR2_BIND_ADDRESS='127.0.0.1', MIR2_SERVER=address, MIR2_CLIENT_CACHE=str(root / 'cache'), MIR2_CLIENT_SETTINGS=str(root / 'settings.json'), DOTNET_ENVIRONMENT='Development', ASPNETCORE_ENVIRONMENT='Development')
server = program / 'src/Server/bin/Debug/net8.0/Mir2.Server.dll'
compat = program / 'Tests/Compatibility/bin/Debug/net8.0/Compatibility.dll'
godot = os.environ.get('GODOT_BIN') or '/Applications/Godot_mono.app/Contents/MacOS/Godot'

def run(command, name, timeout=240):
    with (root / (name + '.log')).open('w') as log:
        result = subprocess.run(command, cwd=program, env=env, stdout=log, stderr=subprocess.STDOUT, timeout=timeout)
    output = (root / (name + '.log')).read_text()
    assert result.returncode == 0 and 'ERROR:' not in output, name + '\n' + output[-6000:]
    print(name + ': ' + '\n'.join(line for line in output.splitlines() if line.startswith('PASS')), flush=True)
    return output

process = None
starts = 0

def api(path, post=False):
    headers = {'Authorization': 'Bearer ' + (data / 'runtime/admin.key').read_text().strip(), 'X-Mir2-Version': hashlib.sha256(str(data).encode()).hexdigest().upper(), 'Content-Type': 'application/json'}
    request = urllib.request.Request(address + path, data=b'{}' if post else None, headers=headers)
    with urllib.request.urlopen(request, timeout=120) as response:
        return json.load(response)

def start():
    global process, starts
    starts += 1
    with (root / f'server-{starts}.log').open('w') as log:
        process = subprocess.Popen(['dotnet', str(server)], cwd=program, env=env, stdout=log, stderr=subprocess.STDOUT)
    deadline = time.monotonic() + 120
    while True:
        assert process.poll() is None, (root / f'server-{starts}.log').read_text()[-6000:]
        try:
            if json.load(urllib.request.urlopen(address + '/health', timeout=2))['ready']:
                return
        except OSError:
            pass
        assert time.monotonic() < deadline, '隔离服务启动超时'
        time.sleep(.25)

def stop():
    global process
    if process is None or process.poll() is not None:
        return
    api('/management/save', True)
    api('/management/stop', True)
    process.terminate()
    process.wait(90)
    process = None

try:
    print('Evidence: ' + str(root), flush=True)
    run(['dotnet', str(compat), '--gameplay-recycle-fixture'], 'fixture')
    run([godot, '--headless', '--editor', '--path', str(program / 'src/Client'), '--import', '--quit'], 'godot-import', 120)
    start()
    for _ in range(2):
        result = api('/management/development/repair-water/prepare', True)
        assert result['added'] == result['listed'] == 0, result
    command = [godot, '--path', str(program / 'src/Client'), '--max-fps', '30', '--', '--server=' + address, '--verify-equipment-automation', '--smoke-record=' + str(root / 'assets.json'), '--screenshot=' + str(root / 'native.png')]
    assert 'PASS native equipment automation:' in run(command, 'native-equipment')
    stop()
    start()
    assert 'PASS native equipment restart:' in run(command + ['--verify-equipment-saved'], 'native-restart')
    run([godot, '--path', str(program / 'src/Client'), '--max-fps', '30', '--', '--server=' + address, '--verify-resource-startup', '--screenshot=' + str(root / 'startup.png')], 'startup-assets', 150)
    stop()
    with sqlite3.connect(data / 'runtime/mir2.sqlite3') as database:
        assert database.execute('pragma integrity_check').fetchone()[0] == 'ok'
    (root / 'result.json').write_text(json.dumps({'passed': True, 'equipmentAndRecycle': True, 'repairWaterPurchase': True, 'petTeleportDrawn': True, 'restartAssets': True, 'sqliteIntegrity': 'ok'}))
    print('PASS 职业换装/截图回收/全身修复及商城/宠物瞬移与真实拾取/完整重启资产。', flush=True)
finally:
    stop()
