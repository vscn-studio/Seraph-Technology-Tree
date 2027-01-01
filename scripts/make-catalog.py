"""Rebuild or check the curated catalog against a directory of mod ZIPs."""
import argparse, fnmatch, json, os, pathlib, re, zipfile

ROOT=pathlib.Path(__file__).resolve().parents[1]
parser=argparse.ArgumentParser(description=__doc__)
parser.add_argument('--pack',type=pathlib.Path,default=os.getenv('VS_PACK'))
parser.add_argument('--check',action='store_true',help='Compare with the checked-in definitions without overwriting them')
args=parser.parse_args()
if not args.pack or not args.pack.is_dir():
    parser.error('Supply a directory of mod ZIPs with --pack or VS_PACK')

# Some mods use unquoted JSON keys or trailing commas in game definitions.
def field(text,key):
    match=re.search(r'''(?i)["']?\b'''+key+r'''\b["']?\s*:\s*["']?([^"',\n}]+)''',text)
    return match[1].strip() if match else ''

def scan_pack(pack):
    mods={}
    for archive in sorted(pack.glob('*.zip'),key=lambda p:p.name.casefold()):
        with zipfile.ZipFile(archive) as z:
            info=next((x for x in z.namelist() if x.lower()=='modinfo.json'),None)
            if not info:raise ValueError(f'Missing modinfo.json in {archive}')
            mid=field(z.read(info).decode('utf-8-sig'),'modid')
            if mid in {'vssttmod','vssamod'}:continue
            if not mid or mid in mods:raise ValueError(f'Missing or duplicate mod ID in {archive}')
            content=any(re.match(r'assets/[^/]+/(item|block)types/.+\.json$',f)
                        and field(z.read(f).decode('utf-8-sig','replace'),'code') for f in z.namelist())
            mods[mid]=dict(file=archive.name,content=content)
    if not mods:raise ValueError(f'No mod ZIPs in {pack}')
    return mods

scan=scan_pack(args.pack)
chapters=[]
def chapter(name,theme,sound,volume):
    chapters.append(dict(Name=name,Theme=theme,Sound=sound,SoundVolume=volume,Cards=[]))
def card(id,parent,title,flavor,goal,codes,mods='',event='structure',tip='',ground=False):
    codes=codes.split() if isinstance(codes,str) else codes
    mods=mods.split() if isinstance(mods,str) else mods
    tips={'place':'须由有建造权限的成员在领地内亲手放置，走近已有方块不会补记。','structure':'建成设施或走近已有设施即可掌握。拆除后仍保留科技进度。','use':'在领地内右键使用该设施一次。','break':'由有建造权限的成员在领地内开采岩石。','kill':'由有建造权限的成员在领地内猎杀狼。','all':'同一领地须掌握以下全部技术，先后顺序不限。'}
    entry=dict(Id=id,Parent=parent,Title=title,Flavor=flavor,Goal=goal,Tip=tip or tips[event],Event=event,Codes=codes,Mods=mods)
    if ground:entry['GroundStorage']=True
    chapters[-1]['Cards'].append(entry)
# Match completed hearths only. The two long designs also register an ns orientation.
hearths = {
    'stonefire': 'betterbonfires:stonefirepit-*',
    'twigfire': 'betterbonfires:bonfire-twigs-*',
    'coalfire': 'betterbonfires:bonfire-roast-*',
    'tripodfire': 'betterbonfires:bonfire-tripod-*',
    'hearthfire': 'betterbonfires:bonfire-hearth*-*',
    'messfire': 'betterbonfires:bonfire-mess*-*',
    'kilnfire': 'betterbonfires:bonfire-kiln-*',
    'beaconfire': 'betterbonfires:bonfire-beacon-*',
}
chapter('星火初燃','石器、营火与第一间能遮风的屋子','block/torch',0.65)
card('knap','','石器打制','石器时代','在领地内摆出石器打制面','game:knappingsurface*',tip='在领地内用燧石开始打制。摆出打制面即可，无需先做出工具。')
card('fire','knap','篝火取暖','别让火灭了','在领地内建成火堆、围石篝火或营火炉床',
     ['game:firepit-cold','game:firepit-lit','game:firepit-extinct',*hearths.values()],'betterbonfires',tip='搭好炉床即可。只铺引火草或只放一部分燃料还不算建成。')
card('grassbox','fire','草编储物','家当就这么点','安置一只草编箱','grasstoropes:grasschest*','grasstoropes')
card('storage','fire','物资储藏','别再扔地上了','安放箱子、固定篮或储物缸',
     'game:chest-* game:labeledchest-* game:stationarybasket* game:storagevessel-* grasstoropes:grasschest-* glazedpots:storagevessel-*',
     'carryon carryonlib storagetweaks cartcarryonpatch grasstoropes glazedpots')
card('bed','storage','床铺搭设','今晚有床睡','放下床铺、床垫或铺好模块化床',
     'game:bed-* game:strawbedding* comfybeds:bed-* kevinsfurniture:furroll* '
     'modularbeds:featherroll-* modularbeds:springroll-* modularbeds:doublemattress-* '
     'modularbeds:*bed-hay* modularbeds:*bed-feather* modularbeds:*bed-spring*',
     'comfybeds modularbeds vsslssmod',tip='模块化床须铺上床垫。只摆床架、钉好空架或在地上躺下都不算。')
card('rack','storage','工具收纳','各就各位','架起工具架','game:toolrack-*','precisepickedup')
card('torch','fire','火把照明','黑夜退散','在墙上或地上立起火把','game:torch-*','clickuptorches torchesheat')
card('trap','fire','设笼捕鱼','愿者上钩','布设渔篓或堰式鱼笼','primitivesurvival:fishbasket-* primitivesurvival:fishbasketinwater* primitivesurvival:weirtrap*','primitivesurvival')
card('hunt','fire','营地防狼','狼来了，真的','在领地内猎杀一头狼','game:wolf-*','bloodtrail creaturefootsteps',event='kill')
card('stone','knap','岩石开采','石头也有脾气','在领地中开采一块岩石','game:rock-*','stonepickaxe visibleoresandminerals',event='break')
card('workspace','knap','手工制作台','有个地方下手','放置实体制作台面','rkncrafting:craftingsurface*','rkncrafting')
card('stamina','bed','劳作与歇脚','留点力气回家','查看耐力恢复，区分坐下休息和躺下入睡',[],'vsslssmod seraphstatushud',event='read',
     tip='长按工具和持续疾跑都会拖延恢复。按 C 查看耐力、疲劳和睡压。')
card('practice','stone','熟能生巧','看看今天的收获','比较一次采矿前后的个人特质进度',[],'seraphleveling',event='read',
     tip='个人特质随角色积累。领地里的「岩石开采」只记录一次符合条件的开采。')
card('foothold','bed','定居营地','此心安处','备齐篝火、储物容器和床铺',['fire','storage','bed'],event='all')
chapter('泥与火之歌','陶器、砖瓦与一口热饭','block/ceramicplace',0.35)
card('clay','fire','陶坯成型','初试陶艺','在领地中开始一件陶坯','game:clayform*',tip='在领地内用黏土开始塑形。摆出陶坯即可，无需等到烧制完成。')
card('kiln','clay','坑窑烧陶','土坑里的魔法','建成一座坑窑','game:pitkiln*')
card('claypot','kiln','第一口陶锅','围着火堆分一锅汤','在地上摆出烧好的陶锅','game:claypot-*-fired game:claypot-*-cooked','betterbonfires cookui',ground=True,
     tip='把空陶锅或装有熟食的陶锅摆在地面上，等任务亮起再移到炉床。生坯和炉内物品不计入。')
card('vessel','kiln','陶缸储藏','能装就是好东西','安置烧制后的储物缸','game:storagevessel-* glazedpots:storagevessel*','glazedpots')
card('quern','vessel','石磨制粉','磨洋工也是技术','在领地中安置石磨','game:quern-*')
card('oven','quern','黏土烤炉','火候的学问','建起黏土烤炉','game:clayoven-*','stickroast')
card('claywheel','clay','陶轮拉坯','这回轮到陶了','安放陶轮','potterwheelfork:potterswheel*','potterwheelfork')
card('brick','kiln','砖石砌筑','砖心不改','以烧制砖块砌起建筑','game:claybricks-*','brickyard')
card('glaze','brick','釉面砖铺设','给日子上点釉','建造釉面砖或釉面地砖','bricklayers:glazedbricks-* bricklayers:glazedtiles-*','bricklayers')
card('clayroof','brick','陶瓦铺顶','头顶一片瓦','铺设陶瓦屋顶','game:clayshingleblock-* bricklayers:clayshingleblock-*','bricklayers vsroofing')
card('stoneoven','oven','石砌炉灶','大厨的野心','建成石砌炉灶控制块','stonebakeoven:ovencontroller*','stonebakeoven ovensmoking')
card('roast','claypot','炉边烘烤','慢火有回甘','安置烧好的乡野烤盘或熏架','rusticcookery:roastingdish-*-fired rusticcookery:smokerack-*','rusticcookery betterbonfires')
card('clayage','oven','陶器与炊事','烟火人家','建好坑窑，安置储物缸、石磨和烤炉',['kiln','vessel','quern','oven'],event='all')
chapter('金石相鸣','铜、青铜与真正的工匠','effect/anvilhit1',0.36)
card('mold','kiln','工具铸模','铸就开端','在领地中安放烧好的工具铸模','game:toolmold-*-fired-*',ground=True)
card('copper','mold','铜砧锻造','铜器时代','安放一座铜砧','game:anvil-copper')
card('forge','copper','锻炉','炉火纯青之前','建起锻炉','game:forge*')
card('bronze','forge','青铜锻造','合金这回事','安放锡青铜、铋青铜或黑青铜砧','game:anvil-tinbronze* game:anvil-bismuthbronze* game:anvil-blackbronze*')
card('lantern','copper','提灯照明','一灯初明','在领地中安放提灯','game:lantern-*','oillampsanywhere candela')
card('key','bronze','钥匙铸模','家门钥匙','安置烧好的钥匙铸模','vsmechanicallocks:keymold-burned-*','vsmechanicallocks',ground=True)
card('workbench','bronze','工具匠工作台','工欲善其事','建立工具匠工作台','toolsmith:workbench*','toolsmith toolsmithweapons')
card('grind','workbench','刃具研磨','磨刀不误砍柴工','安置磨刀石设施','toolsmith:grindstone* game:grindingwheel*','toolsmith')
card('hide','forge','皮革晾制','有皮有面','建成一座制革架','hideracks:rack-*','hideracks')
card('barrel','hide','木桶加工','木桶里的化学','在领地中安置木桶','game:barrel','soapandlyecontinued')
card('quicklime','barrel','石灰烧制','石灰的火候','安放生石灰堆或石灰窑炉床','immersivequicklime:quicklimepile* immersivequicklime:flintbed*','immersivequicklimefork')
card('compass','bronze','罗盘定向','心中自有南北','安放司南或航海罗盘','chinesecompass:sinan chinesecompass:marinerscompass*','chinesecompass',ground=True)
card('bronzeage','bronze','青铜冶金','敲开青铜之门','建起锻炉，安放铜砧和青铜砧',['copper','forge','bronze'],event='all')
chapter('田园有约','耕种、畜牧与越冬的准备','block/plant',1)
card('field','foothold','开垦耕地','种瓜得瓜','领地中拥有耕地','game:farmland-*','farmingrevamped invfarming terraprety ashes')
card('crop','field','作物栽培','春种一粒粟','领地中已有栽种作物','game:crop-* pemmican:crop-* herbalmedicinals:crop-*','longtermfood herbalmedicinals')
card('irrigate','field','农田灌溉','田里不靠天','建造灌溉容器或沟渠','primitivesurvival:irrigationvessel* primitivesurvival:furrowedland*','primitivesurvival')
card('noria','irrigate','筒车提水','水往高处走','安放筒车底座、轮毂或整机','chinesefarming:noria-* chinesefarming:noriacomplete* chinesefarming:noriahub*','chinesefarming')
card('compost','field','堆肥','肥水不流外人田','建起堆肥堆或堆肥槽','naturalfertilizer:manurepile* vsslssmod:compostdung-* cottageindustry:compostbay*','naturalfertilizer')
card('bees','crop','养蜂','嗡嗡嗡有限公司','安放蜂箱','game:skep-*')
card('trough','field','牲畜饲喂','开饭铃响了','为牲畜建起食槽','game:trough-*','catchlivestock betterentityinteraction')
card('nest','trough','禽巢搭建','先有鸡还是先有窝','安放鸡窝或巢箱','game:henbox* genelib:nestbox','genelib flocks')
card('hutch','trough','镂空竹笼','笼里乾坤','在领地内放下镂空竹笼','chinesefarming:bamboocage*','chinesefarming')
card('tranq','hutch','搬运昏睡动物','醒来之前要到家','把昏睡的动物送进围栏',[],'tranqarrows',event='read',tip='留意肩扛提示中的苏醒时间。搬运动物不计入领地进度。')
card('mushroom','crop','菌菇培育','蘑菇不是天上掉的','安放蘑菇培养基','wildfarmingfork:mushroomsubstrate*','wildfarmingfork foragersgamble')
card('slaughter','trough','屠宰加工','庖丁的工作间','建成屠宰台','butchering:butchertable*','butchering butcheringseraphlevelingcompatibility')
card('smokefood','slaughter','肉类熏制','把秋天存起来','建成熏肉架或熏制设施','butchering:smokingrack* primitivesurvival:smoker-*','butchering')
card('foodshelf','smokefood','食品储藏','粮仓不嫌满','安置食品架或食品陈列柜','foodshelves:breadshelf* foodshelves:fooddisplaycase* foodshelves:vegetablebasket*','foodshelves offlinenospoil')
card('silo','foodshelf','谷物筒仓','丰年有余粮','建造谷物筒仓','cottageindustry:grainsilo-*','cottageindustry')
card('farmage','foodshelf','农牧生产','仓廪实','开垦耕地、栽种作物，安置食槽和食品架',['field','crop','trough','foodshelf'],event='all')
chapter('铁与风的回响','块炼铁、传动与第一座机械工坊','effect/latch',0.38)
card('bloomery','bronzeage','块炼炉炼铁','火中取铁','在领地中建起块炼炉底座','game:bloomerybase-*')
card('iron','bloomery','铁砧锻造','打铁还需自身硬','安放铁砧或陨铁砧','game:anvil-iron* game:anvil-meteoriciron*')
card('wind','iron','风力驱动','借东风','架起风车转子','game:windmillrotor-*')
card('waterwheel','iron','水力驱动','水磨功夫','建起水车轮','game:waterwheel-* cottageindustry:largewaterwheel-*','tandemwaterwheelfix cottageindustry')
card('axle','wind','轴传动','传动有方','铺设木传动轴','game:woodenaxle-*')
card('gear','axle','齿轮传动','齿齿相扣','建造大型齿轮','game:largegear3')
card('helve','gear','机械锻锤','锤子自己动了','建起杵锤底座','game:helvehammerbase-*')
card('pulverizer','helve','机械粉碎','磨成粉再说','建造粉碎机框架','game:pulverizerframe-*','em')
card('sawhorse','iron','锯架加工','木头有了着落','安放沉浸木工锯架','immersivewoodworking:sawhorse','immersivewoodworking')
card('split','workspace','木料劈分','劈开一条新路','安放劈木墩或伐木工台',
     'loggingmod:splittinglog* loggingmod:debarkedsplittinglog* loggingmod:boundsplittinglog* loggingmod:advancedsplittinglog* loggingmod:buckingstation* immersivewoodworking:choppingblock*',
     'loggingmod immersivewoodworking')
