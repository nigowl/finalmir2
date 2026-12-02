"""隔离构建、清档导出/启动和失败保护；--split 额外验证实际1GiB分卷。"""
import fcntl
import hashlib
import json
import os
import pathlib
import shutil
import socket
import sqlite3
import struct
import subprocess
import sys
import tempfile
import time
import urllib.request
import zipfile

repo = pathlib.Path(__file__).resolve().parents[2]
tests_directory = pathlib.Path(__file__).resolve().parents[1].name
reference = pathlib.Path(os.environ.get('MIR2_DATA_ROOT', repo / 'data/versions/default')).resolve()
root = pathlib.Path(tempfile.mkdtemp(prefix='mir2-export-test-')).resolve()
code = root / 'source'
env = {key: value for key, value in os.environ.items() if not key.startswith('MIR2_')}
secret = b'PrivacySentinel-should-never-export'


def run(command, **kwargs):
    result = subprocess.run(command, env=kwargs.pop('env', env), text=True,
                            stdout=subprocess.PIPE, stderr=subprocess.STDOUT, **kwargs)
    assert result.returncode == 0, result.stdout
    return result.stdout


def digest(directory):
    return {str(p.relative_to(directory)): hashlib.sha256(p.read_bytes()).hexdigest()
            for p in directory.rglob('*') if p.is_file()}


def port():
    with socket.socket() as probe:
        probe.bind(('127.0.0.1', 0))
        return probe.getsockname()[1]


def http(address, path, key=None):
    request = urllib.request.Request(address + path, headers={'Authorization': 'Bearer ' + key} if key else {})
    with urllib.request.urlopen(request, timeout=3) as response:
        return json.load(response)


