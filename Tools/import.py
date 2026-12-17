"""Rebuild embedded resources from the extracted brief. Never run upstream code."""
from pathlib import Path
import json,re,shutil,hashlib,sys,collections,csv
root=Path(__file__).resolve().parents[1]
src=Path(sys.argv[1]) if len(sys.argv)>1 else root.parent/'OptiVerf_Super_TZ'
data=root/'Core/Data'
def load(p): return json.loads(p.read_text(encoding='utf-8-sig'),strict=False)
def save(p,obj): p.write_text(json.dumps(obj,ensure_ascii=False,indent=1),encoding='utf-8')
def repo(s): return next((src/'sources').glob(s+'_*'))
for s in ('01','03','04','05','17'):
 shutil.copy(repo(s)/'LICENSE',root/'Notices'/(repo(s).name+'.txt'))
shutil.copytree(src/'data/rust',data/'rust',dirs_exist_ok=True)
shutil.copy(src/'data/repo_inventory.json',root/'Notices/Sources.json')
for n in ('allServices','NameExeList','BiosSafeTweaks'):
 shutil.copy(repo('01')/f'src/BoosterX/Resources/Data/Json/{n}.json',data)
for n in ['boosterx_tweaks_full','boosterx_cleanup_raw']:
 shutil.copy(src/f'data/{n}.json',data)
ui=src/'design/OptiVerf_UI'
shutil.copy(ui/'app.ico',root/'Studio')
icons=[]
for group in re.findall(r'constexpr Step shape\d+\[\] = \{(.*?)\};',(ui/'brand.h').read_text(),re.S):
 path=''
 for op,args in re.findall(r"\{'(.)',([^}]+)",group):
  if op in 'MLQCZ':path+=op+' '.join(args.replace('f','').strip().split(',')[:dict(M=2,L=2,Q=4,C=6,Z=0)[op]])
 icons.append(path)
save(data/'icons.json',icons)
items=[]
def pack(name):
 for k,pat in [('security','security|defender|uac|vbs|firewall'),('ai-recall','copilot|recall|cortana|ai_'),('network','network|tcp|dns|nagle'),('privacy','privacy|telemetr|advert|suggest|diagnos|tracking'),('gaming','game|gaming|gpu|dvr|xbox'),('services','service'),('power','power|sleep|battery'),('performance','schedul|performance|latency|memory|priority'),('appearance','explorer|taskbar|context|shell|start|visual|theme|desktop|windows ui|winsearch'),('debloat','remove|appx|debloat')]:
  if re.search(pat,name,re.I):return k
 return 'core'
def add(id,title,description,source,group,steps=[],enabled=False,**kw):
 items.append(dict(id=id,title=title,description=description or group,source=source,pack=kw.pop('pack',pack(group+' '+title)),group=group,steps=steps,enabled=enabled,**kw))
def reg(path,name,values):
 return dict(kind='REG',path=path.replace('HKEY_CURRENT_USER','HKCU').replace('HKEY_LOCAL_MACHINE','HKLM').replace('HKCU:','HKCU').replace('HKLM:','HKLM'),name=name,values=values)
def value(v,typ):
 if v in ['Null','<RemoveEntry>',None]:return '-'
 if typ.upper() in ('REG','DWORD','REG_DWORD'):
  try:return 'D:'+str(int(str(v),16 if str(v).lower().startswith('0x') else 10))
  except:return None
 if typ.upper() in ('REG_SZ','STRING'):return 'S:'+str(v)
def valid(s):return s['path'].startswith(('HKCU\\','HKLM\\')) and s['name'] and s['name']!='/ve' and s['values'] and all(s['values'].values())
def reviewed(steps):return bool(steps) and all(s['path'].lower().startswith(('hkcu\\software\\microsoft\\windows\\currentversion\\explorer','hkcu\\software\\microsoft\\windows\\currentversion\\themes','hkcu\\software\\microsoft\\gamebar','hkcu\\control panel\\mouse','hkcu\\software\\microsoft\\windows\\currentversion\\contentdeliverymanager','hkcu\\software\\microsoft\\windows\\currentversion\\advertisinginfo')) and re.fullmatch('[a-zA-Z0-9._-]+',s['name']) and all(re.fullmatch(r'[DS]:\d{1,5}|-',v) for v in s['values'].values()) for s in steps)
bx=load(data/'boosterx_tweaks_full.json')
assert len(bx)==187 and sum(len(t['Tweaks']) for t in bx)==525
for t in bx:
 steps=[]
 for s in t['Tweaks']:
  if s['TweakType'] not in ['REG','REG_SZ']:continue
  r=reg(s.get('Path') or '',s.get('Key'),{k:value(v.get('Value'),s['TweakType']) for v in s['Values'] for k in v['ValueTypes']})
  if valid(r):steps.append(r)
 flags=t.get('NoSupport') or []
 group=t.get('Category') or 'Basic'
 allowed=reviewed(steps) and t['Name'] in 'setsaccel GameMode setstrans SuggestedAppsStartMenu HideMostUsedApps TaskbarEndTask TrackDocs1 TrackDocs2 ShowTaskViewButton ShowSecondsInSystemClock'.split()
 add('bx.'+t['Id'],t['Name'],group+' · '+', '.join(s['TweakType']+' '+str(s.get('Key') or s.get('Path','')) for s in t['Tweaks'])[:450],'OpenBoosterX',group,steps,allowed and len(steps)==len(t['Tweaks']),flags=flags,complete=len(steps)==len(t['Tweaks']))
