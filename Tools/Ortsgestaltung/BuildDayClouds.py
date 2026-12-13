"""Extract sun-aligned cloud optical contrast from the project's two HDR panoramas.
Only the daylight material references the resulting linear, periodic lookup.
"""
from pathlib import Path
import cv2
import numpy as np

root = Path(__file__).resolve().parents[2]
sky = root / "Assets/ExternalPacks/Resources/ExteriorPack/Sky"


def read(path):
    hdr = cv2.imread(str(path),cv2.IMREAD_UNCHANGED)
    if hdr is None:
        raise ValueError(path)
    return cv2.resize(hdr,(4096,2048),interpolation=cv2.INTER_AREA)


def luminance(image):
    return image @ np.float32([.0722,.7152,.2126])


def sun_position(luma):
    y,x = np.unravel_index(np.argmax(luma[:1024]),(1024,4096))
    return x,(.5-(y+.5)/2048)*np.pi


clouds = luminance(read(root / "Assets/Resources/NeonNature/DaySky.hdr"))
clear = luminance(read(sky / "Qwantani.hdr"))
xc,ac = sun_position(clouds)
xs,at = sun_position(clear)
# Remove broad sky radiance, retaining the photographed cloud shading and silver linings.
reference = np.percentile(clouds,19,axis=1)
ratio = clouds / np.maximum(reference[:,None],.018)
# Don't duplicate the solar disc or its broad aureole in the cloud mask.
row,col = np.indices(ratio.shape)
bearing = ((col-xc+2048)%4096-2048)*(2*np.pi/4096)
alt = (.5-(row+.5)/2048)*np.pi
cosine = np.sin(alt)*np.sin(ac)+np.cos(alt)*np.cos(ac)*np.cos(bearing)
fade = np.clip((1-cosine)/.017,0,1)
stops = np.clip(np.log2(np.maximum(.25,ratio)),-1,2.8)*fade
# Map a horizontal cloud layer between two solar elevations, retaining the horizon and zenith.
v,u = np.indices((512,2048),dtype=np.float32)
elevation = (1-(v+.5)/512)*np.pi/2
source_elev = np.arctan(np.tan(elevation)*np.tan(ac)/np.tan(at))
map_y = (1024-source_elev*2048/np.pi-.5).astype(np.float32)
map_x = np.mod((u+.5)*2-.5+xc-xs,4096).astype(np.float32)
result = cv2.remap(stops.astype(np.float32),map_x,map_y,cv2.INTER_LINEAR,borderMode=cv2.BORDER_WRAP)
cv2.imwrite(str(sky / "DayCloudLight.png"),np.uint8(np.clip((result+1)/3.8,0,1)*255+.5))
print("Cloud and clear sun elevation:",np.degrees([ac,at]))
