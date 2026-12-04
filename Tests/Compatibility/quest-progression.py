#!/usr/bin/env python3
"""隔离检查成长主线、土城独占悬赏、保存回滚、真实TCP与原生商品列表。"""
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
import urllib.error
import urllib.request

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('--program-root', type=Path, required=True)
parser.add_argument('--source-version', type=Path, required=True)
parser.add_argument('--resume', type=Path)
parser.add_argument('--native', action='store_true')
args = parser.parse_args()
program, source = args.program_root.resolve(), args.source_version.resolve()
root = args.resume.resolve() if args.resume else Path(tempfile.mkdtemp(prefix='mir2-quest-progression.', dir='/private/tmp'))
assert '/mir2-quest-progression.' in str(root)
data = root/'version'
print('EVIDENCE', root, flush=True)
progress = json.loads((root/'progress.json').read_text()) if (root/'progress.json').exists() else {}
if not args.resume:
    shutil.copytree(source/'world', data/'world')
    (data/'runtime').mkdir(); (data/'assets').mkdir()
    for kind in ['libraries', 'maps', 'sounds']:
        (data/'assets'/kind).symlink_to(source/'assets'/kind, target_is_directory=True)
    for name in ['manifest.json', 'import-report.json']:
        shutil.copy2(source/'assets'/name, data/'assets'/name)
    with sqlite3.connect('file:'+str(source/'runtime/mir2.sqlite3')+'?mode=ro', uri=True) as origin, sqlite3.connect(data/'runtime/mir2.sqlite3') as db:
        origin.backup(db)
    with sqlite3.connect(data/'runtime/mir2.sqlite3') as db:
        row = db.execute("SELECT data FROM snapshots WHERE name='companions/settings.json'").fetchone()
        if row:
            settings = json.loads(row[0]); settings['Value']['Settings']['Enabled'] = False
            db.execute("UPDATE snapshots SET data=? WHERE name='companions/settings.json'", (json.dumps(settings).encode(),))

def mark(stage):
    progress[stage] = True
    (root/'progress.json').write_text(json.dumps(progress))

def port():
    with socket.socket() as sock:
        sock.bind(('127.0.0.1', 0)); return sock.getsockname()[1]

game, http = port(), port()
address = f'http://127.0.0.1:{http}'
env = os.environ | {'MIR2_PROJECT_ROOT': str(program), 'MIR2_DATA_ROOT': str(data), 'MIR2_RUNTIME_ROOT': str(data/'runtime'),
    'MIR2_GAME_PORT': str(game), 'MIR2_RESOURCE_PORT': str(http), 'MIR2_BIND_ADDRESS': '127.0.0.1', 'MIR2_SERVER': address,
    'MIR2_CLIENT_CACHE': str(root/'cache'), 'MIR2_CLIENT_SETTINGS': str(root/'settings.json')}
compat = program/'Tests/Compatibility/bin/Debug/net8.0/Compatibility.dll'
process = server_log = None

def run(command, name, timeout=240):
    with (root/(name+'.log')).open('w') as log:
        result = subprocess.run(command, cwd=root, env=env, stdout=log, stderr=subprocess.STDOUT, timeout=timeout)
    output = (root/(name+'.log')).read_text()
    assert result.returncode == 0, name+'\n'+output[-7000:]
    assert 'ERROR:' not in output and 'FAIL' not in output, name+'\n'+output[-7000:]
    print(output[-2000:], flush=True)

def api(path, method='GET'):
    headers = {'Authorization': 'Bearer '+(data/'runtime/admin.key').read_text().strip(),
        'X-Mir2-Version': hashlib.sha256(str(data).encode()).hexdigest().upper(), 'Content-Type': 'application/json'}
    request = urllib.request.Request(address+path, method=method, data=b'{}' if method == 'POST' else None, headers=headers)
    with urllib.request.urlopen(request, timeout=180) as response:
        return json.load(response)

def start():
    global process, server_log
    number = len(list(root.glob('server-*.log'))) + 1
    server_log = (root/f'server-{number}.log').open('w')
    process = subprocess.Popen(['dotnet', str(program/'src/Server/bin/Debug/net8.0/Mir2.Server.dll'),
        f'--mir2-instance={program}:{data/"runtime"}:server'], cwd=root, env=env, stdout=server_log, stderr=subprocess.STDOUT)
    deadline = time.monotonic()+180
    while True:
        assert process.poll() is None, (root/f'server-{number}.log').read_text()[-5000:]
        try:
            if json.load(urllib.request.urlopen(address+'/health', timeout=2))['ready']:
                return
        except OSError:
            pass
        assert time.monotonic() < deadline, 'startup timeout'
        time.sleep(.2)

def stop():
    global process, server_log
    if process is None:
        return
    api('/management/save', 'POST')
    process.terminate(); process.wait(90)
    assert process.returncode == 0, 'normal stop failed'
    process = None; server_log.close(); server_log = None

def audit(name):
    path = root/(name+'.json')
    run(['dotnet', str(compat), '--world-content-audit', str(path)], name)
    return json.loads(path.read_text())

