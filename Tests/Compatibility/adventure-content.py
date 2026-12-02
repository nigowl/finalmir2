#!/usr/bin/env python3
"""从现有版本一致性复制到隔离目录验证修复，不改源版本。"""
from pathlib import Path
import argparse,hashlib,json,os,re,shutil,socket,sqlite3,subprocess,tempfile,time,urllib.parse,urllib.request
parser=argparse.ArgumentParser(description=__doc__)
parser.add_argument('--program-root',type=Path,required=True)
parser.add_argument('--source-version',type=Path,required=True)
args=parser.parse_args();program=args.program_root.resolve();source=args.source_version.resolve()
root=Path(tempfile.mkdtemp(prefix='mir2-adventure.',dir='/private/tmp'));data=root/'version';data.mkdir()
print('EVIDENCE',root,flush=True)
shutil.copytree(source/'world',data/'world');(data/'runtime').mkdir();(data/'assets').mkdir()
# 只读复用素材子目录；清单、脚本和数据库均独立，不发素材写入请求。
for kind in ['libraries','maps','sounds']:(data/'assets'/kind).symlink_to(source/'assets'/kind,target_is_directory=True)
for name in ['manifest.json','import-report.json']:shutil.copy2(source/'assets'/name,data/'assets'/name)
with sqlite3.connect('file:'+str(source/'runtime/mir2.sqlite3')+'?mode=ro',uri=True) as origin,sqlite3.connect(data/'runtime/mir2.sqlite3') as target:origin.backup(target)
with sqlite3.connect(data/'runtime/mir2.sqlite3') as db:
    settings=json.loads(db.execute("select data from snapshots where name='companions/settings.json'").fetchone()[0]);settings['Value']['Settings']['Enabled']=False
    db.execute("update snapshots set data=? where name='companions/settings.json'",(json.dumps(settings).encode(),))
def port():
    with socket.socket() as sock:sock.bind(('127.0.0.1',0));return sock.getsockname()[1]
game,http=port(),port();address=f'http://127.0.0.1:{http}'
env=os.environ|{'MIR2_PROJECT_ROOT':str(program),'MIR2_DATA_ROOT':str(data),'MIR2_RUNTIME_ROOT':str(data/'runtime'),'MIR2_BIND_ADDRESS':'127.0.0.1','MIR2_GAME_PORT':str(game),'MIR2_RESOURCE_PORT':str(http),'MIR2_SERVER':address,'DOTNET_ENVIRONMENT':'Development','ASPNETCORE_ENVIRONMENT':'Development'}
runner=['dotnet',str(program/'Tests/Compatibility/bin/Debug/net8.0/Compatibility.dll')]
def run(flags,name):
    with (root/(name+'.log')).open('w') as log:result=subprocess.run(runner+flags,cwd=root,env=env,stdout=log,stderr=subprocess.STDOUT,timeout=240)
    output=(root/(name+'.log')).read_text();print(output[-1600:],flush=True);assert result.returncode==0,name
run(['--hero-skill-reload-fixture'],'fixture')
def audit(name):
    path=root/(name+'.json');run(['--world-content-audit',str(path)],name);return json.loads(path.read_text())
before=audit('before')
def hashes():
    with sqlite3.connect('file:'+str(data/'runtime/mir2.sqlite3')+'?mode=ro',uri=True) as db:return {n:hashlib.sha256(d).hexdigest() for n,d in db.execute('select name,data from snapshots')}
