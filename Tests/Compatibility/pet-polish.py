#!/usr/bin/env python3
"""复用已完成宠物夹具的隔离版本，验证装备格/骑乘原画面/远距拾取及商店层级。"""
import argparse,hashlib,json,os,socket,sqlite3,subprocess,time,urllib.request
from pathlib import Path
p=argparse.ArgumentParser(description=__doc__);p.add_argument('--program-root',type=Path,required=True);p.add_argument('--test-root',type=Path,required=True);p.add_argument('--shop-only',action='store_true');p.add_argument('--saved-only',action='store_true');a=p.parse_args();program=a.program_root.resolve();root=a.test_root.resolve();assert '/mir2-pet-system.' in str(root);data=root/'version';out=root/'polish';out.mkdir(exist_ok=True)
def port():
 with socket.socket() as s:s.bind(('127.0.0.1',0));return s.getsockname()[1]
game,http=port(),port();address=f'http://127.0.0.1:{http}'
env=os.environ|{'MIR2_PROJECT_ROOT':str(program),'MIR2_DATA_ROOT':str(data),'MIR2_RUNTIME_ROOT':str(data/'runtime'),'MIR2_GAME_PORT':str(game),'MIR2_RESOURCE_PORT':str(http),'MIR2_BIND_ADDRESS':'127.0.0.1','MIR2_CLIENT_CACHE':str(root/'polish-cache'),'MIR2_CLIENT_SETTINGS':str(root/'polish-settings.json'),'DOTNET_ENVIRONMENT':'Development','ASPNETCORE_ENVIRONMENT':'Development'}
def api(path):
 h={'Authorization':'Bearer '+(data/'runtime/admin.key').read_text().strip(),'X-Mir2-Version':hashlib.sha256(str(data).encode()).hexdigest().upper()}
 return json.load(urllib.request.urlopen(urllib.request.Request(address+path,headers=h,data=b'{}'),timeout=120))
def start(n):
 log=(out/f'server-{n}.log').open('w');proc=subprocess.Popen(['dotnet',str(program/'src/Server/bin/Debug/net8.0/Mir2.Server.dll'),f'--mir2-instance={program}:{data/"runtime"}:server'],cwd=root,env=env,stdout=log,stderr=subprocess.STDOUT)
 end=time.monotonic()+120
 while True:
  assert proc.poll() is None,'isolated server exited'
  try:
   if json.load(urllib.request.urlopen(address+'/health',timeout=2))['ready']:return proc,log
  except OSError:pass
  assert time.monotonic()<end;time.sleep(.3)
def stop(proc,log):api('/management/save');proc.terminate();proc.wait(90);log.close();assert proc.returncode==0
exe=os.environ.get('GODOT_BIN') or '/Applications/Godot_mono.app/Contents/MacOS/Godot'
base=[exe,'--path',str(program/'src/Client'),'--max-fps','60','--','--server='+address,'--verify-companion-pets','--pet-record='+str(out/'assets.json'),'--screenshot='+str(out/'native.png')]
with (out/'import.log').open('w') as log:subprocess.run([exe,'--headless','--editor','--path',str(program/'src/Client'),'--import','--quit'],cwd=root,env=env,stdout=log,stderr=subprocess.STDOUT,check=True,timeout=120)
for n,flags in [(1,['--verify-pet-polish']+(['--verify-pet-polish-shop-only'] if a.shop_only else [])),(2,['--verify-pets-saved'])]:
 if a.saved_only and n==1:continue
 proc,log=start(n)
 try:
  with (out/f'native-{n}.log').open('w') as output:result=subprocess.run(base+flags,cwd=root,env=env,stdout=output,stderr=subprocess.STDOUT,timeout=240)
  text=(out/f'native-{n}.log').read_text();print(text[-2600:],flush=True);assert result.returncode==0 and 'ERROR:' not in text and 'FAIL' not in text
 finally:stop(proc,log)
with sqlite3.connect(data/'runtime/mir2.sqlite3') as db:assert db.execute('pragma integrity_check').fetchone()[0]=='ok'
print('PASS native pet equipment/mount visuals/loot/shop hierarchy and full restart assets; SQLite integrity.',flush=True)
