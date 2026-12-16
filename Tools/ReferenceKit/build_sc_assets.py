import os, json, math, random, shutil, zipfile
from pathlib import Path
import numpy as np
import trimesh
from PIL import Image, ImageDraw, ImageFont
R=Path(__file__).resolve().parent.parent; A=R/'Assets/SpaceCleanerReferenceKit'; A.mkdir(parents=True,exist_ok=True)
M={'Ivory':('#DEDCD5',.62,.50),'Orange':('#F47721',.48,.48),'Charcoal':('#30343C',.74,.40),'Steel':('#89949C',.88,.57),'Yellow':('#F4BD37',.30,.45),'Blue':('#234C82',.40,.55),'Cyan':('#38DDEB',.15,.65),'Amber':('#FFBA63',.10,.55),'Red':('#E74D4D',.15,.45),'Glass':('#173947',.45,.82),'Rubber':('#171B20',.02,.25)}
manifest=[]; previews={}; current=[]
def add(mesh, mat, pos=(0,0,0), rot=None):
    if rot: mesh.apply_transform(trimesh.transformations.rotation_matrix(math.radians(rot[0]),rot[1]))
    mesh.apply_translation(pos); current.append((mesh,mat))
def box(p,s,m='Ivory',b=.06):
    s=np.array(s,dtype=float); r=min(b,min(s)*.24); h=s/2; pts=[]
    if r<=0: add(trimesh.creation.box(extents=s),m,p);return
    for ax in range(3):
      for a in [-1,1]:
       for c in [-1,1]:
        for d in [-1,1]:
         v=np.array([a,c,d])* (h-r); v[ax]=[a,c,d][ax]*h[ax]; pts.append(v)
    add(trimesh.convex.convex_hull(np.array(pts)),m,p)
def cyl(p,r,l,m='Steel',axis='y',sections=20):
    rot={'x':(90,(0,1,0)),'y':(-90,(1,0,0)),'z':None}[axis];add(trimesh.creation.cylinder(radius=r,height=l,sections=sections),m,p,rot)
def rod(a,b,r,m='Steel'):
    a=np.array(a);b=np.array(b);v=b-a; ll=np.linalg.norm(v)
    if ll<1e-5:return
    mesh=trimesh.creation.cylinder(radius=r,height=ll,sections=12);mesh.apply_transform(trimesh.geometry.align_vectors([0,0,1],v/ll));add(mesh,m,(a+b)/2)
def ring(p,r,t,m='Steel',axis='z',n=24):
    def xyz(a):
        x,y=r*math.cos(a),r*math.sin(a);return np.array(p)+({'z':np.array([x,y,0]),'y':np.array([x,0,y]),'x':np.array([0,x,y])}[axis])
    for i in range(n):rod(xyz(2*math.pi*i/n),xyz(2*math.pi*(i+1)/n),t,m)
def panel(p,s,base='Charcoal',glow='Cyan'):
    x,y,z=p; w,h,d=s;box(p,s,base);box((x,y,z+d/2+.012),(w*.83,h*.68,.025),'Glass',.015);box((x,y+h*.21,z+d/2+.027),(w*.65,.025,.015),glow,.005)
    for i in range(3):box((x-w*.25+i*w*.25,y-h*.38,z+d/2+.022),(w*.09,.035,.03),glow,.007)
def ribbed(p,s,mat='Ivory'):
    x,y,z=p;w,h,d=s;box(p,s,mat,.13)
    for i in [-1,1]:box((x+i*w*.37,y,z),(w*.11,h*1.04,d*1.03),'Charcoal',.035)
    for i in range(4):box((x-w*.27+i*w*.18,y+h*.505,z),(w*.095,.035,d*.66),'Steel',.008)
def tank(p,r,l,axis='z',mat='Orange'):
    cyl(p,r,l,mat,axis); k={'x':0,'y':1,'z':2}[axis]
    for t in [-.38,.38]:q=list(p);q[k]+=l*t;cyl(q,r*1.045,l*.10,'Charcoal',axis)
    for t in [-.51,.51]:q=list(p);q[k]+=l*t;cyl(q,r*.72,l*.07,'Steel',axis)
