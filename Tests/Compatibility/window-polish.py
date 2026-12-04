"""隔离原TCP/Godot：弹窗布局、公开行会、原版光标及鉴定与挂机并行。"""
import argparse
import json
import hashlib
import urllib.error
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
parser.add_argument('--improvements', action='store_true', help='仅验证按钮对齐、设置开关、陪玩招募、背包排列及接敌路径')
parser.add_argument('--guild-features', action='store_true', help='验证行会成员/权限对齐、仓库说明及穿云箭真实购买/烟花/确认传送')
parser.add_argument('--resume', type=Path, help='复用本脚本既有隔离版本，只继续原生及重启阶段')
parser.add_argument('--permissions-only', action='store_true', help='只验证本次无权限/部分权限/可管理职位的界面及越权拒绝')
parser.add_argument('--saved-only', action='store_true', help='只继续原版本完整重启后的恢复检查')
args = parser.parse_args()
program = args.program_root.resolve()
source = args.source_data.resolve()
root = args.resume.resolve() if args.resume else Path(tempfile.mkdtemp(prefix='mir2-heroes.presentation.windows.')).resolve()
assert '/mir2-heroes.presentation.' in str(root), 'resume must use an isolated presentation fixture'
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


def api(path, method='GET'):
    headers = {}
    if path.startswith('/management/'):
        headers = {'Authorization': 'Bearer ' + (data / 'runtime/admin.key').read_text().strip(),
            'X-Mir2-Version': hashlib.sha256(str(data).encode()).hexdigest().upper(), 'Content-Type': 'application/json'}
    request = urllib.request.Request(address + path, method=method, data=b'{}' if method == 'POST' else None, headers=headers)
    with urllib.request.urlopen(request, timeout=180 if method == 'POST' else 10) as response:
        return json.load(response)


process = log = recruiter = recruiter_log = None
starts = max([int(path.stem.split('-')[-1]) for path in root.glob('server-*.log')] or [0]) if args.resume else 0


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


def stop_recruiter(check=False):
    global recruiter, recruiter_log
    if recruiter is None:
        return
    (root / 'recruiter.ready.stop').write_text('停止隔离验证')
    recruiter.wait(30)
    recruiter_log.close()
    output = (root / 'recruiter.log').read_text()
    result = recruiter.returncode
    recruiter = recruiter_log = None
    if check:
        assert result == 0, output
        print(output[-3000:], flush=True)


try:
    if not args.resume:
        run(['dotnet', str(compat), '--fixture', str(data), '--trade-fixture', '--guild-fixture', '--skill-fixture'], 'fixture',
            env | {'MIR2_DATA_ROOT': str(source), 'MIR2_RUNTIME_ROOT': str(root / 'seed-runtime')})
        run(['dotnet', str(compat), '--window-polish-fixture'], 'window-fixture')
        run([godot, '--headless', '--editor', '--path', str(program / 'src/Client'), '--import', '--quit'], 'godot-import', timeout=90)
    start()
    assert api('/assets/manifest')['guildDirectory'] is True
    if args.guild_features and not args.resume:
        assert api('/assets/manifest')['guildRally'] is True
        api('/management/save', 'POST')
        with sqlite3.connect(data / 'runtime/mir2.sqlite3') as database:
            database.execute("CREATE TRIGGER reject_guild_rally BEFORE UPDATE ON snapshots WHEN NEW.name='Server.MirDB' AND NEW.data<>OLD.data BEGIN SELECT RAISE(ABORT,'guild rally failure'); END")
        try:
            api('/management/development/guild-rally/prepare', 'POST')
            raise AssertionError('failure injection did not reject installation')
        except urllib.error.HTTPError as error:
            assert error.code >= 400
        assert not any(item['name'] == '穿云箭' for item in api('/game/item-catalog')), 'failed installation leaked live item'
        with sqlite3.connect(data / 'runtime/mir2.sqlite3') as database:
            database.execute('DROP TRIGGER reject_guild_rally')
        installed = api('/management/development/guild-rally/prepare', 'POST')
        assert installed['added'] == 1 and installed['listed'] == 1 and installed['backup'], installed
        repeated = api('/management/development/guild-rally/prepare', 'POST')
        assert repeated['added'] == repeated['listed'] == 0 and not repeated['backup'], repeated
        stop()
        run(['dotnet', str(compat), '--guild-features-fixture'], 'guild-features-fixture')
        start()
        print('PASS protected installer: injected failure rollback, complete backup, original item definition, inherited shop price, idempotence and restart.', flush=True)
    directory = api('/game/guild-directory?page=2147483647')
    assert directory['total'] == 1 and directory['page'] == 0 and directory['items'][0]['leader'] == 'NativeGuildLead'
    assert set(directory['items'][0]) == {'id', 'name', 'level', 'members', 'capacity', 'leader', 'recruiter'}
    (root / 'public-guild-directory.json').write_text(json.dumps(directory, ensure_ascii=False, indent=2))
    if args.improvements:
        recruiter_log = (root / 'recruiter.log').open('w')
        recruiter = subprocess.Popen(['dotnet', str(compat), '--guild-application-recruiter', str(game), address, str(root / 'recruiter.ready')],
            cwd=root, env=env, stdout=recruiter_log, stderr=subprocess.STDOUT)
        deadline = time.monotonic() + 45
        while not (root / 'recruiter.ready').exists() or not api('/game/guild-directory')['items'][0]['recruiter']:
            assert recruiter.poll() is None, (root / 'recruiter.log').read_text()
            assert time.monotonic() < deadline, '陪玩招募者登录超时'
            time.sleep(.25)
    client = [godot, '--path', str(program / 'src/Client'), '--max-fps', '60', '--',
        '--server=' + address, f'--mir2-instance={program}:{data / "runtime"}:client', '--verify-window-polish', '--window-record=' + str(root / 'assets.json'),
        '--screenshot=' + str(root / 'client.png')]
    if args.permissions_only:
        client += ['--verify-guild-permissions-only']
    elif args.guild_features:
        client += ['--verify-guild-features']
    elif args.improvements:
        client += ['--verify-guild-improvements']
    if not args.saved_only:
        run(client, 'native-permissions' if args.permissions_only else 'native-resumed' if args.resume else 'native', timeout=300)
    stop_recruiter(check=True)
    if not args.permissions_only:
        if not args.saved_only:
            stop()
            start()
        run(client + ['--verify-window-polish-saved'], 'native-restart', timeout=120)
    stop()
    with sqlite3.connect(f'file:{data}/runtime/mir2.sqlite3?mode=ro', uri=True) as database:
        assert database.execute('pragma integrity_check').fetchone()[0] == 'ok'
    print('PASS 原生行会无权限、部分权限、权限编辑、实时撤销及服务端越权拒绝。' if args.permissions_only else
        'PASS 行会成员/权限对齐、原TCP模板/商城/穿云箭拒绝与确认/实际相邻传送、烟花、完整重启资产及SQLite。' if args.guild_features else
        'PASS 按钮对齐、设置开关、真实陪玩招募、背包重登/完整重启及接敌路径。' if args.improvements else
        'PASS 原TCP鉴定/战斗、行会邀请/入退会、弹窗/光标、完整重启资产及SQLite完整性。', flush=True)
finally:
    stop_recruiter()
    stop()