def files():return {str(p.relative_to(data/'world')):p.read_bytes() for p in (data/'world').rglob('*') if p.is_file()}
server=None
try:
    def start(name):
        global server
        log=(root/(name+'.log')).open('w');server=subprocess.Popen(['dotnet',str(program/'src/Server/bin/Debug/net8.0/Mir2.Server.dll')],cwd=root,env=env,stdout=log,stderr=subprocess.STDOUT)
        deadline=time.monotonic()+120
        while True:
            assert server.poll() is None,(root/(name+'.log')).read_text()[-2000:]
            try:
                with urllib.request.urlopen(address+'/health',timeout=2) as response:
                    if json.load(response)['ready']:break
            except OSError:pass
            assert time.monotonic()<deadline,'startup timeout';time.sleep(.2)
    def stop():
        global server
        server.terminate();server.wait(90);assert server.returncode==0;server=None
    start('server')
    headers={'Authorization':'Bearer '+(data/'runtime/admin.key').read_text().strip(),'X-Mir2-Version':hashlib.sha256(str(data).encode()).hexdigest().upper()}
    def api(path,method='GET',body=None):
        req=urllib.request.Request(address+path,method=method,data=None if body is None else json.dumps(body).encode(),headers=headers|{'Content-Type':'application/json'})
        with urllib.request.urlopen(req,timeout=150) as response:return json.load(response)
    daily=[q for q in before['Quests'] if '盟重日常委托' in q['FileName']];assert len(daily)==9
    definitions={q['Index']:api('/management/development/quests/'+str(q['Index'])) for q in daily}
    initial=files();initial_hashes=hashes()
    books=api('/management/development/hero-skill-books/prepare','POST',{});dailies=api('/management/development/mengchong-dailies/prepare','POST',{})
    assert books['skillBooks']>=0 and dailies['quests'] in (0,9),(books,dailies)
    print('Applied isolated content fixes',books,dailies,flush=True)
    after=audit('after')
    implemented=set(re.findall(r'Spell\.(\w+)',(program/'src/Server/Modules/Development/WorldDefinitions.HeroSkills.cs').read_text().split('public int')[0]))
    supported={m['Id'] for m in before['Magics'] if m['Spell'] in implemented};changed=0
    for a,b in zip(before['Books'],after['Books']):
        expected='NoHero' in a['Bind'].split(', ') and a['Shape'] in supported
        if expected:
            changed+=1;assert set(b['Bind'].split(', '))-{'None'} == set(a['Bind'].split(', '))-{'None','NoHero'}
        else:assert a==b
        assert a|{'Bind':b['Bind']}==b
    assert changed==books['skillBooks'] and before['Quests']==after['Quests'] and before['Npcs']==after['Npcs'] and before['Magics']==after['Magics']
    current=files();tokens=set();changed_files={p for p in initial if initial[p]!=current[p]}
    for q in daily:
        new=api('/management/development/quests/'+str(q['Index']));old=definitions[q['Index']]
        assert {k:v for k,v in new.items() if k!='version'}=={k:v for k,v in old.items() if k!='version'}
        path='Envir/Quests/'+q['FileName'].replace('\\','/')+'.txt';a=initial[path].decode('utf-8-sig');b=current[path].decode('utf-8-sig')
        strip=lambda text:re.sub(r'(?m)(^\[@TaskDescription\]\r?\n)[\s\S]*?(?=^\[@|\Z)','',text)
        assert strip(a)==strip(b),'quest tasks/rewards changed'
        tokens.add(re.search(r'\[@ItemTasks\]\s*\n([^\n]+) 3',b).group(1))
    drops={token:[] for token in tokens}
    for path,body in current.items():
        if not path.startswith('Envir/Drops/') or not path.endswith('.txt'):continue
        for line in body.decode('utf-8-sig').splitlines():
            parts=line.split()
            if len(parts)>1 and parts[1] in drops:drops[parts[1]].append(path)
    assert all(len(paths)==1 for paths in drops.values()),drops
    for tier in ['20','30','40']:assert len({v[0] for token,v in drops.items() if '盟重'+tier+'档' in token})==3
    areas={}
    for token,paths in drops.items():
        drop=paths[0][len('Envir/Drops/'):-4]
        ids={m['Index'] for m in before['Monsters'] if (m['DropPath'] or m['Name']).replace('\\','/')==drop}
        areas[token]={m['Index'] for m in before['Maps'] if not m['NoFight'] and not m['NoDropMonster'] and set(m['Respawns']) & ids}
    for tier in ['20','30','40']:
        group=[maps for token,maps in areas.items() if '盟重'+tier+'档' in token]
        assert all(group[i] and not group[i]&group[j] for i in range(3) for j in range(i+1,3)), 'daily maps overlap'
    assert all(p.startswith(('Envir/Drops/','Envir/Quests/MongchonProvince/MudWall/盟重日常委托/')) for p in changed_files)
    for name,value in initial_hashes.items():
        if name.startswith(('Accounts/','Guilds/')):assert hashes()[name]==value,'assets changed: '+name
    stable=files();saved=hashes();backups=set((data/'runtime/backups').glob('definitions-*'))
    assert api('/management/development/hero-skill-books/prepare','POST',{})=={'skillBooks':0}
    assert api('/management/development/mengchong-dailies/prepare','POST',{})=={'quests':0}
    assert files()==stable and hashes()==saved and set((data/'runtime/backups').glob('definitions-*'))==backups,'not idempotent'
    assert any((b/'mir2.sqlite3').exists() for b in backups) and any((b/'world').exists() for b in backups),'missing full/script backup'
    print('PASS exact book flags, nine separate drop sources, preserved IDs/rewards/assets, idempotence and full/script backups.',flush=True)
    path='Envir/NPCs/WhiteValley/Encampment/Captain.txt';document=api('/management/development/file?'+urllib.parse.urlencode({'path':path}))
    wrong='[@MAIN1]\n#SAY\nSET [526] 1\n';content=document['content'].replace('\r\n','\n')
    if wrong in content:
        api('/management/development/file','PUT',{'path':path,'version':document['version'],'content':content.replace(wrong,'[@MAIN1]\n#ACT\nSET [526] 1\nGOTO @MAIN2\n')});api('/management/restart','POST',{})
    assert '#SAY\nSET [526]' not in api('/management/development/file?'+urllib.parse.urlencode({'path':path}))['content']
    run(['--hero-skill-reload-session',str(game),str(root/'heroes.json')],'heroes')
    stop();start('server-restart');run(['--hero-skill-reload-session',str(game),str(root/'heroes.json'),'--verify-save'],'heroes-restart');stop()
    with sqlite3.connect('file:'+str(data/'runtime/mir2.sqlite3')+'?mode=ro',uri=True) as db:assert db.execute('pragma integrity_check').fetchone()[0]=='ok'
    (root/'result.json').write_text(json.dumps({'skillBooks':changed,'dailyQuests':9,'changedFiles':sorted(changed_files)},ensure_ascii=False,indent=2))
    print('PASS actual five-class TCP login/resummon and full restart, conserved shared assets, Chinese NPC repair and SQLite integrity.',flush=True)
finally:
    if server is not None:stop()