def save(name,cat,desc,preview=False):
    global current
    folder=A/'Models'/cat;folder.mkdir(parents=True,exist_ok=True); f=folder/(name+'.obj'); mtl=folder/'SC_Palette.mtl'
    if not mtl.exists():
      with mtl.open('w') as o:
       for k,(h,metal,smooth) in M.items():
        rgb=[int(h[i:i+2],16)/255 for i in (1,3,5)];o.write(f'newmtl SC_{k}\nKd '+ ' '.join(f'{x:.4f}' for x in rgb)+f'\nKs {metal:.2f} {metal:.2f} {metal:.2f}\nNs {smooth*100:.1f}\nillum 2\n\n')
    index=1; uv=1; tris=0; allv=[]
    with f.open('w') as o:
      o.write('# Space Cleaner procedural prototype; meters, Y up, +Z forward\nmtllib SC_Palette.mtl\n')
      for mat in M:
       meshes=[me for me,ma in current if ma==mat];
       if not meshes:continue
       o.write(f'o SC_{mat}\nusemtl SC_{mat}\ns off\n')
       for me in meshes:
        v=np.asarray(me.vertices);allv.append(v);faces=np.asarray(me.faces);tris+=len(faces)
        for p in v:o.write('v %.6f %.6f %.6f\n'%tuple(p))
        for face,norm in zip(faces,me.face_normals):
          axes=[j for j in range(3) if j!=np.argmax(np.abs(norm))]
          for p in v[face][:,axes]:o.write('vt %.6f %.6f\n'%tuple(p))
          o.write('f '+' '.join(f'{int(j)+index}/{uv+k}' for k,j in enumerate(face))+'\n');uv+=3
        index+=len(v)
    allv=np.concatenate(allv);bounds=np.round(allv.max(0)-allv.min(0),3).tolist();manifest.append(dict(id=name,category=cat,path=str(f.relative_to(R)),triangles=tris,size_m=bounds,description=desc,quality='procedural prototype / blockout'))
    if preview:previews[name]=current
    current=[]
# capsules: base recognizable shell, no navigable interior here; standalone interior kit below
for stage in range(1,5):
    box((0,1.55,0),(2.85,2.65,4.8),'Ivory',.32);box((0,1.55,1.62),(2.92,2.48,1.18),'Orange',.25);box((0,1.97,2.26),(2.24,1.12,.18),'Glass',.09)
    box((0,1.97,2.37),(.105,1.09,.08),'Charcoal',.02);box((0,1.12,2.27),(2.22,.22,.13),'Charcoal');box((0,.31,0),(2.55,.42,4.45),'Charcoal',.15)
    for side in [-1,1]:
      x=side*1.43;box((x,1.55,-.37),(.16,1.85,1.27),'Charcoal',.08);box((x+side*.09,1.55,-.37),(.13,1.62,1.05),'Ivory',.08);box((x+side*.17,1.35,-.04),(.07,.12,.32),'Yellow');box((x,2.65,-1.02),(.22,.22,1.85),'Orange')
      cyl((side*.83,.85,-2.43),.40,.55,'Charcoal','z');cyl((side*.83,.85,-2.73),.25,.07,'Cyan','z');box((side*1.05,.65,2.45),(.34,.17,.13),'Amber')
      if stage>=2:ribbed((side*1.87,1.15,-.90),(.76,1.14,2.30),'Orange');tank((side*1.89,2.0,-1.0),.25,1.55,'z','Steel')
      if stage>=3:tank((side*2.08,.58,-1.15),.28,2.15,'z','Blue');rod((side*1.26,2.65,-1.7),(side*1.85,2.9,-.9),.07,'Steel')
      if stage>=4:ribbed((side*1.91,2.75,-1.12),(.88,.65,1.62),'Ivory');box((side*1.95,2.76,-.27),(.55,.24,.045),'Cyan')
    if stage>=3:box((0,3.02,-1.25),(1.3,.48,1.6),'Charcoal',.1);cyl((0,3.48,-1.25),.09,.55,'Steel');ring((0,3.78,-1.25),.48,.045,'Steel','y');cyl((0,3.78,-1.25),.47,.08,'Ivory')
    if stage>=4:rod((.8,2.85,-2.1),(.95,3.75,-2.1),.055);box((.95,3.78,-2.1),(.22,.22,.22),'Amber')
    save(f'capsule_stage_{stage:02d}','Capsule','Внешний блокинг капсулы, не интерьер и не коллайдер.',True)
