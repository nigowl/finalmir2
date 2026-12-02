#!/usr/bin/env python3
"""显式迁移的隔离回归：不修改源版本，不在正式输出目录构建。"""
import argparse,concurrent.futures,hashlib,json,os,pathlib,shutil,socket,sqlite3,subprocess,tempfile,time,urllib.request
p=argparse.ArgumentParser();p.add_argument('--program-root',type=pathlib.Path,required=True);p.add_argument('--source-data',type=pathlib.Path,required=True);a=p.parse_args()
program=a.program_root.resolve();source=a.source_data.resolve();root=pathlib.Path(tempfile.mkdtemp(prefix='mir2-classic-')).resolve();os.chmod(root,0o700);data=root/'version';data.mkdir();(data/'runtime').mkdir()
shutil.copytree(source/'world',data/'world');os.symlink(source/'assets',data/'assets',target_is_directory=True)
database=data/'runtime/mir2.sqlite3'
with sqlite3.connect(f'file:{source}/runtime/mir2.sqlite3?mode=ro',uri=True) as s,sqlite3.connect(database) as t:s.backup(t)
os.chmod(database,0o600)
dll=program/'src/Server/bin/Debug/net8.0/Mir2.Server.dll'
env=os.environ|{'MIR2_DATA_ROOT':str(data),'MIR2_RUNTIME_ROOT':str(data/'runtime'),'DOTNET_ENVIRONMENT':'Development','ASPNETCORE_ENVIRONMENT':'Development'}
plan=json.loads((program/'src/Server/Modules/Development/ClassicEquipmentRevision.json').read_text())
def hash_bytes(value):return hashlib.sha256(value).hexdigest()
def snapshot():
 with sqlite3.connect(database) as c:
  assert c.execute('PRAGMA integrity_check').fetchone()[0]=='ok'
  return {t:{n:(hash_bytes(b),u) for n,b,u in c.execute(f'SELECT name,data,updated_utc FROM {t}')} for t in ['snapshots','previous_snapshots']}
def files():return {str(f.relative_to(data/'world')):hash_bytes(f.read_bytes()) for f in (data/'world').rglob('*') if f.is_file()}
def run(check=False,success=True):
 r=subprocess.run(['dotnet',str(dll),'--classic-equipment']+(['--check'] if check else []),cwd=root,env=env,text=True,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,timeout=90)
 (root/('migration-check.log' if check else 'migration-apply.log')).write_text(r.stdout)
 assert (r.returncode==0)==success,r.stdout[-5000:]
 return r.stdout
before=snapshot();world=files();run(True);assert snapshot()==before and files()==world
with sqlite3.connect(database) as c:c.executescript("CREATE TRIGGER reject_classic BEFORE UPDATE ON snapshots WHEN OLD.name='Server.MirDB' BEGIN SELECT RAISE(ABORT,'classic rollback check'); END;")
run(success=False);assert snapshot()==before and files()==world
with sqlite3.connect(database) as c:c.execute('DROP TRIGGER reject_classic')
print('PASS 预检只读、SQLite写入故障整批回滚及世界文件保持。',flush=True)
result=run();after=snapshot();assert before['snapshots']['Server.MirDB']!=after['snapshots']['Server.MirDB']
assert {k:v for k,v in before['snapshots'].items() if k!='Server.MirDB'}=={k:v for k,v in after['snapshots'].items() if k!='Server.MirDB'}
assert files()==world
backup_count=len(list((data/'runtime/backups').glob('classic-equipment-*')))
run();assert snapshot()==after and len(list((data/'runtime/backups').glob('classic-equipment-*')))==backup_count
# 回滚测试产生的备份和成功备份均必须能完整读回，不仅检查文件存在。
for backup in (data/'runtime/backups').glob('classic-equipment-*/mir2.sqlite3'):
 with sqlite3.connect(backup) as c:
  assert c.execute('PRAGMA integrity_check').fetchone()[0]=='ok'
  assert {n:hash_bytes(b) for n,b in c.execute('select name,data from snapshots')}=={n:v[0] for n,v in before['snapshots'].items()}
print('PASS 504项迁移、完整备份可读、重复执行无写入，账号/行会/设置/陪玩原快照逐字节保持。',flush=True)
# 下列为隔离启动准备，发生在迁移保护检查之后；不运行正式陪玩，也不发出LLM请求。
with sqlite3.connect(database) as c:
 r=c.execute("select data from snapshots where name='companions/settings.json'").fetchone()
 if r:
  cfg=json.loads(r[0]);cfg['Value']['Enabled']=False
  c.execute("update snapshots set data=? where name='companions/settings.json'",(json.dumps(cfg).encode(),))
