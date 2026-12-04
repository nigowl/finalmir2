#!/usr/bin/env python3
"""隔离原TCP：陪玩真实购宠/购骑、碎片升级、骑乘赶路、任务衔接与重启。"""
import argparse,hashlib,json,os,shutil,socket,sqlite3,subprocess,tempfile,time,urllib.request
from pathlib import Path
p=argparse.ArgumentParser(description=__doc__);p.add_argument('--program-root',type=Path,required=True);p.add_argument('--reference',type=Path,required=True);p.add_argument('--resume',type=Path);p.add_argument('--native-only',action='store_true');a=p.parse_args()
program=a.program_root.resolve();reference=a.reference.resolve();root=a.resume.resolve() if a.resume else Path(tempfile.mkdtemp(prefix='mir2-companions-pets-',dir='/private/tmp')).resolve();data=root/'version';print(root,flush=True)
assert '/private/tmp/' in str(root) and not any(str(reference) in line and 'Mir2.Server' in line for line in subprocess.check_output(['ps','-axo','command'],text=True).splitlines()),'reference must be stopped'
if not a.resume:
 data.mkdir()
 shutil.copytree(reference/'world',data/'world');(data/'runtime').mkdir();(data/'assets/maps').mkdir(parents=True)
 with sqlite3.connect('file:'+str(reference/'runtime/mir2.sqlite3')+'?mode=ro',uri=True) as src,sqlite3.connect(data/'runtime/mir2.sqlite3') as dest:
  src.backup(dest);dest.execute("DELETE FROM snapshots WHERE name LIKE 'companions/%'")
 for f in (reference/'assets/maps').iterdir():
  if f.is_file():shutil.copy2(f,data/'assets/maps'/f.name)
 for name in ['libraries','sounds']:(data/'assets'/name).symlink_to(reference/'assets'/name)
 for name in ['manifest.json','import-report.json']:
  if (reference/'assets'/name).exists():shutil.copy2(reference/'assets'/name,data/'assets'/name)
def port():
 with socket.socket() as s:s.bind(('127.0.0.1',0));return s.getsockname()[1]
http,game=port(),port();address=f'http://127.0.0.1:{http}'
env=os.environ|{'MIR2_PROJECT_ROOT':str(program),'MIR2_DATA_ROOT':str(data),'MIR2_RUNTIME_ROOT':str(data/'runtime'),'MIR2_GAME_PORT':str(game),'MIR2_RESOURCE_PORT':str(http),'MIR2_BIND_ADDRESS':'127.0.0.1','DOTNET_ENVIRONMENT':'Development','ASPNETCORE_ENVIRONMENT':'Development'}
compat=program/'Tests/Compatibility/bin/Debug/net8.0/Compatibility.dll';server=program/'src/Server/bin/Debug/net8.0/Mir2.Server.dll';process=log=None;key='';starts=0;ident='';cid=aid=0
version=hashlib.sha256(str(data).encode()).hexdigest().upper()
def call(path,body=None,method=None):
 h={'Authorization':'Bearer '+key,'X-Mir2-Version':version,'Content-Type':'application/json'}
 with urllib.request.urlopen(urllib.request.Request(address+path,headers=h,data=None if body is None else json.dumps(body).encode(),method=method),timeout=30) as r:return json.load(r)
def wait(predicate,seconds=120):
 end=time.monotonic()+seconds
 while time.monotonic()<end:
  assert process.poll() is None,'server exited'
  result=predicate()
  if result:return result
  time.sleep(.4)
 raise AssertionError('等待结果超时：'+str(root))
def start():
 global process,log,key,starts
 starts+=1;log=(root/f'server-{starts}.log').open('w');process=subprocess.Popen(['dotnet',str(server),f'--mir2-instance={program}:{data/"runtime"}:server'],cwd=root,env=env,stdout=log,stderr=subprocess.STDOUT)
 def ready():
  try:return call('/health')['ready']
  except OSError:return False
 wait(ready);key=(data/'runtime/admin.key').read_text().strip()
def stop():
 global process,log
 if process is None:return
 call('/management/save',{});call('/management/stop',{});process.terminate();process.wait(90);assert process.returncode==0;process=None;log.close();log=None
base='/management/companions'
def command(action):
 row=call(base+'/'+ident)['row'];return call(base+'/'+ident+'/command',{'action':action,'version':row['profile']['version']})
def detail():
 d=call(base+'/'+ident);assert not d['row']['lastError'],d['row']['lastError'];(root/'latest.json').write_text(json.dumps(d,ensure_ascii=False,indent=2));return d
def offline():return not call('/management/admin/characters/'+str(cid))['online']
def fixture(stage):
 with (root/f'fixture-{stage}.log').open('w') as out:
  r=subprocess.run(['dotnet',str(compat),'--companion-pet-fixture',str(cid),stage],cwd=root,env=env,stdout=out,stderr=subprocess.STDOUT)
 assert r.returncode==0,(root/f'fixture-{stage}.log').read_text()