# mothership exterior, common core and radial modules
for stage in range(1,5):
    cyl((0,3,0),5.3,3.0,'Ivory','y',32);cyl((0,4.65,0),4.4,.5,'Charcoal','y',32);cyl((0,5.65,0),2.4,2.0,'Orange','y',24);cyl((0,7,0),1.4,.8,'Ivory');ring((0,4.95,0),4.48,.09,'Cyan','y',32)
    ribbed((0,2.6,7.0),(5.0,3.7,5.6),'Ivory');box((0,2.6,9.84),(3.5,2.55,.12),'Glass');box((0,.85,9.95),(3.8,.18,.55),'Yellow')
    for x in [-2.3,2.3]:cyl((x,1.6,-4.8),.8,1.8,'Charcoal','z');cyl((x,1.6,-5.76),.52,.1,'Cyan','z')
    for i in range(2*stage):
      angle=math.pi*(i+0.5)/stage;d=np.array([math.cos(angle),0,math.sin(angle)]);t=np.array([-d[2],0,d[0]]);start=d*4.5+np.array([0,2.7,0]);end=d*(7.4+stage*.6)+np.array([0,2.7,0]);
      for k in [-1,1]:rod(start+t*k*.7,end+t*k*.7,.22,'Steel');rod(start+t*k*.7+np.array([0,.8,0]),end-t*k*.7,.10,'Orange')
      x,y,z=end; ribbed((x,y,z),(3.1,2.2,3.5),'Orange' if i%2 else 'Ivory');tank((x,y+1.45,z),.47,2.4,'z','Blue');box((x,y,z+1.78),(1.9,.4,.12),'Cyan')
      if stage>=3:box((x+d[0]*2.6,y+.6,z+d[2]*2.6),(2.5,.16,2.5),'Blue');box((x+d[0]*2.6,y+.7,z+d[2]*2.6),(2.4,.04,.07),'Steel')
    if stage>=4:ring((0,2.7,0),12,.18,'Steel','y',40)
    rod((0,7,0),(0,9.2,0),.12);box((0,9.2,0),(.3,.3,.3),'Amber')
    save(f'mothership_stage_{stage:02d}','Mothership','Внешний блокинг орбитальной фабрики; модули не являются игровой планировкой.',True)
# Props: distinctive equipment modules
for name,desc,kind in [('material_separator','Сепаратор материалов','sep'),('plasma_furnace','Плазменная печь','furnace'),('fuel_condenser','Топливный конденсатор','tank'),('catalytic_reactor','Каталитический реактор','reactor'),('spectral_sorter','Спектральный сортировщик','sort'),('processing_chamber','Камера переработки','chamber'),('recycler_basic','Базовый утилизатор','furnace')]:
    box((0,.12,0),(1.4,.24,.95),'Charcoal');ribbed((0,.76,0),(1.2,1.05,.78),'Ivory');panel((.32,1.13,.43),(.38,.31,.10))
    if kind in ['furnace','chamber','reactor']:cyl((-.16,.76,.44),.34,.18,'Charcoal','z');ring((-.16,.76,.55),.29,.045,'Orange','z');cyl((-.16,.76,.56),.23,.04,'Amber' if kind=='furnace' else 'Cyan','z')
    elif kind=='tank':
      for x in [-.32,.16]:tank((x,1.06,.0),.22,1.10,'y','Blue')
      rod((-.32,1.65,0),(.16,1.65,0),.06)
    elif kind=='sep':
      for x in [-.31,.12]:cyl((x,1.36,0),.21,.48,'Steel','y');ring((x,1.61,0),.17,.035,'Orange','y')
      box((-.12,.59,.48),(.65,.19,.13),'Yellow')
    else:
      for y in [.6,.8,1.0]:box((-.17,y,.43),(.58,.07,.11),'Cyan')
      box((0,1.36,0),(1.1,.18,.54),'Orange')
    for x in [-.66,.66]:rod((x,.3,-.29),(x,1.12,-.29),.055);rod((x,1.12,-.29),(x,1.12,.32),.055)
    save(name,'Processing',desc,True)
