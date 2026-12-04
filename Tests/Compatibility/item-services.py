"""隔离原TCP/Godot：物品拖入框、原物品服务、超重传送与英雄边框。"""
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
mode = parser.add_mutually_exclusive_group()
mode.add_argument('--presentation-only', action='store_true')
mode.add_argument('--equipment-slots-only', action='store_true')
mode.add_argument('--equipment-recycle-settings-only', action='store_true')
mode.add_argument('--interaction-only', action='store_true')
mode.add_argument('--hero-portrait-only', action='store_true')
args = parser.parse_args()
program = args.program_root.resolve()
source = args.source_data.resolve()
root = Path(tempfile.mkdtemp(prefix='mir2-heroes.presentation.services.')).resolve()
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
    run(['dotnet', str(compat), '--item-service-fixture'] + (['--item-presentation-fixture'] if args.presentation_only or args.equipment_slots_only or args.equipment_recycle_settings_only or args.interaction_only else []), 'service-fixture')
    if args.equipment_slots_only:
        run(['dotnet', str(compat), '--equipment-slot-fixture'], 'equipment-slot-fixture')
    if args.interaction_only:
        run(['dotnet', str(compat), '--interaction-fixture'], 'interaction-fixture')
    run([godot, '--headless', '--editor', '--path', str(program / 'src/Client'), '--import', '--quit'], 'godot-import', timeout=90)
    start()
    assert api('/assets/manifest')['npcItemServices'] is True
    base = [godot, '--path', str(program / 'src/Client'), '--max-fps', '60', '--',
        '--server=' + address, f'--mir2-instance={program}:{data / "runtime"}:client',
        '--screenshot=' + str(root / 'client.png')]
    if not args.presentation_only and not args.equipment_slots_only and not args.equipment_recycle_settings_only:
        run(base + ['--verify-hero-portrait'], 'native-hero-border', timeout=180)
        if args.hero_portrait_only:
            print('PASS 英雄头像、512px素材、血蓝环及原TCP交互专项。', flush=True)
            raise SystemExit(0)
    client = base + ['--verify-item-services', '--services-record=' + str(root / 'assets.json')]
    if args.interaction_only:
        run(client + ['--verify-item-presentation', '--verify-game-interactions'], 'native-game-interactions', timeout=180)
        run(client + ['--verify-item-presentation', '--verify-ui-polish'], 'native-ui-polish', timeout=300)
        run(client + ['--verify-item-presentation', '--verify-automatic-combat'], 'native-automatic-combat', timeout=180)
    elif args.equipment_slots_only:
        run(client + ['--verify-item-presentation', '--verify-equipment-slots'], 'native-equipment-slots', timeout=180)
        run(client + ['--verify-item-presentation', '--verify-item-rule-columns'], 'native-item-rule-columns', timeout=180)
    elif args.equipment_recycle_settings_only:
        run(client + ['--verify-item-presentation', '--verify-equipment-recycle-settings'], 'native-equipment-recycle-settings', timeout=180)
    elif args.presentation_only:
        admin_port = port()
        admin_env = env | {'MIR2_ADMIN_PORT': str(admin_port), 'MIR2_SERVER': address}
        with (root / 'admin.log').open('w') as admin_log:
            admin = subprocess.Popen(['dotnet', str(program / 'src/Admin/bin/Debug/net8.0/Mir2.Admin.dll')], cwd=root, env=admin_env, stdout=admin_log, stderr=subprocess.STDOUT)
            try:
                run(['node', str(program / 'Tests/Management/item-presentation.cjs'), str(root)], 'settings-browser', admin_env)
            finally:
                admin.terminate(); admin.wait(90)
        run(client + ['--verify-item-presentation'], 'native-presentation', timeout=240)
    else:
        run(client, 'native-services', timeout=300)
    if args.equipment_recycle_settings_only:
        stop()
        with sqlite3.connect(f'file:{data}/runtime/mir2.sqlite3?mode=ro', uri=True) as database:
            assert database.execute('pragma integrity_check').fetchone()[0] == 'ok'
        print('PASS 品质保护开关、选档、保存重开、资产及SQLite完整性。', flush=True)
        raise SystemExit(0)
    stop()
    start()
    if args.presentation_only:
        import hashlib
        request = urllib.request.Request(address + '/management/settings', headers={'Authorization': 'Bearer ' + (data / 'runtime/admin.key').read_text().strip(), 'X-Mir2-Version': hashlib.sha256(str(data).encode()).hexdigest().upper()})
        with urllib.request.urlopen(request) as response:
            assert json.load(response)['values']['autoIdentifyEquipmentDrops'] is True
    if args.presentation_only:
        with urllib.request.urlopen(request) as response:
            saved = json.load(response)
        update = urllib.request.Request(address + '/management/settings', data=json.dumps({'values': saved['values'] | {'autoIdentifyEquipmentDrops': False}, 'version': saved['version']}).encode(), method='PUT', headers=dict(request.headers) | {'Content-Type': 'application/json'})
        with urllib.request.urlopen(update) as response:
            assert json.load(response)['values']['autoIdentifyEquipmentDrops'] is False
    run(client + ['--verify-services-saved'] + (['--verify-drop-off'] if args.presentation_only else []), 'native-services-restart', timeout=180)
    if args.presentation_only:
        stop(); start()
        with urllib.request.urlopen(request) as response:
            assert json.load(response)['values']['autoIdentifyEquipmentDrops'] is False
        run(client + ['--verify-services-saved'], 'native-disabled-restart', timeout=120)
    stop()
    with sqlite3.connect(f'file:{data}/runtime/mir2.sqlite3?mode=ro', uri=True) as database:
        assert database.execute('pragma integrity_check').fetchone()[0] == 'ok'
    print('PASS ' + ('原商店购买/卖出/修理、精修HUD、设置说明/保存、真实反击/主动攻击/怪物归属及重启资产/SQLite。' if args.interaction_only else
        '人物/英雄双槽轮换、原穿戴拒绝、物品三列筛选批量勾选、保存重开与完整重启资产及SQLite完整性。' if args.equipment_slots_only else
        '物品展示、设置浏览器确认/取消/重置、自动鉴定重启持久化与资产一致。' if args.presentation_only else
        '原TCP单件/全部鉴定、修理/升级/出售/回收、挂机并行、超重传送、英雄完整边框与重启资产及SQLite完整性。'), flush=True)
finally:
    stop()
