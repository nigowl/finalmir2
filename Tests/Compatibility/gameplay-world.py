"""隔离玩法修订、真实Godot用途回收和完整重启资产检查。先在独立源码副本构建。"""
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

p = argparse.ArgumentParser(description=__doc__)
p.add_argument('--program-root', type=Path, required=True)
p.add_argument('--source-data', type=Path, required=True)
a = p.parse_args()
program, source = a.program_root.resolve(), a.source_data.resolve()
root = Path(tempfile.mkdtemp(prefix='mir2-gameplay-world.', dir='/private/tmp')).resolve()
data = root / 'version'
(data / 'runtime').mkdir(parents=True)
shutil.copytree(source / 'world', data / 'world')
(data / 'assets').mkdir()
for asset in (source / 'assets').iterdir():
    if asset.is_dir():
        (data / 'assets' / asset.name).symlink_to(asset.resolve(), target_is_directory=True)
    else:
        shutil.copy2(asset, data / 'assets' / asset.name)
with sqlite3.connect('file:' + str(source / 'runtime/mir2.sqlite3') + '?mode=ro', uri=True) as src, sqlite3.connect(data / 'runtime/mir2.sqlite3') as dst:
    src.backup(dst)
    key = 'companions/settings.json'
    row = dst.execute('select data from snapshots where name=?', (key,)).fetchone()
    if row:
        settings = json.loads(row[0])
        settings['Value']['Settings']['Enabled'] = False
        dst.execute('update snapshots set data=? where name=?', (json.dumps(settings).encode(), key))

def port():
    with socket.socket() as s:
        s.bind(('127.0.0.1', 0))
        return s.getsockname()[1]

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
    headers = {'Authorization': 'Bearer ' + (data / 'runtime/admin.key').read_text().strip(), 'X-Mir2-Version': hashlib.sha256(str(data).encode()).hexdigest().upper(), 'Content-Type': 'application/json'}
    for path in ['/management/save', '/management/stop']:
        request = urllib.request.Request(address + path, data=b'{}', headers=headers)
        with urllib.request.urlopen(request, timeout=120) as response:
            assert response.status == 200
    process.terminate()
    process.wait(90)
    assert process.returncode in (0, -15, 143), '隔离服务未正常退出'
    process = None

print('隔离证据：' + str(root), flush=True)
try:
    run(['dotnet', str(server), '--gameplay-world', '--check'], 'migration-preview')
    run(['dotnet', str(server), '--gameplay-world'], 'migration-install')
    run(['dotnet', str(compat), '--gameplay-audit', str(root / 'after.json')], 'world-audit')
    audit = json.loads((root / 'after.json').read_text())
    assert not audit['GeometryErrors'] and not audit['DropErrors']
    assert all(spawn['ValidCells'] for m in audit['Maps'] for spawn in m['Spawns'] if spawn['Count'])
    assert all(e['Movement']['SourceWalkable'] and e['Destination'] and e['Destination']['Walkable'] for m in audit['Maps'] if m['Index'] < 439 for e in m['Exits'])
    quests = {q['Index']: q for q in audit['Quests']}
    assert quests[74]['Class'] == 31 and quests[75]['RequiredQuest'] == 74 and quests[143]['Accept'] and quests[146]['Accept']
    run(['dotnet', str(compat), '--gameplay-recycle-fixture'], 'recycle-fixture')
    run([godot, '--headless', '--editor', '--path', str(program / 'src/Client'), '--import', '--quit'], 'godot-import', 120)
    start()
    command = [godot, '--path', str(program / 'src/Client'), '--max-fps', '30', '--', '--server=' + address, '--verify-gameplay-recycle', '--smoke-record=' + str(root / 'assets.json'), '--screenshot=' + str(root / 'native.png')]
    assert 'PASS native purpose recycling:' in run(command, 'native-recycle')
    stop()
    start()
    assert 'PASS native purpose recycling:' in run(command + ['--verify-recycle-saved'], 'native-restart')
    run([godot, '--path', str(program / 'src/Client'), '--max-fps', '30', '--', '--server=' + address, '--verify-resource-startup', '--screenshot=' + str(root / 'startup.png')], 'startup-assets', 150)
    stop()
    with sqlite3.connect(data / 'runtime/mir2.sqlite3') as database:
        assert database.execute('pragma integrity_check').fetchone()[0] == 'ok'
    (root / 'result.json').write_text(json.dumps({'passed': True, 'maps': len(audit['Maps']), 'monsters': len(audit['Monsters']), 'quests': len(audit['Quests']), 'recycleCount': 3, 'restartAssets': True}))
    print('PASS 玩法地形/入口/任务审计、真实Godot自动回收、金币/编号/保护、重启与冷启动素材。', flush=True)
finally:
    stop()
