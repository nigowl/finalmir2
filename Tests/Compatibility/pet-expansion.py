#!/usr/bin/env python3
"""宠物/坐骑扩充、碎片、真实NPC与重启回归；仅已有隔离版本。"""
import argparse,hashlib,json,os,re,sqlite3,subprocess,time,urllib.error,urllib.request
from pathlib import Path
p=argparse.ArgumentParser(description=__doc__);p.add_argument('--program-root',type=Path,required=True);p.add_argument('--test-root',type=Path,required=True);p.add_argument('--install-only',action='store_true');p.add_argument('--resume-combat',action='store_true');args=p.parse_args()
program=args.program_root.resolve();root=args.test_root.resolve();data=root/'version';assert '/mir2-pet-system.expansion.' in str(root)
statefile=root/'expansion-stages.json';stages=json.loads(statefile.read_text()) if statefile.exists() else {}
def mark(name):stages[name]=True;statefile.write_text(json.dumps(stages))
import socket
def port():
 with socket.socket() as s:s.bind(('127.0.0.1',0));return s.getsockname()[1]
game,http=port(),port();address=f'http://127.0.0.1:{http}'
env=os.environ|{'MIR2_PROJECT_ROOT':str(program),'MIR2_DATA_ROOT':str(data),'MIR2_RUNTIME_ROOT':str(data/'runtime'),'MIR2_GAME_PORT':str(game),'MIR2_RESOURCE_PORT':str(http),'MIR2_BIND_ADDRESS':'127.0.0.1','MIR2_CLIENT_CACHE':str(root/'cache'),'MIR2_CLIENT_SETTINGS':str(root/'settings.json'),'MIR2_SERVER':address,'DOTNET_ENVIRONMENT':'Development','ASPNETCORE_ENVIRONMENT':'Development'}
process=log=None

def api(path,post=False):
 headers={'Authorization':'Bearer '+(data/'runtime/admin.key').read_text().strip(),'X-Mir2-Version':hashlib.sha256(str(data).encode()).hexdigest().upper(),'Content-Type':'application/json'}
 return json.load(urllib.request.urlopen(urllib.request.Request(address+path,headers=headers,data=b'{}' if post else None),timeout=180))
def ready():
 end=time.monotonic()+180
 while True:
  assert process.poll() is None,'isolated server exited'
  try:
   if json.load(urllib.request.urlopen(address+'/health',timeout=2))['ready']:return
  except OSError:pass
  assert time.monotonic()<end,'startup timeout';time.sleep(.2)
def start():
 global process,log
 n=len(list(root.glob('expansion-server-*.log')))+1;log=(root/f'expansion-server-{n}.log').open('w')
 process=subprocess.Popen(['dotnet',str(program/'src/Server/bin/Debug/net8.0/Mir2.Server.dll'),f'--mir2-instance={program}:{data/"runtime"}:server'],cwd=root,env=env,stdout=log,stderr=subprocess.STDOUT);ready()
def stop():
 global process,log
 if process is None:return
 api('/management/save',True);process.terminate();process.wait(90);assert process.returncode==0,'normal stop failed';process=None;log.close();log=None

def run(command,name):
 with (root/(name+'.log')).open('w') as out:r=subprocess.run(command,cwd=root,env=env,stdout=out,stderr=subprocess.STDOUT,timeout=300)
 text=(root/(name+'.log')).read_text();assert r.returncode==0 and 'ERROR:' not in text and 'FAIL' not in text,name+'\n'+text[-6000:];print(text[-1800:],flush=True)