card('quarry','iron','楔裂采石','开山有术','在领地中布设楔与羽','stonequarry:plugandfeather-*','stonequarryrepckfipil')
card('mechanicalage','pulverizer','机械工坊','机械之心','架设传动轴、大齿轮、杵锤底座和粉碎机框架',['axle','gear','helve','pulverizer'],event='all')
chapter('炉火照长夜','钢铁、加工与规模化生产','block/cokeovendoor-close',0.42)
card('refractory','pulverizer','耐火砖砌筑','耐得住这份热','砌筑优质耐火砖','game:refractorybricks-good-*','pyrogenesiscontinued')
card('coffin','refractory','石棺渗碳炉','黑箱炼钢法','建造石棺渗碳炉的棺体','game:stonecoffinsection-*')
card('steel','coffin','炼钢准备','钢铁时代的门槛','备好优质耐火砖、渗碳炉棺体和铁砧',['refractory','coffin','iron'],'smithingplusplus',event='all',tip='同一领地备齐以下设施即可，无需先炼出钢锭。')
card('sawmill','sawhorse','机械锯木','木屑纷飞','架设沉浸木工锯木机机架','immersivewoodworking:sawmill-frame-*','immersivewoodworking')
card('debarker','sawmill','机械剥皮','树皮分家','架设机械剥皮机机架','immersivewoodworking:debarker-frame-*','immersivewoodworking')
card('chopper','debarker','机械劈柴','柴火自由','架设机械劈柴机机架','immersivewoodworking:chopper-frame-*','immersivewoodworking')
card('millstones','gear','大型石磨','大磨盘转起来','建成乡村工业石磨主体','cottageindustry:stonemill-*','cottageindustry')
card('highbloomery','bloomery','高炉炼铁','炉子还能再大点','搭建高炉炼铁设施的炉膛','cottageindustry:highbloomery-hearth-*','cottageindustry')
card('saltpond','barrel','盐田晒盐','海风里的结晶','建造盐田主池','fieldsofsalt:pondmain','fieldsofsalt')
card('screw','waterwheel','螺旋提水','阿基米德点了个赞','建造螺旋提水装置','game:archimedesscrew-* archimedes_screw:water-*','thetruearchimedesscrew')
card('spinning','crop','纺车纺纱','一线牵千丝','安置纺车','spinningwheel:hpspinningwheel*','spinningwheel')
card('loom','spinning','飞梭织布','经纬之间','安置飞梭织机','spinningwheel:hpflyshuttleloom*','spinningwheel')
card('gunsmith','steel','枪匠工作台','火药时代的工位','建造枪匠工作台','gunsofhistory:gunsmithbench*','gunsofhistory')
card('industryage','steel','规模化生产','百工兴作','做好炼钢准备，架设锯木机机架和大石磨',['steel','sawmill','millstones'],event='all')
chapter('人间烟火','饮水、草药、舒适与公共卫生','effect/water-fill2',0.62)
card('well','wellwall','水井汲水','吃水不忘挖井人','建造井口或汲水滑轮','vsslssmod:wellhead watersheds:wellpulley*','vsslssmod watersheds')
card('pump','well','手压水泵','一压一口甘泉','建造手压水泵底座','vsslssmod:pumpbase','vsslssmod')
card('filter','well','饮水净化','清清白白一杯水','安置过滤锅或水处理设施','vsslssmod:filterpot vsslssmod:watertreatment','vsslssmod')
card('hydration','filter','饮水与体温','等一等再喝','检查水质和温度，确认饮水已被吸收',[],'vsslssmod',event='read',
     tip='看准交互提示。空手对已摆放的水桶按 Shift + 右键会清洗身体。')
card('latrine','well','厕所建造','文明从这里开始','建造厕所','vsslssmod:latrine','vsslssmod')
card('bath','filter','沐浴设施','把风尘洗一洗','建造木浴桶或铜浴缸','vsslssmod:bathtub vsslssmod:copperbathtub','vsslssmod')
card('ashsoap','bath','火灰制皂','灶灰也有用','用火堆灰烬制碱液，再用木桶制皂',[],'vsslssmod betterbonfires',event='read',tip='看清桶内产物再密封。制皂是操作指南，不计入公共卫生的建设条件。')
card('chimney','fire','烟囱排烟','让烟往高处走','建造生活模拟烟囱','vsslssmod:chimney vsslssmod:chimney-*','realsmoke realsmokeqppatch vsslssmod')
card('tea','claypot','陶壶煮茶','先喝口茶再说','安置陶茶壶','herbalinfusions:clayteapot','herbalinfusions slowtox yangcoifix betterbonfires',ground=True)
card('dryherbs','tea','草药晾晒','留住一缕草木香','建造草药晾架','herbalinfusions:dryingframe-* herbalinfusions:dryingframewall-*','herbalinfusions')
card('mortar','dryherbs','药臼研磨','草木有方','安置药臼','herbalmedicinals:mortar','herbalmedicinals',ground=True)
card('apothecary','mortar','药剂调制','药师的小天地','建造药剂工作台','herbalmedicinals:apothecarybench-*','herbalmedicinals progressivebleeding downed carried tranqarrows')
card('firstaid','apothecary','伤口止血','先稳住伤势','在人体窗确认出血，练习按压和包扎',[],'vsslssmod progressivebleeding',event='read',
     tip='按住 P 只在持续按压时减轻最大伤口的出血。包扎后再核对所有伤口。')
card('rescue','firstaid','同伴救援','报出最近的路标','倒地后报告位置，队友按提示拖离险处并救援',[],'downed carried',event='read',
     tip='本包倒地时会隐藏地图。出发前先约定沿途集合点。')
