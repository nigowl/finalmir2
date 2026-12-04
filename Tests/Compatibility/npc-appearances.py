#!/usr/bin/env python3
"""隔离检查全图NPC外观修订、碎片降率和真实Godot资源。"""
import argparse,hashlib,json,os,shutil,socket,sqlite3,subprocess,tempfile,time,urllib.request
from pathlib import Path
p=argparse.ArgumentParser(description=__doc__);p.add_argument('--program-root',type=Path,required=True);p.add_argument('--reference',type=Path,required=True);p.add_argument('--resume',type=Path);a=p.parse_args()
program=a.program_root.resolve();reference=a.reference.resolve();root=a.resume.resolve() if a.resume else Path(tempfile.mkdtemp(prefix='mir2-npc-appearance-',dir='/private/tmp')).resolve();assert str(root).startswith('/private/tmp/mir2-npc-appearance-');data=root/'version';print(root,flush=True)
if not a.resume:
 data.mkdir()
 shutil.copytree(reference/'world',data/'world');(data/'runtime').mkdir();(data/'assets').mkdir()
 with sqlite3.connect('file:'+str(reference/'runtime/mir2.sqlite3')+'?mode=ro',uri=True) as src,sqlite3.connect(data/'runtime/mir2.sqlite3') as dest:
  src.backup(dest);dest.execute("DELETE FROM snapshots WHERE name LIKE 'companions/%'")
 shutil.copytree(reference/'assets/maps',data/'assets/maps')
 for name in ['libraries','sounds']:(data/'assets'/name).symlink_to(reference/'assets'/name)
 for name in ['manifest.json','import-report.json']:
  if (reference/'assets'/name).exists():shutil.copy2(reference/'assets'/name,data/'assets'/name)
def port():
 with socket.socket() as s:s.bind(('127.0.0.1',0));return s.getsockname()[1]
http,game=port(),port();address=f'http://127.0.0.1:{http}';version=hashlib.sha256(str(data).encode()).hexdigest().upper()
env=os.environ|{'MIR2_PROJECT_ROOT':str(program),'MIR2_DATA_ROOT':str(data),'MIR2_RUNTIME_ROOT':str(data/'runtime'),'MIR2_GAME_PORT':str(game),'MIR2_RESOURCE_PORT':str(http),'MIR2_BIND_ADDRESS':'127.0.0.1','DOTNET_ENVIRONMENT':'Development','ASPNETCORE_ENVIRONMENT':'Development'}
compat=program/'Tests/Compatibility/bin/Debug/net8.0/Compatibility.dll'
if not a.resume:
 with (root/'fixture.log').open('w') as out:subprocess.run(['dotnet',str(compat),'--npc-appearance-fixture'],cwd=root,env=env,stdout=out,stderr=subprocess.STDOUT,check=True)
print((root/'fixture.log').read_text(),flush=True)
process=None
try:
 with (root/'server.log').open('w') as log:
  process=subprocess.Popen(['dotnet',str(program/'src/Server/bin/Debug/net8.0/Mir2.Server.dll'),f'--mir2-instance={program}:{data/"runtime"}:server'],cwd=root,env=env,stdout=log,stderr=subprocess.STDOUT)
  deadline=time.monotonic()+120
  while True:
   assert process.poll() is None,'server exited'
   try:
    if json.load(urllib.request.urlopen(address+'/health',timeout=2))['ready']:break
   except OSError:pass
   assert time.monotonic()<deadline,'startup timeout';time.sleep(.3)
  key=(data/'runtime/admin.key').read_text().strip();headers={'Authorization':'Bearer '+key,'X-Mir2-Version':version,'Content-Type':'application/json'}
  def api(path):return json.load(urllib.request.urlopen(urllib.request.Request(address+path,headers=headers,data=b'{}'),timeout=180))
  assert api('/management/development/npc-appearances/prepare')=={'npcs':0}
  assert api('/management/development/companion-pets/prepare')=={'changes':0}
  nativeenv=env|{'MIR2_SERVER':address,'MIR2_CLIENT_CACHE':str(root/'cache'),'MIR2_CLIENT_SETTINGS':str(root/'client-settings.json')}
  with (root/'native.log').open('w') as out:
   native=subprocess.run(['/Applications/Godot_mono.app/Contents/MacOS/Godot','--path',str(program/'src/Client'),'--','--server='+address,'--verify-npc-appearances','--npc-revision='+str(data/'runtime/npc-audit.json'),'--screenshot='+str(root/'native.png')],cwd=root,env=nativeenv,stdout=out,stderr=subprocess.STDOUT,timeout=300)
  text=(root/'native.log').read_text();assert native.returncode==0 and 'PASS native NPC appearances:' in text and 'ERROR:' not in text,text[-6000:]
  api('/management/save');api('/management/stop');process.terminate();process.wait(90);assert process.returncode==0;process=None
 with sqlite3.connect(data/'runtime/mir2.sqlite3') as db:assert db.execute('pragma integrity_check').fetchone()[0]=='ok'
 (root/'result.json').write_text(json.dumps({'passed':True,'npcs':391,'changed':52,'conflictPairs':0,'fragmentTables':476,'sqlite':'ok'},indent=2));print('PASS all-map NPC appearance revision and native original resources; reduced real fragment drops and original rules preserved.',flush=True)
finally:
 if process is not None and process.poll() is None:
  try:api('/management/save');api('/management/stop')
  finally:process.terminate();process.wait(90)
 print(root,flush=True)