# Interior modular kit: pivot floor center; no ceiling/floor holes unless explicit
for n,d in [('floor','Пол 4×4 м'),('ceiling','Потолочная панель 4×4 м'),('wall','Глухая стена 4×3 м'),('doorway','Стена с реальным проёмом'),('window_wall','Стена с окном'),('corridor','Коридор 4 м, открытые торцы'),('damaged_wall','Повреждённая стена с проходом')]:
    if n in ['floor','ceiling','corridor']:
      y=3.1 if n=='ceiling' else -.11;box((0,y,0),(4,.22,4),'Charcoal');
      for x in [-1.65,1.65]:box((x,y+.12,0),(.10,.025,3.8),'Orange')
      for z in [-1.5,-.5,.5,1.5]:box((0,y+.12,z),(2.9,.025,.035),'Steel')
      if n=='ceiling':box((0,2.95,0),(.33,.08,2.6),'Amber')
    if n in ['wall','doorway','window_wall','damaged_wall','corridor']:
      zs=[0] if n!='corridor' else []
      for z in zs:
       if n=='wall':box((0,1.5,z),(4,3,.24),'Ivory');box((0,.45,z+.14),(3.8,.7,.08),'Charcoal')
       else:
        for x in [-1.53,1.53]:box((x,1.5,z),(.94,3,.24),'Ivory');box((x,1.5,z+.16),(.16,2.8,.08),'Orange')
        box((0,2.72,z),(2.12,.56,.24),'Charcoal')
        if n=='window_wall':box((0,.53,z),(2.12,1.06,.24),'Ivory');box((0,1.72,z),(2.12,1.32,.08),'Glass')
        if n=='damaged_wall':rod((-1.06,2.42,.12),(-.6,1.82,.12),.045,'Steel');rod((1.1,2.4,.12),(.77,1.4,.12),.03,'Orange')
      if n=='corridor':
       box((0,3.1,0),(4,.22,4),'Charcoal');box((0,2.95,0),(.20,.07,2.7),'Amber')
       for x in [-1.91,1.91]:
        box((x,1.5,0),(.22,3,4),'Ivory');box((x*.94,.56,0),(.08,.40,3.8),'Charcoal')
        for z in [-1.8,0,1.8]:box((x*.93,1.5,z),(.16,3,.15),'Orange')
    save(n,'InteriorKit',d, n in ['corridor','doorway'])