card('distill','tea','蒸馏设备','滴滴皆学问','安置蒸馏头或冷凝桶','herbalinfusions:stillhead-* herbalinfusions:wormtub','herbalinfusions')
card('ferment','distill','发酵酿造','时间是最后一味料','安置发酵桶','herbalinfusions:fermentingvat','herbalinfusions')
card('incense','dryherbs','熏香','一炉清香','安置香炉或熏香碗','herbalsmokeables:censer herbalsmokeables:incensebowl','herbalsmokeables',ground=True)
card('tankard','ferment','酒器陈设','举杯邀明月','安放啤酒杯或高脚杯','tankardsandgoblets:tankard-* tankardsandgoblets:goblet-*','tankardsandgoblets',ground=True)
card('comfort','bed','家具陈设','陋室也有春天','安置家具柜或床头柜','kevinsfurniture:cabinet-* kevinsfurniture:nightstand-*','kevinsfurniture vsslssmod')
card('publichealth','bath','公共卫生','安居才能乐业','建好取水、净水、如厕和沐浴设施',['well','filter','latrine','bath'],event='all')
chapter('山河与归途','道路、建筑与航行的准备','block/planks',0.84)
card('path','foothold','道路铺设','路是走出来的','修建石路或夯土路','game:stonepath-* game:packeddirt desirepaths:soilpath-*','desirepaths fastpackeddirtpaths footprints')
card('scaffold','path','脚手架搭建','再往高处搭一层','搭设施工脚手架','scaffolding:scaffolding-*','scaffolding easybuilding')
card('chisel','scaffold','微方块雕刻','一凿一世界','在领地内雕刻微方块','game:chiseledblock* game:microblock*','chiseltools chiseledwallmounting freeplace')
card('roof','scaffold','屋顶铺设','屋上有瓦，心里不慌','铺设屋顶结构的方块','vsroofing:roof-* game:slantedroofing* bricklayers:slantedroofing*','bricklayers vsroofing')
card('garden','path','花坛营造','篱边自有小天地','建造花坛','flowerbeds:flowerbed-* flowerbeds:flowerbedlow-* flowerbeds:flowerbedhalfraised-*','flowerbeds seasonalflowers duncansgrass')
card('gate','roof','城门防御','一夫当关','建造闸门、吊桥或城门','portcullis:portcullis-* portcullis:drawbridge-* portcullis:door-*','portcullis')
card('bridge','path','绳桥架设','天堑变通途','搭建绳桥','ziplines:ropebridge-* primitivesurvival:monkeybridge-*','ziplines')
card('rope','bridge','绳索攀登','山高自有攀登处','固定攀爬绳或岩钉','ziplines:climbingrope-* ziplines:piton-*','ziplines crawlanddive')
card('cart','path','车架装配','商队出发之前','放置车架建筑','cartwrightscaravan:cartcarcass*','cartwrightscaravan')
card('horsehaul','cart','马辕挂车','让马儿搭把手','给成年马装马辕，挂接手推车',[],'vsscpmod equusferus cartwrightscaravan',event='read',tip='挂接动作不计入领地进度。先空车试走，再装货。')
card('waymap','compass','绘制纸图','把回家的路画下来','主手持已绘制的纸莎草或羊皮纸地图','immersivemaps:map-papyrus immersivemaps:map-parchment','immersivemaps immersivemapsapi',event='map',tip='在有建造权的领地内，主手拿起绘制好的普通纸图。空白图不计入。')
card('naval','waymap','船首装饰','愿乘长风','安置船首像，为船坞作准备','shipwright:agedfigurehead-*','shipwright walkableentities equusferus',ground=True)
card('weather','waymap','气温预报','观天知冷暖','安放时序温度预报仪','dynamicseasonaltemperature:temporaltempforecaster*','dynamicseasonaltemperature betterandimprovedweather2 icecycle')
card('routes','bridge','交通网络','四通八达','修路、架设绳桥并绘制纸图',['path','bridge','waymap'],event='all')
chapter('文明的余音','贸易、艺术与先民留下的问号','player/coin4',1)
card('council','foothold','绘制部落范围','把家园画下来','在纸图上绘制范围并保存','immersivemaps:map-papyrus immersivemaps:map-parchment','vsscsmod immersivemapsapi immersivemaps',event='sketch',tip='在有建造权的领地内，主手拿起已保存手绘线条的普通纸图。无需提交领地。')
card('shop','council','柜台贸易','开张大吉','建造商店柜台','vinconomy:shopregister-* vinconomy:purchasestall-*','vinconomy commercially')
card('warehouse','shop','分类仓储','仓库管理员上线','安置资源箱或装备专用架','purposefulstorage:resourcebin-* purposefulstorage:weaponrack-*','purposefulstorage')
card('art','council','绘画','颜料比语言更长久','安置画架或画布','vintagecanvas:easel-* vintagecanvas:canvas-*','vintagecanvas')
card('music','art','乐谱与留声','给文明留点旋律','安置乐谱架、唱机或八音盒','vsinstrumentsredux:musiclectern-* vsinstrumentsredux:phonograph-* vsinstrumentsredux:musicbox-*','vsinstrumentsredux vsinstrumentsreduxexpansionc jaunt')
card('piano','music','大型乐器','此间有清音','安置钢琴、古筝或管风琴','vsinstrumentsredux:instrument_standingpiano-* vsinstrumentsredux:instrument_guzheng-* vsinstrumentsredux:instrument_pipeorgan-*','vsinstrumentsreduxexpansionc')
card('archive','council','典籍收藏','书页间的文明','建造书架或卷轴架','game:bookshelf game:scrollrack','seraphguide seraphguidepackage betterhandbook pinyinsearch')
card('translocator','iron','传送器操作','先民的门铃','在领地内与传送器交互','game:statictranslocator-*','komet',event='use')
card('jonas','translocator','约纳斯装置','约纳斯的回声','建造约纳斯装置','game:jonas-*')
card('civilized','archive','城镇文化','文明不会自己长出来','保存手绘范围，安置柜台、画架或画布及书架或卷轴架',['council','shop','art','archive'],event='all')
card('seraph','civilized','综合聚落','炽天使，欢迎回家','发展青铜冶金、机械工坊、规模化生产、公共卫生与城镇文化',['bronzeage','mechanicalage','industryage','publichealth','civilized'],event='all')

chapter('汽笛初鸣','蒸汽动力、矿车轨道与沿线信号','block/heavymetal-hit',0.34)
card('engine','gear','初型蒸汽机','第一声汽笛','安装原始蒸汽机','yangtransport:steamengine-primitive-*','yangtransport')
card('simpleengine','engine','简易蒸汽机','锅炉旁的改进','安装简易蒸汽机','yangtransport:steamengine-simple-*','yangtransport')
card('standardengine','simpleengine','标准蒸汽机','轮轴有了节拍','安装标准蒸汽机','yangtransport:steamengine-standard-*','yangtransport')
card('advancedengine','standardengine','高级蒸汽机','让飞轮转起来','安装高级蒸汽机','yangtransport:steamengine-advanced-*','yangtransport')
card('tram','engine','矿车铺轨','矿洞里的两条线','铺设一段矿车轨道','yangtransport:wagonrails-*','collisionflowfields evilinteractionrangehack integratedmodmanager yttenhancedinteractionfiltering yangtransport')
card('tramturn','tram','矿道转弯','矿脉往左拐','铺出矿车弯轨或坡轨','yangtransport:wagonrails-turn-* yangtransport:wagonrails-slope-*','yangtransport')
card('tramcross','tramturn','矿道交会','岔路口慢行','铺出矿车三岔或交叉轨道','yangtransport:wagonrails-tw-* yangtransport:wagonrails-crossing-*','yangtransport')
card('tramstop','tram','矿车站台','到站卸货','铺设矿车车站轨道','yangtransport:wagonrails_station-*','yangtransport')
card('tramone','tramstop','矿道单行','请勿逆行','铺设矿车单向轨道','yangtransport:wagonrails_oneway-*','yangtransport')
card('tramsignal','tramstop','矿道信号','灯亮再走','铺设矿车信号轨道','yangtransport:wagonrails_signal-*','yangtransport')
card('tramchain','tramsignal','矿道连锁','前方还有一盏灯','铺设矿车连锁信号轨道','yangtransport:wagonrails_chain-*','yangtransport')
card('tramline','tramchain','矿区运输','一车接一车','备齐矿车轨道、车站、单行和两种信号','tram tramstop tramone tramsignal tramchain',event='all')

chapter('铁道纵横','标准轨道、道岔与铁路枢纽','block/metaldoor-place',0.35)
card('rail','tram','干线铺轨','始于一根枕木','铺设标准直轨','yangtransport:widerails_straight-*','yangtransport')
card('railbend','rail','铁路转弯','沿山绕行','铺设标准急弯或缓弯轨道','yangtransport:widerails_turn_sharp-* yangtransport:widerails_turn_wide-*','yangtransport')
card('railslope','rail','铁路爬坡','翻过山脊','铺设标准长坡或短坡轨道','yangtransport:widerails_slope_long-* yangtransport:widerails_slope_short-*','yangtransport')
card('swerve','railbend','错位变线','借道而过','铺设标准偏移轨道','yangtransport:widerails_swerve-*','yangtransport')
card('fork','rail','铁路道岔','下一站往哪边','铺设标准分岔轨道','yangtransport:widerails_fork-*','yangtransport')
card('station','rail','铁路车站','月台候车','铺设标准车站轨道','yangtransport:widerails_station-*','yangtransport')
card('oneway','station','干线单行','去程与回程','铺设标准单向轨道','yangtransport:widerails_oneway-*','yangtransport')
card('signal','station','区间信号','车距有数','铺设标准信号轨道','yangtransport:widerails_signal-*','yangtransport')
card('chainsignal','signal','联锁信号','路口留空','铺设标准连锁信号轨道','yangtransport:widerails_chain-*','yangtransport')
card('railsplit','fork','扩展分岔','多一条去路','铺设扩展单分岔或双分岔轨道','yttextendedrails:widerails_split-* yttextendedrails:widerails_dsplit-*','yttextendedrails')
card('tsplit','railsplit','丁字分岔','左右逢源','铺设丁字分岔轨道','yttextendedrails:widerails_tsplit-*','yttextendedrails')
card('pcross','fork','平面交叉','两线相逢','铺设普通或紧凑型十字交叉轨道','yttextendedrails:widerails_pcrossing-* yttextendedrails:widerails_pcrossing_compact-*','yttextendedrails')
card('ncross','pcross','斜向交叉','斜穿干线','铺设斜向交叉轨道','yttextendedrails:widerails_ncrossing-*','yttextendedrails')
card('tcross','pcross','丁字交汇','三方来客','铺设丁字交叉轨道','yttextendedrails:widerails_tcrossing-*','yttextendedrails')
card('xcross','tcross','多向交汇','四方通达','铺设多向交叉轨道','yttextendedrails:widerails_xcrossing-*','yttextendedrails')
card('railhub','xcross','铁路枢纽','列车即将进站','建成直轨、车站、道岔、联锁与多向交汇','rail station fork chainsignal xcross',event='all')

chapter('轮轴之间','齿轮换向、离合制动与物料输送','block/chute',0.5)
card('angle','axle','转角传动','换个方向使劲','架设转角齿轮','game:angledgears-*')
card('spur','angle','正齿轮','小齿拨大轮','安装正齿轮','game:spurgear-*')
card('vertical','spur','立式齿轮','立起来转','安装立式齿轮','cottageindustry:verticalgear*','cottageindustry')
card('pinion','vertical','笼式小齿轮','圆笼咬合','安装笼式小齿轮','cottageindustry:lanternpinion*','cottageindustry')
card('transmission','angle','传动箱','动力有了去处','安装传动箱','game:transmission-*')
card('clutch','transmission','离合控制','合时转，离时停','安装离合器','game:clutch-*')
card('brake','transmission','机械制动','该停就停','安装制动器','game:brake-*')
card('toggle','clutch','曲柄传动','一推一拉','安装木制传动连杆','game:woodentoggle-*')
card('pushbeam','axle','人力推杆','今天轮到我推磨','在传动轴上装好人力推杆','cottageindustry:pushbeam cottageindustry:pushbeamshaft-*','cottageindustry',
     tip='装到轴上后走近立柱即可。只做出手中的推杆还需安装。')
card('hopper','angle','漏斗进料','一口吞下','安装漏斗','game:hopper')
card('chute','hopper','滑槽输送','顺势而下','铺设输送滑槽','game:chute-*')
card('spout','chute','磨坊出料','面粉落袋','安装磨坊出料口','cottageindustry:mealspout-*','cottageindustry')
card('barrelrun','chute','滚桶轨道','滚着进窖','铺设滚桶轨道','cottageindustry:barrelrun-*','cottageindustry')
card('switchrun','barrelrun','滚桶分流','各回各窖','放置滚桶轨道开关','cottageindustry:barrelswitch-*','cottageindustry')
card('cellar','barrelrun','酒窖装卸','酒桶稳稳落地','安装酒窖滑架或滚桶门','cottageindustry:cellarskid* cottageindustry:barreldoor*','cottageindustry')
card('control','brake','动力调度','收放自如','备齐转角齿轮、传动箱、离合器与制动器','angle transmission clutch brake',event='all')

chapter('百炼成器','炭窑、风箱、铸造与枪匠工序','block/ingot',0.44)
card('charcoal','fire','木炭烧制','封土留火','在领地内建起木炭窑','game:charcoalpit')
card('ingotmold','charcoal','金属锭模','积少成锭','安放烧好的金属锭模','game:ingotmold-*-fired',ground=True)
card('moldrack','ingotmold','铸模收纳','一排等着开浇','架设铸模架','game:moldrack*')
card('bellows','charcoal','风箱鼓风','炉膛深呼吸','安装风箱','game:bellows-*')
card('hearth','bellows','工业锻炉','炉床铺炭','安放乡村工业锻炉炉床','cottageindustry:forgehearth*','cottageindustry')
card('bloomchimney','bellows','炉身加高','热气往上走','建造块炼炉烟道','game:bloomerychimney*')
card('furnacewall','bloomchimney','高炉砌筑','炉身渐高','搭建高炉炉身或炉喉','cottageindustry:highbloomery-section* cottageindustry:highbloomery-throat*','cottageindustry')
card('blastair','furnacewall','高炉送风','让炉火再旺些','安装高炉风箱','cottageindustry:highbloomerybellows-*','cottageindustry')
card('coke','charcoal','焦炉封门','封炉候火','安装焦炉门','game:cokeovendoor-*')
card('coffinlid','coke','石棺封盖','盖上最后一块石板','安放渗碳炉的石棺盖','game:stonecoffinlid-*')
card('limegrate','coke','石灰窑炉箅','石灰窑也要透气','安装拱形炉箅','immersivequicklime:domedgrate*','immersivequicklimefork')
card('gunstock','moldrack','枪托雕刻','木纹顺着手心','摆出枪匠雕刻台面','gunsofhistory:carvingsurface*','gunsofhistory')
card('gunmold','gunstock','枪件铸模','模中藏机巧','安放烧制好的枪匠铸模','gunsofhistory:castmold-*-fired-*','gunsofhistory',ground=True)
card('gunshop','gunmold','枪械工坊','木与金属相合','备齐枪匠工作台、雕刻台面与枪件铸模','gunsmith gunstock gunmold',event='all')
card('foundry','blastair','铸造车间','风助火势','备齐炭窑、金属锭模、锻炉炉床和高炉风箱','charcoal ingotmold hearth blastair',event='all')

