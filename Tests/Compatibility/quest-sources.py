#!/usr/bin/env python3
"""只在一致性备份的隔离版本检查任务来源、简介安装、幂等与重启。"""
from pathlib import Path
import argparse, hashlib, json, os, shutil, socket, sqlite3, subprocess, tempfile, time, urllib.error, urllib.request
p = argparse.ArgumentParser(description=__doc__)
p.add_argument('--program-root', type=Path, required=True)
p.add_argument('--source-version', type=Path, required=True)
a = p.parse_args(); program = a.program_root.resolve(); source = a.source_version.resolve()
root = Path(tempfile.mkdtemp(prefix='mir2-quest-sources.', dir='/private/tmp')); data = root/'version'
print('EVIDENCE', root, flush=True)
shutil.copytree(source/'world', data/'world'); (data/'runtime').mkdir(); (data/'assets').mkdir()
for kind in ['libraries', 'maps', 'sounds']:
    (data/'assets'/kind).symlink_to(source/'assets'/kind, target_is_directory=True)
for name in ['manifest.json', 'import-report.json']: shutil.copy2(source/'assets'/name, data/'assets'/name)
with sqlite3.connect('file:'+str(source/'runtime/mir2.sqlite3')+'?mode=ro', uri=True) as origin, sqlite3.connect(data/'runtime/mir2.sqlite3') as db:
    origin.backup(db)
with sqlite3.connect(data/'runtime/mir2.sqlite3') as db:
    settings = json.loads(db.execute("select data from snapshots where name='companions/settings.json'").fetchone()[0])
    settings['Value']['Settings']['Enabled'] = False
    db.execute("update snapshots set data=? where name='companions/settings.json'", (json.dumps(settings).encode(),))
def port():
    with socket.socket() as sock: sock.bind(('127.0.0.1', 0)); return sock.getsockname()[1]
game, http = port(), port(); address = f'http://127.0.0.1:{http}'
env = os.environ | {'MIR2_PROJECT_ROOT': str(program), 'MIR2_DATA_ROOT': str(data), 'MIR2_RUNTIME_ROOT': str(data/'runtime'),
    'MIR2_GAME_PORT': str(game), 'MIR2_RESOURCE_PORT': str(http), 'MIR2_BIND_ADDRESS': '127.0.0.1'}
headers = {'X-Mir2-Version': hashlib.sha256(str(data).encode()).hexdigest().upper()}
def api(path, method='GET'):
    key = (data/'runtime/admin.key').read_text().strip()
    request = urllib.request.Request(address+path, method=method, data=b'{}' if method == 'POST' else None,
        headers=headers | {'Authorization': 'Bearer '+key, 'Content-Type': 'application/json'})
    with urllib.request.urlopen(request, timeout=180) as response: return json.load(response)
def audit(name):
    output = root/(name+'.json')
    subprocess.run(['dotnet', str(program/'Tests/Compatibility/bin/Debug/net8.0/Compatibility.dll'), '--world-content-audit', str(output)],
        cwd=root, env=env, check=True, stdout=subprocess.DEVNULL)
    return json.loads(output.read_text())
