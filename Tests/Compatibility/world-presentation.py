"""隔离原TCP/Godot：走跑步态、原尸体、冷缓存倒地、掉落过渡与正常重启。"""
import argparse
import hashlib
import http.server
import json
import os
from pathlib import Path
import shutil
import socket
import sqlite3
import subprocess
import tempfile
import threading
import time
import urllib.error
import urllib.parse
import urllib.request

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('--program-root', type=Path, required=True)
parser.add_argument('--source-data', type=Path, required=True)
args = parser.parse_args()
program, source = args.program_root.resolve(), args.source_data.resolve()
root = Path(tempfile.mkdtemp(prefix='mir2-world-presentation.')).resolve()
data = root / 'version'
compat = program / 'Tests/Compatibility/bin/Debug/net8.0/Compatibility.dll'
server = program / 'src/Server/bin/Debug/net8.0/Mir2.Server.dll'
godot = os.environ.get('GODOT_BIN') or shutil.which('godot') or '/Applications/Godot_mono.app/Contents/MacOS/Godot'
print('隔离证据：' + str(root), flush=True)


def port():
    with socket.socket() as listener:
        listener.bind(('127.0.0.1', 0))
        return listener.getsockname()[1]


game, resource = port(), port()
address = f'http://127.0.0.1:{resource}'
env = os.environ | {'MIR2_PROJECT_ROOT': str(program), 'MIR2_DATA_ROOT': str(data),
    'MIR2_RUNTIME_ROOT': str(data / 'runtime'), 'MIR2_BIND_ADDRESS': '127.0.0.1',
    'MIR2_GAME_PORT': str(game), 'MIR2_RESOURCE_PORT': str(resource),
    'MIR2_CLIENT_CACHE': str(root / 'cache'), 'MIR2_CLIENT_SETTINGS': str(root / 'settings.json'),
    'DOTNET_ENVIRONMENT': 'Development', 'ASPNETCORE_ENVIRONMENT': 'Development'}


def run(command, name, custom_env=None, timeout=180):
    with (root / (name + '.log')).open('w') as output:
        result = subprocess.run(command, cwd=root, env=custom_env or env, stdout=output, stderr=subprocess.STDOUT, timeout=timeout)
    log = (root / (name + '.log')).read_text()
    assert result.returncode == 0 and 'ERROR:' not in log and 'FAIL' not in log, name + '\n' + log[-10000:]
    print(log[-4500:], flush=True)
    return log


cold_requests = []


class Proxy(http.server.BaseHTTPRequestHandler):
    protocol_version = 'HTTP/1.1'

    def do_GET(self):
        path = urllib.parse.unquote(urllib.parse.urlsplit(self.path).path)
        query = urllib.parse.parse_qs(urllib.parse.urlsplit(self.path).query)
        index = int(query.get('index', ['-1'])[0])
        if path.endswith('/frame/Monster/103') and 144 <= index <= 223:
            cold_requests.append(index)
            time.sleep(.25)
        try:
            response = urllib.request.urlopen(address + self.path, timeout=30)
        except urllib.error.HTTPError as error:
            response = error
        with response:
            content = response.read()
            self.send_response(response.status)
            for header in ('Content-Type', 'X-Content-SHA256'):
                if response.headers.get(header):
                    self.send_header(header, response.headers[header])
            self.send_header('Content-Length', str(len(content)))
            self.end_headers()
            self.wfile.write(content)

    def log_message(self, *_args):
        pass


proxy = http.server.ThreadingHTTPServer(('127.0.0.1', 0), Proxy)
proxy_thread = threading.Thread(target=proxy.serve_forever, daemon=True)
proxy_thread.start()
process = server_log = None
starts = 0


def start():
    global process, server_log, starts
    starts += 1
    server_log = (root / f'server-{starts}.log').open('w')
    process = subprocess.Popen(['dotnet', str(server), f'--mir2-instance={program}:{data / "runtime"}:server'],
        cwd=root, env=env, stdout=server_log, stderr=subprocess.STDOUT)
    deadline = time.monotonic() + 120
    while time.monotonic() < deadline:
        assert process.poll() is None, (root / f'server-{starts}.log').read_text()[-5000:]
        try:
            with urllib.request.urlopen(address + '/health', timeout=3) as response:
                if json.load(response)['ready']:
                    return
        except OSError:
            pass
        time.sleep(.25)
    raise AssertionError('隔离服务端未就绪')


def stop():
    global process, server_log
    if process is None:
        return
    process.terminate()
    process.wait(90)
    assert process.returncode == 0, (root / f'server-{starts}.log').read_text()[-5000:]
    process = None
    server_log.close()
    server_log = None


try:
    run(['dotnet', str(compat), '--fixture', str(data)], 'fixture',
        env | {'MIR2_DATA_ROOT': str(source), 'MIR2_RUNTIME_ROOT': str(root / 'seed-runtime')})
    run([godot, '--headless', '--editor', '--path', str(program / 'src/Client'), '--import', '--quit'], 'godot-import', timeout=90)
    start()
    client = [godot, '--path', str(program / 'src/Client'), '--max-fps', '60', '--',
        '--server=' + f'http://127.0.0.1:{proxy.server_port}', f'--mir2-instance={program}:{data / "runtime"}:client',
        '--verify-world-presentation', '--world-record=' + str(root / 'snapshot.json'), '--screenshot=' + str(root / 'world.png')]
    log = run(client, 'native', timeout=240)
    assert 'PASS native world presentation:' in log and len(set(cold_requests)) >= 10, cold_requests
    stop()
    start()
    log = run(client + ['--world-presentation-saved'], 'native-restart', timeout=120)
    assert 'PASS native world presentation restart:' in log
    stop()
    with sqlite3.connect(f'file:{data}/runtime/mir2.sqlite3?mode=ro', uri=True) as database:
        assert database.execute('pragma integrity_check').fetchone()[0] == 'ok'
    report = {'result': 'passed', 'coldDelayMs': 250, 'coldDeathFrames': sorted(set(cold_requests)),
        'snapshotSha256': hashlib.sha256((root / 'snapshot.json').read_bytes()).hexdigest(), 'sqliteIntegrity': 'ok'}
    (root / 'verified.json').write_text(json.dumps(report, indent=2))
    print('PASS isolated original TCP, real Godot, delayed death frames, complete restart and SQLite integrity.', flush=True)
finally:
    stop()
    proxy.shutdown()
    proxy.server_close()
    proxy_thread.join(5)
    print('场景表现证据：' + str(root), flush=True)