chapter('林深石远','伐木、木料堆存与矿石开采','block/chop1',0.44)
card('chopblock','split','劈柴墩','落斧有处','安置沉浸木工劈柴墩','immersivewoodworking:choppingblock*','immersivewoodworking')
card('boundlog','split','加固劈木墩','扎牢再劈','放置捆扎或高级劈木墩','loggingmod:boundsplittinglog* loggingmod:advancedsplittinglog*','loggingmod')
card('bucking','split','架上截木','把长料架稳','搭好普通或大型截木台','loggingmod:buckingstation-*','loggingmod',
     tip='绑绳完工后再走近核对。散放的树干、未绑的框架和锯架各有别的用途。')
card('logsaw','boundlog','伐木锯台','顺着纹理锯','放置伐木扩展的标准或高级锯架','loggingmod:sawhorsestandard* loggingmod:sawhorseadvanced*','loggingmod')
card('trunks','logsaw','原木堆场','圆木别乱滚','建造原木储架或吊架','loggingmod:trunkstorage-* loggingmod:trunksling-*','loggingmod')
card('sticks','trunks','枝条收纳','积枝成捆','放置树枝储架','loggingmod:stickstorage','loggingmod')
card('resin','logsaw','树脂收集','林中的琥珀','安放树脂架','loggingmod:resinrack-*','loggingmod')
card('tar','resin','木焦油收集','松香留在罐中','放置烧好的带孔陶罐或焦油罐','immersivewoodworking:perforatedpot-*-fired immersivewoodworking:tarpot','immersivewoodworking',ground=True)
card('slab','trunks','半木铺板','一木两用','铺设半圆木板','immersivewoodworking:halflogslab*','immersivewoodworking')
card('rubble','stone','碎石收集','碎石也有用','安置碎石储仓','stonequarry:rubblestorage*','stonequarryrepckfipil')
card('cutrock','rubble','整石存放','留一块好石料','放置采石场石板','stonequarry:stoneslab-*','stonequarryrepckfipil vsscpmod')
card('firequarry','stone','火烧采石','趁岩石还热','在领地内亲手敲碎一块裂岩','game:crackedrock-*','betterbonfires',event='break',tip='判定的是开采裂岩。仅加热、浇水或让岩石直接碎落都不能代替这一步。')
card('blast','rubble','爆破采石','开山之前','布设岩石爆破弹','primitivesurvival:rockblastingbomb* game:bomb-*','primitivesurvival')
card('copperore','rubble','铜矿开采','山壁上一点绿','在领地内开采含自然铜的矿石','game:ore-*-nativecopper-*',event='break',tip='有建造权限的成员须在领地内亲自开采对应矿石。')
card('coalore','copperore','煤层开采','地下的燃料','开采褐煤、烟煤或无烟煤矿石','game:ore-lignite-* game:ore-bituminouscoal-* game:ore-anthracite-*',event='break',tip='有建造权限的成员须在领地内亲自开采对应矿石。')
card('ironore','copperore','铁矿开采','铁砧从这里来','开采赤铁矿、磁铁矿或褐铁矿','game:ore-*-hematite-* game:ore-*-magnetite-* game:ore-*-limonite-*',event='break',tip='有建造权限的成员须在领地内亲自开采对应矿石。')
card('miner','ironore','矿场经营','地底的家底','在同一领地开采铜矿、煤矿与铁矿','copperore coalore ironore',event='all')

chapter('四时农事','果木、田间水利与谷仓设施','block/leafy-picking',0.75)
card('cutting','crop','浆果扦插','一枝也能成园','插下浆果灌木插枝','game:fruitingbushcutting-*',event='place')
card('orchard','cutting','果树育苗','多年后乘凉','在领地栽下果树插枝','game:fruittree-cutting',event='place')
card('hive','cutting','蜂群入巢','新邻居嗡嗡叫','领地内拥有住进蜂群的蜂箱','game:skep-*-populated-*')
card('plough','field','曲辕犁翻土','把田垄推直','用曲辕犁翻出三行相邻耕地',[],'chinesefarming',event='read',tip='农具本身不计进度。翻出的耕地可完成「开垦耕地」。')
card('seeder','plough','三脚耧车','三行一道走','沿中间一垄播种，试用挽具牵引',[],'chinesefarming',event='read',tip='耧车本身不计进度。种下的作物可完成「作物栽培」。')
card('pole','seeder','竹扁担挑运','两头都是收成','将箱笼挂在扁担两端并挑起',[],'chinesefarming',event='read',tip='扁担是可搬动的实体。要记录竹笼，请另将空笼放在领地内。')
card('flume','noria','水槽引流','一渠清水','安装筒车引水槽','chinesefarming:noriaflume-*','chinesefarming')
card('sluice','flume','田间水闸','开合有时','安装筒车水闸','chinesefarming:noriagate-*','chinesefarming')
card('hay','cutting','干草打捆','冬天的口粮','存放干草块或捆扎草包','game:hay-* cottageindustry:haybale','cottageindustry')
card('haystack','hay','草垛储草','一垛过冬粮','建造乡村工业草垛','cottageindustry:haystack','cottageindustry')
card('dryrack','hay','作物风干','等北风来','架设乡村工业晾晒架','cottageindustry:dryingrack','cottageindustry')
card('weathering','dryrack','露天陈放','日晒雨淋','架设露天风化架','cottageindustry:weatheringrack*','cottageindustry')
card('ensile','haystack','青贮发酵','草料封仓','建造发酵筒仓','cottageindustry:fermentationsilo-*','cottageindustry')
card('staddle','hay','仓底防潮','离地三尺','安放仓底垫石或筒仓支脚','cottageindustry:staddlestone-* cottageindustry:silostilt','cottageindustry')
card('raiser','staddle','筒仓提升','高处投料','安装筒仓提升装置','cottageindustry:siloraiser-*','cottageindustry')
card('shelter','raiser','仓顶遮雨','雨打不湿粮','铺设筒仓顶棚','cottageindustry:siloroof-*','cottageindustry')
card('granary','shelter','丰收粮仓','颗粒归仓','备齐筒仓、垫脚、提升装置和顶棚','silo staddle raiser shelter',event='all')

chapter('渔猎山泽','设陷、渡水、屠宰与野外照明','block/reedtrapshut',0.45)
card('snare','trap','绳套设捕','静候脚步','布设绳套陷阱','primitivesurvival:snare-*','primitivesurvival')
card('trail','snare','循迹寻兽','泥地会留下线索','沿脚印和血迹判断猎物去向，认清回营路线',[],'footprints bloodtrail creaturefootsteps vsslssmod',event='read',
     tip='玩家也会留下脚印。先在营地边缘走一小圈，认清自己的足迹。')
card('deadfall','snare','落石陷阱','一触即落','布设落石陷阱','primitivesurvival:deadfall-*','primitivesurvival')
card('baskettrap','snare','编筐诱捕','小门只进不出','放置捕兽筐或捕兽箱','game:baskettrap-* game:trapcrate-*','catchlivestock')
card('stake','trap','岸边立桩','下水之前','在岸边或水中安放木桩','primitivesurvival:stake-* primitivesurvival:stakeinwater-*','primitivesurvival')
card('trotline','stake','延绳垂钓','一线多钩','布设带饵的延绳钓具','primitivesurvival:limbtrotlinelure*','primitivesurvival')
card('dock','stake','浮动码头','靠岸有处','建造浮动码头','primitivesurvival:floatingdock-*','primitivesurvival')
card('raft','dock','木筏渡河','一筏随波','安放木筏','primitivesurvival:raft-*','primitivesurvival')
card('fireflies','dock','萤火微光','星光落入瓶中','放置萤火虫照明设施','primitivesurvival:fireflies*','primitivesurvival')
card('woodlight','fireflies','木灯照明','夜归的路标','放置木灯或灯罐支架','primitivesurvival:woodlantern-* primitivesurvival:woodjarholder-*','primitivesurvival')
card('hook','baskettrap','悬挂分割','离地好下刀','放置屠宰挂钩或吊顶挂钩','butchering:butcherhook-* butchering:butcherhookceiling-*','butchering')
card('smokehook','hook','炉上熏钩','肉挂烟上','安置乡野炊事熏钩','rusticcookery:smokehook*','rusticcookery')
card('ivory','hook','牙材拼合','珍贵的余料','放置象牙块','butchering:ivoryblock*','butchering')
card('trophy','hook','鹿角陈列','山林的记忆','装上鹿角挂座','game:antlermount')
card('fishcamp','dock','湖畔营地','渔火照归舟','备齐鱼笼、木桩、浮动码头和木筏','trap stake dock raft',event='all')

chapter('灶边食事','烤炉、制粉、果汁与盐池配套','block/quern',0.4)
card('cooktop','stoneoven','炉台烹煮','炖上一锅','安装石炉烹饪台面','stonebakeoven:ovencookingtop*','stonebakeoven')
card('baketop','cooktop','炉台烘焙','面包出炉','安装石炉烘焙台面','stonebakeoven:ovenbakingtop*','stonebakeoven')
card('grill','cooktop','石炉烧烤','滋滋作响','安装石炉烤架','stonebakeoven:ovengrill*','stonebakeoven')
card('pie','baketop','馅饼上桌','切开才知馅','在领地内摆放一份进过烤炉的馅饼','game:pie-partbaked game:pie-perfect game:pie-charred',ground=True,
     tip='半熟、烤好和烤焦的馅饼均可记录。分餐前先检查熟度。')
card('sieve','quern','细筛过粉','留下细腻','架设亚麻筛','game:sieve-*')
card('meal','sieve','磨盘装配','石上碾谷','安放乡村工业磨盘','cottageindustry:millstones-*','cottageindustry')
card('press','cooktop','水果压榨','一滴也不浪费','搭建水果压榨机','game:fruitpress-*')
card('tub','press','脚踏榨汁','踩出果香','放置踩压桶或石制榨汁池','cottageindustry:treadingtub* cottageindustry:lagar-*','cottageindustry')
card('leverpress','tub','杠杆压榨','四两拨千斤','安装杠杆压榨机','cottageindustry:leverpress-*','cottageindustry')
card('spacer','leverpress','压榨垫块','再往下压一点','安放压榨垫块','cottageindustry:pressspacer','cottageindustry')
card('saltwater','saltpond','盐田引水','引海入池','安装盐田水源装置','fieldsofsalt:source*','fieldsofsalt')
card('saltchannel','saltwater','盐渠输水','卤水弯弯','铺设盐田水渠','fieldsofsalt:channel-*','fieldsofsalt')
card('connector','saltchannel','盐池接驳','最后一段水路','安装盐池连接器','fieldsofsalt:connector*','fieldsofsalt')
card('saltworks','connector','盐场营建','海水走过的路','备齐盐池、水源装置、水渠与连接器','saltpond saltwater saltchannel connector',event='all')
card('kitchen','grill','复合炉灶','一炉三用','备齐石炉控制块、烹饪台、烘焙台与烤架','stoneoven cooktop baketop grill',event='all')