# freestanding props, separate pivots for moving elements
for n,desc in [('hatch_leaf','Створка люка; отдельный меш'),('launch_lever_base','Основание рычага'),('launch_lever_handle','Подвижный рычаг, pivot в основании'),('oxygen_station','Кислородная станция'),('emergency_oxygen','Аварийная кислородная станция'),('pilot_seat','Кресло пилота'),('cargo_crate','Грузовой ящик'),('cargo_rack','Грузовой стеллаж'),('workbench','Верстак'),('shop_terminal','Терминал магазина'),('research_terminal','Лабораторный терминал'),('loadout_terminal','Терминал экипировки'),('automation_terminal','Промышленный терминал'),('strategic_table','Стратегический стол'),('bunk','Койка'),('locker','Шкафчик'),('archive_terminal','Архивный терминал'),('generator','Генератор питания'),('gravity_unit','Генератор гравитации'),('ventilation_unit','Вентиляция'),('access_keypad','Панель доступа'),('emergency_light','Аварийный светильник'),('ceiling_light','Светильник'),('hazard_panel','Электрический опасный узел'),('rotor','Вращающийся механизм'),('radiation_canister','Контейнер с маркировкой опасности'),('gas_vent','Клапан выброса газа'),('black_box','Чёрный ящик'),('data_pad','Носитель записи'),('sample_vial','Лабораторный образец'),('photo_frame','Личный сувенир'),('wrist_pda','Корпус PDA без рига'),('flashlight','Корпус фонаря'),('lab_pod','Экспериментальная камера'),('drone_dock','Док дрона'),('robot_arm','Манипулятор без рига'),('fuel_tank','Топливный бак'),('solar_panel','Солнечная панель'),('radiator','Радиатор')]:
    if n=='hatch_leaf':box((0,1.05,0),(1.75,2.1,.24),'Ivory',.14);box((0,1.5,.14),(.85,.48,.05),'Glass');box((.60,.95,.17),(.12,.28,.09),'Orange');box((0,.27,.14),(1.4,.15,.05),'Yellow')
    elif n=='launch_lever_base':box((0,.12,0),(.40,.24,.46),'Charcoal');box((0,.25,0),(.23,.05,.32),'Orange')
    elif n=='launch_lever_handle':rod((0,0,0),(0,.32,-.10),.035);cyl((0,.32,-.10),.055,.24,'Orange','x')
    elif n in ['oxygen_station','emergency_oxygen']:
      box((0,.13,0),(.85,.26,.62),'Charcoal');tank((-.22,.85,0),.20,1.22,'y','Steel');tank((.22,.85,0),.20,1.22,'y','Blue');panel((0,1.41,.25),(.51,.28,.16));rod((-.22,1.52,0),(.22,1.52,0),.065)
    elif n=='pilot_seat':box((0,.27,0),(.58,.42,.62),'Charcoal');box((0,.56,0),(.62,.16,.61),'Rubber');box((0,.98,-.25),(.58,.82,.19),'Charcoal');box((0,1.38,-.25),(.37,.24,.17),'Rubber');
    elif n in ['cargo_crate','black_box','radiation_canister']:
      size=(.75,.48,.56) if n=='cargo_crate' else (.34,.25,.36);w,h,d=size;ribbed((0,h/2,0),size,'Yellow' if n=='radiation_canister' else 'Orange');box((0,h*.62,d/2+.02),(w*.38,.09,.04),'Charcoal');box((0,h+.03,0),(w*.45,.06,.10),'Steel')
    elif n in ['cargo_rack','locker']:
      for x in [-.65,.65]:box((x,1.0,0),(.11,2,.60),'Charcoal')
      for y in [.15,.8,1.45,1.95]:box((0,y,0),(1.35,.11,.60),'Ivory')
      if n=='locker':box((0,1.05,.33),(1.20,1.66,.09),'Orange');box((.43,1.05,.40),(.05,.26,.08),'Steel')
    elif n in ['workbench','strategic_table']:
      box((0,.12,0),(1.65,.24,.9),'Charcoal');box((0,.55,0),(.82,.7,.62),'Ivory');box((0,.98,0),(1.7,.16,.95),'Orange');box((0,1.07,0),(1.52,.035,.78),'Glass');
      if n=='strategic_table':ring((0,1.10,0),.35,.019,'Cyan','y')
    elif 'terminal' in n:
      box((0,.10,0),(.80,.20,.62),'Charcoal');box((0,.65,0),(.57,.92,.45),'Ivory');panel((0,1.29,.06),(.85,.56,.29));box((0,1.01,.35),(.72,.12,.23),'Orange')
    elif n=='bunk':box((0,.20,0),(.91,.40,2.0),'Charcoal');box((0,.48,0),(.87,.16,1.95),'Ivory');box((0,.59,-.72),(.72,.14,.38),'Amber')
    elif n in ['generator','gravity_unit','ventilation_unit','hazard_panel','gas_vent']:
      ribbed((0,.72,0),(1.0,1.40,.68),'Ivory');panel((.24,1.1,.38),(.35,.30,.08));
      if n in ['gravity_unit','ventilation_unit']:ring((-.12,.66,.38),.31,.04,'Charcoal','z');cyl((-.12,.66,.40),.25,.06,'Steel','z')
      else:for_dummy=0;box((-.12,.57,.37),(.47,.45,.08),'Yellow' if n=='hazard_panel' else 'Orange');rod((-.34,.26,.36),(-.34,1.22,.36),.045)
    elif n=='access_keypad':panel((0,.15,0),(.22,.30,.08));
    elif n in ['emergency_light','ceiling_light']:box((0,.04,0),(.64,.08,.24),'Charcoal');box((0,.095,0),(.53,.07,.15),'Red' if n=='emergency_light' else 'Amber')
    elif n=='rotor':cyl((0,.08,0),.17,.16,'Steel');
    elif n=='data_pad':panel((0,.16,0),(.34,.32,.06));
    elif n=='sample_vial':tank((0,.14,0),.055,.26,'y','Cyan')
    elif n=='photo_frame':box((0,.13,0),(.30,.26,.04),'Ivory');box((0,.13,.028),(.25,.21,.015),'Blue')
    elif n=='wrist_pda':box((0,.045,0),(.22,.09,.29),'Charcoal');box((0,.098,0),(.18,.03,.23),'Orange');box((0,.12,0),(.14,.02,.18),'Glass');box((0,.135,-.075),(.12,.008,.018),'Cyan')
    elif n=='flashlight':cyl((0,.10,0),.055,.26,'Charcoal','z');cyl((0,.10,.13),.079,.075,'Orange','z');cyl((0,.10,.172),.059,.01,'Amber','z')
    elif n=='lab_pod':cyl((0,.12,0),.55,.24,'Charcoal');cyl((0,1.0,0),.44,1.58,'Glass');ring((0,.35,0),.49,.04,'Cyan','y');ring((0,1.68,0),.49,.04,'Cyan','y');cyl((0,1.87,0),.55,.25,'Ivory')
    elif n=='drone_dock':box((0,.12,0),(1.6,.24,1.55),'Charcoal');ring((0,.26,0),.57,.03,'Cyan','y');
    elif n=='robot_arm':cyl((0,.15,0),.29,.3,'Charcoal');rod((0,.30,0),(.2,1.0,0),.13,'Orange');rod((.2,1.0,0),(.8,1.2,0),.10,'Ivory');cyl((.2,1.0,0),.15,.22,'Steel','z');
    elif n=='fuel_tank':tank((0,.65,0),.42,1.2,'y','Blue')
    elif n in ['solar_panel','radiator']:
      box((0,.05,0),(2.8,.10,1.2),'Charcoal');
      for i in range(8):box((-1.2+i*.34,.115,0),(.30,.03,1.05),'Blue' if n=='solar_panel' else 'Steel')
    if n=='rotor':
      for i in range(6):a=i*math.pi/3;rod((0,.09,0),(.45*math.cos(a),.09,.45*math.sin(a)),.055,'Orange')
    save(n,'Props',desc,n in ['strategic_table','oxygen_station','wrist_pda','lab_pod','launch_lever_handle','generator'])
