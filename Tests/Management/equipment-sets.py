"""隔离套装API、原TCP、浏览器、Godot和完整重启；使用已独立构建的程序。"""
import argparse,hashlib,json,os,pathlib,socket,sqlite3,subprocess,tempfile,time,urllib.request,urllib.error
parser=argparse.ArgumentParser()
repo=pathlib.Path(__file__).resolve().parents[2]
parser.add_argument('--program-root',type=pathlib.Path,default=repo)
parser.add_argument('--source-version',type=pathlib.Path,default=repo/'data/versions/default')
parser.add_argument('--ui',action='store_true');parser.add_argument('--native',action='store_true')
args=parser.parse_args();program=args.program_root.resolve();root=pathlib.Path(tempfile.mkdtemp(prefix='mir2-sets-')).resolve();data=root/'version'
def port():
    with socket.socket() as sock:sock.bind(('127.0.0.1',0));return sock.getsockname()[1]
game,http,admin=port(),port(),port();address=f'http://127.0.0.1:{http}';children=[]
env=os.environ|{'MIR2_DATA_ROOT':str(data),'MIR2_RUNTIME_ROOT':str(data/'runtime'),'MIR2_GAME_PORT':str(game),'MIR2_RESOURCE_PORT':str(http),'MIR2_ADMIN_PORT':str(admin),'MIR2_SERVER':address,'ASPNETCORE_ENVIRONMENT':'Development','DOTNET_ENVIRONMENT':'Development'}
compat=program/'Tests/Compatibility/bin/Debug/net8.0/Compatibility.dll'
def run(extra,environment=env):subprocess.run(['dotnet',str(compat),*extra],cwd=root,env=environment,check=True,timeout=120)
def start(kind,phase):
    log=open(root/f'{kind}-{phase}.log','w');dll=program/f'src/{kind.title()}/bin/Debug/net8.0/Mir2.{kind.title()}.dll'
    process=subprocess.Popen(['dotnet',str(dll),f'--mir2-instance={program}:{data/"runtime"}:{kind}'],cwd=root,env=env,stdout=log,stderr=subprocess.STDOUT);children.append((process,log))
    endpoint=address+'/health' if kind=='server' else f'http://127.0.0.1:{admin}/health';deadline=time.monotonic()+90
    while True:
        assert process.poll() is None,(root/f'{kind}-{phase}.log').read_text()
        try:
            with urllib.request.urlopen(endpoint,timeout=2) as response:
                health=json.load(response)
                if kind!='server' or health['ready']:break
        except OSError:pass
        assert time.monotonic()<deadline;time.sleep(.2)
    return process
def stop(process):process.terminate();process.wait(90)
try:
    run(['--fixture',str(data),'--gm-fixture'],os.environ|{'MIR2_DATA_ROOT':str(args.source_version.resolve())})
    bootstrap=start('server','bootstrap');stop(bootstrap)
    run(['--equipment-set-fixture']);server=start('server','first')
    headers={'Authorization':'Bearer '+(data/'runtime/admin.key').read_text().strip(),'X-Mir2-Version':hashlib.sha256(str(data).encode()).hexdigest().upper(),'Content-Type':'application/json'}
    def api(method='GET',payload=None,custom=None):
        request=urllib.request.Request(address+'/management/equipment-sets',data=None if payload is None else json.dumps(payload).encode(),headers=headers if custom is None else custom,method=method)
        with urllib.request.urlopen(request,timeout=60) as response:return json.load(response)
    initial=api();assert initial['catalog']['sets']==[]
    ids=json.loads((data/'set-items.json').read_text())
    catalog={'schema':1,'sets':[{'id':1,'name':'套装回归','enabled':True,'items':ids,'bonuses':[
        {'pieces':4,'stats':{'values':{'HP':20,'HPDrainRatePercent':10}},'effects':1},
        {'pieces':6,'stats':{'values':{'HP':30}},'effects':8},
        {'pieces':7,'stats':{'values':{'HP':50}},'effects':18}]}]}
    saved=api('PUT',{'catalog':catalog,'version':initial['version']})
    for payload,custom in [({'catalog':catalog,'version':initial['version']},None),({'catalog':catalog,'version':saved['version']},headers|{'X-Mir2-Version':'wrong'})]:
        try:api('PUT',payload,custom);raise AssertionError('接受过期编辑或错误版本')
        except urllib.error.HTTPError as error:assert error.code in (400,409)
    assert api()['catalog']==saved['catalog']
    run(['--equipment-set-session',str(game),str(root/'assets.json')])
    if args.ui:
        admin_process=start('admin','ui')
        subprocess.run(['node',str(repo/'Tests/Management/equipment-sets.cjs'),str(root),f'http://127.0.0.1:{admin}'],cwd=repo,env=env,check=True,timeout=180);stop(admin_process)
    if args.native:
        godot=os.environ.get('GODOT_BIN','/Applications/Godot_mono.app/Contents/MacOS/Godot')
        with open(root/'native-import.log','w') as log:subprocess.run([godot,'--headless','--editor','--path',str(program/'src/Client'),'--import','--quit'],cwd=root,env=env,stdout=log,stderr=subprocess.STDOUT,check=True,timeout=90)
        with open(root/'native.log','w') as log:
            subprocess.run([godot,'--path',str(program/'src/Client'),'--max-fps','30','--',f'--server={address}','--verify-equipment-sets',f'--screenshot={root/"native.png"}'],cwd=root,env=env|{'MIR2_CLIENT_CACHE':str(root/'cache'),'MIR2_CLIENT_SETTINGS':str(root/'client.json')},stdout=log,stderr=subprocess.STDOUT,check=True,timeout=120)
        assert 'PASS native equipment sets:' in (root/'native.log').read_text(),(root/'native.log').read_text()
    stop(server);server=start('server','restarted');run(['--equipment-set-session',str(game),str(root/'assets.json'),'--verify-save']);stop(server)
    with sqlite3.connect(data/'runtime/mir2.sqlite3') as db:
        assert db.execute('pragma integrity_check').fetchone()[0]=='ok'
        assert db.execute("select count(*) from snapshots where name='settings/equipment-sets.json'").fetchone()[0]==1
    assert list((data/'runtime/backups').glob('admin-*/mir2.sqlite3'))
    print('PASS 套装API版本/冲突保护、在线同步、原TCP与SQLite完整重启。',flush=True)
finally:
    for process,log in reversed(children):
        if process.poll() is None:stop(process)
        log.close()
    print('Equipment set evidence: '+str(root),flush=True)
