#!/usr/bin/env python3
"""衣服性别：隔离数据迁移、原TCP人物/英雄穿戴和完整重启。"""
import argparse,concurrent.futures,hashlib,json,os,pathlib,shutil,socket,sqlite3,subprocess,tempfile,time,urllib.request
p=argparse.ArgumentParser();p.add_argument('--program-root',type=pathlib.Path,required=True);p.add_argument('--source-data',type=pathlib.Path,required=True);a=p.parse_args();program=a.program_root.resolve();source=a.source_data.resolve()
root=pathlib.Path(tempfile.mkdtemp(prefix='mir2-armour-genders-')).resolve();os.chmod(root,0o700);data=root/'version';data.mkdir();(data/'runtime').mkdir();shutil.copytree(source/'world',data/'world');os.symlink(source/'assets',data/'assets',target_is_directory=True)
database=data/'runtime/mir2.sqlite3'
with sqlite3.connect(f'file:{source}/runtime/mir2.sqlite3?mode=ro',uri=True) as s,sqlite3.connect(database) as t:s.backup(t)
os.chmod(database,0o600)
dll=program/'src/Server/bin/Debug/net8.0/Mir2.Server.dll';compat=program/'Tests/Compatibility/bin/Debug/net8.0/Compatibility.dll'
env=os.environ|{'MIR2_DATA_ROOT':str(data),'MIR2_RUNTIME_ROOT':str(data/'runtime'),'DOTNET_ENVIRONMENT':'Development','ASPNETCORE_ENVIRONMENT':'Development'}
plan=json.loads((program/'src/Server/Modules/Development/ArmourGenderRevision.json').read_text())
def snapshots():
 with sqlite3.connect(database) as c:
  assert c.execute('pragma integrity_check').fetchone()[0]=='ok'
  return {t:{n:(hashlib.sha256(b).hexdigest(),u) for n,b,u in c.execute(f'select name,data,updated_utc from {t}')} for t in ['snapshots','previous_snapshots']}
def files():return {str(f.relative_to(data/'world')):hashlib.sha256(f.read_bytes()).hexdigest() for f in (data/'world').rglob('*') if f.is_file()}
def migrate(check=False,success=True):
 r=subprocess.run(['dotnet',str(dll),'--armour-genders']+(['--check'] if check else []),cwd=root,env=env,text=True,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,timeout=90)
 (root/('check.log' if check else 'apply.log')).write_text(r.stdout);assert (r.returncode==0)==success,r.stdout[-5000:]
before=snapshots();world=files();migrate(True);assert snapshots()==before and files()==world
with sqlite3.connect(database) as c:c.executescript("CREATE TRIGGER reject_gender BEFORE UPDATE ON snapshots WHEN OLD.name='Server.MirDB' BEGIN SELECT RAISE(ABORT,'gender rollback'); END;")
migrate(success=False);assert snapshots()==before and files()==world
with sqlite3.connect(database) as c:c.execute('DROP TRIGGER reject_gender')
migrate();after=snapshots();assert {k:v for k,v in before['snapshots'].items() if k!='Server.MirDB'}=={k:v for k,v in after['snapshots'].items() if k!='Server.MirDB'};assert files()==world
count=len(list((data/'runtime/backups').glob('armour-genders-*')));migrate();assert snapshots()==after and len(list((data/'runtime/backups').glob('armour-genders-*')))==count
for backup in (data/'runtime/backups').glob('armour-genders-*/mir2.sqlite3'):
 with sqlite3.connect(backup) as c:
  assert c.execute('pragma integrity_check').fetchone()[0]=='ok'
  assert {n:hashlib.sha256(b).hexdigest() for n,b in c.execute('select name,data from snapshots')}=={n:v[0] for n,v in before['snapshots'].items()}