try:
    run(['rsync', '-a', '--exclude=.git/', '--exclude=/data/', '--exclude=/build/',
         '--exclude=bin/', '--exclude=obj/', '--exclude=.godot/', '--exclude=.mono/', str(repo) + '/', str(code) + '/'])
    for project in ['scripts/VersionExport/VersionExport.csproj', tests_directory + '/Compatibility/Compatibility.csproj']:
        print(run(['dotnet', 'build', project, '-c', 'Release', '--nologo', '-v', 'quiet',
                   '--disable-build-servers'], cwd=code).strip(), flush=True)
    fixture = code / 'data/versions/待导出版本'
    fixture.parent.mkdir(parents=True)
    run(['dotnet', str(code / tests_directory / 'Compatibility/bin/Release/net8.0/Compatibility.dll'),
         '--fixture', str(fixture), '--guild-fixture'], cwd=root,
        env=env | {'MIR2_DATA_ROOT': str(reference)})
    for name in ['libraries', 'sounds']:
        (fixture / 'assets' / name).unlink()
        (fixture / 'assets' / name).mkdir()
    (fixture / 'assets/libraries/test.Lib').write_bytes(b'export-asset')
    (fixture / 'assets/sounds/test.wav').write_bytes(b'export-sound')
    original = fixture / 'import/Crystal Database'
    shutil.copytree(original, fixture / 'world')
    for name in ['Envir/NameLists/名单.txt', 'Envir/Values/进度.txt', 'Envir/Goods/1.msd',
                 'Envir/BannedIPs.txt', 'Envir/DisabledChars.txt', 'Exports/accounts.txt', 'Guilds/0.mgd']:
        path = fixture / 'world' / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(secret)
    setup = fixture / 'world/Configs/Setup.ini'
    setup.write_text(setup.read_text() + '\n[General]\nGMPassword=' + secret.decode() + '\n')
    (fixture / '.server.lock').touch()
    (fixture / 'runtime/backups').mkdir(parents=True)
    (fixture / 'runtime/admin.key').write_bytes(secret)
    (fixture / 'runtime/backups/old.sqlite3').write_bytes(secret)
    world = (original / 'Server.MirDB').read_bytes()
    assert world[-4:] == bytes(4)

    def string(value):
        assert len(value) < 128
        return bytes([len(value)]) + value

    territory = struct.pack('<ii', 1, 0) + string(b'Territory') + string(secret) * 3 + struct.pack('<iii', 0, 1, 0)
    owned_world = world[:-4] + struct.pack('<i', 1) + territory
    database = fixture / 'runtime/mir2.sqlite3'
    with sqlite3.connect(database) as db:
        db.executescript('CREATE TABLE snapshots(name TEXT PRIMARY KEY,data BLOB NOT NULL,updated_utc TEXT NOT NULL);'
                         'CREATE TABLE previous_snapshots(name TEXT PRIMARY KEY,data BLOB NOT NULL,updated_utc TEXT NOT NULL);'
                         'CREATE TABLE metadata(key TEXT PRIMARY KEY,value TEXT NOT NULL);'
                         "INSERT INTO metadata VALUES('seed_imported','private-source-path');")
        data = {'Server.MirDB': owned_world, 'Server.MirADB': (original / 'Server.MirADB').read_bytes(),
                'settings/item-prices.json': b'{"Schema":1,"Items":[]}',
                'settings/public-shop.json': '{"Schema":3,"Tabs":[{"Id":0,"Name":"测试商城","Products":[]}]}'.encode(),
                'settings/equipment-sets.json': b'{"Schema":1,"Sets":[]}',
                'companions/config.json': secret, 'Guilds/0.mgd': secret, 'Conquests/1.mcd': secret,
                'Envir/Goods/1.msd': secret, 'Server.MengchongDailyDay': secret}
        db.executemany('INSERT INTO snapshots VALUES(?,?,?)', [(k, v, 'fixture') for k, v in data.items()])
        db.executemany('INSERT INTO previous_snapshots VALUES(?,?,?)', [(k, secret, 'fixture') for k in data])
    before = digest(fixture)
    tool = ['dotnet', str(code / 'scripts/VersionExport/bin/Release/net8.0/VersionExport.dll')]
    variables = env | {'MIR2_PROJECT_ROOT': str(code)}

    def export(output, expected=None, extra_env=None):
        result = subprocess.run(tool + [str(fixture), str(output)], env=variables | (extra_env or {}),
                                cwd=root, text=True, stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
        if expected:
            assert result.returncode != 0 and expected in result.stdout, result.stdout
        else:
            assert result.returncode == 0, result.stdout
        return result.stdout

    output = root / '清档包'
    print(export(output).strip(), flush=True)
    assert digest(fixture) == before, '导出修改了源数据'
    menu = run(tool, cwd=root, env=variables, input='1\n')
    assert '选择要导出的版本编号' in menu
    assert len(list((code / 'build/exports').glob('*/version.zip'))) == 1
    export(output, '已存在')
    export(fixture / 'inside', '输出不能')
    export(root / 'runtime-override', 'MIR2_RUNTIME_ROOT', {'MIR2_RUNTIME_ROOT': str(root / 'other')})
    with (fixture / '.server.lock').open('rb+') as lock:
        fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        export(root / 'locked', '独占锁')
    link = fixture / 'assets/maps/linked.map'
    link.symlink_to(fixture / 'assets/maps/0.map')
    export(root / 'symlink', '符号链接')
    link.unlink()
    assert digest(fixture) == before, '失败保护修改了源数据'
    for corrupt, message in [(owned_world + b'unknown', '未知尾部'), (b'bad', '导出失败')]:
        with sqlite3.connect(database) as db:
            db.execute("UPDATE snapshots SET data=? WHERE name='Server.MirDB'", (corrupt,))
        export(root / ('invalid-' + str(len(corrupt))), message)
    with sqlite3.connect(database) as db:
        db.execute("UPDATE snapshots SET data=? WHERE name='Server.MirDB'", (owned_world,))
        db.execute("UPDATE snapshots SET data=? WHERE name='settings/public-shop.json'", (b'{"Schema":999}',))
    export(root / 'unknown-settings', '不支持的商城')
    with sqlite3.connect(database) as db:
        db.execute("UPDATE snapshots SET data=? WHERE name='settings/public-shop.json'", (data['settings/public-shop.json'],))
    fail_bin = root / 'fail-bin'
    fail_bin.mkdir()
    (fail_bin / 'zip').write_text('#!/bin/sh\nexit 9\n')
    (fail_bin / 'zip').chmod(0o755)
    export(root / 'zip-failed', 'ZIP 打包', {'PATH': str(fail_bin) + os.pathsep + env['PATH']})
    assert not (root / 'zip-failed').exists() and not list(root.glob('.export-*'))

    with zipfile.ZipFile(output / 'version.zip') as archive:
        assert archive.testzip() is None
        archive.extractall(root / 'restored')
    restored = root / 'restored' / fixture.name
    assert not (restored / 'import').exists()
    assert sorted(p.name for p in (restored / 'runtime').iterdir()) == ['mir2.sqlite3']
    assert all(secret not in p.read_bytes() for p in restored.rglob('*') if p.is_file()), '泄露了旧数据'
    assert (restored / 'world/Envir/NameLists/名单.txt').read_bytes() == b''
    assert (restored / 'world/Envir/Values/进度.txt').read_bytes() == b''
    gm = [line.split('=', 1)[1] for line in (restored / 'world/Configs/Setup.ini').read_text().splitlines()
          if line.startswith('GMPassword=')]
    assert gm and all(len(value) == 64 and int(value, 16) >= 0 for value in gm)
    with sqlite3.connect(restored / 'runtime/mir2.sqlite3') as db:
        rows = dict(db.execute('SELECT name,data FROM snapshots'))
        assert set(rows) == {'Server.MirDB', 'settings/item-prices.json', 'settings/public-shop.json', 'settings/equipment-sets.json'}
        assert rows['Server.MirDB'] == world, '静态世界定义发生变化'
        assert rows['settings/public-shop.json'] == data['settings/public-shop.json']
        assert rows['settings/equipment-sets.json'] == data['settings/equipment-sets.json']
        assert db.execute('SELECT count(*) FROM previous_snapshots').fetchone()[0] == 0
        assert db.execute('SELECT count(*) FROM metadata').fetchone()[0] == 0
        assert db.execute('PRAGMA integrity_check').fetchone()[0] == 'ok'
    variables = env | {'MIR2_DATA_ROOT': str(restored), 'MIR2_GAME_PORT': str(port()),
                       'MIR2_RESOURCE_PORT': str(port()), 'DOTNET_ENVIRONMENT': 'Production'}
    address = 'http://127.0.0.1:' + variables['MIR2_RESOURCE_PORT']
    with (root / 'server.log').open('w') as log:
        process = subprocess.Popen(['dotnet', str(code / 'src/Server/bin/Release/net8.0/Mir2.Server.dll'),
                                    f'--mir2-instance={code}:{restored}/runtime:server'], cwd=root,
                                   env=variables, stdout=log, stderr=subprocess.STDOUT)
        try:
            deadline = time.monotonic() + 90
            while time.monotonic() < deadline:
                assert process.poll() is None, (root / 'server.log').read_text()
                try:
                    if http(address, '/health')['ready']:
                        break
                except OSError:
                    pass
                time.sleep(.2)
            else:
                raise AssertionError('导出模板启动超时')
            key = (restored / 'runtime/admin.key').read_text().strip()
            assert key and key.encode() != secret
            assert http(address, '/management/admin/accounts', key) == []
            assert http(address, '/management/admin/guilds', key) == []
            with socket.create_connection(('127.0.0.1', int(variables['MIR2_GAME_PORT'])), timeout=3):
                pass
        finally:
            process.terminate()
            process.wait(timeout=65)
        assert process.returncode == 0, (root / 'server.log').read_text()
    print('清档模板启动、零账号/行会、实际TCP监听与正常保存退出通过。', flush=True)

    if '--split' in sys.argv:
        # 用真实不可压缩数据跨过固定1GiB阈值，不能只验证参数字符串。
        with (fixture / 'assets/libraries/large.Lib').open('wb') as file:
            for _ in range(1025):
                file.write(os.urandom(1024 * 1024))
        split = root / 'split'
        print(run([str(repo / 'export-version.sh'), str(fixture), str(split)], cwd=root).strip(), flush=True)
        assert (split / 'version.z01').stat().st_size == 1 << 30
        assert (split / 'version.zip').stat().st_size < 1 << 30
        print('实际1GiB ZIP分卷及合并CRC验证通过。', flush=True)
    print('导出、源文件保护、运行锁、路径/格式/失败清理检查通过。', flush=True)
except BaseException:
    print('失败现场保留：' + str(root), file=sys.stderr)
    raise
else:
    shutil.rmtree(root)
