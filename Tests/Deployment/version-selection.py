"""本地/发布入口版本选择、实际参数转发及缺失数据保护。"""
import json
import os
import pathlib
import shutil
import subprocess
import sys
import tempfile

repo = pathlib.Path(__file__).resolve().parents[2]
with tempfile.TemporaryDirectory(prefix='mir2-version-select-') as temporary:
    root = pathlib.Path(temporary) / 'project'
    (root / 'scripts').mkdir(parents=True)
    for name in ('start-server.sh', 'start-admin.sh', 'start-client.sh'):
        shutil.copy2(repo / name, root / name)
    shutil.copy2(repo / 'scripts/launch.sh', root / 'scripts/launch.sh')
    version = root / 'data/versions/复古'
    for name, data in (
        ('world/Configs/Setup.ini', b'[General]\n'),
        ('runtime/mir2.sqlite3', b'fixture'),
        ('assets/import-report.json', b'[]'),
    ):
        path = version / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(data)
    environment = {key: value for key, value in os.environ.items() if not key.startswith('MIR2_')}
    commands = (
        [str(root / 'start-server.sh'), '--data-version', '复古', '--check-data'],
        [str(root / 'start-admin.sh'), '--watch', '--data-version=复古', '--check-data'],
    )
    for command in commands:
        subprocess.run(command, cwd='/tmp', env=environment, check=True)
    subprocess.run([str(root / 'start-server.sh'), '--check-data'], cwd='/tmp',
                   env=environment | {'MIR2_VERSION': '复古'}, check=True)
    missing = subprocess.run([str(root / 'start-server.sh'), '--data-version', '不存在', '--check-data'],
                             cwd='/tmp', env=environment, text=True, capture_output=True)
    assert missing.returncode != 0 and '目录不存在' in missing.stderr
    assert not (root / 'data/versions/不存在').exists()
    server = root / 'server'
    server.mkdir()
    shutil.copy2(repo / 'scripts/deployment/start-version.sh', server / 'start.sh')
    (server / 'start.sh').chmod(0o755)
    (server / 'Mir2.Server').write_text('fixture')
    (server / 'Mir2.Server').chmod(0o755)
    subprocess.run([str(server / 'start.sh'), '--data-version', '复古', '--check-data'],
                   cwd='/tmp', env=environment, check=True)
    assert subprocess.run([str(server / 'start.sh'), '--data-version', '不存在', '--check-data'],
                          cwd='/tmp', env=environment, stdout=subprocess.DEVNULL,
                          stderr=subprocess.DEVNULL).returncode != 0
    invalid = subprocess.run([str(root / 'start-server.sh'), '--data-version', '../复古', '--check-data'],
                             cwd='/tmp', env=environment, text=True, capture_output=True)
    assert invalid.returncode != 0 and '单层目录名' in invalid.stderr
    assert not (version / 'runtime/processes').exists()
    shutil.copytree(version, version.with_name('default'))
    tools = root / 'tools'
    tools.mkdir()
    # 强制包含子脚本使用系统Bash；macOS的3.2会在nounset下拒绝直接展开空数组。
    (tools / 'bash').symlink_to('/bin/bash')
    stub = f'#!{sys.executable}\n' + '''import json, os, pathlib, sys
name = pathlib.Path(sys.argv[0]).name
if name == 'ps' or name == 'dotnet' and sys.argv[1:2] == ['build']:
    sys.exit(0)
if name == 'godot' and sys.argv[1:] == ['--version']:
    print('4.7.2.stable.mono')
else:
    print(json.dumps({'args': sys.argv[1:], 'data': os.environ['MIR2_DATA_ROOT']}))
'''
    for name in ('dotnet', 'godot', 'ps'):
        path = tools / name
        path.write_text(stub)
        path.chmod(0o755)
    environment.update(PATH=str(tools) + os.pathsep + environment['PATH'], GODOT_BIN=str(tools / 'godot'))

    def launch(script, arguments=(), version_name='default'):
        result = subprocess.run(['/bin/bash', str(script), *arguments], cwd='/tmp', env=environment,
                                text=True, capture_output=True, timeout=10)
        assert result.returncode == 0, result.stdout + result.stderr
        value = json.loads(result.stdout.splitlines()[-1])
        assert pathlib.Path(value['data']) == (root / 'data/versions' / version_name).resolve(), value
        return value['args']

    forwarded = ['--marker', '含 空格', '', '*']
    for role in ('server', 'admin', 'client'):
        script = root / f'start-{role}.sh'
        plain = launch(script)
        selected = launch(script, ['--data-version', '复古'], '复古')
        assert plain and all(plain) and len(plain) == len(selected), (plain, selected)
        if role == 'client':
            assert launch(script, ['--', *forwarded])[-5:] == forwarded + [plain[-1]]
        else:
            assert launch(script, forwarded) == plain + forwarded
    watch = launch(root / 'start-admin.sh', ['--watch'])
    assert watch[0] == 'watch' and watch[-1].startswith('--mir2-instance=')
    for role in ('server', 'admin'):
        folder = root / role
        folder.mkdir(exist_ok=True)
        shutil.copy2(repo / 'scripts/deployment/start-version.sh', folder / 'start.sh')
        (folder / 'start.sh').chmod(0o755)
        app = folder / ('Mir2.Server' if role == 'server' else 'Mir2.Admin')
        app.write_text(stub)
        app.chmod(0o755)
        assert launch(folder / 'start.sh') == []
        assert launch(folder / 'start.sh', ['--data-version', '复古'], '复古') == []
        assert launch(folder / 'start.sh', forwarded) == forwarded
print('PASS 系统Bash无参数默认default、三端/管理watch/发布参数转发、选版及缺失/路径保护。')