chapter('满架丰年','分装、储冰与食材保鲜','block/basketopen',0.7)
card('seedbin','foodshelf','留种储藏','留一把给来年','安放种子箱或种子架','foodshelves:seedbins* foodshelves:seedshelf*','foodshelves')
card('eggbasket','seedbin','蛋类收纳','轻拿轻放','安放蛋篮或蛋架','foodshelves:eggbasket* foodshelves:eggshelf*','foodshelves')
card('fruitbasket','seedbin','果蔬分篮','各自一篮','放置水果篮、蘑菇篮或南瓜柜','foodshelves:fruitbasket* foodshelves:mushroombasket* foodshelves:pumpkincase*','foodshelves')
card('floursack','seedbin','面粉装袋','存下磨坊的收成','安置面粉袋','foodshelves:floursack*','foodshelves')
card('pieshelf','floursack','馅饼陈列','趁热上架','放置馅饼架','foodshelves:pieshelf*','foodshelves')
card('jar','seedbin','罐装储粮','透过玻璃看余粮','安置大小玻璃储物罐','foodshelves:jar-* foodshelves:jarlarge*','foodshelves',ground=True)
card('jarstand','jar','瓶罐置架','瓶瓶罐罐排排坐','放置罐架或壁柜','foodshelves:jarstand* foodshelves:wallcabinet*','foodshelves',ground=True)
card('hanging','jarstand','悬挂厨具','抬头就能取','架设吊架或桶钩','foodshelves:ceilingrack* foodshelves:buckethook*','foodshelves')
card('counter','jarstand','厨房层架','台上台下都有用','放置带架餐桌、双层架、矮架或吧台架','foodshelves:tablewshelf* foodshelves:doubleshelf* foodshelves:shortshelf* foodshelves:barshelf*','foodshelves')
card('showfood','counter','食品展台','今日供应','安置食品展示台','foodshelves:fooddisplayblock*','foodshelves')
card('icebox','seedbin','藏冰','留住冬天','安放储冰柜','foodshelves:icekeeper*','foodshelves')
card('coldstore','icebox','冷藏柜','盛夏的一丝凉','安装冷藏柜','foodshelves:coolingcabinet*','foodshelves')
card('fruitcooler','coldstore','鲜果冷藏','夏果留到秋天','安放水果冷藏柜','foodshelves:fruitcooler*','foodshelves')
card('freezer','coldstore','冻肉储存','猎物也能过冬','安放肉类冷冻柜','foodshelves:meatfreezer*','foodshelves')
card('coldchain','freezer','低温储藏','一窖霜雪','备齐储冰柜、冷藏柜、鲜果柜与冻肉柜','icebox coldstore fruitcooler freezer',event='all')

chapter('茶香药韵','浸泡、压茶、药剂与熏香器具','block/cloth',0.75)
card('herbbox','dryherbs','草药分拣','百草入匣','安置草药箱','herbalinfusions:herbbox*','herbalinfusions')
card('hangherb','herbbox','吊挂阴干','梁下有余香','安装吊顶式草药晾架','herbalinfusions:dryingframeceiling*','herbalinfusions')
card('infuse','herbbox','草木浸泡','一盏春色','安放浸泡容器','herbalinfusions:infusionvessel*','herbalinfusions')
card('teapress','infuse','压茶成饼','把茶香压紧','安放压茶机','herbalinfusions:teapress*','herbalinfusions')
card('teashelf','teapress','茶具收纳','静候来客','放置茶架','herbalinfusions:teashelf*','herbalinfusions')
card('kettle','infuse','香料煮饮','小火温香','安置香料煮锅','herbalinfusions:mullingkettle*','herbalinfusions')
card('metalkettle','kettle','金属煮锅','一锅待客','放置青铜或铁制煮锅','herbalinfusions:bronzekettle* herbalinfusions:ironkettle*','herbalinfusions')
card('tincture','herbbox','酊剂收存','瓶上记得贴签','建造酊剂架','herbalinfusions:tinctureshelf*','herbalinfusions')
card('alchemy','tincture','炼金器具','玻璃里的颜色','安放炼金器具','herbalmedicinals:alchemicalset*','herbalmedicinals',ground=True)
card('lampmed','alchemy','药用灯具','药师案头的灯','放置药用鸦片灯','herbalmedicinals:opiumlamp*','herbalmedicinals')
card('rollboard','hangherb','卷制工作板','卷起干叶','放置卷制板','herbalsmokeables:rollingboard*','herbalsmokeables')
card('humidor','rollboard','恒湿收存','湿度恰到好处','安放保湿盒或烟灰缸','herbalsmokeables:humidor* herbalsmokeables:ashtray*','herbalsmokeables')
card('incensestick','hangherb','线香陈设','一线青烟','放置线香座、香架或熏香器','herbalsmokeables:incenseholder* herbalsmokeables:incensestand* herbalsmokeables:incenseburner*','herbalsmokeables',ground=True)
card('hangcenser','incensestick','悬炉熏香','香从梁上来','安装悬挂香炉','herbalsmokeables:hangingcenser*','herbalsmokeables',ground=True)
card('teahouse','teashelf','茶坊开张','请坐，喝茶','备齐草药箱、浸泡容器、压茶机与茶架','herbbox infuse teapress teashelf',event='all')

chapter('岁月成酿','蒸馏、调配、陈年与窖藏','block/barrelopen',0.6)
card('boiler','press','煮醪锅炉','汽从锅起','安装立式锅炉','game:verticalboiler-*')
card('condenser','boiler','冷凝收集','化汽为滴','安装冷凝器','game:condenser-*')
card('freshwater','condenser','海水取淡','盐留锅底，水入桶中','收集冷凝水并核对水质',[],'vsslssmod',event='read',tip='要看接收容器的水质说明。设备建设进度由前两项分别记录。')
card('largevessel','boiler','大桶发酵','多酿一季','安放大型发酵桶','herbalinfusions:largefermentingvat*','herbalinfusions')
card('still','largevessel','金属蒸馏头','收拢酒汽','安装青铜或铁制蒸馏头','herbalinfusions:bronzestillhead* herbalinfusions:ironstillhead*','herbalinfusions')
card('worm','still','金属冷凝桶','绕几圈便凉','安放青铜或铁制盘管冷凝桶','herbalinfusions:bronzewormtub* herbalinfusions:ironwormtub*','herbalinfusions')
card('strainer','largevessel','酒液过滤','澄清见底','安装过滤架','herbalinfusions:filterstand*','herbalinfusions',ground=True)
card('blend','strainer','酒液调配','各取一味','安放调配桶','herbalinfusions:blendingcask*','herbalinfusions')
card('ageing','blend','酒桶陈年','春秋藏在桶里','放置陈年酒桶','herbalinfusions:ageingtun*','herbalinfusions')
card('amphora','ageing','双耳酒罐','两耳便于提携','安放双耳陶罐','herbalinfusions:amphora*','herbalinfusions',ground=True)
card('keg','ageing','酒桶分装','从窖里到桌边','安放小酒桶或酿造木桶','herbalinfusions:keg* herbalinfusions:woodbarrel*','herbalinfusions',ground=True)
card('bottles','keg','瓶装窖藏','封存一季果香','安放窖藏瓶、酒瓶或大肚瓶','herbalinfusions:cellarbottle* tankardsandgoblets:t&g-*','herbalinfusions tankardsandgoblets',ground=True)
card('bottlerack','bottles','酒瓶陈列','横卧一排','放置酒瓶架','herbalinfusions:bottlerack*','herbalinfusions')
card('barrelrack','keg','酒桶上架','取用不必搬桶','安装桶架、酒槽或酒槽架','foodshelves:barrelrack* foodshelves:tun*','foodshelves')
card('brewpub','barrelrack','酒馆开席','杯中有乾坤','安放草药酿造的酒杯','herbalinfusions:tankard*','herbalinfusions',ground=True)
card('distillery','worm','蒸馏作坊','酒香穿巷','备齐大型发酵桶、金属蒸馏头、冷凝桶与酒瓶架','largevessel still worm bottlerack',event='all')

chapter('窑火流彩','砖窑、瓷器、彩玻璃与拼花地面','block/glass',0.43)
card('kilndoor','kiln','窑门封火','留住窑温','安装窑门','game:doorkiln-*')
card('kilngrate','kilndoor','耐火炉箅','热气向上','砌入耐火砖炉箅','game:refractorybrickgrating*')
card('brickflue','kilngrate','砖砌烟道','一缕炊烟','建造黏土砖烟囱','game:claybrickchimney-*')
card('bowl','kiln','陶碗上桌','盛一碗热汤','摆放烧制的陶碗','game:bowl-*-fired*',ground=True)
card('porcelain','bowl','瓷釉餐具','一抹光泽','摆放烧好的瓷碗、釉碗或釉面杯',
     'bricklayers:porcelainbowl-burnt-* bricklayers:porcelainbowl-meal-* bricklayers:glazedbowl-burnt-* bricklayers:glazedbowl-meal-* bricklayers:glazedmug-burnt-*',
     'bricklayers',ground=True)
card('porcelainlamp','porcelain','瓷灯映夜','碗中一豆光','安置烧好的瓷制油灯','bricklayers:porcelainoillamp-* bricklayers:porcelainoillampempty-genie-fired-*','bricklayers',ground=True)
card('glazestamp','porcelain','纹样上蜡','留一枚方格印','摆出上蜡或着色的纹样模具','bricklayers:pattern-waxed-* bricklayers:pattern-colored-*','bricklayers',ground=True)
card('patternware','glazestamp','印花复烧','再进一次窑','在地上摆出待复烧的格纹杯、格纹或条纹花盆、种植盆',
     'bricklayers:glazedmug-raw-*-checker bricklayers:glazedflowerpot-raw-*-checker bricklayers:glazedflowerpot-raw-*-lines '
     'bricklayers:glazedplanter-raw-*-checker bricklayers:glazedplanter-raw-*-lines','bricklayers',ground=True,
     tip='先摆出带纹样的生坯，再送去烧制。复烧后的杯子和花盆分别计入瓷釉餐具和彩釉花器。')
card('colourpot','porcelain','彩釉花器','花与釉相衬','放置烧好的上釉花盆或种植盆','bricklayers:glazedflowerpot-burnt-* bricklayers:glazedplanter-burnt-* glazedpots:flowerpot* glazedpots:clayplanter*','bricklayers glazedpots',ground=True)
card('colourvat','porcelain','彩陶储液','各色各一缸','放置烧好的彩色储物缸、缸底或小液缸','bricklayers:storagevesselcolored-burnt-* bricklayers:vesselcoloredbase-burnt-* bricklayers:vatliquidsmall*','bricklayers',ground=True)
card('tilework','kilndoor','陶砖铺地','脚下有花纹','铺设陶地砖或陶砖半砖','game:tile-* game:tileslab-* bricklayers:claytile*','bricklayers')
card('pattern','tilework','纹样铺装','一方一景','铺设整块釉面地砖或菱形石砖','bricklayers:glazedtiles-* bricklayers:glazedtile-* game:diamond-*','bricklayers',
     tip='用完整地砖铺地。贴在其他方块表面的薄釉片只作装饰，走近时检测到的是下方的方块。')
card('stonefloor','pattern','石砖地坪','石纹相接','铺设石地砖或小块石砖','bricklayers:stonetile* bricklayers:smallstonebrick*','bricklayers')
card('glasswork','kilndoor','玻璃采光','满室通明','安装玻璃块、玻璃板或玻璃半砖','game:glass-* game:glasspane-* game:glassslab-*')
card('stained','glasswork','彩色玻璃','彩光落在地上','安装彩色玻璃或半砖','bricklayers:glasscolored* bricklayers:glassslabcolored*','bricklayers')
card('ceramics','stained','窑场百色','出窑见分晓','备齐窑门、炉箅、瓷釉餐具和彩色玻璃','kilndoor kilngrate porcelain stained',event='all')