# exploration exterior proxies
for name,scale,desc in [('derelict_escape_pod',.75,'Аварийная капсула'),('derelict_freighter_small',1.2,'Малый грузовой корабль'),('derelict_freighter_large',2.4,'Крупный корабль'),('derelict_station',3.4,'Орбитальная станция'),('secret_lab_exterior',2.0,'Секретная лаборатория'),('story_wreck',2.8,'Особая сюжетная локация')]:
    s=scale;box((0,s*.8,0),(s*2,s*1.8,s*4),'Charcoal',s*.15);ribbed((0,s*.9,s*1.5),(s*2.1,s*1.7,s*1.5),'Ivory');box((0,s*1.2,s*2.28),(s*1.5,s*.65,s*.12),'Glass');
    for side in [-1,1]:
      tank((side*s*1.2,s*.7,-s*.45),s*.3,s*2,'z','Steel');rod((side*s*.95,s*1.5,-s*1.5),(side*s*1.6,s*1.9,-s*.7),s*.035,'Orange');box((side*s*1.03,s*.9,s*.4),(s*.09,s*.8,s*.9),'Orange')
    if 'station' in name or 'lab' in name:ring((0,s*.9,0),s*2.0,s*.12,'Steel','z',24);rod((-s*2,s*.9,0),(s*2,s*.9,0),s*.09,'Steel')
    for j in range(5):box((-.55*s+j*.26*s,1.77*s,-.9*s),(s*.12,s*.07,s*.9),'Steel')
    save(name,'Exploration',desc+' — внешний прокси, не готовая исследуемая локация.',True)
