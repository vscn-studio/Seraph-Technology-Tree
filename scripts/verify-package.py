import pathlib,sys,zipfile,json,re,struct
root=pathlib.Path(__file__).resolve().parents[1]
path=pathlib.Path(sys.argv[1])
with zipfile.ZipFile(path) as z:
 names=set(z.namelist())
 assert len(names)==len(z.namelist()) and z.testzip() is None
 expected={'vssttmod.dll','LICENSE','modinfo.json','modicon.png','THIRD-PARTY-NOTICES/ASSET-CREDITS.txt'}
 for directory in ('assets/vssttmod/config','assets/vssttmod/lang'):
  expected.update(p.relative_to(root).as_posix() for p in (root/directory).glob('*.json') if p.is_file())
 assert names==expected, names ^ expected
 icon=z.read('modicon.png')
 assert icon==(root/'modicon.png').read_bytes()
 assert icon.startswith(b'\x89PNG\r\n\x1a\n\x00\x00\x00\rIHDR')
 width,height=struct.unpack_from('>II',icon,16)
 assert width==height and width>0
 assert z.read('LICENSE')==(root/'LICENSE').read_bytes()
 assert z.read('THIRD-PARTY-NOTICES/ASSET-CREDITS.txt')==(root/'ASSET-CREDITS.md').read_bytes()
 assert {'modinfo.json','vssttmod.dll','assets/vssttmod/config/starter.json','assets/vssttmod/config/commands-zh-cn.json'}<=names
 assert {n for n in names if n.endswith('.dll')}=={'vssttmod.dll'}
 assert all('\\' not in n and not n.startswith('/') and '..' not in n.split('/') for n in names)
 info=json.loads(z.read('modinfo.json'))
 assert info['modid']=='vssttmod' and info['authors']==['HansJack'] and info==json.loads((root/'modinfo.json').read_text(encoding='utf-8-sig'))
 assert info['requiredOnClient'] and info['requiredOnServer']
 for name in names:
  if not name.endswith(('.json','.txt','.dll')): continue
  data=z.read(name)
  for word in ('成就','achievement','vssamod'):
   for encoding in ('utf-8','utf-16-le'):
    assert word.encode(encoding) not in data.lower(), (name, word)
 assert not any(n.endswith(('/tree.json','/guide.json','/coverage.json','/questbook.json','.questbook.json')) for n in names)
 starter=json.loads(z.read('assets/vssttmod/config/starter.json'))
 assert starter['Format']==1 and starter['Chapters'][0]['Cards'][0]['Id']=='author_start'
 pack=json.loads((root/'books/seraph/questbook.json').read_bytes())
 assert pack['Format']==1 and 'Commands' not in pack and 'Commands' not in starter
 tree=pack['Chapters']
 ids={card['Id'] for ch in tree for card in ch['Cards']}
 assert len(ids)==478 and len(tree)==33
 for name in names:
  if name.startswith('assets/'):assert z.read(name)==(root/name).read_bytes(),name
 book=pack['Guide']
 assert set(book)=={'Introduction','Lessons','MainPath','Videos'} and all(book['Introduction'][lang].strip() for lang in ('Zh','En'))
 assert len(set(book['MainPath']))==len(book['MainPath']) and set(book['MainPath'])<=ids
 assert all(l['PrepareZh'] and l['PrepareEn'] and l['ResultZh'] and l['ResultEn'] for l in book['Lessons'])
 for lesson in book['Lessons']:
  if 'Materials' in lesson:
   icons=lesson['Materials']
   assert 1<=len(icons)<=6 and len(set(icons))==len(icons)
   assert all(re.fullmatch(r'[a-z0-9_-]+:[a-z0-9_/-]+',code) for code in icons)
 lessons=[key for lesson in book['Lessons'] for key in lesson['Cards']]
 assert len(set(lessons))==len(lessons)
 assert set(lessons)=={c['Id'] for ch in tree for c in ch['Cards'] if c['Event']!='all'}
 coverage=pack['Coverage']
 assert len(coverage)==155 and len({m['ModId'] for m in coverage})==155
 assert all(set(m['Cards'])<=ids for m in coverage)
 print('Package verified',info['version'],len(tree),'chapters',len(ids),'cards','one introduction',len(lessons),'guided tasks',len(coverage),'mods',len(names),'entries')