chapter('土木营造','墙基、梁架、屋面与通道','block/dirt1',0.75)
card('earth','scaffold','夯土筑墙','一层一层夯实','建造夯土墙或草拌泥墙','game:rammed-* game:cob-*')
card('adobe','earth','泥砖筑墙','晒干也能成砖','砌筑泥砖墙或泥砖半砖','game:mudbrick* bricklayers:mudbricks*','bricklayers')
card('wattle','earth','枝条编墙','枝条交错','以编条墙或枝条层搭建结构','game:wattle-* game:stickslayer*')
card('masonry','earth','干砌石墙','严丝合缝','以干砌石或圆石砌筑墙体','game:drystone-* game:cobblestone*')
card('ashlar','masonry','规整石作','棱角分明','砌筑石砖、抛光岩石或石英半砖','game:stonebrick* game:rockpolished* game:polishedrockslab* game:quartzslab*')
card('coursing','ashlar','砖阶收边','步步齐整','铺设砖带、砖阶或砖半砖','game:brickcourse-* game:brickslabs-* game:brickstairs-* bricklayers:glazedbrickslab* bricklayers:glazedbrickstairs*','bricklayers')
card('render','adobe','墙面抹灰','抚平最后一道缝','建造灰泥墙面','game:plaster-*')
card('timber','earth','木板搭建','一块板的用处','铺设木板、木阶或木板半砖','game:planks* game:plankstairs-*')
card('frame','timber','梁柱支撑','梁上有梁','架设木梁、方木或支撑链','game:beam-* game:logquad-* game:supportchain-*')
card('bamboo','timber','竹材搭建','竹节相连','放置堆叠竹材或竹篱','game:stackedbamboo* game:fencebamboo-*')
card('ladder','frame','梯道搭设','一步一登','架设梯子或安装活板门','game:ladder-* game:trapdoor-*')
card('shingle','frame','屋面收边','瓦垄齐整','铺设木瓦块、陶瓦半砖或陶瓦阶梯','game:shingleblock-* game:clayshinglelabs-* game:clayshinglestairs-*')
card('boardwalk','timber','栈道通行','湿地不湿鞋','铺设木道、石路半砖或石阶路','game:woodenpath-* game:stonepathslab-* game:stonepathstairs-*')
card('house','shingle','梁稳瓦齐','顶上再无漏雨','备齐梁柱、梯道、屋面收边和玻璃采光','frame ladder shingle glasswork',event='all')

chapter('精雕细作','雕刻投影与功能方块修饰','block/rock-hit-pickaxe',0.42)
card('projector','chisel','雕刻投影','依样下凿','放置雕刻投影仪','chiseltools:chiselprojector*','chiseltools')
card('carvedanvil','projector','雕纹铁砧','锤下有花纹','放置雕刻砧座','chiseltools:chiseledanvil*','chiseltools')
card('carvedforge','carvedanvil','雕纹锻炉','炉边刻痕','安装雕刻锻炉','chiseltools:chiseledforge*','chiseltools')
card('carvedfire','projector','雕纹火塘','石围炉边','安装雕刻火塘或烟囱','chiseltools:chiseledfirepit* chiseltools:chiseledchimney*','chiseltools')
card('carvedoven','carvedfire','雕纹烤炉','烘焙也讲究','安装雕刻烤炉','chiseltools:chiseledoven*','chiseltools')
card('carvedbarrel','carvedoven','雕纹容器','桶身刻下记号','放置雕刻木桶或储物缸','chiseltools:chiseledbarrel* chiseltools:chiseledstoragevessel*','chiseltools')
card('carvedchest','projector','雕纹箱柜','箱面有乾坤','放置雕刻箱或展示柜','chiseltools:chiseledchest* chiseltools:chiseleddisplaycase*','chiseltools')
card('carvedshelf','carvedchest','雕纹置架','收纳也入画','安装雕刻置物架、工具架或装饰书架','chiseltools:chiseledshelf* chiseltools:chiseledtoolrack* chiseltools:decobookshelf*','chiseltools')
card('carvedroom','carvedshelf','雕花桌床','床头案边','放置雕刻床或雕刻桌','chiseltools:chiseledbed* chiseltools:table*','chiseltools')
card('carvedgarden','projector','雕花庭院','凿石栽花','放置雕刻花盆、种植盆或木栅栏','chiseltools:chiseledflowerpot* chiseltools:chiseledplanter* chiseltools:chiseledwoodenfence*','chiseltools')
card('carvedsign','carvedgarden','雕纹标牌','一凿一字','立起雕刻标牌','chiseltools:chiseledsign*','chiseltools')
card('carver','carvedroom','雕工之家','处处见手艺','完成雕纹锻炉、容器、桌床和庭院','carvedforge carvedbarrel carvedroom carvedgarden',event='all')

chapter('灯暖家常','取水、照明、家具与窗饰','block/door',0.45)
card('wellwall','bucket','井壁砌筑','一圈一圈向下','砌筑水井井壁','vsslssmod:wellwall','vsslssmod')
card('drain','wellwall','导流接水','一滴也别漏','安置导流锅','vsslssmod:drainpot','vsslssmod')
card('lamp','torch','油灯照明','火光落进碗里','放置油灯',
     ['game:oillamp-genie-*-fired', *[f'game:oillamp-*-{side}' for side in ('up','down','north','east','south','west')]],
     'oillampsanywhere',ground=True)
card('holder','lamp','火把托架','墙上留一束光','安装火把托架','game:torchholder-*')
card('candle','lamp','脂烛照明','一点烛火','摆放油脂蜡烛','candela:tallowcandle*','candela',ground=True)
card('table','lamp','桌椅摆设','围桌而坐','摆放桌、椅、茶几或矮凳','game:table-* game:chair-* kevinsfurniture:coffeetable* kevinsfurniture:primitivestool*','kevinsfurniture')
card('knife','table','刀具归位','手边有刀','放置刀座','kevinsfurniture:knifeblock*','kevinsfurniture')
card('stove','knife','室内炉灶','围炉夜话','安装室内炉灶','kevinsfurniture:stove*','kevinsfurniture')
card('thermometer','stove','室温观察','沉浮知冷暖','放置伽利略温度计','kevinsfurniture:galileothermometer*','kevinsfurniture')
card('cushion','table','坐卧铺陈','脚下添一层暖','铺设草席、布面、皮饰面或坐垫','game:rushmat game:linen-* game:overlay-leather-* kevinsfurniture:floor_cushion*','kevinsfurniture')
card('canopy','cushion','床帐布置','一帘好梦','安置床帐、凯尔特床或皮帘','kevinsfurniture:canopy* kevinsfurniture:celticbed* kevinsfurniture:leatherflap*','kevinsfurniture')
card('shelving','table','家用橱架','柜中有序','安置橱柜、搁架、高架或花式床头柜','game:cabinet-* game:shelf-* kevinsfurniture:tallshelf-* kevinsfurniture:doorlesscabinet* kevinsfurniture:nightstandfancy*','kevinsfurniture')
card('window','shelving','开合窗扇','推窗见晴','安装推拉窗、平开窗或小窗','kevinsfurniture:slidewindow* kevinsfurniture:swingwindow* kevinsfurniture:smallwindows*','kevinsfurniture')
card('highwindow','window','高窗斜窗','屋檐下的光','安装高窗或斜窗','kevinsfurniture:tallwindow* kevinsfurniture:angledwindow*','kevinsfurniture')
card('home','canopy','温暖居室','炉边等你回家','备齐桌椅、炉灶、床帐和开合窗扇','table stove canopy window',event='all')

chapter('高墙内外','围栏、城防、路标与庭院','block/metaldoor',0.35)
card('fence','path','围栏划界','围出一方地','搭建木栅栏、粗木栏或石围栏','game:woodenfence-* game:roughhewnfence-* game:drystonefence-* game:fencecoral-*')
card('fencegate','fence','院门装配','来去有门','安装木、竹或编条栅栏门','game:woodenfencegate-* game:roughhewnfencegate-* game:bamboogate-* game:wattlegate-*')
card('doors','fencegate','门扇安装','遮风也挡雨','装上一扇木门或金属门','game:door-* game:metaldoor-*')
card('lever','doors','城防开关','一拨即动','安装城防拉杆或开关','portcullis:lever-* portcullis:switch-*','portcullis')
card('drawbridge','lever','吊桥传动','跨过护城河','安装吊桥轴杆','portcullis:axlelever-*','portcullis')
card('pillory','lever','旧式刑具','广场的警示','架设枷架或断头台','portcullis:pillory-* portcullis:guillotine-*','portcullis')
card('brazier','doors','守夜火盆','星夜守望','放置城防火盆','portcullis:brazier-*','portcullis')
card('streetlamp','brazier','街灯照明','一路灯火','立起灯柱或风化灯柱','portcullis:lightpole-* portcullis:weatheredpole-*','portcullis')
card('sign','streetlamp','路标指引','岔路不迷途','安放标牌或路标','game:sign-* game:signpost')
card('pumpkin','streetlamp','节庆灯饰','稻草人值夜','安放南瓜灯或稻草人灯','flowerbeds:pumpkinlantern* flowerbeds:scarecrowlantern*','flowerbeds')
card('memorial','pumpkin','庭园石饰','石头也有故事','放置庭园墓碑、手形摆件或城防石饰','flowerbeds:gardengravestone* flowerbeds:gardenhands* portcullis:therock-*','flowerbeds portcullis')
card('vine','fence','藤蔓上墙','爬上半面墙','在领地内亲手铺设藤蔓','game:wildvine-*',event='place')
card('lightning','doors','高处避雷','雷雨之前','安装避雷针','game:lightningrod')
card('fort','drawbridge','城关守备','开门迎客，落闸守城','备齐城门、开关、吊桥传动和守夜火盆','gate lever drawbridge brazier',event='all')

chapter('万物归架','分类储物、衣物与武备陈列','block/chestopen',0.57)
card('crate','storage','装箱分拣','贴签再入库','放置板条箱、标记箱或大型木箱','game:crate game:labeledchest-* game:trunk-*')
card('produce','crate','农产分装','刚从田里来','安放农产箱、麻袋或柳条篮','cottageindustry:producecrate cottageindustry:sack cottageindustry:wickerbasket','cottageindustry')
card('textile','crate','布匹收纳','整匹摊开','安装布架、绳架或毛毯架','purposefulstorage:clothrack* purposefulstorage:roperack* purposefulstorage:blanketrack*','purposefulstorage')
card('pelts','textile','毛皮存放','大小分开','放置毛皮架','purposefulstorage:peltrack*','purposefulstorage')
card('wardrobe','textile','衣橱整理','换季不慌','放置衣橱或裤架','purposefulstorage:wardrobe* purposefulstorage:pantsrack* kevinsfurniture:wardrobe*','purposefulstorage kevinsfurniture clothingzfightfix')
card('accessory','wardrobe','衣饰挂放','从头到脚','安装帽架、鞋架、手套架或腰带钩','purposefulstorage:hatrack* purposefulstorage:shoerack* purposefulstorage:gloverack* purposefulstorage:belthooks* kevinsfurniture:shoerack*','purposefulstorage kevinsfurniture')
card('jewel','wardrobe','首饰展架','小物有托','放置项链座或勋章架','purposefulstorage:necklacestand* purposefulstorage:medallionrack*','purposefulstorage')
card('saddle','pelts','鞍具收存','卸鞍歇脚','安放马鞍架或滑翔翼挂架','purposefulstorage:saddlerack* purposefulstorage:glidermount*','equusferus purposefulstorage')
card('arms','crate','弓矛收纳','矢有所归','安装箭架或矛架','purposefulstorage:arrowrack* purposefulstorage:spearrack*','purposefulstorage')
card('sword','arms','宝剑陈列','藏锋于室','安放剑座或挂剑板','purposefulstorage:swordpedestal* purposefulstorage:swordplaque*','purposefulstorage')
card('gearshelf','crate','零件分类','每颗齿轮都有位置','放置齿轮架或约纳斯零件柜','purposefulstorage:gearrack* purposefulstorage:jonaspartscabinet*','purposefulstorage')
card('schematic','gearshelf','图纸归档','下次照着做','安装图纸架或音筒架','purposefulstorage:schematicrack* purposefulstorage:tuningcylinderrack*','purposefulstorage')
card('medcab','crate','药品专柜','瓶签朝外','放置药剂柜','purposefulstorage:apothecarycabinet*','purposefulstorage')
card('butterfly','medcab','蝴蝶标本','一墙春色','安置蝴蝶展示板','purposefulstorage:butterflydisplaypanel*','purposefulstorage')
card('depot','gearshelf','分区库房','闭眼也找得到','完成装箱分拣、衣橱整理、弓矛收纳和零件分类','crate wardrobe arms gearshelf',event='all')