# component inventory mesh proxies
for name in ['satellite_processor','magnetic_coil','energy_core','gyroscope','filter_module','data_block','hydraulic_actuator','rare_alloy','quantum_module']:
    if name in ['magnetic_coil','gyroscope','energy_core']:
      cyl((0,.12,0),.12,.24,'Charcoal');ring((0,.16,0),.13,.018,'Orange' if name=='magnetic_coil' else 'Cyan','y',16);cyl((0,.25,0),.08,.04,'Steel')
    elif name=='hydraulic_actuator':tank((0,.08,0),.06,.35,'z','Steel');rod((0,.08,.16),(0,.08,.28),.025)
    else:box((0,.065,0),(.24,.13,.20),'Steel' if name=='rare_alloy' else 'Charcoal');box((0,.14,0),(.17,.02,.13),'Cyan' if name=='quantum_module' else 'Orange');
    save(name,'Components','Прокси исследовательского компонента.')
# industrial harvesters
for st in [1,2,3]:
    ribbed((0,.85,0),(1.8+st*.35,1.5,2.5+st*.4),'Ivory');cyl((0,.85,1.65),.66+st*.12,.35,'Charcoal','z');ring((0,.85,1.86),.58+st*.12,.055,'Cyan');
    for x in [-1,1]:tank((x*(1.0+st*.14),.75,-.3),.31,2.0,'z','Orange')
    save(f'harvester_mk_{st}','Endgame','Экспериментальный визуальный прокси промышленного харвестера.',True)
# manifest
(R/'asset_manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2),encoding='utf8')
print('models',len(manifest),'triangles',sum(m['triangles'] for m in manifest))
# create preview sheet via orthographic face rendering, depth sorted
font=ImageFont.truetype('/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf',16)
keys=list(previews); cols=4; cw,ch=300,210; sheet=Image.new('RGB',(cols*cw,math.ceil(len(keys)/cols)*ch),'#151b23');draw=ImageDraw.Draw(sheet)
view=np.array([.8,.58,1.0]);view/=np.linalg.norm(view);right=np.cross([0,1,0],view);right/=np.linalg.norm(right);up=np.cross(view,right);light=np.array([.35,.8,.45]);light/=np.linalg.norm(light)
for i,name in enumerate(keys):
    meshes=previews[name]; vv=np.concatenate([m.vertices for m,ma in meshes]);proj=np.stack([vv@right,vv@up],1); mn=proj.min(0);mx=proj.max(0);center=(mn+mx)/2;scale=min((cw-35)/max(mx[0]-mn[0],.001),(ch-49)/max(mx[1]-mn[1],.001));ox=(i%cols)*cw+cw/2;oy=(i//cols)*ch+(ch-23)/2;fs=[]
    for me,ma in meshes:
     rgb=np.array([int(M[ma][0][j:j+2],16) for j in (1,3,5)]);v=me.vertices; p=np.stack([v@right,v@up],1);dep=v@view
     for face,n in zip(me.faces,me.face_normals):
      if n@view<=0:continue
      col=tuple(np.clip(rgb*(.44+.56*max(0,n@light)),0,255).astype(int));pts=[(float(ox+(p[j,0]-center[0])*scale),float(oy-(p[j,1]-center[1])*scale)) for j in face];fs.append((dep[face].mean(),pts,col))
    for _,pts,col in sorted(fs,key=lambda x:x[0]):draw.polygon(pts,fill=col)
    draw.text(((i%cols)*cw+10,(i//cols)*ch+ch-25),name,fill='#dcdcdc',font=font)
    draw.rectangle(((i%cols)*cw,(i//cols)*ch,(i%cols+1)*cw-1,(i//cols+1)*ch-1),outline='#39434c')
sheet.save(R/'MODEL_PREVIEW.jpg',quality=90)
