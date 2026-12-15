from pathlib import Path
from PIL import Image, ImageDraw, ImageFont, ImageFilter
import numpy as np, json, math, shutil
R=Path(__file__).resolve().parent.parent; A=R/'Assets/SpaceCleanerReferenceKit'; S=A/'UI'; S.mkdir(exist_ok=True); T=A/'Textures';T.mkdir(exist_ok=True)
# white line sprites are tintable; antialiased, transparent
names=['mail','catalog','components','research','quests','signals','overview','history','discovery','credits','fuel','oxygen','cargo','capsule','mothership','equipment','debris_cluster','component','experimental','tracked','danger','arrow_up','arrow_down','favorite','lock','check','close','back','unread','signal_sos','signal_unknown','signal_encrypted','signal_archive','signal_mysterious','contract','story','exploration','event','hand','magnet','cutter','harpoon','gravity_collector','net','shredder','flashlight','scanner','play','pause','power','gravity','atmosphere','access','settings','shop_available','radio','warning','drones','filter','sort','pin','recycle','map']
def render(name):
 im=Image.new('RGBA',(256,256));d=ImageDraw.Draw(im); c=(255,255,255,255); w=11
 def L(*p):d.line([(int(x*2),int(y*2)) for x,y in p],fill=c,width=w,joint='curve')
 def rect(x,y,a,b,r=3):d.rounded_rectangle((x*2,y*2,a*2,b*2),radius=r*2,outline=c,width=w)
 def ell(x,y,a,b):d.ellipse((x*2,y*2,a*2,b*2),outline=c,width=w)
 def poly(*p):L(*p,p[0])
 if name in ['mail','unread']:rect(17,32,111,96);L((18,34),(64,69),(110,34));L((18,95),(48,69));L((110,95),(80,69));
 elif name in ['catalog','cargo','component','components','equipment','debris_cluster']:poly((64,16),(108,39),(108,89),(64,113),(20,89),(20,39));L((20,39),(64,64),(108,39));L((64,64),(64,113));
 elif name in ['research','experimental']:ell(18,46,110,82);ell(46,18,82,110);L((30,30),(98,98));ell(59,59,69,69)
 elif name in ['quests','contract','story','history','signal_archive']:rect(30,18,101,112);L((44,43),(84,43));L((44,61),(84,61));L((44,80),(72,80));
 elif name in ['signals','signal_sos','signal_unknown','signal_encrypted','signal_mysterious','radio']:L((12,67),(29,67),(39,38),(52,92),(66,28),(79,84),(92,55),(115,55));
 elif name in ['credits','fuel','oxygen']: 
  if name=='credits':ell(18,18,110,110);L((82,42),(49,42),(38,52),(38,76),(49,86),(82,86));L((31,59),(71,59));L((31,69),(71,69))
  elif name=='fuel':poly((64,12),(99,63),(105,82),(94,103),(64,116),(34,103),(23,82),(29,63));L((39,83),(49,99),(63,102))
  else:ell(20,30,77,94);L((88,65),(107,65),(112,73),(88,94),(112,94))
 elif name in ['capsule','mothership','drones']:poly((20,87),(20,52),(45,23),(86,23),(109,52),(109,87),(85,101),(42,101));L((30,53),(99,53));L((42,102),(42,112));L((85,102),(85,112))
 elif name in ['danger','warning']:poly((64,15),(115,108),(13,108));L((64,43),(64,76));ell(61,87,67,93)
 elif name in ['arrow_up','arrow_down']:ys=(35,86) if name=='arrow_up' else (90,39);L((22,ys[1]),(64,ys[0]),(106,ys[1]))
 elif name in ['favorite','pin','tracked','discovery','exploration','event','map','overview','scanner']:poly((64,13),(82,46),(116,64),(82,82),(64,115),(46,82),(12,64),(46,46));ell(52,52,76,76)
 elif name=='lock':rect(30,57,98,111);d.arc((42*2,17*2,86*2,78*2),180,360,fill=c,width=w);L((64,75),(64,92))
 elif name=='check':L((23,66),(51,94),(105,30))
 elif name=='close':L((30,30),(98,98));L((98,30),(30,98))
 elif name=='back':L((61,25),(20,64),(61,103));L((20,64),(110,64))
 elif name=='play':poly((39,21),(105,64),(39,107))
 elif name=='pause':rect(29,23,49,105);rect(79,23,99,105)
 elif name in ['magnet','gravity_collector']:L((25,24),(25,76),(35,97),(64,107),(93,97),(103,76),(103,24));L((25,50),(44,50),(44,24));L((103,50),(84,50),(84,24))
 elif name in ['cutter','harpoon','flashlight','shredder']:poly((19,80),(66,32),(99,45),(110,60),(57,105));L((66,32),(83,16),(115,35));
 elif name=='hand':poly((30,63),(30,38),(42,31),(48,58),(48,19),(62,16),(66,55),(72,24),(83,26),(83,64),(96,46),(108,52),(105,83),(90,110),(48,110));
 elif name=='net':poly((12,29),(115,29),(88,107),(40,107));L((35,29),(53,107));L((91,29),(75,107));L((25,60),(103,60));L((33,84),(95,84))
 elif name=='power':L((64,13),(64,61));d.arc((20*2,24*2,108*2,112*2),-55,235,fill=c,width=w)
 elif name=='gravity':L((22,30),(64,74),(106,30));L((22,65),(64,109),(106,65))
 elif name=='atmosphere':ell(15,15,113,113);L((22,49),(105,49));L((22,79),(105,79))
 elif name in ['access','settings','filter','sort','shop_available','recycle']:rect(24,24,104,104);L((39,47),(89,47));L((39,64),(89,64));L((39,81),(73,81))
 else:ell(20,20,108,108);L((40,64),(88,64))
 if name=='unread':d.ellipse((183,32,223,72),fill=c)
 return im.resize((128,128),Image.Resampling.LANCZOS)