chapter('市集开张','摊位陈列、专营商铺与结算服务','block/largechestopen',0.45)
card('mat','shop','摊布开市','地上铺一席','安放单人或双人摊布','vinconomy:shopmat*','vinconomy')
card('shopshelf','mat','货架陈列','货到上架','安装商店货架','vinconomy:shopshelf*','vinconomy')
card('shopcrate','shopshelf','整箱出售','按箱计价','放置贸易货箱','vinconomy:crate*','vinconomy')
card('shoptool','shopshelf','工具铺','各行有好器','安放商店工具架或武器挂板','vinconomy:shoptoolrack* vinconomy:weaponplaque*','vinconomy')
card('clothing','mat','成衣摊','试试合不合身','开设服装摊位','vinconomy:clothingstall*','vinconomy')
card('statue','clothing','雕塑展售','立体的招牌','放置雕塑展台','vinconomy:sculpturestand*','vinconomy')
card('buffet','mat','自助餐桌','任君取用','摆设自助餐桌','vinconomy:buffettable*','vinconomy')
card('shopbarrel','buffet','桶装售卖','一桶好生意','放置商店货桶','vinconomy:shopbarrel*','vinconomy')
card('dispenser','shopbarrel','饮品售卖','斟一杯','安装商店饮品分配器','vinconomy:shopdispenser*','vinconomy')
card('teller','mat','自动柜员','钱款有去处','安装自动柜员机','vinconomy:autoteller*','vinconomy')
card('coupon','teller','票券裁切','一刀一张','放置票券切割器','vinconomy:couponslicer*','vinconomy')
card('gacha','coupon','扭蛋摊位','转出小惊喜','放置扭蛋摊位','vinconomy:gachastall*','vinconomy')
card('bazaar','teller','百业市集','南来北往','备齐货架、成衣摊、自助餐桌和自动柜员机','shopshelf clothing buffet teller',event='all')

chapter('画堂乐声','绘画、展览与乐器陈设','block/vinyl',0.35)
card('palette','art','调色入画','先找一抹蓝','放置调色盘','vintagecanvas:palette*','vintagecanvas',ground=True)
card('landscape','palette','横幅画架','山水铺开','放置横版画架','vintagecanvas:heasel*','vintagecanvas')
card('largecanvas','landscape','大幅画布','给远方多留一点位置','安放大型画布','vintagecanvas:largecanvas*','vintagecanvas')
card('fresco','palette','湿壁画','墙壁也是画布','铺设壁画灰泥','vintagecanvas:frescoplaster*','vintagecanvas')
card('showcase','palette','展柜布置','隔着玻璃看珍藏','摆放展示柜、高展柜或城防展柜','game:displaycase-* game:talldisplaycase-* portcullis:displaycase-*','portcullis')
card('mannequin','showcase','人台展示','衣袍自有风姿','安置人台','game:mannequin-*')
card('plaque','showcase','铭牌陈列','名字留在这里','安置铭牌','game:plaque-*')
card('bench','music','琴凳就位','演出前先坐好','安置琴凳','vsinstrumentsredux:pianobench*','vsinstrumentsredux')
card('strings','bench','弦乐陈设','弦上有清风','摆放筝琴或扬琴','vsinstrumentsredux:instrument_koto-* vsinstrumentsredux:instrument_hammereddulcimer-*','vsinstrumentsredux vsinstrumentsreduxexpansionc')
card('drums','bench','鼓乐陈设','鼓点落地','安置木鼓或太鼓','vsinstrumentsredux:instrument_logdrum-* vsinstrumentsredux:instrument_taikodrum-*','vsinstrumentsredux vsinstrumentsreduxexpansionc')
card('mallet','drums','键盘打击乐','木与金属的回声','放置木琴、马林巴、颤音琴或钟琴','vsinstrumentsredux:instrument_xylophone-* vsinstrumentsredux:instrument_marimba-* vsinstrumentsredux:instrument_vibraphone-* vsinstrumentsredux:instrument_glockenspiel-*','vsinstrumentsredux vsinstrumentsreduxexpansionc')
card('bells','mallet','管钟陈设','一排清响','放置管钟','vsinstrumentsredux:instrument_tubularbells-*','vsinstrumentsredux vsinstrumentsreduxexpansionc')
card('theremin','bench','电子乐器','隔空奏响','放置特雷门琴','vsinstrumentsredux:instrument_theremin-*','vsinstrumentsredux vsinstrumentsreduxexpansionc')
card('resonator','theremin','共鸣留声','岁月有声','安置共鸣器','game:resonator-*')
card('hall','bells','演奏大厅','等候第一声','备齐大型乐器、弦乐、鼓乐、管钟与琴凳','piano strings drums bells bench',event='all')

chapter('远行拾遗','野外补给、航海与古代装置','block/teleporter',0.27)
card('bucket','foothold','木桶汲水','把水带回营地','放置木水桶','game:woodbucket',ground=True)
card('pan','bucket','淘洗砂砾','盘底有惊喜','摆放木制淘洗盘','game:pan-wooden',ground=True)
card('iceharvest','bucket','冰块储备','把寒冬带回家','在领地亲手放置湖冰、冰川冰或压实冰','game:ice-* game:glacierice game:lakeice game:packedglacierice','icecycle',event='place')
card('soilwork','bucket','肥土改良','沃土留给下一季','亲手铺设高肥力土壤','game:soil-high-*',event='place')
card('packed','soilwork','干土路基','晴天铺路','亲手铺设干燥夯土','game:drypackeddirt',event='place')
card('metalstock','pan','金属储备','把锭堆成块','放置金属块','game:metalblock-*')
card('figurehead','packed','船首雕像','航程的守护者','摆放原版船首像','game:figurehead-*','shipwright',ground=True)
card('flare','figurehead','烟花布设','夜空的标记','在领地内布设一枚原始生存烟花',
     'primitivesurvival:firework-*','primitivesurvival',tip='放好任一款成品后走近确认，点火前就能记入领地进度。')
card('relic','figurehead','异域烛台','黑夜里的奇物','放置亡者之手烛台','primitivesurvival:handofthedead-*','primitivesurvival')
card('rickety','metalstock','简易传送器','摇摇晃晃也能走','安放简易传送器','game:tobtlocator-*')
card('returnbase','rickety','归途装置','总有一条路回家','安放基地返回传送器','game:basereturnteleporter')
card('terminus','returnbase','终点传送器','寻回足迹','安放终点传送器','game:corpsereturnteleporter-*')
card('ward','rickety','裂隙防护','挡住不速之客','建造裂隙防护装置','game:riftward')
card('wayfarer','terminus','远行准备','出门也要有归途','备齐地图、罗盘、船首雕像和基地返回装置','waymap compass figurehead returnbase',event='all')

chapter('围炉安寝','从枝火到四锅合灶，从木床架到双人床','effect/cooking',0.4)
card('twigfire','fire','荒径枝火','四根木棍过一夜','搭起荒径枝火',hearths['twigfire'],'betterbonfires')
card('coalfire','twigfire','炭床直烤','一层红炭','搭起炭床直烤炉床',hearths['coalfire'],'betterbonfires')
card('stonefire','twigfire','围石篝火','石头围住一圈暖意','将原版火堆升级为围石篝火',hearths['stonefire'],'betterbonfires',tip='认准「围石篝火」。给其他炉床加可拆围石不会完成此项。')
card('tripodfire','twigfire','三足架锅','今夜有汤','建成三足架锅炉床',hearths['tripodfire'],'betterbonfires')
card('hearthfire','tripodfire','双锅营火','一边煨汤，一边炖肉','建成双锅营火炉床',hearths['hearthfire'],'betterbonfires cookui')
card('cookcheck','hearthfire','对锅查菜谱','还差哪一味','在多锅营火中切换配方提示',[],'cookui betterbonfires',event='read',tip='配方提示由客户端显示。查看提示和做出菜肴都不单独计进度。')
card('messfire','hearthfire','长灶与烤串','给烤串留个位子','建成长灶与烤串炉床',hearths['messfire'],'betterbonfires')
card('kilnfire','messfire','泥炭合灶','四口锅一起开','建成泥炭合灶炉床',hearths['kilnfire'],'betterbonfires cookui')
card('beaconfire','coalfire','斜搭大火堆','远处也看得见','建成斜搭大火堆',hearths['beaconfire'],'betterbonfires')
card('campkitchen','hearthfire','营地开伙','来盛一碗','备齐围石篝火、双锅营火和烧制的陶碗','stonefire hearthfire bowl',event='all')
card('bedframe','bed','单人床架','先把木料锯齐','放下普通、板条或加固单人床架','modularbeds:bed-* modularbeds:slattedbed-* modularbeds:sturdybed-*','modularbeds attributerenderinglibrary')
card('bedjoin','bedframe','钉床铺垫','锤声停了就能睡','给组装好的单人床铺上床垫',
     [f'modularbeds:{frame}-{pad}*' for frame in ('bed','slattedbed','sturdybed') for pad in ('hay','feather','spring')],
     'modularbeds',tip='单人床架已装干草床、羽毛床垫或弹簧床垫才算完成。单放床垫不算。')
card('bedroll','bedframe','随行床垫','在路上也睡个好觉','把羽毛或弹簧床垫单独铺在地上','modularbeds:featherroll-* modularbeds:springroll-*','modularbeds')
card('doublepad','bedroll','双人床垫','两张拼成一张','在地上单独铺开双人床垫','modularbeds:doublemattress-*','modularbeds')
card('doubleframe','bedframe','双人床架','并肩看星星','放下任一款双人床架','modularbeds:doublebed-* modularbeds:doubleslattedbed-* modularbeds:doublesturdybed-*','modularbeds attributerenderinglibrary')
card('madebed','bedjoin','添枕加毯','枕边留一盏灯','给模块化床加装枕头或毯子','modularbeds:*bed-*pillow* modularbeds:*bed-*cover*','modularbeds',tip='单人床、双人床都可以。只装床垫或绗缝床褥还需添枕头或毯子。')
card('bunkhouse','madebed','客舍留宿','给过路人留个铺','备齐铺垫的单人床、双人床架、双人床垫，并添枕或毯','bedjoin doubleframe doublepad madebed',event='all')

chapter('仰望星河','天象盘、观测日志与陨石坑里的线索','effect/deepbell',0.26)
card('skydisc','kiln','墙上的天象盘','留住一轮落日','把天象盘挂在墙面上','astraterra:sky-disc-wall-*','astraterra',
     tip='领地记录挂在墙上的天象盘。平放的盘和盘缘刻痕由玩家自己保管。')
card('sextant','skydisc','六分仪测角','把月亮移到海面','把天体的高度角和方位角记进书里',[],'astraterra',event='read',
     tip='在不同夜晚用同一本书复测，输入 .stars sightings 比较记录。')
card('starchart','skydisc','手绘星座','给星星连上线','用手持望远镜在书中画出一个星座',[],'astraterra',event='read',
     tip='用专门的空白书。画下第一个星座后，这本书会锁定普通文字编辑。')
card('astrolabe','starchart','星盘推算','明晚还在这里吗','刻制当地盘片并查找星座的观测时刻',[],'astraterra',event='read',
     tip='远行后留意纬度偏差提示。重刻前，星盘仍按原地点推算。')
card('skytripod','skydisc','望远镜三脚架','把目光留在原处','在坚实地面安放望远镜三脚架','astraterra:telescopetripod','astraterra',
     tip='摆好空架即可记录。装上手持镜后，同伴也能沿着你的视线观测。')
