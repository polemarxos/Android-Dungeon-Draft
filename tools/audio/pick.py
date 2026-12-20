# Picks Kenney CC0 sounds for Dungeon Draft, makes them mono, trims leading silence,
# fades the tail and normalises the peak. Output: out/<bank>_<n>.ogg
import glob, os, subprocess, sys
import numpy as np
R=os.environ.get('SND_DIR', 'snd')
def F(pat): 
    fs=sorted(glob.glob(R+'/**/'+pat, recursive=True)); fs=[f for f in fs if not f.endswith('.import') and '/out/' not in f]
    assert fs, pat; return fs
banks = {
 'click':   F('click_00[1-5].wav')[:4] if glob.glob(R+'/**/click_001.wav',recursive=True) else F('click_*.wav')[:4],
 'select':  F('select_*.wav')[:4],
 'back':    F('back_*.wav')[:3],
 'error':   F('error_*.wav')[:3],
 'confirm': F('confirmation_*.wav')[:3],
 'toggle':  F('toggle_*.wav')[:3],
 'pick':    F('book_flip_*.ogg'),
 'drop':    F('book_place_*.ogg'),
 'stepstone': F('footstep_concrete_*.ogg'),
 'stepwet':   F('footstep_carpet_*.ogg'),
 'stepsnow':  F('footstep_snow_*.ogg'),
 'punch':   F('impact_punch_medium_*.ogg'),
 'punchbig':F('impact_punch_heavy_*.ogg'),
 'soft':    F('impact_soft_heavy_*.ogg'),
 'slime':   F('impact_soft_medium_*.ogg'),
 'bone':    F('impact_wood_light_*.ogg'),
 'metal':   F('impact_metal_medium_*.ogg'),
 'block':   F('impact_plate_medium_*.ogg'),
 'heavy':   F('impact_metal_heavy_*.ogg'),
 'wood':    F('impact_wood_heavy_*.ogg'),
 'plank':   F('impact_plank_medium_*.ogg'),
 'swing':   F('draw_knife_*.ogg') + F('knife_slice*.ogg'),
 'chop':    F('chop.ogg'),
 'coin':    F('handle_coins*.ogg'),
 'equip':   F('cloth_belt*.ogg') + F('belt_handle_*.ogg') + F('handle_small_leather*.ogg'),
 'latch':   F('metal_latch.ogg') + F('metal_click.ogg'),
 'creak':   F('creak_*.ogg'),
 'dooropen':F('door_open_*.ogg'),
 'doorclose':F('door_close_*.ogg'),
 'cloth':   F('cloth_[0-9].ogg'),
 'pot':     F('metal_pot_*.ogg'),
 'bell':    F('impact_bell_heavy_*.ogg')[:3],
 'glass':   F('impact_glass_light_*.ogg')[:3],
}
os.makedirs(R+'/out', exist_ok=True)
for f in glob.glob(R+'/out/*.ogg'): os.remove(f)
for b, fs in banks.items():
    for i, f in enumerate(fs[:6]):
        o=f'{R}/out/{b}_{i}.ogg'
        raw=subprocess.run(['ffmpeg','-v','error','-i',f,'-ac','1','-ar','44100','-f','f32le','-'],capture_output=True,check=True).stdout
        x=np.frombuffer(raw,np.float32).copy()
        a=np.abs(x); pk=a.max()
        on=np.nonzero(a>pk*0.02)[0]; s0=max(0,on[0]-60); s1=min(len(x),on[-1]+int(0.03*44100))
        x=x[s0:s1]
        n=min(len(x)//4,int(0.02*44100)); x[-n:]*=np.linspace(1,0,n)
        x*=0.7/pk   # peak at -3 dB, room for the codec
        subprocess.run(['ffmpeg','-v','error','-y','-f','f32le','-ar','44100','-ac','1','-i','-','-c:a','libvorbis','-q:a','5',o],input=x.astype(np.float32).tobytes(),check=True)
print(sum(len(v[:6]) for v in banks.values()),'files')