with sqlite3.connect(database) as c:
 (root/'corrected-world.bin').write_bytes(c.execute("select data from snapshots where name='Server.MirDB'").fetchone()[0])
 row=c.execute("select data from snapshots where name='companions/settings.json'").fetchone()
 if row:
  config=json.loads(row[0]);config['Value']['Enabled']=False;c.execute("update snapshots set data=? where name='companions/settings.json'",(json.dumps(config).encode(),))
print('PASS 24项性别迁移、预检只读、故障回滚、幂等、完整备份及其他快照/world文件保持。',flush=True)
def port():
 with socket.socket() as s:s.bind(('127.0.0.1',0));return s.getsockname()[1]
http,game=port(),port();url=f'http://127.0.0.1:{http}';env|={'MIR2_RESOURCE_PORT':str(http),'MIR2_GAME_PORT':str(game),'MIR2_SERVER':url};child=None;log=None
try:
 def start(phase):
  global child,log
  log=open(root/f'{phase}.log','w');child=subprocess.Popen(['dotnet',str(dll)],cwd=root,env=env,stdout=log,stderr=subprocess.STDOUT);deadline=time.monotonic()+90
  while True:
   assert child.poll() is None,(root/f'{phase}.log').read_text()[-6000:]
   try:
    with urllib.request.urlopen(url+'/health',timeout=2) as r:
     if json.load(r)['ready']:break
   except OSError:pass
   assert time.monotonic()<deadline;time.sleep(.2)
 def stop():
  global child
  child.terminate();assert child.wait(90)==0;log.close();child=None
 start('full-version')
 headers={'Authorization':'Bearer '+(data/'runtime/admin.key').read_text().strip(),'X-Mir2-Version':hashlib.sha256(str(data).encode()).hexdigest().upper()}
 def api(route):
  with urllib.request.urlopen(urllib.request.Request(url+route,headers=headers),timeout=20) as r:return json.load(r)
 catalog=api('/game/item-catalog');armour=[i for i in catalog if i['type']==2];assert len(armour)==180
 def check_item(entry):
  row=api('/management/admin/items/'+str(entry['index']));name=row['internalName'];expected=1 if '（男）' in name else 2 if '（女）' in name else {1393:1,1394:1,1395:2,1396:2}.get(row['id'])
  assert expected is not None and row['requiredGender']==expected,(row['id'],row['name'],row['requiredGender']);return row
 with concurrent.futures.ThreadPoolExecutor(max_workers=8) as e:rows=list(e.map(check_item,armour))
 assert next(i for i in rows if i['id']==1608)['name']=='玄灵昆仑宝甲'
 assert next(i for i in rows if i['id']==1602)['name']=='玄灵昆仑宝衣'
 (root/'all-armour.json').write_text(json.dumps(rows,ensure_ascii=False,indent=2));stop();print('PASS 全部180项衣服性别API及昆仑男甲/女衣名称保持。',flush=True)
 # 新建空场景夹具，不读取或改动源版账户。
 data=root/'tcp';env|={'MIR2_DATA_ROOT':str(data),'MIR2_RUNTIME_ROOT':str(data/'runtime')}
 subprocess.run(['dotnet',str(compat),'--fixture',str(data),'--gm-fixture'],cwd=root,env=os.environ|{'MIR2_DATA_ROOT':str(source)},check=True,timeout=90)
 start('tcp-bootstrap');stop()
 subprocess.run(['dotnet',str(compat),'--armour-gender-fixture',str(root/'corrected-world.bin')],cwd=root,env=env,check=True,timeout=90)
 for phase in ['tcp-first','tcp-restored']:
  start(phase);subprocess.run(['dotnet',str(compat),'--armour-gender-session',str(game),str(root/'assets.json')],cwd=root,env=env,check=True,timeout=90);stop()
 print('PASS 衣服性别原TCP拒绝/成功、人物英雄目标、资产和完整重启。',flush=True)
finally:
 if child is not None:child.terminate();child.wait(90);log.close()
 print('Armour fixture: '+str(root),flush=True)