def files():return {str(f.relative_to(data/'world')):hashlib.sha256(f.read_bytes()).hexdigest() for f in (data/'world').rglob('*') if f.is_file()}
try:
 start()
 if not stages.get('installed'):
  api('/management/save',True);before={kind:api('/management/development/catalog/'+kind) for kind in ['items','monsters','maps','npcs','quests']};original=files()
  with sqlite3.connect(data/'runtime/mir2.sqlite3') as db:db.execute("CREATE TRIGGER reject_expansion BEFORE UPDATE ON snapshots WHEN NEW.name='Server.MirDB' AND NEW.data<>OLD.data BEGIN SELECT RAISE(ABORT,'pet expansion failure'); END")
  try:api('/management/development/companion-pets/prepare',True);raise AssertionError('injected SQL failure not rejected')
  except urllib.error.HTTPError as e:assert e.code==500
  finally:
   with sqlite3.connect(data/'runtime/mir2.sqlite3') as db:db.execute('DROP TRIGGER reject_expansion')
  assert original==files(),'failed install changed world files'
  for kind in before:assert api('/management/development/catalog/'+kind)==before[kind],('failed install changed definitions',kind)
  result=api('/management/development/companion-pets/prepare',True);assert result['changes']>0;ready()
  count=len(list((data/'runtime/backups').iterdir()));assert api('/management/development/companion-pets/prepare',True)['changes']==0;assert count==len(list((data/'runtime/backups').iterdir()))
  after={kind:api('/management/development/catalog/'+kind) for kind in before}
  for kind in before:
   actual={i['id']:i for i in after[kind]};assert all(actual[i['id']]==i for i in before[kind]),('existing names/statistics changed',kind)
  shared=(program/'src/Shared/PetCompanions.cs').read_text()
  pets=json.loads('['+re.search(r'PetNames = \[(.*?)\];',shared).group(1)+']');mounts=json.loads('['+re.search(r'MountNames = \[(.*?)\];',shared).group(1)+']');names={i['name'] for i in after['items']}
  assert len(pets)==20 and all(name+'灵契' in names for name in pets)
  assert len(mounts)==47 and all(name+'·'+str(level)+'阶' in names for name in mounts for level in range(1,10))
  catalog=api('/game/item-catalog');assert all(next(i for i in catalog if i['name']==name)['material'] for name in ['宠物碎片','坐骑碎片'])
  (root/'expansion-install.json').write_text(json.dumps({'changes':result['changes'],'before':{k:len(v) for k,v in before.items()},'after':{k:len(v) for k,v in after.items()}},ensure_ascii=False,indent=2));mark('installed');mark('composition')
  print('PASS expansion SQL failure rollback, preserved original definitions, 20 pets/47 nine-tier mounts, fragments classification and idempotence.',flush=True)
 if not stages.get('composition'):
  api('/management/development/companion-pets/prepare',True);ready();assert api('/management/development/companion-pets/prepare',True)['changes']==0;mark('composition')
 stop()
 if args.install_only:raise SystemExit(0)
 compat=program/'Tests/Compatibility/bin/Debug/net8.0/Compatibility.dll'
 if not stages.get('fixture'):run(['dotnet',str(compat),'--pet-expansion-fixture'],'expansion-fixture');mark('fixture')
 godot='/Applications/Godot_mono.app/Contents/MacOS/Godot'
 if not stages.get('native'):
  run([godot,'--headless','--editor','--path',str(program/'src/Client'),'--import','--quit'],'expansion-import');start()
  run([godot,'--path',str(program/'src/Client'),'--max-fps','60','--','--server='+address,'--verify-companion-pets','--verify-pet-expansion',*(['--resume-pet-combat'] if args.resume_combat else []),'--pet-record='+str(root/'expansion-assets.json'),'--screenshot='+str(root/'expansion.png'),f'--mir2-instance={program}:{data/"runtime"}:client'],'expansion-native');mark('native');stop()
 if not stages.get('saved'):
  start();run([godot,'--path',str(program/'src/Client'),'--max-fps','60','--','--server='+address,'--verify-companion-pets','--verify-pet-expansion','--verify-pets-saved','--pet-record='+str(root/'expansion-assets.json'),'--screenshot='+str(root/'expansion-saved.png'),f'--mir2-instance={program}:{data/"runtime"}:client'],'expansion-saved');mark('saved');stop()
 if not stages.get('layout'):
  start();run([godot,'--path',str(program/'src/Client'),'--max-fps','60','--','--server='+address,'--verify-companion-pets','--verify-pet-expansion','--verify-shop-disclosure','--pet-record='+str(root/'expansion-assets.json'),'--screenshot='+str(root/'shop-layout.png'),f'--mir2-instance={program}:{data/"runtime"}:client'],'expansion-layout');mark('layout');stop()
 with sqlite3.connect(data/'runtime/mir2.sqlite3') as db:assert db.execute('pragma integrity_check').fetchone()[0]=='ok'
 print('PASS real NPC varieties/purchase/fragments/drop/upgrade/equipment tooltip and full restart.',flush=True)
finally:
 if process is not None:process.terminate();process.wait(90)
 if log is not None:log.close()
