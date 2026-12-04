#!/usr/bin/env python3
"""隔离原引擎/原TCP/Godot宠物坐骑与悬赏安装验证，不修改default。"""
import argparse, hashlib, json, os, re, shutil, socket, sqlite3, subprocess, time, urllib.request, urllib.error
from pathlib import Path
p=argparse.ArgumentParser(description=__doc__);p.add_argument('--program-root',type=Path,required=True);p.add_argument('--test-root',type=Path,required=True);args=p.parse_args()
program=args.program_root.resolve();root=args.test_root.resolve();assert '/mir2-pet-system.' in str(root);data=root/'version'
progress=json.loads((root/'stages.json').read_text()) if (root/'stages.json').exists() else {}
def mark(name):progress[name]=True;(root/'stages.json').write_text(json.dumps(progress))
def port():
 with socket.socket() as s:s.bind(('127.0.0.1',0));return s.getsockname()[1]
game,http=port(),port();address=f'http://127.0.0.1:{http}'
env=os.environ|{'MIR2_PROJECT_ROOT':str(program),'MIR2_DATA_ROOT':str(data),'MIR2_RUNTIME_ROOT':str(data/'runtime'),'MIR2_GAME_PORT':str(game),'MIR2_RESOURCE_PORT':str(http),'MIR2_BIND_ADDRESS':'127.0.0.1','MIR2_CLIENT_CACHE':str(root/'cache'),'MIR2_CLIENT_SETTINGS':str(root/'settings.json'),'MIR2_SERVER':address,'DOTNET_ENVIRONMENT':'Development','ASPNETCORE_ENVIRONMENT':'Development'}
compat=program/'Tests/Compatibility/bin/Debug/net8.0/Compatibility.dll';process=log=None

def run(command,name,timeout=300):
 with (root/(name+'.log')).open('w') as out:r=subprocess.run(command,cwd=root,env=env,stdout=out,stderr=subprocess.STDOUT,timeout=timeout)
 output=(root/(name+'.log')).read_text();assert r.returncode==0 and 'ERROR:' not in output and 'FAIL' not in output,name+'\n'+output[-7000:];print(output[-1500:],flush=True)
def api(path,post=False):
 h={'Authorization':'Bearer '+(data/'runtime/admin.key').read_text().strip(),'X-Mir2-Version':hashlib.sha256(str(data).encode()).hexdigest().upper(),'Content-Type':'application/json'}
 return json.load(urllib.request.urlopen(urllib.request.Request(address+path,headers=h,data=b'{}' if post else None),timeout=180))
def start():
 global process,log
 n=len(list(root.glob('server-*.log')))+1;log=(root/f'server-{n}.log').open('w')
 process=subprocess.Popen(['dotnet',str(program/'src/Server/bin/Debug/net8.0/Mir2.Server.dll'),f'--mir2-instance={program}:{data/"runtime"}:server'],cwd=root,env=env,stdout=log,stderr=subprocess.STDOUT)
 end=time.monotonic()+180
 while True:
  assert process.poll() is None,(root/f'server-{n}.log').read_text()[-5000:]
  try:
   if json.load(urllib.request.urlopen(address+'/health',timeout=2))['ready']:return
  except OSError:pass
  assert time.monotonic()<end,'startup timeout';time.sleep(.2)
def stop():
 global process,log
 if process is None:return
 api('/management/save',True);process.terminate();process.wait(90);assert process.returncode==0,'normal stop failed';process=None;log.close();log=None