def port():
 with socket.socket() as s:s.bind(('127.0.0.1',0));return s.getsockname()[1]
http,game=port(),port();env|={'MIR2_RESOURCE_PORT':str(http),'MIR2_GAME_PORT':str(game)};url=f'http://127.0.0.1:{http}'
headers={};child=None;log=None
try:
 def request(route):
  with urllib.request.urlopen(urllib.request.Request(url+route,headers=headers),timeout=15) as r:return json.load(r)
 def start(phase):
  global child,log
  log=open(root/f'server-{phase}.log','w');child=subprocess.Popen(['dotnet',str(dll)],cwd=root,env=env,stdout=log,stderr=subprocess.STDOUT)
  deadline=time.monotonic()+90
  while True:
   assert child.poll() is None,(root/f'server-{phase}.log').read_text()[-6000:]
   try:
    if request('/health')['ready']:break
   except OSError:pass
   assert time.monotonic()<deadline;time.sleep(.2)
 def stop():
  global child,log
  child.terminate();assert child.wait(90)==0;log.close();child=None
 start('first');headers={'Authorization':'Bearer '+(data/'runtime/admin.key').read_text().strip(),'X-Mir2-Version':hashlib.sha256(str(data).encode()).hexdigest().upper()}
 def verify(patch):
  row=request('/management/admin/items/'+str(patch['Id']));assert row['internalName']==patch['Name']
  assert {k:v for k,v in row['stats']['values'].items() if v}==patch['Stats'],(patch['Id'],row['stats'])
  for k in ['RequiredType','RequiredClass','RequiredAmount','Weight','Durability']:
   if k in patch:
    expected={'Level':0,'MaxDC':3,'MaxMC':4,'MaxSC':5}[patch[k]] if k=='RequiredType' else {'Assassin':8,'Archer':16}[patch[k]] if k=='RequiredClass' else patch[k]
    assert row[k[0].lower()+k[1:]]==expected,(patch['Id'],k)
  return row
 with concurrent.futures.ThreadPoolExecutor(max_workers=8) as e:rows=list(e.map(verify,plan))
 (root/'verified-items.json').write_text(json.dumps(rows,ensure_ascii=False,indent=2))
 catalog=request('/game/item-catalog');assert len(catalog)==1652
 named={row['index']:row['name'] for row in catalog}
 for id,expected in {242:'炼狱',248:'屠龙',337:'幽灵道袍',338:'幽灵战衣',539:'白金项链',487:'道士手镯',600:'道士头盔',1372:'青血长枪',1488:'烈锋昆仑神珠'}.items():assert named[id]==expected,(id,named[id])
 sets=request('/management/equipment-sets');(root/'verified-sets.json').write_text(json.dumps(sets,ensure_ascii=False,indent=2))
 ids={s['name']:s['items'] for s in sets['candidates']}
 assert 491 in ids['祖玛·道士'] and 275 in ids['祖玛·道士'] and 496 not in ids['祖玛·道士']
 assert 496 in ids['沃玛·道士'] and 491 not in ids['沃玛·道士']
 assert 550 in ids['沃玛·战士'] and 558 not in ids['沃玛·战士'] and 598 not in ids['祖玛·法师']
 subprocess.run(['dotnet',str(program/'Tests/Compatibility/bin/Debug/net8.0/Compatibility.dll'),'--classic-equipment-session',str(game),str(root/'tcp-assets.json')],cwd=root,env=env|{'MIR2_SERVER':url},check=True,timeout=90)
 stop();start('restored')
 with concurrent.futures.ThreadPoolExecutor(max_workers=8) as e:restored=list(e.map(verify,plan))
 assert rows==restored
 subprocess.run(['dotnet',str(program/'Tests/Compatibility/bin/Debug/net8.0/Compatibility.dll'),'--classic-equipment-session',str(game),str(root/'tcp-assets.json')],cwd=root,env=env|{'MIR2_SERVER':url},check=True,timeout=90)
 stop();print('PASS 全部修正项管理API回读、套装候选及两轮原引擎完整启动/正常保存退出。',flush=True)
finally:
 if child is not None:
  child.terminate();child.wait(90);log.close()
 print('Classic fixture: '+str(root),flush=True)