try:
    if not progress.get('installed'):
        before = json.loads((root/'before.json').read_text()) if (root/'before.json').exists() else audit('before')
        start()
        if not progress.get('install-rollback'):
            original_files = {str(path.relative_to(data/'world')): path.read_bytes() for path in (data/'world').rglob('*') if path.is_file()}
            with sqlite3.connect(data/'runtime/mir2.sqlite3') as db:
                db.execute("CREATE TRIGGER reject_progression BEFORE UPDATE ON snapshots WHEN NEW.name='Server.MirDB' AND NEW.data<>OLD.data BEGIN SELECT RAISE(ABORT,'quest install failure'); END")
            try:
                api('/management/development/quest-progression/prepare', 'POST')
                raise AssertionError('injected install failure did not reject')
            except urllib.error.HTTPError as error:
                assert error.code == 500
            finally:
                with sqlite3.connect(data/'runtime/mir2.sqlite3') as db:
                    db.execute('DROP TRIGGER reject_progression')
            assert original_files == {str(path.relative_to(data/'world')): path.read_bytes() for path in (data/'world').rglob('*') if path.is_file()}, 'failed install changed scripts'
            mark('install-rollback')
        if not progress.get('mainline-installed'):
            assert api('/management/development/quest-progression/prepare', 'POST')['quests'] == 34
            mark('mainline-installed')
        if not progress.get('bounties-installed'):
            assert api('/management/development/town-bounties/prepare', 'POST')['quests'] == 20
            mark('bounties-installed')
        backups = len(list((data/'runtime/backups').iterdir()))
        for endpoint in ['quest-progression', 'town-bounties']:
            assert api('/management/development/'+endpoint+'/prepare', 'POST')['quests'] == 0
        assert len(list((data/'runtime/backups').iterdir())) == backups
        checks = api('/management/companions/world-checks')
        (root/'world-checks.json').write_text(json.dumps(checks, ensure_ascii=False, indent=2))
        stop(); after = audit('after')
        assert before['Items'] == after['Items'] and before['Monsters'] == after['Monsters'], 'quest install changed item/monster definitions'
        old = {quest['Index']: quest for quest in after['Quests']}
        assert all(quest == old[quest['Index']] for quest in before['Quests']), 'changed original quest definitions'
        added = [quest for quest in after['Quests'] if quest['Group'] == '成长主线' or quest['Group'].startswith('土城悬赏·')]
        assert len(added) == 54
        new_ids = {quest['Index'] for quest in added}
        assert not [quest for quest in checks['quests'] if quest['id'] in new_ids and quest['warnings']], 'new quest content audit warnings'
        mark('installed')
        print('PASS protected installs: 34 chain + 20 bounty templates, actual sources, fault rollback, idempotence and preserved original definitions.', flush=True)
    if not progress.get('fixture'):
        run(['dotnet', str(compat), '--quest-progression-fixture'], 'play-fixture'); mark('fixture')
    start()
    record = root/'assets.json'
    if not progress.get('played'):
        with sqlite3.connect(data/'runtime/mir2.sqlite3') as db:
            previous = dict(db.execute("SELECT name,data FROM snapshots WHERE name IN ('Server.MirADB','Server.TownBountyBoard')"))
        if record.exists():
            run(['dotnet', str(compat), '--quest-progression-session', str(game), str(record), '--verify-save', '--rollover-bounty'], 'real-tcp-resume')
        else:
            run(['dotnet', str(compat), '--quest-progression-session', str(game), str(record)], 'real-tcp')
        with sqlite3.connect(data/'runtime/mir2.sqlite3') as db:
            db.execute("CREATE TRIGGER reject_board_save BEFORE UPDATE ON snapshots WHEN NEW.name='Server.TownBountyBoard' BEGIN SELECT RAISE(ABORT,'bounty save failure'); END")
        try:
            api('/management/save', 'POST'); raise AssertionError('injected board save did not reject')
        except urllib.error.HTTPError as error:
            assert error.code == 500
        finally:
            with sqlite3.connect(data/'runtime/mir2.sqlite3') as db:
                db.execute('DROP TRIGGER reject_board_save')
        with sqlite3.connect(data/'runtime/mir2.sqlite3') as db:
            assert dict(db.execute("SELECT name,data FROM snapshots WHERE name IN ('Server.MirADB','Server.TownBountyBoard')")) == previous, 'failed save split accounts and board state'
        api('/management/save', 'POST'); mark('played')
    if args.native and not progress.get('native'):
        godot = os.environ.get('GODOT_BIN') or shutil.which('godot') or '/Applications/Godot_mono.app/Contents/MacOS/Godot'
        run([godot, '--headless', '--editor', '--path', str(program/'src/Client'), '--import', '--quit'], 'godot-import')
        active = next(name for name, state in json.loads(record.read_text()).items() if state['Active'])
        run([godot, '--path', str(program/'src/Client'), '--max-fps', '60', '--', '--server='+address,
            '--verify-list-polish', '--list-account='+active, '--screenshot='+str(root/'lists.png'),
            f'--mir2-instance={program}:{data/"runtime"}:client'], 'native-lists')
        mark('native')
    stop()
    if not progress.get('saved'):
        start(); run(['dotnet', str(compat), '--quest-progression-session', str(game), str(record), '--verify-save'], 'restart'); stop(); mark('saved')
    if not progress.get('expired'):
        run(['dotnet', str(compat), '--quest-progression-fixture', '--expire-bounty'], 'expire-fixture')
        start(); run(['dotnet', str(compat), '--quest-progression-session', str(game), str(record), '--verify-expired'], 'expired-restart'); stop(); mark('expired')
    with sqlite3.connect(data/'runtime/mir2.sqlite3') as db:
        assert db.execute('PRAGMA integrity_check').fetchone()[0] == 'ok'
    print('PASS isolated quest progression, exclusive bounty lifecycle, two complete restarts and SQLite integrity.', flush=True)
finally:
    if process is not None:
        process.terminate(); process.wait(90)
    if server_log is not None:
        server_log.close()