for n in names:render(n).save(S/(n+'.png'))
# reusable nine-slice surfaces; white border can tint; backgrounds transparent; alpha as specified
for name,bg,edge in [('panel_dark',(12,26,34,225),(56,221,235,190)),('panel_selected',(46,38,25,240),(244,119,33,255)),('panel_warning',(44,19,24,240),(231,77,77,255)),('panel_neutral',(15,25,32,230),(170,188,198,180))]:
 im=Image.new('RGBA',(128,128));d=ImageDraw.Draw(im);d.rounded_rectangle((2,2,125,125),radius=10,fill=bg,outline=edge,width=2);im.save(S/(name+'.png'))
for n,on in [('checkbox_off',False),('checkbox_on',True)]:
 im=Image.new('RGBA',(64,64));d=ImageDraw.Draw(im);d.rounded_rectangle((5,5,58,58),radius=8,fill=(17,31,42,255),outline=(56,221,235,255),width=3)
 if on:d.line([(16,32),(27,44),(48,19)],fill=(56,221,235,255),width=6,joint='curve')
 im.save(S/(n+'.png'))
for n in ['compass_tick_major','compass_tick_minor','crosshair','segment_fill','segment_empty','signal_strength','compass_edge_fade']:
 im=Image.new('RGBA',(128,128));d=ImageDraw.Draw(im);c=(255,255,255,255)
 if 'tick' in n:d.rectangle((61,5,66,80 if 'major' in n else 40),fill=c)
 elif n=='crosshair':
  for p in [(17,63,49,65),(79,63,111,65),(63,17,65,49),(63,79,65,111)]:d.rectangle(p,fill=c)
 elif n=='signal_strength':
  for i in range(5):d.rectangle((10+i*23,112-(i+1)*19,25+i*23,112),fill=c)
 elif n=='compass_edge_fade':
  for x in range(128):d.line((x,62,x,65),fill=(255,255,255,int(255*min(1,x/24,(127-x)/24))))
 else:d.rounded_rectangle((6,48,122,80),radius=4,fill=(255,255,255,255 if n=='segment_fill' else 55))
 im.save(S/(n+'.png'))
# tileable procedural maps; base color + metallic smoothness URP + normal; low amplitude for blockout
palette={'Ivory':('#DEDCD5',.62,.50),'Orange':('#F47721',.48,.48),'Charcoal':('#30343C',.74,.40),'Steel':('#89949C',.88,.57),'Yellow':('#F4BD37',.30,.45),'Blue':('#234C82',.40,.55),'Cyan':('#38DDEB',.15,.65),'Amber':('#FFBA63',.10,.55),'Red':('#E74D4D',.15,.45),'Glass':('#173947',.45,.82),'Rubber':('#171B20',.02,.25)}
rng=np.random.default_rng(20261215); N=512
for name,(he,met,sm) in palette.items():
 folder=T/name;folder.mkdir(exist_ok=True);rgb=np.array([int(he[i:i+2],16) for i in (1,3,5)]);x,y=np.meshgrid(np.arange(N)/N,np.arange(N)/N);noise=.025*rng.normal(size=(N,N))+.024*np.sin(2*np.pi*(3*x+2*y))+.015*np.sin(2*np.pi*(7*x-5*y));
 if name in ['Cyan','Amber','Red','Glass']:noise*=.2
 arr=np.clip(rgb[None,None,:]*(1+noise[:,:,None]),0,255).astype('uint8');Image.fromarray(arr,'RGB').save(folder/'BaseColor.png');
 metal=np.zeros((N,N,4),dtype=np.uint8);metal[:,:,0]=int(255*met);metal[:,:,3]=np.clip((sm+noise)*255,0,255).astype('uint8');Image.fromarray(metal,'RGBA').save(folder/'MetallicSmoothness.png')
 gx=(np.roll(noise,1,1)-np.roll(noise,-1,1))*.35;gy=(np.roll(noise,1,0)-np.roll(noise,-1,0))*.35;z=np.ones_like(gx);l=np.sqrt(gx*gx+gy*gy+z*z);normal=np.stack([gx/l,gy/l,z/l],-1);Image.fromarray(((normal*.5+.5)*255).astype('uint8'),'RGB').save(folder/'Normal.png')
# UI preview contact sheet
font=ImageFont.truetype('/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf',12);files=sorted(S.glob('*.png'));out=Image.new('RGB',(960,math.ceil(len(files)/8)*91),'#101b25');d=ImageDraw.Draw(out)
for i,p in enumerate(files):
 im=Image.open(p).convert('RGBA');im.thumbnail((55,55));x=(i%8)*120;y=(i//8)*91;out.paste(im,(x+(120-im.width)//2,y+6),im);d.text((x+4,y+67),p.stem[:19],font=font,fill='#d8e5ee')
out.save(R/'UI_PREVIEW.jpg',quality=91)
print('sprites',len(files),'textures',len(list(T.rglob('*.png'))))