wu=load(repo('03')/'config/tweaks.json')
assert len(wu)==69
for k,t in wu.items():
 steps=[]
 for s in t.get('registry',[]):
  if not {'Path','Name','Value','Type'}<=s.keys():continue
  r=reg(s['Path'],s['Name'],{'ON':value(s['Value'],s['Type']),'DEFAULT':value(s.get('OriginalValue'),s['Type'])})
  if valid(r):steps.append(r)
 complete=len(steps)==len(t.get('registry',[])) and not any(t.get(x) for x in ['InvokeScript','service','ScheduledTask','appx','feature','tasks'])
 add('winutil.'+k,t['Content'],t.get('Description'), 'Winutil',t.get('category',''),steps,complete and reviewed(steps),complete=complete)
def parsefile(f):
 path='';rows=[];ok=True
 if not f or not (p:=repo('04')/'Regfiles'/f).exists():return [],False
 for row in p.read_text(encoding='utf-16' if p.read_bytes()[:2]==b'\xff\xfe' else 'utf-8-sig',errors='replace').splitlines():
  row=row.strip()
  if not row or row.startswith((';','Windows Registry')):continue
  if row.startswith('['):
   path=row[1:-1]
   if path.startswith('-'):ok=False
   continue
  m=re.fullmatch(r'"([^"]+)"=(dword:[0-9a-fA-F]+|"[^"]*"|-)',row)
  if not m:ok=False;continue
  n,v=m.groups()
  r=reg(path,n,{'ON':('D:'+str(int(v[6:],16)) if v.startswith('dword:') else '-' if v=='-' else 'S:'+v[1:-1])})
  if valid(r):rows.append(r)
  else:ok=False
 return rows,ok
for t in load(repo('04')/'Config/Features.json')['Features']:
 k=t['FeatureId'];steps,ok=parsefile(t['RegistryKey'])
 add('w11.'+k,k,t['RegistryKey'] or k,'Win11Debloat',t['Category'] or 'Windows',steps,ok and reviewed(steps),complete=ok,minBuild=int(t['MinVersion'] or 17763),maxBuild=int(t['MaxVersion'] or 99999))
apps=load(repo('04')/'Config/Apps.json')['Apps']
save(data/'apps.json',apps)
for i,t in enumerate(apps):
 add('appx.'+str(i),str(t['AppId']),t.get('Recommendation','')+' · '+t.get('RemovalMethod',''),'Win11Debloat','Appx',pack='debloat')
seen=set()
for t in csv.DictReader(open(src/'data/operations_inventory.tsv'),delimiter='\t'):
 if t['source'] not in ['sophia','winutil_features'] or t['tweak_id'] in seen:continue
 seen.add(t['tweak_id'])
 add(t['source']+'.'+t['tweak_id'],t['tweak_name'],t['target']+' '+t['notes']+' '+t['group'],'Sophia' if t['source']=='sophia' else 'Winutil',t['group'])
for t in load(data/'boosterx_cleanup_raw.json')['cleanup']:add('clean.'+t['name'],t['name'],t['type'],'OpenBoosterX',t['header'],pack='cleanup')
for t in load(data/'BiosSafeTweaks.json'):add('bios.'+t['id'],t['displayName'],t['description'],'OpenBoosterX',t['vendor'],pack='bios-safe')
for t in load(data/'rust/rust.tweaks.json')['tweaks']:
 steps=[reg(s['hive']+'\\'+s['path'],s['name'],{k:'-' if isinstance(v,dict) else value(v,s['type']) for k,v in s['value'].items()}) for s in t['steps']]
 add(t['id'],t['name']['ru'],t['description']['ru']+' '+' '.join(t['breaks']['ru']),'OptiVerf','Rust',steps,True,pack='rust',en=t['name']['en'],detailsEn=t['description']['en'],minBuild=t['conditions']['os']['minBuild'],reboot=t['requiresReboot'],risk=t['risk'])
save(data/'catalog.json',items)
print('Index',len(items),collections.Counter(x['source'] for x in items),'write',sum(t['enabled'] for t in items))
print([t['title'] for t in items if t['enabled']])