try:
 for flag in ['pet-companion','bounty-board','npc-dialogue','pet-ownership','follower-path']:
  if not progress.get('checks-'+flag):run(['dotnet',str(compat),'--'+flag+'-checks'],'checks-'+flag);mark('checks-'+flag)
 start()
 if not progress.get('installed'):
  before={kind:api('/management/development/catalog/'+kind) for kind in ['items','monsters','maps','npcs','quests']};(root/'before.json').write_text(json.dumps(before,ensure_ascii=False))
  original={str(f.relative_to(data/'world')):f.read_bytes() for f in (data/'world').rglob('*') if f.is_file()}
  with sqlite3.connect(data/'runtime/mir2.sqlite3') as db:db.execute("CREATE TRIGGER reject_pet_install BEFORE UPDATE ON snapshots WHEN NEW.name='Server.MirDB' AND NEW.data<>OLD.data BEGIN SELECT RAISE(ABORT,'pet install failure'); END")
  try:api('/management/development/companion-pets/prepare',True);raise AssertionError('injected install failure did not reject')
  except urllib.error.HTTPError as e:assert e.code==500
  finally:
   with sqlite3.connect(data/'runtime/mir2.sqlite3') as db:db.execute('DROP TRIGGER reject_pet_install')
  assert original=={str(f.relative_to(data/'world')):f.read_bytes() for f in (data/'world').rglob('*') if f.is_file()},'failed install changed scripts'
  assert api('/management/development/companion-pets/prepare',True)['changes']>0
  backups=len(list((data/'runtime/backups').iterdir()));assert api('/management/development/companion-pets/prepare',True)['changes']==0;assert backups==len(list((data/'runtime/backups').iterdir()))
  after={kind:api('/management/development/catalog/'+kind) for kind in before};(root/'after.json').write_text(json.dumps(after,ensure_ascii=False))
  shared=(program/'src/Shared/PetCompanions.cs').read_text();pets=json.loads('['+re.search(r'PetNames = \[(.*?)\];',shared).group(1)+']');mounts=json.loads('['+re.search(r'MountNames = \[(.*?)\];',shared).group(1)+']')
  wanted_items={name+'灵契' for name in pets}|{name+'·'+str(level)+'阶' for name in mounts+['青骢马'] for level in range(1,10)}|{'宠物碎片','坐骑碎片'}
  wanted_monsters={name+'·'+str(level)+'级' for name in pets for level in range(1,10)}
  added_counts={'items':len(wanted_items-{i['name'] for i in before['items']}),'monsters':len(wanted_monsters-{i['name'] for i in before['monsters']}),'npcs':len({'灵兽商人','盟重马倌'}-{i['name'] for i in before['npcs']}),'maps':0,'quests':0}
  for kind,added in added_counts.items():
   assert len(after[kind])==len(before[kind])+added,(kind,'count')
   actual={i['id']:i for i in after[kind]};assert all(actual[i['id']]==i for i in before[kind]),(kind,'original definitions changed')
  assert api('/management/development/quest-progression/prepare',True)['quests']==34
  assert api('/management/development/town-bounties/prepare',True)['quests']==20
  mark('installed');print('PASS protected pet/mount installs, SQL fault rollback, idempotence, preserved definitions, 34 story/20 bounty definitions.',flush=True)
 stop()
 if not progress.get('fixture'):run(['dotnet',str(compat),'--pet-companion-fixture'],'fixture');mark('fixture')
 start();godot=os.environ.get('GODOT_BIN') or '/Applications/Godot_mono.app/Contents/MacOS/Godot'
 if not progress.get('native'):
  run([godot,'--headless','--editor','--path',str(program/'src/Client'),'--import','--quit'],'import')
  run([godot,'--path',str(program/'src/Client'),'--max-fps','60','--','--server='+address,'--verify-companion-pets','--pet-record='+str(root/'assets.json'),'--screenshot='+str(root/'client.png'),f'--mir2-instance={program}:{data/"runtime"}:client'],'native');mark('native')
 stop()
 if not progress.get('saved'):
  start();run([godot,'--path',str(program/'src/Client'),'--max-fps','60','--','--server='+address,'--verify-companion-pets','--verify-pets-saved','--pet-record='+str(root/'assets.json'),'--screenshot='+str(root/'saved.png'),f'--mir2-instance={program}:{data/"runtime"}:client'],'restart');stop();mark('saved')
 with sqlite3.connect(data/'runtime/mir2.sqlite3') as db:assert db.execute('PRAGMA integrity_check').fetchone()[0]=='ok'
 print('PASS isolated companion pet/mount original-TCP purchase, upgrade, sale, automatic pickup, restart and SQLite integrity.',flush=True)
finally:
 if process is not None:process.terminate();process.wait(90)
 if log is not None:log.close()