try:
 if a.resume:
  old=json.loads((root/'latest.json').read_text())['row'];ident=old['profile']['id'];cid=old['characterId'];aid=old['accountId'];audit=json.loads((root/'pets-audit.json').read_text())
 else:
  start();settings=call(base+'/overview')['settings'];call(base+'/settings',{'settings':settings|{'enabled':True,'maxOnline':1}},'PUT')
  profile=call(base,{'name':'PetBot','class':0,'gender':0,'enabled':True,'acceptGroup':False,'chat':False,'llmMode':0,'traits':{'frugality':50,'exploration':0,'risk':50},'schedule':{'timeZone':'UTC','windows':[{'days':127,'allDay':True}],'attendance':100,'jitterMinutes':0,'sessionMinutes':30,'restMinutes':0,'dailyMinutes':60}});ident=profile['id'];command('start')
  def entered():
   r=detail()['row'];return r if r['characterId'] and call('/management/admin/characters/'+str(r['characterId']))['online'] else False
  r=wait(entered);cid=r['characterId'];aid=r['accountId'];command('stop');wait(offline);stop();fixture('pets');start();command('start');samples=[];seen=set()
  def developed():
   d=detail();c=call('/management/admin/characters/'+str(cid));samples.append({'runtime':d.get('runtime'),'events':d['events'],'character':c});(root/'samples.json').write_text(json.dumps(samples,ensure_ascii=False))
   seen.update(e['text'] for e in d['events']);events=seen
   return c if {'pet-upgrade:成功','mount-upgrade:成功','mount-toggle:成功'}.issubset(events) else False
  character=wait(developed,180);command('stop');wait(offline);stop();fixture('audit');audit=json.loads((data/'runtime/pet-audit.json').read_text());assert len(audit['Pets'])==1 and audit['Pets'][0]['Level']==2 and audit['Mount']['Level']==2 and audit['Materials']==[],audit
  assert 0<audit['Gold']<160000;gold=audit['Gold'];(root/'pets-audit.json').write_text(json.dumps(audit,ensure_ascii=False));print('PASS 原TCP购买、灵契领养/装备、首只坐骑穿戴、双方10碎片升级、乘骑与金币材料守恒。',flush=True)
  start();saved=call('/management/admin/characters/'+str(cid));command('start');wait(lambda:detail().get('runtime'));time.sleep(4);command('stop');wait(offline);stop();fixture('audit');restored=json.loads((data/'runtime/pet-audit.json').read_text());assert restored['Gold']==gold and restored['Pets']==audit['Pets'] and restored['Mount']==audit['Mount'],restored
  print('PASS 完整重启后宠物等级/装备意图、坐骑编号/阶级、金币保持，不重复采购升级。',flush=True)
 if not a.native_only:
  fixture('story');story=json.loads((data/'runtime/story-fixture.json').read_text());start();command('start')
  saw_second=[False]
  def story_done():
   d=detail();tasks=(d.get('runtime') or {}).get('tasks',[]);(root/'world-checks.json').write_text(json.dumps(call(base+'/world-checks'),ensure_ascii=False));character=call('/management/admin/characters/'+str(cid));(root/'story-character.json').write_text(json.dumps(character,ensure_ascii=False))
   if set(story).issubset(character['completedQuests']):return True
   if any(task.startswith('02级历练') for task in tasks):saw_second[0]=True
   return saw_second[0] and not any(task.startswith('02级历练') for task in tasks)
  wait(story_done,180);command('stop');wait(offline);stop();fixture('audit');storyaudit=json.loads((data/'runtime/pet-audit.json').read_text());assert set(story).issubset(storyaudit['Completed']),storyaudit
  print('PASS 原TCP两项成长主线依前置连续接取、击杀、交付。',flush=True)
  fixture('bounty');start();before=sum(e['text']=='quest:成功' for e in detail()['events']);command('start');wait(lambda:sum(e['text']=='quest:成功' for e in detail()['events'])>=before+4,240);command('stop');wait(offline);stop();fixture('audit')
  with sqlite3.connect(data/'runtime/mir2.sqlite3') as db:assert db.execute('pragma integrity_check').fetchone()[0]=='ok'
  print('PASS 原TCP悬赏接取、完成、交付并再接新单；SQLite integrity_check=ok。',flush=True)
 fixture('native');start()
 nativeenv=env|{'MIR2_SERVER':address,'MIR2_CLIENT_CACHE':str(root/'cache'),'MIR2_CLIENT_SETTINGS':str(root/'client-settings.json')}
 with (root/'native.log').open('w') as out:
  native=subprocess.run(['/Applications/Godot_mono.app/Contents/MacOS/Godot','--path',str(program/'src/Client'),'--','--server='+address,'--verify-item-failures','--screenshot='+str(root/'native.png')],cwd=root,env=nativeenv,stdout=out,stderr=subprocess.STDOUT,timeout=240)
 text=(root/'native.log').read_text();assert native.returncode==0 and 'PASS native Godot/TCP:' in text and 'ERROR:' not in text,text[-6000:]
 stop();print('PASS 原生Godot/TCP精确失败提示、骑乘同类灵契无消耗切换、宠物75%缩放与主人名。',flush=True)
 (root/'result.json').write_text(json.dumps({'character':cid,'account':aid,'profile':ident,'passed':True,'story':json.loads((data/'runtime/story-fixture.json').read_text()) if (data/'runtime/story-fixture.json').exists() else [],'audit':audit},ensure_ascii=False,indent=2))
finally:
 if process is not None and process.poll() is None:stop()
 print(root,flush=True)