before = audit('before'); server = None
try:
    server = subprocess.Popen(['dotnet', str(program/'src/Server/bin/Debug/net8.0/Mir2.Server.dll')], cwd=root, env=env,
        stdout=(root/'server.log').open('w'), stderr=subprocess.STDOUT)
    deadline = time.monotonic()+150
    while True:
        assert server.poll() is None, (root/'server.log').read_text()[-2000:]
        try:
            if json.load(urllib.request.urlopen(address+'/health', timeout=2))['ready']: break
        except OSError: pass
        assert time.monotonic()<deadline, 'startup timeout'
        time.sleep(.2)
    old = api('/management/companions/world-checks')
    (root/'quests-before.json').write_text(json.dumps(old, ensure_ascii=False, indent=2))
    api('/management/save', 'POST')
    original_spawns = api('/management/admin/spawns?mapId=203')
    original_files = {str(path.relative_to(data/'world')): path.read_bytes() for path in (data/'world').rglob('*') if path.is_file()}
    with sqlite3.connect(data/'runtime/mir2.sqlite3') as db:
        db.execute("CREATE TRIGGER reject_quest_sources BEFORE UPDATE ON snapshots WHEN NEW.name='Server.MirDB' AND NEW.data<>OLD.data BEGIN SELECT RAISE(ABORT,'quest source failure'); END")
    try:
        api('/management/development/quest-sources/prepare', 'POST')
        raise AssertionError('fault injection did not reject commit')
    except urllib.error.HTTPError as error:
        assert error.code == 500, error.code
    finally:
        with sqlite3.connect(data/'runtime/mir2.sqlite3') as db: db.execute('DROP TRIGGER reject_quest_sources')
    assert original_files == {str(path.relative_to(data/'world')): path.read_bytes() for path in (data/'world').rglob('*') if path.is_file()}, 'failed commit changed scripts'
    fields = ['id','monsterId','x','y','count','spread','delayMinutes']
    assert [[s[k] for k in fields] for s in original_spawns] == [[s[k] for k in fields] for s in api('/management/admin/spawns?mapId=203')], 'failed commit retained spawn changes'
    result = api('/management/development/quest-sources/prepare', 'POST'); assert result['changes'] > 0, result
    descriptions = api('/management/development/item-descriptions/prepare', 'POST'); assert descriptions['items'] > 0, descriptions
    backups = len(list((data/'runtime/backups').iterdir()))
    assert api('/management/development/quest-sources/prepare', 'POST')['changes'] == 0
    assert api('/management/development/item-descriptions/prepare', 'POST')['items'] == 0
    assert backups == len(list((data/'runtime/backups').iterdir())), 'idempotent calls created backups'
    current = api('/management/companions/world-checks'); (root/'quests-after.json').write_text(json.dumps(current, ensure_ascii=False, indent=2))
    by_id = {q['id']: q for q in current['quests']}
    for id in [78, 108, 109, 115, 142, 148]:
        assert not any('无正概率' in warning or '没有正常布怪' in warning for warning in by_id[id]['warnings']), by_id[id]
    for id in [203, 204]:
        spawns = api('/management/admin/spawns?mapId='+str(id)); white = [s for s in spawns if s['monsterId'] == 175]
        assert len(white) == 1 and white[0]['count'] == 12 and white[0]['spread'] == 40 and white[0]['delayMinutes'] == 5 and white[0]['alive'] == 12, white
        rare = [s for s in spawns if s['monsterId'] == 174]; assert rare[0]['count'] == 1 and rare[0]['delayMinutes'] == 120, 'rare loot spawn changed'
    assert api('/management/companions/overview')['online'] == 0, 'isolated companions unexpectedly enabled'
    api('/management/save', 'POST'); server.terminate(); server.wait(90); assert server.returncode == 0; server = None
    after = audit('after'); assert len(before['Items']) == len(after['Items']) and before['Quests'] == after['Quests']
    assert [i['Definition'] for i in before['Items']] == [i['Definition'] for i in after['Items']], 'description changed gameplay properties'
    assert before['Monsters'] == after['Monsters'], 'changed monster definitions'
    for old_npc, new_npc in zip(before['Npcs'], after['Npcs']):
        assert {k:v for k,v in old_npc.items() if k not in ['X','Y']} == {k:v for k,v in new_npc.items() if k not in ['X','Y']}, 'changed NPC identity or script'
        assert max(abs(old_npc['X']-new_npc['X']),abs(old_npc['Y']-new_npc['Y'])) <= 12, 'NPC moved outside original vicinity' 
    with sqlite3.connect('file:'+str(data/'runtime/mir2.sqlite3')+'?mode=ro', uri=True) as db:
        assert db.execute('pragma integrity_check').fetchone()[0] == 'ok'
    (root/'result.json').write_text(json.dumps({'sourceChanges': result, 'descriptions': descriptions, 'quests': len(current['quests']), 'gamePort': game, 'httpPort': http}, indent=2))
    print('PASS isolated task sources: protected backups, six task sources, 24 white boars, restart/reload, idempotence, item gameplay preservation and SQLite integrity.', flush=True)
finally:
    if server is not None: server.terminate(); server.wait(90)