card('deepsky','skytripod','深空望远镜','光斑里藏着星云','安放一台深空望远镜','astraterra:deepskytelescope','astraterra',
     tip='深空望远镜自带镜架。三脚架上安装精密望远镜仍是普通架设。')
card('clockdrive','deepsky','发条追星','星移，镜随','给深空望远镜装上发条跟踪器并开启跟踪',[],'astraterra',event='read',
     tip='初装时跟踪关闭。进入目镜后按鼠标中键切换。')
card('observatory','deepsky','村落观星台','这一夜轮到谁值守','挂好天象盘，安放望远镜三脚架和深空望远镜','skydisc skytripod deepsky',event='all')
card('starshower','skydisc','流星与彗星','相约下一次回归','找出流星雨的辐射点，查询彗星的回归时间',[],'astraterra cataclysm',event='read',
     tip='流星雨的亮迹在高空消散。寻找陨石坑时留意碎裂火球、扬尘和水花。')
card('impactsite','starshower','沿迹寻陨','一颗火球，几处落点','沿火球飞行方向寻找撞击坑和陨石碎片',[],'cataclysm',event='read',
     tip='撞击会避开受保护的领地。野外调查和拾取标本都不要求领地建造权。')
card('meteorite','impactsite','陨石分拣','同一片天，不同的石头','按成分和尺寸分批，选择炼陨铁或提取镍',[],'cataclysm',event='read',
     tip='同一炉使用同种、同尺寸的碎片。先看物品说明，再决定攒够一炉还是送去粉碎。')
card('waterspout','weather','漏斗云与水龙卷','看云底，也看水面','辨认龙卷风预警，为村民和船只选择避风处',[],'cataclysm',event='read',
     tip='龙卷风与水龙卷默认由管理员触发。服务器可另开自然生成。')

chapter('铺路成街','从铲下的泥土到街心的光面地砖','block/gravel',0.45)
card('roadbed','foothold','压实路基','踩稳第一步','在领地内铺出压实泥土','game:packeddirt','vscngroundworks',
     tip='第一遍压实后先走近确认。再压一遍会变成夯土，可用于「夯土筑墙」。')
card('loosen','roadbed','旧路还田','把路让给麦穗','用锄头分层松土，再切回耕地模式',[],'vscngroundworks',event='read',
     tip='低肥力泥土也会自然生成。复垦可接着做「开垦耕地」。')
card('stonepath','roadbed','散石铺路','一石一脚印','铺一格完整的石子小径','game:stonepath-*','vscngroundworks')
card('pathslab','stonepath','半阶缓坡','抬脚半格','修出石子小径台阶','game:stonepathslab-*','vscngroundworks')
card('pathstairs','stonepath','石径登高','顺坡而上','修出石子小径楼梯','game:stonepathstairs-*','vscngroundworks')
card('woodpath','roadbed','锯板铺木路','沿岸听脚步','铺一格任意木种的木路','game:woodenpath-*','vscngroundworks')
card('rockfinish','roadbed','原石磨光','留下石头的纹理','把一整块磨光石用在工地上','game:rockpolished-*','vscngroundworks',
     tip='整块磨光石计入进度。加工半砖前先走近确认。')
card('laytiles','rockfinish','满铺石地砖','六片拼一格','铺设整块暗面或光面石地砖',
     'bricklayers:stonetiles-dull-* bricklayers:stonetiles-polished-*','vscngroundworks bricklayers',
     tip='只认占满一格的石地砖。薄贴片也能装饰地面，可用于「石砖地坪」。')
card('polishtiles','laytiles','地砖抛光','石面映天光','在领地内铺出整块光面石地砖','bricklayers:stonetiles-polished-*','vscngroundworks bricklayers',
     tip='原位抛光和直接铺光面砖都算。走近成品可同时掌握「满铺石地砖」。')
card('lifttiles','laytiles','拆砖复用','换个地方再铺','用锤子或镐回收整块地砖的六片砖料',[],'vscngroundworks bricklayers',event='read',
     tip='拆前先看岩性和光泽。下次铺设另备胶结料。')
card('streets','polishtiles','街巷相通','从河岸走到广场','铺出石子小径、半阶、楼梯、木路和光面石地砖',
     'stonepath pathslab pathstairs woodpath polishtiles',event='all')

chapter('木工流水线','截木、去枝、分流与水力试车','block/wood-tool',0.55)
# Frames become oriented timberline blocks on placement. Assembly and stock live in the block entity.
card('crosscut','axle','动力截木锯','先截出一根原木','安放动力截木锯架','vsslssmod:timberline-crosscut-*','vsslssmod rkncrafting',
     tip='本章按机架落地记进度。装配、钉牢与试车请对照机架提示和箱中产物检查。')
card('timberdrive','crosscut','机架下的传动','箭头管木料，轴管动力','从横轴引出竖轴，逐台检查空载转动',[],'vsslssmod',event='read',
     tip='每格辊道也需要独立的底部竖轴。收料斗靠重力卸料。')
card('firstlog','timberdrive','第一根原木','听锯弓来回响','给截木锯送一段净枝树干，在前方箱中收取原木',[],'vsslssmod loggingmod',event='read',
     tip='先用一台锯和一个箱子试车。截木锯要吃存有木料的净枝树干。')
card('delimber','crosscut','动力去枝机','木棍走侧门','在截木锯上游安放去枝机架','vsslssmod:timberline-delimber-*','vsslssmod')
card('woodcollector','delimber','木工收料斗','给木棍留个出口','安放木工收料斗架','vsslssmod:timberline-collector-*','vsslssmod')
card('feedrack','delimber','树干进料架','长木排队进场','安放树干进料架底架','vsslssmod:timberline-feedrack-*','vsslssmod loggingmod')
card('logrollers','crosscut','原木输送辊道','顺着铁箭头','架设一段原木输送辊道','vsslssmod:timberline-rollers-*','vsslssmod')
card('logdiverter','logrollers','原木分流器','一根原木走一路','安放原木分流器架','vsslssmod:timberline-diverter-*','vsslssmod')
card('timberline','logdiverter','木料分拣场','树干进场，原木分道','备齐进料架、去枝机、截木锯、辊道、分流器和收料斗的机架',
     'feedrack delimber crosscut logrollers logdiverter woodcollector',event='all')
card('milloutlets','logdiverter','三路接机','锯板、剥皮、劈柴','按各机进料高度接好三条支路和出料斗',[],'vsslssmod immersivewoodworking',event='read',
     tip='左右以面向出料方向为准。量高度时从各台接收机的底座起算。')
card('millplan','crosscut','木场放样','先在空地上量一量','量出三台主机的中心位置，标记送料方向与地下轴线',[],'vsslssmod loggingmod',event='read',
     tip='从截木锯向后量，每隔三格标一处机心。先留出地板下的空间，再铺地面。')
card('milltrial','millplan','水力联调','一棵树，五只箱','让水轮带动木工线，跟着一段带枝树干检查五处收料箱',[],'vsslssmod cottageindustry realisticwater realisticrapids',event='read',
     tip='示例按由南向北送料。实际木场可沿铁箭头认进出口。')
card('millservice','milltrial','停机检修','木料停在哪一格','查找堵料位置，刹车后取料换刀',[],'vsslssmod',event='read',
     tip='先停进料，等辊道送空。检查跨界处的两台设备是否在同一领地。')
card('woodyard','timberline','木工联合车间','村里有了木料场','建成木料分拣场，备齐制动器和锯木、剥皮、劈柴三台机架',
     'timberline brake sawmill debarker chopper',event='all')

dest=ROOT/'books/seraph/questbook.json'
# Every installed mod has a named connection. Infrastructure stays informational.
for ch in chapters:
 for c in ch['Cards']:
  c['Mods'].extend({
   'knap':['toolsmith'], 'fire':['loggingmod','vsslssmod','realsmoke'],
   'jonas':['craftablelocusts'], 'publichealth':['vsslssmod'],
   'path':['vscngroundworks'], 'boardwalk':['vscngroundworks'], 'stonefloor':['vscngroundworks']
  }.get(c['Id'],[]))
attached={}
for ch in chapters:
 for c in ch['Cards']:
  for mod in c['Mods']:attached.setdefault(mod,[]).append(c['Id'])
groups={
'阅读与汉化': 'vscnlangpack vscnlangpackupdater chineselinebreak fontsettings pinyinsearch extrainfo seraphguide seraphguidepackage betterhandbook',
'界面与状态': 'autosaveindicator hudclockpatch seraphstatushud vsimgui unbindhotkeys',
'运行与服务': 'algernonsterrainsampler jsonpatcheslib launchergoauth vsdirector simplevoicechat',
'生存规则': 'classesremoved dead seraphleveling survivalcomplements vsslssmod',
'地形与水文': 'watersheds realisticwater realisticrapids betterandimprovedweather2',
'制作与兼容': 'betternails billposting cbr envelopes em soapandlyecontinued spyglassfork'
}
for group,mods in groups.items():
 for mod in mods.split():
  if mod not in attached:
   target={'阅读与汉化':'archive','界面与状态':'council','运行与服务':'council','生存规则':'foothold','地形与水文':'well','制作与兼容':'workbench'}[group]
   attached[mod]=[target]
   for ch in chapters:
    for c in ch['Cards']:
     if c['Id']==target:c['Mods'].append(mod)
# Catch additions to the pack explicitly so changes require an intentional choice.
unmapped=set(scan)-set(attached)
if unmapped:raise SystemExit('Missing integration assignments '+str(sorted(unmapped)))
stale=set(attached)-set(scan)
if stale:raise SystemExit('Remove obsolete integration assignments '+str(sorted(stale)))
notes={}
for line in (ROOT/'scripts/pack-notes.txt').read_text(encoding='utf8').splitlines():
 ids,zh,en=line.split('|')
 for mid in ids.split():
  if mid in notes:raise ValueError('Duplicate mod note '+mid)
  notes[mid]=(zh,en)
if set(scan)!=set(notes):raise ValueError('Review pack notes: '+str(sorted(set(scan)^set(notes))))
coverage=[]
for mid,mod in scan.items():
 zh,en=notes[mid]
 coverage.append(dict(ModId=mid,Archive=mod['file'],Cards=attached[mid],
  Role='content' if mod['content'] else 'system',Note=zh,NoteEn=en))
reg=(ROOT/'tests/fixtures/registry.txt').read_text(encoding='utf-8').splitlines()
for ch in chapters:
    for c in ch['Cards']:
        if c['Event']=='all':continue
        prefix={'kill':'!', 'map':'@', 'sketch':'@'}.get(c['Event'],'')
        for pattern in c['Codes']:
            if not any(fnmatch.fnmatchcase(x,prefix+pattern) for x in reg):
                raise ValueError(f"No registry sample for {c['Id']}: {pattern}")

# Preserve translations, tutorial scenes and recipe overrides maintained in the book.
book=json.loads(dest.read_text(encoding='utf8'))
existing={c['Id']:c for ch in book['Chapters'] for c in ch['Cards']}
stages={ch['Cards'][0]['Id']:ch for ch in book['Chapters']}
for ch in chapters:
    old=stages.get(ch['Cards'][0]['Id'],{})
    ch.update({key:old[key] for key in ('NameEn','ThemeEn') if key in old})
    for c in ch['Cards']:
        old=existing.get(c['Id'],{})
        c.update({key:old[key] for key in ('TitleEn','FlavorEn','GoalEn','TipEn','Icon','Recipes','Plan') if key in old})
if args.check:
    if book['Chapters']!=chapters or book['Coverage']!=coverage:
        raise SystemExit(f'Out of date: {dest}')
else:
    book.update(Chapters=chapters,Coverage=coverage)
    dest.write_bytes((json.dumps(book,ensure_ascii=False,indent=2)+'\n').encode('utf8'))
print(len(chapters),'chapters',sum(len(x['Cards']) for x in chapters),'cards',len(coverage),'mods')
