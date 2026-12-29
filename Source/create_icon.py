from pathlib import Path
from PIL import Image,ImageDraw
# Original cube and magnifier concept approved for next release.
S=1024; scale=S/120
im=Image.new('RGBA',(S,S),(0,0,0,0)); d=ImageDraw.Draw(im)
def p(coords):return [(round(x*scale),round(y*scale)) for x,y in coords]
def box(coords):return tuple(round(a*scale) for a in coords)
d.rounded_rectangle(box((3,3,117,117)),radius=round(22*scale),fill='#15232D',outline='#344854',width=round(1.3*scale))
d.polygon(p([(46,14),(80,32),(46,51),(12,32)]),fill='#A2EDDA')
d.polygon(p([(12,32),(46,51),(46,89),(12,70)]),fill='#349C89')
d.polygon(p([(46,51),(80,32),(80,70),(46,89)]),fill='#65CDB8')
d.line(p([(90,87),(107,104)]),fill='#15232D',width=round(15*scale));d.line(p([(92,89),(106,103)]),fill='#78E4CE',width=round(10*scale));d.ellipse(box((101,98,111,108)),fill='#78E4CE')
d.ellipse(box((53,47,105,99)),fill='#15232D');d.ellipse(box((58,52,100,94)),outline='#78E4CE',width=round(7*scale))
base=Path(__file__).parent; im=im.resize((256,256),Image.Resampling.LANCZOS);im.save(base/'app-icon.png');im.save(base/'app.ico',sizes=[(16,16),(24,24),(32,32),(48,48),(64,64),(128,128),(256,256)])
print('icon sizes',Image.open(base/'app.ico').ico.sizes())
